using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Mapping;
using ArchitectureEngine.Core.Metadata;
using ArchitectureEngine.Core.Query;
using ArchitectureEngine.Core.Store;

namespace ArchitectureEngine.Core.Services;

/// <summary>The use cases of one page. Controllers and app code call this.</summary>
/// <typeparam name="TModel">Page model.</typeparam>
public interface ICrudService<TModel> where TModel : class
{
    /// <summary>Lists one page of rows.</summary>
    Task<PagedResult<TModel>> ListAsync(PageQuery query, CancellationToken cancellationToken = default);

    /// <summary>Gets one row by id (typed, or text to parse). Throws <see cref="CrudNotFoundException"/>.</summary>
    Task<TModel> GetAsync(object id, CancellationToken cancellationToken = default);

    /// <summary>Creates a row and returns it as stored.</summary>
    Task<TModel> CreateAsync(TModel model, CancellationToken cancellationToken = default);

    /// <summary>Updates a row and returns it as stored.</summary>
    Task<TModel> UpdateAsync(object id, TModel model, CancellationToken cancellationToken = default);

    /// <summary>Deletes a row.</summary>
    Task DeleteAsync(object id, CancellationToken cancellationToken = default);

    /// <summary>True when no other row has this value for a <c>[Unique]</c> field.</summary>
    Task<bool> IsUniqueAsync(string field, string? value, object? excludeId, CancellationToken cancellationToken = default);
}

/// <summary>Dependencies of <see cref="CrudService{TModel, TEntity}"/>, bundled so subclass constructors stay stable.</summary>
/// <typeparam name="TModel">Page model.</typeparam>
/// <typeparam name="TEntity">Entity.</typeparam>
public class CrudServiceContext<TModel, TEntity>(
    PageRegistry registry,
    ICrudStore store,
    CrudQueryBuilder<TModel, TEntity> query,
    PageMapper<TModel, TEntity> mapper,
    IEnumerable<ICrudHooks<TModel>> hooks,
    ValueParser parser,
    ITenantContext tenant,
    IServiceProvider services)
    where TModel : class
    where TEntity : class
{
    /// <summary>The page.</summary>
    public virtual PageMetadata Page { get; } = (registry ?? throw new ArgumentNullException(nameof(registry))).GetByModel(typeof(TModel));

    /// <summary>Persistence.</summary>
    public virtual ICrudStore Store { get; } = store;

    /// <summary>Query building.</summary>
    public virtual CrudQueryBuilder<TModel, TEntity> Query { get; } = query;

    /// <summary>Mapping.</summary>
    public virtual PageMapper<TModel, TEntity> Mapper { get; } = mapper;

    /// <summary>Registered hooks for this page.</summary>
    public virtual IReadOnlyList<ICrudHooks<TModel>> Hooks { get; } = hooks?.ToList() ?? [];

    /// <summary>Text-to-value parsing.</summary>
    public virtual ValueParser Parser { get; } = parser;

    /// <summary>The caller's tenant.</summary>
    public virtual ITenantContext Tenant { get; } = tenant;

    /// <summary>The request's service provider (used by validation attributes).</summary>
    public virtual IServiceProvider Services { get; } = services;
}

/// <summary>
/// Default use-case pipeline for a page. Every step is virtual: subclass and override only the step
/// you need. Subclasses are discovered automatically (no registration).
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
/// <typeparam name="TEntity">Entity.</typeparam>
public class CrudService<TModel, TEntity>(CrudServiceContext<TModel, TEntity> context) : ICrudService<TModel>
    where TModel : class
    where TEntity : class
{
    /// <summary>Dependencies.</summary>
    protected virtual CrudServiceContext<TModel, TEntity> Context { get; } = context ?? throw new ArgumentNullException(nameof(context));

    /// <summary>The page.</summary>
    protected virtual PageMetadata PageMetadata => Context.Page;

    // ---------------------------------------------------------------- queries

    /// <inheritdoc />
    public virtual async Task<PagedResult<TModel>> ListAsync(PageQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (page, size) = Context.Query.NormalizePaging(query.Page, query.Size);
        var filtered = BuildListQuery(query);

        var total = await Context.Store.CountAsync(filtered, cancellationToken).ConfigureAwait(false);
        var items = await Context.Store.ToListAsync(Context.Query.ApplyPaging(Project(filtered), page, size), cancellationToken)
            .ConfigureAwait(false);

        return new PagedResult<TModel>(items, total, page, size);
    }

    /// <inheritdoc />
    public virtual async Task<TModel> GetAsync(object id, CancellationToken cancellationToken = default)
    {
        var key = Context.Query.ParseKey(id);
        var query = Project(Context.Query.ApplyFixedFilters(BaseQuery()).Where(Context.Query.KeyEquals(key)));
        return await Context.Store.FirstOrDefaultAsync(query, cancellationToken).ConfigureAwait(false)
            ?? throw NotFound(id);
    }

    /// <inheritdoc />
    public virtual async Task<bool> IsUniqueAsync(string field, string? value, object? excludeId, CancellationToken cancellationToken = default)
    {
        var property = PageMetadata.Find(field ?? string.Empty);
        if (property is not { IsUnique: true })
            throw new CrudValidationException("field", $"'{field}' isn't a unique field.");

        var typed = ParseFieldValue(property, value);
        var key = excludeId is null ? null : Context.Query.ParseKey(excludeId);
        return !await ExistsWithValueAsync(property, typed, key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The base query for this page: no tracking, limited to rows the caller may read. Override to add includes or scoping.</summary>
    protected virtual IQueryable<TEntity> BaseQuery() =>
        Context.Query.ApplyTenantScope(Context.Store.Query<TEntity>(), Context.Tenant, forWrite: false);

    /// <summary>The filtered, sorted list query (before projection and paging).</summary>
    protected virtual IQueryable<TEntity> BuildListQuery(PageQuery query) => Context.Query.Apply(BaseQuery(), query);

    /// <summary>Projects entities to page models in SQL.</summary>
    protected virtual IQueryable<TModel> Project(IQueryable<TEntity> query) => query.Select(Context.Mapper.Projection);

    // ---------------------------------------------------------------- commands

    /// <inheritdoc />
    public virtual async Task<TModel> CreateAsync(TModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        EnsureCanWrite();
        await ValidateAsync(model, existingKey: null, cancellationToken).ConfigureAwait(false);
        await OnBeforeSaveAsync(model, isNew: true, cancellationToken).ConfigureAwait(false);

        var entity = CreateEntity();
        await MapToEntityAsync(model, entity, isNew: true, cancellationToken).ConfigureAwait(false);
        await StampAsync(entity, isNew: true, cancellationToken).ConfigureAwait(false);
        await PersistAsync(entity, isNew: true, cancellationToken).ConfigureAwait(false);

        var saved = await MapToModelAsync(entity, cancellationToken).ConfigureAwait(false);
        await OnAfterSaveAsync(saved, isNew: true, cancellationToken).ConfigureAwait(false);
        return saved;
    }

    /// <inheritdoc />
    public virtual async Task<TModel> UpdateAsync(object id, TModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        EnsureCanWrite();
        var key = Context.Query.ParseKey(id);
        var entity = await FindForUpdateAsync(key, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);

        await ValidateAsync(model, key, cancellationToken).ConfigureAwait(false);
        await OnBeforeSaveAsync(model, isNew: false, cancellationToken).ConfigureAwait(false);

        await MapToEntityAsync(model, entity, isNew: false, cancellationToken).ConfigureAwait(false);
        await StampAsync(entity, isNew: false, cancellationToken).ConfigureAwait(false);
        await PersistAsync(entity, isNew: false, cancellationToken).ConfigureAwait(false);

        var saved = await MapToModelAsync(entity, cancellationToken).ConfigureAwait(false);
        await OnAfterSaveAsync(saved, isNew: false, cancellationToken).ConfigureAwait(false);
        return saved;
    }

    /// <inheritdoc />
    public virtual async Task DeleteAsync(object id, CancellationToken cancellationToken = default)
    {
        EnsureCanWrite();
        var key = Context.Query.ParseKey(id);
        var entity = await FindForUpdateAsync(key, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);

        await OnBeforeDeleteAsync(key, cancellationToken).ConfigureAwait(false);
        await RemoveAsync(entity, cancellationToken).ConfigureAwait(false);
        await OnAfterDeleteAsync(key, cancellationToken).ConfigureAwait(false);
    }

    // ---------------------------------------------------------------- steps

    /// <summary>
    /// Loads a tracked entity by key, limited to rows the caller may change (tenant scope, fixed filters).
    /// Another tenant's row is simply not found (404), so its existence isn't revealed.
    /// </summary>
    protected virtual Task<TEntity?> FindForUpdateAsync(object key, CancellationToken cancellationToken)
    {
        var scoped = Context.Query.ApplyTenantScope(Context.Store.QueryForUpdate<TEntity>(), Context.Tenant, forWrite: true);
        var query = Context.Query.ApplyFixedFilters(scoped).Where(Context.Query.KeyEquals(key));
        return Context.Store.FirstOrDefaultAsync(query, cancellationToken);
    }

    /// <summary>Checks write rights that don't depend on the row: shared (global) pages are written by the host only.</summary>
    protected virtual void EnsureCanWrite()
    {
        if (PageMetadata.Tenancy == PageTenancy.Shared && !Context.Tenant.IsHost)
            throw new CrudForbiddenException($"'{PageMetadata.Id}' is shared data; only the host can change it.");
    }

    /// <summary>
    /// Validates the model: DataAnnotations on every property, then <c>[Unique]</c> checks.
    /// Throws <see cref="CrudValidationException"/> with all errors.
    /// </summary>
    protected virtual async Task ValidateAsync(TModel model, object? existingKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string field, string message)
        {
            if (!errors.TryGetValue(field, out var list)) errors[field] = list = [];
            list.Add(message);
        }

        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model, Context.Services, items: null), results, validateAllProperties: true);
        foreach (var result in results)
        {
            var members = result.MemberNames.Any() ? result.MemberNames : [string.Empty];
            foreach (var member in members)
                Add(JsonNamingPolicy.CamelCase.ConvertName(member), result.ErrorMessage ?? "Invalid value.");
        }

        foreach (var property in PageMetadata.Properties.Where(p => p.IsUnique && !errors.ContainsKey(p.JsonName)))
        {
            var value = property.Property.GetValue(model);
            if (value is null || value is string { Length: 0 })
                continue;
            if (await ExistsWithValueAsync(property, value, existingKey, cancellationToken).ConfigureAwait(false))
                Add(property.JsonName, $"{property.Label} '{value}' is already used.");
        }

        if (errors.Count > 0)
            throw new CrudValidationException(errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
    }

    /// <summary>True when another row (not <paramref name="excludeKey"/>) has this value.</summary>
    protected virtual Task<bool> ExistsWithValueAsync(PropertyMetadata property, object? value, object? excludeKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(property);
        var source = property.UniquePerTenant ? BaseQuery() : Context.Store.Query<TEntity>();
        var query = Context.Query.ApplyFixedFilters(source).Where(Context.Query.PropertyEquals(property, value));
        if (excludeKey is not null)
            query = query.Where(Context.Query.KeyNotEquals(excludeKey));
        return Context.Store.AnyAsync(query, cancellationToken);
    }

    /// <summary>Parses a text value for a field to its entity type.</summary>
    protected virtual object? ParseFieldValue(PropertyMetadata property, string? value)
    {
        ArgumentNullException.ThrowIfNull(property);
        return Context.Parser.Parse(value, property.EntityType!, property.JsonName);
    }

    /// <summary>Runs <see cref="ICrudHooks{TModel}.BeforeSaveAsync"/> on every hook.</summary>
    protected virtual async Task OnBeforeSaveAsync(TModel model, bool isNew, CancellationToken cancellationToken)
    {
        foreach (var hook in Context.Hooks)
            await hook.BeforeSaveAsync(model, isNew, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs <see cref="ICrudHooks{TModel}.AfterSaveAsync"/> on every hook.</summary>
    protected virtual async Task OnAfterSaveAsync(TModel model, bool isNew, CancellationToken cancellationToken)
    {
        foreach (var hook in Context.Hooks)
            await hook.AfterSaveAsync(model, isNew, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs <see cref="ICrudHooks{TModel}.BeforeDeleteAsync"/> on every hook.</summary>
    protected virtual async Task OnBeforeDeleteAsync(object key, CancellationToken cancellationToken)
    {
        foreach (var hook in Context.Hooks)
            await hook.BeforeDeleteAsync(key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs <see cref="ICrudHooks{TModel}.AfterDeleteAsync"/> on every hook.</summary>
    protected virtual async Task OnAfterDeleteAsync(object key, CancellationToken cancellationToken)
    {
        foreach (var hook in Context.Hooks)
            await hook.AfterDeleteAsync(key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates a new entity.</summary>
    protected virtual TEntity CreateEntity() => Context.Mapper.CreateEntity();

    /// <summary>Copies the model's fields onto the entity. Override to call domain methods (DDD).</summary>
    protected virtual Task MapToEntityAsync(TModel model, TEntity entity, bool isNew, CancellationToken cancellationToken) =>
        Context.Mapper.MapToEntityAsync(model, entity, isNew, cancellationToken);

    /// <summary>
    /// Sets engine-managed columns before saving. New rows on tenant pages get the active tenant (never a
    /// value from the request); the tenant of an existing row never changes.
    /// </summary>
    protected virtual Task StampAsync(TEntity entity, bool isNew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (!isNew || PageMetadata.TenantProperty is not { } tenantProperty)
            return Task.CompletedTask;

        var tenantId = Context.Tenant.TenantId;
        if (tenantId is null && PageMetadata.Tenancy == PageTenancy.Tenant)
            throw new CrudForbiddenException($"Creating '{PageMetadata.ItemTitle}' needs an active tenant.");
        if (tenantId is null && !Context.Tenant.IsHost)
            throw new CrudForbiddenException($"'{PageMetadata.Id}' needs an active tenant.");

        tenantProperty.SetValue(entity, tenantId); // null = shared row (host only, SharedWithTenantRows)
        return Task.CompletedTask;
    }

    /// <summary>Adds (when new) and saves.</summary>
    protected virtual Task PersistAsync(TEntity entity, bool isNew, CancellationToken cancellationToken)
    {
        if (isNew)
            Context.Store.Add(entity);
        return Context.Store.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Removes and saves.</summary>
    protected virtual Task RemoveAsync(TEntity entity, CancellationToken cancellationToken)
    {
        Context.Store.Remove(entity);
        return Context.Store.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Reloads the saved row through the projection, so computed values are current.</summary>
    protected virtual Task<TModel> MapToModelAsync(TEntity entity, CancellationToken cancellationToken) =>
        GetAsync(Context.Mapper.GetEntityKey(entity), cancellationToken);

    /// <summary>Creates the not-found error.</summary>
    protected virtual CrudNotFoundException NotFound(object id) => new(PageMetadata.Id, id);
}
