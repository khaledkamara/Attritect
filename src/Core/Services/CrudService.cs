using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using Attritect.Abstractions;
using Attritect.Core.Events;
using Attritect.Core.Localization;
using Attritect.Core.Mapping;
using Attritect.Core.Metadata;
using Attritect.Core.Query;
using Attritect.Core.Store;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.Core.Services;

/// <summary>
/// A page as a source of lookup options and foreign-key checks. Resolved by page id
/// (keyed DI service), so one page can validate keys that point to another.
/// </summary>
public interface ICrudLookupSource
{
    /// <summary>
    /// Options (key + text) visible to the caller: text containing <paramref name="search"/>, and/or the given
    /// <paramref name="ids"/> (to label existing values). Ordered by text.
    /// </summary>
    Task<IReadOnlyList<LookupItem>> LookupAsync(string? search, IReadOnlyList<string>? ids, int take, CancellationToken cancellationToken = default);

    /// <summary>True when the row exists and the caller may see it (tenant scope, fixed filters).</summary>
    Task<bool> IsVisibleAsync(object id, CancellationToken cancellationToken = default);
}

/// <summary>The use cases of one page. Controllers and app code call this.</summary>
/// <typeparam name="TModel">Page model.</typeparam>
public interface ICrudService<TModel> : ICrudLookupSource where TModel : class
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

    /// <summary>
    /// True when no other row has this value for a <c>[Unique]</c> field. <paramref name="otherValues"/> (JSON names)
    /// gives the value a <c>[Unique(Within = ...)]</c> field is unique within, e.g. <c>buildingId</c>.
    /// </summary>
    Task<bool> IsUniqueAsync(string field, string? value, object? excludeId, IReadOnlyDictionary<string, string?> otherValues,
        CancellationToken cancellationToken = default) =>
        IsUniqueAsync(field, value, excludeId, cancellationToken);

    /// <summary>
    /// The key of the row the caller can see whose <c>[Unique]</c> field has this value, or null. Imports use it to
    /// update existing rows.
    /// </summary>
    Task<object?> FindKeyAsync(string field, string? value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates as a create (<paramref name="id"/> null) or an update of that row would, without saving:
    /// field rules, unique values, references and <c>Validating</c> handlers. Throws
    /// <see cref="CrudValidationException"/> with every error. Used by import checks and forms.
    /// </summary>
    Task ValidateAsync(TModel model, object? id = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a row with the given key instead of a generated one, e.g. to bring back a hard-deleted row under
    /// its old key. Same validation, events and stamping as a create. Throws <see cref="CrudConflictException"/>
    /// when the key is already used (by any row) or the database refuses an explicit key (e.g. SQL Server
    /// identity columns: the EF store switches <c>IDENTITY_INSERT</c> on for that save).
    /// </summary>
    Task<TModel> CreateWithKeyAsync(TModel model, object key, CancellationToken cancellationToken = default);

    /// <summary>Soft-deleted rows (soft-delete pages only), with the same filters, sort and paging as a list.</summary>
    Task<PagedResult<TModel>> ListDeletedAsync(PageQuery query, CancellationToken cancellationToken = default);

    /// <summary>Brings a soft-deleted row back (same key) and returns it.</summary>
    Task<TModel> RestoreAsync(object id, CancellationToken cancellationToken = default);

    /// <summary>Removes a soft-deleted row from the database for good.</summary>
    Task PurgeAsync(object id, CancellationToken cancellationToken = default);
}

/// <summary>Dependencies of <see cref="CrudService{TModel, TEntity}"/>, bundled so subclass constructors stay stable.</summary>
/// <typeparam name="TModel">Page model.</typeparam>
/// <typeparam name="TEntity">Entity.</typeparam>
public class CrudServiceContext<TModel, TEntity>(
    PageRegistry registry,
    ICrudStoreProvider stores,
    IPageReader<TModel> reader,
    CrudQueryBuilder<TModel, TEntity> query,
    PageMapper<TModel, TEntity> mapper,
    IEnumerable<ICrudBehavior<TModel>> behaviors,
    CrudEventPublisher events,
    ValueParser parser,
    ITenantContext tenant,
    CrudText text,
    IServiceProvider services,
    Attritect.Core.Security.CrudAccess access)
    where TModel : class
    where TEntity : class
{
    /// <summary>Field and row access of the current caller.</summary>
    public virtual Attritect.Core.Security.CrudAccess Access { get; } = access;

    /// <summary>All pages (for lookups and parents).</summary>
    public virtual PageRegistry Registry { get; } = registry ?? throw new ArgumentNullException(nameof(registry));

    /// <summary>The page.</summary>
    public virtual PageMetadata Page { get; } = (registry ?? throw new ArgumentNullException(nameof(registry))).GetByModel(typeof(TModel));

    /// <summary>Store selection (read side, write side; per page, e.g. for tenant databases).</summary>
    public virtual ICrudStoreProvider Stores { get; } = stores;

    /// <summary>The write side for this page: changes and consistent reads.</summary>
    public virtual ICrudWriteStore Writes => Stores.WriteStore(Page);

    /// <summary>The read side for this page: lists, gets and lookups (entity or read entity).</summary>
    public virtual IPageReader<TModel> Reader { get; } = reader;

    /// <summary>Query building.</summary>
    public virtual CrudQueryBuilder<TModel, TEntity> Query { get; } = query;

    /// <summary>Mapping.</summary>
    public virtual PageMapper<TModel, TEntity> Mapper { get; } = mapper;

    /// <summary>Behaviors wrapping each operation, outermost first.</summary>
    public virtual IReadOnlyList<ICrudBehavior<TModel>> Behaviors { get; } =
        (behaviors ?? []).OrderBy(b => b.Order).ThenBy(b => b.GetType().FullName, StringComparer.Ordinal).ToList();

    /// <summary>Event publishing.</summary>
    public virtual CrudEventPublisher Events { get; } = events;

    /// <summary>Text-to-value parsing.</summary>
    public virtual ValueParser Parser { get; } = parser;

    /// <summary>The caller's tenant.</summary>
    public virtual ITenantContext Tenant { get; } = tenant;

    /// <summary>Translation of messages and labels.</summary>
    public virtual CrudText Text { get; } = text;

    /// <summary>The request's service provider (validation attributes, events).</summary>
    public virtual IServiceProvider Services { get; } = services;

    /// <summary>The request's unit of work; while it's active, saves join its transaction.</summary>
    public virtual CrudUnitOfWork? UnitOfWork => Services.GetService<CrudUnitOfWork>();
}

/// <summary>
/// Default use-case pipeline for a page. Each public operation runs the behaviors, then its <c>...CoreAsync</c>
/// step, which publishes events around the work. Every step is virtual: subclass and override only the step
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

    // ================================================================ permissions in the service (opt-in)

    /// <summary>
    /// With <see cref="CrudEngineOptions.EnforcePermissionsInService"/>, checks the caller's page permission for an
    /// operation called from code (the HTTP API checks before calling). Without the option, nothing.
    /// </summary>
    protected virtual async Task EnsurePermittedAsync(CrudAction action, CancellationToken cancellationToken)
    {
        if (!Context.Services.GetRequiredService<CrudEngineOptions>().EnforcePermissionsInService) return;
        var permissions = Context.Services.GetService<ICrudPermissionProvider>();
        if (permissions is null || !await permissions.IsAllowedAsync(PageMetadata.Permission, action, cancellationToken).ConfigureAwait(false))
            throw new CrudForbiddenException(Context.Text.Format("You don't have permission for this action on '{0}'.", PageMetadata.Id));
    }

    /// <summary>Runs an operation after <see cref="EnsurePermittedAsync"/>.</summary>
    protected virtual async Task<T> EnforcedAsync<T>(CrudAction action, Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await EnsurePermittedAsync(action, cancellationToken).ConfigureAwait(false);
        return await operation().ConfigureAwait(false);
    }

    /// <summary>Runs an operation after <see cref="EnsurePermittedAsync"/>.</summary>
    protected virtual async Task EnforcedAsync(CrudAction action, Func<Task> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await EnsurePermittedAsync(action, cancellationToken).ConfigureAwait(false);
        await operation().ConfigureAwait(false);
    }

    // ================================================================ public operations (behaviors → core)

    /// <inheritdoc />
    public virtual Task<PagedResult<TModel>> ListAsync(PageQuery query, CancellationToken cancellationToken = default)
    {
        Func<PageQuery, CancellationToken, Task<PagedResult<TModel>>> next = ListCoreAsync;
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (q, ct) => behavior.ListAsync(q, inner, ct);
        }

        return EnforcedAsync(CrudAction.View, () => next(query, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<TModel> GetAsync(object id, CancellationToken cancellationToken = default)
    {
        Func<object, CancellationToken, Task<TModel>> next = GetCoreAsync;
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (i, ct) => behavior.GetAsync(i, inner, ct);
        }

        return EnforcedAsync(CrudAction.View, () => next(id, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<TModel> CreateAsync(TModel model, CancellationToken cancellationToken = default)
    {
        Func<TModel, CancellationToken, Task<TModel>> next = (m, ct) => Context.Writes.ExecuteResilientAsync(c => CreateCoreAsync(m, c), ct);
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (m, ct) => behavior.CreateAsync(m, inner, ct);
        }

        return EnforcedAsync(CrudAction.Create, () => next(model, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<TModel> UpdateAsync(object id, TModel model, CancellationToken cancellationToken = default)
    {
        Func<object, TModel, CancellationToken, Task<TModel>> next = (i, m, ct) => Context.Writes.ExecuteResilientAsync(c => UpdateCoreAsync(i, m, c), ct);
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (i, m, ct) => behavior.UpdateAsync(i, m, inner, ct);
        }

        return EnforcedAsync(CrudAction.Update, () => next(id, model, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task DeleteAsync(object id, CancellationToken cancellationToken = default)
    {
        Func<object, CancellationToken, Task> next = (i, ct) => Context.Writes.ExecuteResilientAsync(async c => { await DeleteCoreAsync(i, c).ConfigureAwait(false); return true; }, ct);
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (i, ct) => behavior.DeleteAsync(i, inner, ct);
        }

        return EnforcedAsync(CrudAction.Delete, () => next(id, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual async Task ValidateAsync(TModel model, object? id = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        EnsureCanWrite();
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var key = id is null ? null : Context.Query.ParseKey(id);
        if (key is null)
            ClearReadOnlyFields(model);
        else if (await FindForUpdateAsync(key, cancellationToken).ConfigureAwait(false) is { } entity)
            KeepReadOnlyFields(model, entity);
        await ValidateCoreAsync(model, key, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public virtual Task<TModel> CreateWithKeyAsync(TModel model, object key, CancellationToken cancellationToken = default)
    {
        Func<TModel, object, CancellationToken, Task<TModel>> next = (m, k, ct) => Context.Writes.ExecuteResilientAsync(c => CreateWithKeyCoreAsync(m, k, c), ct);
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (m, k, ct) => behavior.CreateWithKeyAsync(m, k, inner, ct);
        }

        return EnforcedAsync(CrudAction.Create, () => next(model, key, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<PagedResult<TModel>> ListDeletedAsync(PageQuery query, CancellationToken cancellationToken = default)
    {
        Func<PageQuery, CancellationToken, Task<PagedResult<TModel>>> next = ListDeletedCoreAsync;
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (q, ct) => behavior.ListDeletedAsync(q, inner, ct);
        }

        return EnforcedAsync(CrudAction.Restore, () => next(query, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<TModel> RestoreAsync(object id, CancellationToken cancellationToken = default)
    {
        Func<object, CancellationToken, Task<TModel>> next = (i, ct) => Context.Writes.ExecuteResilientAsync(c => RestoreCoreAsync(i, c), ct);
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (i, ct) => behavior.RestoreAsync(i, inner, ct);
        }

        return EnforcedAsync(CrudAction.Restore, () => next(id, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task PurgeAsync(object id, CancellationToken cancellationToken = default)
    {
        Func<object, CancellationToken, Task> next = (i, ct) => Context.Writes.ExecuteResilientAsync(async c => { await PurgeCoreAsync(i, c).ConfigureAwait(false); return true; }, ct);
        foreach (var behavior in Context.Behaviors.Reverse())
        {
            var inner = next;
            next = (i, ct) => behavior.PurgeAsync(i, inner, ct);
        }

        return EnforcedAsync(CrudAction.Purge, () => next(id, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<bool> IsUniqueAsync(string field, string? value, object? excludeId, CancellationToken cancellationToken = default) =>
        IsUniqueAsync(field, value, excludeId, new Dictionary<string, string?>(), cancellationToken);

    /// <inheritdoc />
    public virtual async Task<bool> IsUniqueAsync(string field, string? value, object? excludeId, IReadOnlyDictionary<string, string?> otherValues,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(otherValues);
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var property = PageMetadata.Find(field ?? string.Empty);
        if (property is not null && Context.Access.Fields(PageMetadata).Hidden.Contains(property.Name))
            throw new CrudValidationException("field", Context.Text.Format("You can't check '{0}'.", property.JsonName));
        if (property is not { IsUnique: true })
            throw new CrudValidationException("field", $"'{field}' isn't a unique field.");

        var typed = ParseFieldValue(property, value);
        var key = excludeId is null ? null : Context.Query.ParseKey(excludeId);
        if (UniqueScope(property) is not { } scope)
            return !await ExistsWithValueAsync(property, typed, key, cancellationToken).ConfigureAwait(false);

        var given = otherValues.FirstOrDefault(v => string.Equals(v.Key, scope.JsonName, StringComparison.OrdinalIgnoreCase)).Value;
        var within = string.IsNullOrEmpty(given) ? null : ParseFieldValue(scope, given);
        return !await ExistsWithValueAsync(property, typed, within, key, RowState.Active, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public virtual async Task<object?> FindKeyAsync(string field, string? value, CancellationToken cancellationToken = default)
    {
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var property = PageMetadata.Find(field ?? string.Empty);
        if (property is not null && Context.Access.Fields(PageMetadata).Hidden.Contains(property.Name))
            throw new CrudValidationException("field", Context.Text.Format("You can't check '{0}'.", property.JsonName));
        if (property is not { IsUnique: true })
            throw new CrudValidationException("field", $"'{field}' isn't a unique field.");
        if (string.IsNullOrEmpty(value)) return null;

        var typed = ParseFieldValue(property, value);
        var query = Context.Query.ApplyFixedFilters(ConsistentQuery()).Where(Context.Query.PropertyEquals(property, typed)).Take(2);
        var rows = await Context.Writes.ToListAsync(query, cancellationToken).ConfigureAwait(false);
        return rows.Count == 1 ? Context.Mapper.GetEntityKey(rows[0]) : null;
    }

    /// <inheritdoc />
    public virtual async Task<IReadOnlyList<LookupItem>> LookupAsync(string? search, IReadOnlyList<string>? ids, int take, CancellationToken cancellationToken = default)
    {
        await EnsurePermittedAsync(CrudAction.View, cancellationToken).ConfigureAwait(false);
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        return await Context.Reader.LookupAsync(search, ids, take, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public virtual async Task<bool> IsVisibleAsync(object id, CancellationToken cancellationToken = default)
    {
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var key = Context.Query.ParseKey(id);
        return await Context.Writes.AnyAsync(Context.Query.ApplyFixedFilters(ConsistentQuery()).Where(Context.Query.KeyEquals(key)), cancellationToken)
            .ConfigureAwait(false);
    }

    // ================================================================ core steps

    /// <summary>List: <c>Listing</c> → query (+ handler filters) → <c>Listed</c>.</summary>
    protected virtual Task<PagedResult<TModel>> ListCoreAsync(PageQuery query, CancellationToken cancellationToken) =>
        ListRowsAsync(query, RowState.Active, cancellationToken);

    /// <summary>ListDeleted: soft-delete pages only, then like a list over deleted rows.</summary>
    protected virtual Task<PagedResult<TModel>> ListDeletedCoreAsync(PageQuery query, CancellationToken cancellationToken)
    {
        EnsureSoftDelete();
        return ListRowsAsync(query, RowState.Deleted, cancellationToken);
    }

    /// <summary>Lists active or soft-deleted rows; <c>Listing</c> handlers (and their filters) apply to both.</summary>
    protected virtual async Task<PagedResult<TModel>> ListRowsAsync(PageQuery query, RowState rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        EnsureNotProbingHiddenFields(query);
        var listing = new Listing<TModel>(PageMetadata.Id, query, Context.Services);
        await PublishBeforeAsync(listing, cancellationToken).ConfigureAwait(false);
        ThrowIfStopped(listing, cancelMeansForbidden: true);
        query = listing.Query;
        EnsureKnownFilters(query, listing.AcceptedFilters);
        EnsureParentFilter(query);

        var (page, size) = Context.Query.NormalizePaging(query.Page, query.Size);
        var projected = Context.Reader.List(query, rows);
        foreach (var filter in listing.Filters)
            projected = projected.Where(filter);

        var items = await Context.Reader.Store.ToListAsync(Context.Query.ApplyPaging(projected, page, size), cancellationToken)
            .ConfigureAwait(false);
        // A page that isn't full is the last one, so its size gives the total without a COUNT.
        var total = items.Count < size && (items.Count > 0 || page == 1)
            ? (page - 1) * size + items.Count
            : query.KnownTotal ?? await Context.Reader.Store.CountAsync(projected, cancellationToken).ConfigureAwait(false);
        foreach (var item in items) Redact(item);
        var result = new PagedResult<TModel>(items, total, page, size);

        await PublishAfterReadAsync(new Listed<TModel>(PageMetadata.Id, query, result, Context.Services), cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Get: <c>Viewing</c> → load → <c>Viewed</c>.</summary>
    protected virtual async Task<TModel> GetCoreAsync(object id, CancellationToken cancellationToken)
    {
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var key = Context.Query.ParseKey(id);
        var viewing = new Viewing<TModel>(PageMetadata.Id, key, Context.Services);
        await PublishBeforeAsync(viewing, cancellationToken).ConfigureAwait(false);
        ThrowIfStopped(viewing, cancelMeansForbidden: true);

        var model = await LoadModelAsync(key, consistent: false, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);
        await PublishAfterReadAsync(new Viewed<TModel>(PageMetadata.Id, key, model, Context.Services), cancellationToken).ConfigureAwait(false);
        return Redact(model);
    }

    /// <summary>Create: validate (+ <c>Validating</c>) → <c>Creating</c> → map → stamp → save → <c>Created</c>.</summary>
    protected virtual async Task<TModel> CreateCoreAsync(TModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        EnsureCanWrite();
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        ClearReadOnlyFields(model);
        await ValidateCoreAsync(model, existingKey: null, cancellationToken).ConfigureAwait(false);

        var creating = new Creating<TModel>(PageMetadata.Id, model, Context.Services);
        await PublishBeforeAsync(creating, cancellationToken).ConfigureAwait(false);
        ThrowIfStopped(creating);

        var entity = await NewEntityAsync(model, cancellationToken).ConfigureAwait(false);
        await StampAsync(entity, isNew: true, cancellationToken).ConfigureAwait(false);
        EnsureInRowScope(entity);
        var checkInStore = RowScopeNeedsStore();
        var domainEvents = TakeDomainEvents(entity);

        return Redact(await CommitWithRowCheckAsync(
            async ct =>
            {
                await PersistAsync(entity, isNew: true, ct).ConfigureAwait(false);
                if (checkInStore) await EnsureInRowScopeInStoreAsync(entity, ct).ConfigureAwait(false);
                return await MapToModelAsync(entity, ct).ConfigureAwait(false);
            },
            saved => new Created<TModel>(PageMetadata.Id, Context.Mapper.GetEntityKey(entity), saved, Context.Services),
            typeof(Created<TModel>), domainEvents, checkInStore, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Create with a given key: key free (any row, any tenant)? → validate → <c>Creating</c> → map → stamp → set key → save → <c>Created</c>.</summary>
    protected virtual async Task<TModel> CreateWithKeyCoreAsync(TModel model, object id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(id);
        EnsureCanWrite();
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        ClearReadOnlyFields(model);
        var key = Context.Query.ParseKey(id);
        if (PageMetadata.Key.EntityPath is not [var keyProperty] || !keyProperty.CanWrite)
            throw new CrudConflictException(Context.Text.Format("'{0}' can't create rows with a chosen key.", PageMetadata.Id));
        if (await Context.Writes.AnyAsync(Context.Writes.Query<TEntity>(RowState.Any).Where(Context.Query.KeyEquals(key)), cancellationToken).ConfigureAwait(false))
            throw new CrudConflictException(Context.Text.Format("Key '{0}' is already used.", key));

        await ValidateCoreAsync(model, existingKey: null, cancellationToken).ConfigureAwait(false);
        var creating = new Creating<TModel>(PageMetadata.Id, model, Context.Services);
        await PublishBeforeAsync(creating, cancellationToken).ConfigureAwait(false);
        ThrowIfStopped(creating);

        var entity = await NewEntityAsync(model, cancellationToken).ConfigureAwait(false);
        await StampAsync(entity, isNew: true, cancellationToken).ConfigureAwait(false);
        keyProperty.SetValue(entity, key);
        EnsureInRowScope(entity);
        var checkInStore = RowScopeNeedsStore();
        var domainEvents = TakeDomainEvents(entity);

        return Redact(await CommitWithRowCheckAsync(
            async ct =>
            {
                await PersistWithKeyAsync(entity, ct).ConfigureAwait(false);
                if (checkInStore) await EnsureInRowScopeInStoreAsync(entity, ct).ConfigureAwait(false);
                return await MapToModelAsync(entity, ct).ConfigureAwait(false);
            },
            saved => new Created<TModel>(PageMetadata.Id, key, saved, Context.Services),
            typeof(Created<TModel>), domainEvents, checkInStore, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Inserts a new row whose key is already set, through the store's <see cref="ICrudWriteStore.AddWithKeyAsync"/>
    /// (which allows explicit identity values where the database needs a switch, e.g. SQL Server).
    /// </summary>
    protected virtual Task PersistWithKeyAsync(TEntity entity, CancellationToken cancellationToken) =>
        Context.Writes.AddWithKeyAsync(entity, cancellationToken);

    /// <summary>Update: load → validate (+ <c>Validating</c>) → <c>Updating</c> → map → stamp → save → <c>Updated</c>.</summary>
    protected virtual async Task<TModel> UpdateCoreAsync(object id, TModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        EnsureCanWrite();
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var key = Context.Query.ParseKey(id);
        var entity = await FindForUpdateAsync(key, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);
        KeepReadOnlyFields(model, entity);
        EnsureParentUnchanged(model, entity);
        await ValidateCoreAsync(model, key, cancellationToken).ConfigureAwait(false);

        if (Context.Events.HasHandlers(typeof(Updating<TModel>)))
        {
            var original = await LoadModelAsync(key, consistent: true, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);
            var updating = new Updating<TModel>(PageMetadata.Id, key, model, original, Context.Services);
            await PublishBeforeAsync(updating, cancellationToken).ConfigureAwait(false);
            ThrowIfStopped(updating);
        }

        await ApplyChangesAsync(model, entity, cancellationToken).ConfigureAwait(false);
        await StampAsync(entity, isNew: false, cancellationToken).ConfigureAwait(false);
        EnsureInRowScope(entity);
        var checkInStore = RowScopeNeedsStore();
        var domainEvents = TakeDomainEvents(entity);

        return Redact(await CommitWithRowCheckAsync(
            async ct =>
            {
                await PersistAsync(entity, isNew: false, ct).ConfigureAwait(false);
                if (checkInStore) await EnsureInRowScopeInStoreAsync(entity, ct).ConfigureAwait(false);
                return await MapToModelAsync(entity, ct).ConfigureAwait(false);
            },
            saved => new Updated<TModel>(PageMetadata.Id, key, saved, Context.Services),
            typeof(Updated<TModel>), domainEvents, checkInStore, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Delete: load → <c>Deleting</c> (can veto) → remove → <c>Deleted</c>.</summary>
    protected virtual async Task DeleteCoreAsync(object id, CancellationToken cancellationToken)
    {
        EnsureCanWrite();
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var key = Context.Query.ParseKey(id);
        var entity = await FindForUpdateAsync(key, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);

        TModel? model = null;
        if (Context.Events.HasHandlers(typeof(Deleting<TModel>)) || Context.Events.HasHandlers(typeof(Deleted<TModel>)))
            model = await LoadModelAsync(key, consistent: true, cancellationToken).ConfigureAwait(false);

        var deleting = new Deleting<TModel>(PageMetadata.Id, key, model!, Context.Services);
        await PublishBeforeAsync(deleting, cancellationToken).ConfigureAwait(false);
        ThrowIfStopped(deleting);
        if (PageMetadata.IsSoftDelete)
            await EnsureNotReferencedAsync(key, cancellationToken).ConfigureAwait(false);
        if (DomainAdapter is { } adapter)
            await adapter.DeletingAsync(entity, cancellationToken).ConfigureAwait(false);
        var domainEvents = TakeDomainEvents(entity);

        await CommitAsync(
            async ct =>
            {
                await RemoveAsync(entity, ct).ConfigureAwait(false);
                return true;
            },
            _ => new Deleted<TModel>(PageMetadata.Id, key, model!, Context.Services),
            typeof(Deleted<TModel>), domainEvents, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Restore: load the deleted row → <c>Restoring</c> (can veto) → clear the flag → <c>Restored</c>.</summary>
    protected virtual async Task<TModel> RestoreCoreAsync(object id, CancellationToken cancellationToken)
    {
        EnsureSoftDelete();
        EnsureCanWrite();
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var key = Context.Query.ParseKey(id);
        var entity = await FindForUpdateAsync(key, RowState.Deleted, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);
        var model = await Context.Reader.LoadAsync(key, consistent: true, RowState.Deleted, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);

        await EnsureUniqueOnRestoreAsync(model, key, cancellationToken).ConfigureAwait(false);

        var restoring = new Restoring<TModel>(PageMetadata.Id, key, model, Context.Services);
        await PublishBeforeAsync(restoring, cancellationToken).ConfigureAwait(false);
        ThrowIfStopped(restoring);

        MarkDeleted(entity, deleted: false);
        return Redact(await CommitAsync(
            async ct =>
            {
                await Context.Writes.SaveChangesAsync(ct).ConfigureAwait(false);
                return await MapToModelAsync(entity, ct).ConfigureAwait(false);
            },
            saved => new Restored<TModel>(PageMetadata.Id, key, saved, Context.Services),
            typeof(Restored<TModel>), [], cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Deleted rows don't hold their unique values, so another row may have taken one meanwhile. Restoring
    /// would then create a duplicate: refuse it (409) and say which value to change first.
    /// </summary>
    protected virtual async Task EnsureUniqueOnRestoreAsync(TModel model, object key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        foreach (var property in PageMetadata.Properties.Where(p => p.IsUnique))
        {
            var value = property.Property.GetValue(model);
            if (value is null || value is string { Length: 0 }) continue;
            var taken = UniqueScope(property) is { } scope
                ? await ExistsWithValueAsync(property, value, scope.Property.GetValue(model), key, RowState.Active, cancellationToken).ConfigureAwait(false)
                : await ExistsWithValueAsync(property, value, key, RowState.Active, cancellationToken).ConfigureAwait(false);
            if (taken)
                throw new CrudConflictException(Context.Text.Format("{0} '{1}' is now used by another {2}; change or delete that one before restoring.",
                    Context.Text.Translate(property.Label), value, Context.Text.Translate(PageMetadata.ItemTitle)));
        }
    }

    /// <summary>Purge: load the deleted row → <c>Purging</c> (can veto) → remove it from the database → <c>Purged</c>.</summary>
    protected virtual async Task PurgeCoreAsync(object id, CancellationToken cancellationToken)
    {
        EnsureSoftDelete();
        EnsureCanWrite();
        await PrepareAccessAsync(cancellationToken).ConfigureAwait(false);
        var key = Context.Query.ParseKey(id);
        var entity = await FindForUpdateAsync(key, RowState.Deleted, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);
        var model = await Context.Reader.LoadAsync(key, consistent: true, RowState.Deleted, cancellationToken).ConfigureAwait(false) ?? throw NotFound(id);

        var purging = new Purging<TModel>(PageMetadata.Id, key, model, Context.Services);
        await PublishBeforeAsync(purging, cancellationToken).ConfigureAwait(false);
        ThrowIfStopped(purging);

        await CommitAsync(
            async ct =>
            {
                Context.Writes.RemovePermanently(entity);
                await Context.Writes.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            _ => new Purged<TModel>(PageMetadata.Id, key, model, Context.Services),
            typeof(Purged<TModel>), [], cancellationToken).ConfigureAwait(false);
    }

    // ================================================================ commit & events

    /// <summary>
    /// Runs a write and its after-event. If any handler of the after-event (or of a domain event) asked for
    /// <see cref="EventPhase.InTransaction"/>, the write and those handlers share a transaction, so a handler
    /// failure rolls the write back. After-commit handlers run last; their failures are logged.
    /// </summary>
    protected virtual Task<TResult> CommitAsync<TResult>(
        Func<CancellationToken, Task<TResult>> write, Func<TResult, object> afterEvent, Type afterEventType,
        IReadOnlyList<object> domainEvents, CancellationToken cancellationToken) =>
        CommitAsync(write, afterEvent, afterEventType, domainEvents, inTransaction: false, cancellationToken);

    // The usual commit unless the write checks row rules in the store, so overrides of the original signature keep
    // seeing every ordinary create and update.
    private Task<TResult> CommitWithRowCheckAsync<TResult>(
        Func<CancellationToken, Task<TResult>> write, Func<TResult, object> afterEvent, Type afterEventType,
        IReadOnlyList<object> domainEvents, bool checkInStore, CancellationToken cancellationToken) =>
        checkInStore
            ? CommitAsync(write, afterEvent, afterEventType, domainEvents, inTransaction: true, cancellationToken)
            : CommitAsync(write, afterEvent, afterEventType, domainEvents, cancellationToken);

    /// <summary>
    /// Runs a write and its after-event, as <see cref="CommitAsync{TResult}(Func{CancellationToken, Task{TResult}}, Func{TResult, object}, Type, IReadOnlyList{object}, CancellationToken)"/>.
    /// <paramref name="inTransaction"/> forces a transaction even without in-transaction handlers, for writes that
    /// check something in the database after saving and must roll back when the check fails.
    /// </summary>
    protected virtual async Task<TResult> CommitAsync<TResult>(
        Func<CancellationToken, Task<TResult>> write, Func<TResult, object> afterEvent, Type afterEventType,
        IReadOnlyList<object> domainEvents, bool inTransaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(afterEvent);
        ArgumentNullException.ThrowIfNull(domainEvents);

        var events = Context.Events;
        if (Context.UnitOfWork is { IsActive: true } unit)
        {
            // Part of a unit of work: write inside its transaction; after-commit handlers wait for the unit.
            await unit.EnlistAsync(Context.Writes, cancellationToken).ConfigureAwait(false);
            var unitResult = await write(cancellationToken).ConfigureAwait(false);
            var unitAfter = afterEvent(unitResult);
            await events.PublishAsync(unitAfter, EventPhase.InTransaction, tolerateFailures: false, cancellationToken).ConfigureAwait(false);
            foreach (var domainEvent in domainEvents)
                await events.PublishAsync(domainEvent, EventPhase.InTransaction, tolerateFailures: false, cancellationToken).ConfigureAwait(false);
            unit.AfterCommit(async ct =>
            {
                await events.PublishAsync(unitAfter, EventPhase.AfterCommit, tolerateFailures: true, ct).ConfigureAwait(false);
                foreach (var domainEvent in domainEvents)
                    await events.PublishAsync(domainEvent, EventPhase.AfterCommit, tolerateFailures: true, ct).ConfigureAwait(false);
            });
            return unitResult;
        }

        var needsTransaction = inTransaction
                               || events.HasHandlers(afterEventType, EventPhase.InTransaction)
                               || domainEvents.Any(d => events.HasHandlers(d.GetType(), EventPhase.InTransaction));
        TResult result;
        object after;

        if (needsTransaction)
        {
            var transaction = await Context.Writes.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                result = await write(cancellationToken).ConfigureAwait(false);
                after = afterEvent(result);
                await events.PublishAsync(after, EventPhase.InTransaction, tolerateFailures: false, cancellationToken).ConfigureAwait(false);
                foreach (var domainEvent in domainEvents)
                    await events.PublishAsync(domainEvent, EventPhase.InTransaction, tolerateFailures: false, cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        else
        {
            result = await write(cancellationToken).ConfigureAwait(false);
            after = afterEvent(result);
        }

        async Task PublishAfterCommitAsync(CancellationToken ct)
        {
            await events.PublishAsync(after, EventPhase.AfterCommit, tolerateFailures: true, ct).ConfigureAwait(false);
            foreach (var domainEvent in domainEvents)
                await events.PublishAsync(domainEvent, EventPhase.AfterCommit, tolerateFailures: true, ct).ConfigureAwait(false);
        }

        // Inside the app's own transaction: wait for its commit (nothing on rollback). Otherwise: now.
        if (!Context.Writes.DeferUntilOuterCommit(PublishAfterCommitAsync))
            await PublishAfterCommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Runs a before-event's handlers (failures propagate).</summary>
    protected virtual Task PublishBeforeAsync(object e, CancellationToken cancellationToken) =>
        Context.Events.PublishAsync(e, phase: null, tolerateFailures: false, cancellationToken);

    /// <summary>Runs a read after-event's handlers (Listed, Viewed); failures are logged.</summary>
    protected virtual Task PublishAfterReadAsync(object e, CancellationToken cancellationToken) =>
        Context.Events.PublishAsync(e, phase: null, tolerateFailures: true, cancellationToken);

    /// <summary>Turns handler errors (400) or a cancel (409, or 403 for reads) into exceptions.</summary>
    protected virtual void ThrowIfStopped(BeforePageEvent<TModel> e, bool cancelMeansForbidden = false)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.ErrorMessages.Count > 0)
            throw new CrudValidationException(TranslateErrors(e.ErrorMessages));
        if (e.IsCanceled)
        {
            var reason = e.CancelMessage is { } message ? Translate(message) : Context.Text.Translate("The operation was canceled.");
            throw cancelMeansForbidden ? new CrudForbiddenException(reason) : new CrudConflictException(reason);
        }
    }

    /// <summary>
    /// Translates a message from a rule for the request's culture: the text is the key; values, if any, are filled in
    /// after translating. A message without values is never formatted.
    /// </summary>
    protected virtual string Translate(CrudMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.Arguments.Count == 0
            ? Context.Text.Translate(message.Text)
            : Context.Text.Format(message.Text, [.. message.Arguments]);
    }

    /// <summary>Translates every field error from a rule (<see cref="Translate(CrudMessage)"/>).</summary>
    protected virtual IReadOnlyDictionary<string, string[]> TranslateErrors(IReadOnlyDictionary<string, IReadOnlyList<CrudMessage>> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return errors.ToDictionary(e => e.Key, e => e.Value.Select(Translate).ToArray(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Collects and clears the entity's domain events, by convention: a public <c>DomainEvents</c> collection,
    /// cleared with a public <c>ClearDomainEvents()</c> method if present, otherwise by clearing the list.
    /// The Domain needs no engine reference. They're dispatched after the save (or inside its transaction).
    /// </summary>
    protected virtual IReadOnlyList<object> TakeDomainEvents(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var property = typeof(TEntity).GetProperty("DomainEvents", BindingFlags.Public | BindingFlags.Instance);
        if (property?.GetValue(entity) is not IEnumerable source)
            return [];

        var events = source.Cast<object>().Where(e => e is not null).ToList();
        if (events.Count == 0)
            return events;

        var clear = typeof(TEntity).GetMethod("ClearDomainEvents", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
        if (clear is not null) clear.Invoke(entity, null);
        else if (source is IList { IsReadOnly: false } list) list.Clear();
        return events;
    }

    // ================================================================ steps

    /// <summary>
    /// The page's rows the caller may read, from the <b>write</b> side (current state). Used where reads must be
    /// consistent: unique checks and foreign-key checks. Lists and gets use the reader (read side).
    /// </summary>
    protected virtual IQueryable<TEntity> ConsistentQuery() =>
        ApplyRowScope(Context.Query.ApplyTenantScope(Context.Writes.Query<TEntity>(), Context.Tenant, forWrite: false));

    /// <summary>Loads one row as a page model (no events): from the read side, or the write side when <paramref name="consistent"/>.</summary>
    protected virtual Task<TModel?> LoadModelAsync(object key, bool consistent, CancellationToken cancellationToken) =>
        Context.Reader.LoadAsync(key, consistent, cancellationToken);

    /// <summary>
    /// Loads a tracked entity by key, limited to rows the caller may change (tenant scope, fixed filters).
    /// Another tenant's row is simply not found (404), so its existence isn't revealed.
    /// </summary>
    protected virtual Task<TEntity?> FindForUpdateAsync(object key, CancellationToken cancellationToken) =>
        FindForUpdateAsync(key, RowState.Active, cancellationToken);

    /// <summary>Loads a tracked entity among active or soft-deleted rows the caller may change.</summary>
    protected virtual Task<TEntity?> FindForUpdateAsync(object key, RowState rows, CancellationToken cancellationToken)
    {
        var scoped = ApplyRowScope(Context.Query.ApplyTenantScope(Context.Writes.QueryForUpdate<TEntity>(rows), Context.Tenant, forWrite: true));
        var query = Context.Query.ApplyFixedFilters(scoped, rows).Where(Context.Query.KeyEquals(key));
        return Context.Writes.FirstOrDefaultAsync(query, cancellationToken);
    }

    // ================================================================ field and row access

    /// <summary>Works out the caller's field and row access for this page (once per request).</summary>
    protected virtual Task PrepareAccessAsync(CancellationToken cancellationToken) => Context.Access.PrepareAsync(PageMetadata, cancellationToken);

    /// <summary>Keeps only the rows the caller's row rules allow (own rows, scope by claim, custom rules).</summary>
    protected virtual IQueryable<TEntity> ApplyRowScope(IQueryable<TEntity> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Context.Access.RowFilter<TEntity>(PageMetadata) is { } filter ? query.Where(filter) : query;
    }

    /// <summary>
    /// A new or changed row must stay inside the caller's row rules (403 otherwise), checked in memory before the save.
    /// Rules that read through a navigation can't be checked here (navigations aren't loaded): see
    /// <see cref="RowScopeNeedsStore"/>.
    /// </summary>
    protected virtual void EnsureInRowScope(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (Context.Access.RowFilter<TEntity>(PageMetadata) is { } filter && !ReadsThroughNavigation(filter) && !filter.Compile(preferInterpretation: true)(entity))   // runs once: compiling costs far more than it saves
            throw OutsideRowScope();
    }

    /// <summary>
    /// True when the caller's row rules read through a navigation: the write then checks the saved row in the store
    /// (<see cref="EnsureInRowScopeInStoreAsync"/>) inside its transaction.
    /// </summary>
    protected virtual bool RowScopeNeedsStore() =>
        Context.Access.RowFilter<TEntity>(PageMetadata) is { } filter && ReadsThroughNavigation(filter);

    /// <summary>
    /// Checks a saved row against the row rules in the database, inside the write's transaction, for rules that read
    /// through a navigation (<c>n =&gt; n.Folder.CreatedBy == id</c>). Throws (rolling the write back) when the row
    /// is outside them.
    /// </summary>
    protected virtual async Task EnsureInRowScopeInStoreAsync(TEntity entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (Context.Access.RowFilter<TEntity>(PageMetadata) is not { } filter) return;
        var row = Context.Writes.Query<TEntity>(RowState.Any)
            .Where(Context.Query.KeyEquals(Context.Mapper.GetEntityKey(entity)))
            .Where(filter);
        if (!await Context.Writes.AnyAsync(row, cancellationToken).ConfigureAwait(false))
            throw OutsideRowScope();
    }

    /// <summary>
    /// True when a row filter reads a property that isn't a plain value (a reference or collection navigation, an
    /// owned type): such a filter can't run on an entity in memory, whose navigations aren't loaded.
    /// </summary>
    protected virtual bool ReadsThroughNavigation(LambdaExpression filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var finder = new NavigationFinder(filter.Parameters[0]);
        finder.Visit(filter.Body);
        return finder.Found;
    }

    /// <summary>The error for a row written outside the caller's row rules (403).</summary>
    protected virtual CrudForbiddenException OutsideRowScope() =>
        new(Context.Text.Format("This {0} would be outside the rows you may change.", Context.Text.Translate(PageMetadata.ItemTitle)));

    /// <summary>Finds member access on the filter's parameter whose type isn't a plain value.</summary>
    protected class NavigationFinder(ParameterExpression parameter) : ExpressionVisitor
    {
        /// <summary>True once a navigation was found.</summary>
        public bool Found { get; protected set; }

        /// <inheritdoc />
        protected override Expression VisitMember(MemberExpression node)
        {
            ArgumentNullException.ThrowIfNull(node);
            if (node.Expression == parameter && !IsPlainValue(node.Type)) Found = true;
            return base.VisitMember(node);
        }

        /// <summary>Scalars a database column holds (and their nullable forms).</summary>
        protected virtual bool IsPlainValue(Type type)
        {
            ArgumentNullException.ThrowIfNull(type);
            var t = Nullable.GetUnderlyingType(type) ?? type;
            return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(Guid)
                || t == typeof(DateTime) || t == typeof(DateTimeOffset) || t == typeof(DateOnly) || t == typeof(TimeOnly)
                || t == typeof(TimeSpan) || t == typeof(byte[]);
        }
    }

    /// <summary>Removes values the caller may not see ([Restricted] without view).</summary>
    protected virtual TModel Redact(TModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        foreach (var name in Context.Access.Fields(PageMetadata).Hidden)
            SetDefault(model, PageMetadata.Find(name)!.Property);
        return model;
    }

    /// <summary>
    /// A new row: values of fields the caller may not change are ignored, and so are <c>[ServerSet]</c> values (the
    /// rules set those).
    /// </summary>
    protected virtual void ClearReadOnlyFields(TModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        foreach (var name in Context.Access.Fields(PageMetadata).ReadOnly)
            SetDefault(model, PageMetadata.Find(name)!.Property);
        foreach (var property in PageMetadata.Properties.Where(p => p.IsServerSet))
            SetDefault(model, property.Property);
    }

    /// <summary>
    /// An update: fields the caller may not change keep their stored values, and so do <c>[ServerSet]</c> values
    /// (the rules see the stored value and may change it).
    /// </summary>
    protected virtual void KeepReadOnlyFields(TModel model, TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(entity);
        var keep = Context.Access.Fields(PageMetadata).ReadOnly.Select(name => PageMetadata.Find(name)!)
            .Concat(PageMetadata.Properties.Where(p => p.IsServerSet))
            .Distinct();
        foreach (var property in keep)
        {
            if (property.EntityPath is not [var stored] || !property.Property.CanWrite) continue;
            var value = stored.GetValue(entity);
            if (value is null || property.ClrType.IsInstanceOfType(value)) property.Property.SetValue(model, value);
        }
    }

    /// <summary>Filters and sorts can't use hidden fields (they would reveal the values).</summary>
    protected virtual void EnsureNotProbingHiddenFields(PageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var hidden = Context.Access.Fields(PageMetadata).Hidden;
        if (hidden.Count == 0) return;
        var names = hidden.Select(n => PageMetadata.Find(n)!.JsonName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in query.Filters.Keys.Where(k => names.Contains(k.Split('.')[0])))
            throw new CrudValidationException(key, Context.Text.Format("You can't filter on '{0}'.", key.Split('.')[0]));
        foreach (var sort in query.Sort.Where(s => names.Contains(s.Field)))
            throw new CrudValidationException("sort", Context.Text.Format("You can't sort on '{0}'.", sort.Field));
    }

    private static void SetDefault(object target, PropertyInfo property)
    {
        if (!property.CanWrite) return;
        var type = property.PropertyType;
        property.SetValue(target, type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null);
    }

    /// <summary>Restore, purge and the deleted list only exist on soft-delete pages.</summary>
    protected virtual void EnsureSoftDelete()
    {
        if (!PageMetadata.IsSoftDelete)
            throw new CrudValidationException("page", Context.Text.Format("'{0}' deletes rows permanently; it has no deleted rows.", PageMetadata.Id));
    }

    /// <summary>
    /// A soft delete keeps the row, so the database can't stop it the way a foreign key stops a hard delete.
    /// This does it instead: if any active row of another page points at this one (<c>[Lookup]</c> or
    /// <c>[Parent]</c>), the delete is a conflict (409), across tenants like a real foreign key.
    /// </summary>
    protected virtual async Task EnsureNotReferencedAsync(object key, CancellationToken cancellationToken)
    {
        var seen = new HashSet<(Type, string)>();
        foreach (var page in Context.Registry.Pages)
        {
            foreach (var property in page.Properties.Where(p => p.ReferencedPageModel == typeof(TModel) && p.Field is not null && p.EntityPath is [_]))
            {
                var foreignKey = property.EntityPath![0];
                if (!seen.Add((page.EntityType, foreignKey.Name))) continue;

                var store = Context.Stores.WriteStore(page);
                var task = (Task<bool>)AnyReferenceMethod.MakeGenericMethod(page.EntityType)
                    .Invoke(this, [store, foreignKey, page.SoftDeleteProperty, key, cancellationToken])!;
                if (await task.ConfigureAwait(false))
                    throw new CrudConflictException(Context.Text.Format("{0} is still used in {1}; remove it there first.",
                        Context.Text.Translate(PageMetadata.ItemTitle), Context.Text.Translate(page.Title)));
            }
        }
    }

    private static readonly MethodInfo AnyReferenceMethod =
        typeof(CrudService<TModel, TEntity>).GetMethod(nameof(AnyReferenceAsync), BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>True when an active row of <typeparamref name="TReference"/> has <paramref name="foreignKey"/> = <paramref name="key"/> (parameterized).</summary>
    protected virtual Task<bool> AnyReferenceAsync<TReference>(ICrudReadStore store, PropertyInfo foreignKey, PropertyInfo? softDelete, object key, CancellationToken cancellationToken)
        where TReference : class
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(foreignKey);
        ArgumentNullException.ThrowIfNull(key);
        var targetType = Nullable.GetUnderlyingType(foreignKey.PropertyType) ?? foreignKey.PropertyType;
        var holderType = typeof(ReferenceKey<>).MakeGenericType(foreignKey.PropertyType);
        var holder = Activator.CreateInstance(holderType)!;
        holderType.GetProperty("Value")!.SetValue(holder, Convert.ChangeType(key, targetType, CultureInfo.InvariantCulture));

        var e = Expression.Parameter(typeof(TReference), "e");
        Expression body = Expression.Equal(Expression.Property(e, foreignKey), Expression.Property(Expression.Constant(holder), "Value"));
        if (softDelete is not null)
            body = Expression.AndAlso(body, Expression.Equal(Expression.Property(e, softDelete), Expression.Constant(false)));

        var query = store.Query<TReference>().Where(Expression.Lambda<Func<TReference, bool>>(body, e));
        return store.AnyAsync(query, cancellationToken);
    }

    /// <summary>Sets or clears the soft-delete flag and the deletion time.</summary>
    protected virtual void MarkDeleted(TEntity entity, bool deleted)
    {
        ArgumentNullException.ThrowIfNull(entity);
        PageMetadata.SoftDeleteProperty!.SetValue(entity, deleted);
        if (PageMetadata.DeletedByProperty is { } by)
            by.SetValue(entity, deleted
                ? Context.Services.GetRequiredService<AuditFieldResolver>().ConvertUser(Context.Services.GetService<ICrudUser>()?.Id, by.PropertyType)
                : null);
        if (PageMetadata.DeletedAtProperty is not { } at) return;
        var now = (Context.Services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        object? value = !deleted ? null : at.PropertyType == typeof(DateTimeOffset?) ? (object)now : now.UtcDateTime;
        at.SetValue(entity, value);
    }

    /// <summary>Checks write rights that don't depend on the row: shared (global) pages are written by the host only.</summary>
    protected virtual void EnsureCanWrite()
    {
        if (PageMetadata.Tenancy == PageTenancy.Shared && !Context.Tenant.IsHost)
            throw new CrudForbiddenException($"'{PageMetadata.Id}' is shared data; only the host can change it.");
    }

    /// <summary>
    /// Validates the model: DataAnnotations on every property, <c>[Unique]</c> checks, then <c>Validating</c>
    /// handlers. Throws <see cref="CrudValidationException"/> with all errors.
    /// </summary>
    protected virtual async Task ValidateCoreAsync(TModel model, object? existingKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string field, string message)
        {
            if (!errors.TryGetValue(field, out var list)) errors[field] = list = [];
            list.Add(message);
        }

        foreach (var (field, message) in ValidateAttributes(model))
            Add(field, message);

        foreach (var property in PageMetadata.Properties.Where(p => p.IsUnique && !errors.ContainsKey(p.JsonName)))
        {
            var value = property.Property.GetValue(model);
            if (value is null || value is string { Length: 0 })
                continue;
            if (UniqueScope(property) is { } scope)
            {
                if (await ExistsWithValueAsync(property, value, scope.Property.GetValue(model), existingKey, RowState.Active, cancellationToken).ConfigureAwait(false))
                    Add(property.JsonName, Context.Text.Format("{0} '{1}' is already used in this {2}.",
                        Context.Text.Translate(property.Label), value, Context.Text.Translate(scope.Label)));
            }
            else if (await ExistsWithValueAsync(property, value, existingKey, cancellationToken).ConfigureAwait(false))
                Add(property.JsonName, Context.Text.Format("{0} '{1}' is already used.", Context.Text.Translate(property.Label), value));
        }

        foreach (var property in PageMetadata.Properties.Where(p => p.ReferencedPageModel is not null && p.Field is not null && !errors.ContainsKey(p.JsonName)))
        {
            if (await ValidateReferenceAsync(property, property.Property.GetValue(model), cancellationToken).ConfigureAwait(false) is { } error)
                Add(property.JsonName, error);
        }

        var validating = new Validating<TModel>(PageMetadata.Id, existingKey, model, Context.Services);
        await PublishBeforeAsync(validating, cancellationToken).ConfigureAwait(false);
        foreach (var (field, messages) in TranslateErrors(validating.ErrorMessages))
            foreach (var message in messages)
                Add(field, message);

        if (errors.Count > 0)
            throw new CrudValidationException(errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        ThrowIfStopped(validating);
    }

    /// <summary>
    /// DataAnnotations rules of the model: every property's <see cref="ValidationAttribute"/>s, then (when those pass)
    /// class-level attributes and <see cref="IValidatableObject"/>. Messages come from <see cref="ValidationMessage"/>, so
    /// they're translatable and name the field by its translated label.
    /// </summary>
    protected virtual IEnumerable<(string Field, string Message)> ValidateAttributes(TModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var errors = new List<(string, string)>();
        foreach (var property in typeof(TModel).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var rules = property.GetCustomAttributes<ValidationAttribute>(inherit: true).ToList();
            if (rules.Count == 0) continue;
            rules.ForEach(PrepareRule);
            var label = Context.Text.Translate(PageMetadata.Find(property.Name)?.Label ?? property.Name);
            var context = new ValidationContext(model, Context.Services, items: null) { MemberName = property.Name, DisplayName = label };
            var value = property.GetValue(model);
            foreach (var rule in rules.OrderBy(r => r is RequiredAttribute ? 0 : 1))
            {
                if (rule.GetValidationResult(value, context) is not { } failed || failed == ValidationResult.Success) continue;
                errors.Add((JsonNamingPolicy.CamelCase.ConvertName(property.Name), ValidationMessage(rule, label, failed)));
                if (rule is RequiredAttribute) break;   // one "required" says it all
            }
        }

        if (errors.Count > 0) return errors;
        var whole = new ValidationContext(model, Context.Services, items: null);
        var results = new List<ValidationResult>();
        foreach (var rule in typeof(TModel).GetCustomAttributes<ValidationAttribute>(inherit: true))
        {
            PrepareRule(rule);
            if (rule.GetValidationResult(model, whole) is { } failed && failed != ValidationResult.Success) results.Add(failed);
        }
        if (model is IValidatableObject validatable) results.AddRange(validatable.Validate(whole));
        foreach (var result in results)
            foreach (var member in result.MemberNames.DefaultIfEmpty(string.Empty))
                errors.Add((JsonNamingPolicy.CamelCase.ConvertName(member), Context.Text.Translate(result.ErrorMessage ?? "Invalid value.")));
        return errors;
    }

    /// <summary>
    /// Prepares a DataAnnotations rule before it runs (each validation gets fresh attribute instances). By default,
    /// <see cref="RangeAttribute"/> reads its limits and converts values in the invariant culture: limits are written
    /// in code (<c>"0.01"</c>), and the request's culture (Arabic, German, French) would otherwise fail to parse them.
    /// </summary>
    protected virtual void PrepareRule(ValidationAttribute rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule is RangeAttribute range)
        {
            range.ParseLimitsInInvariantCulture = true;
            range.ConvertValueInInvariantCulture = true;
        }
    }

    /// <summary>
    /// The message for a broken rule. A message the app set on the attribute (<c>ErrorMessage</c>) is translated and
    /// formatted with the label and the rule's values; otherwise the engine's own translatable template is used.
    /// </summary>
    protected virtual string ValidationMessage(ValidationAttribute rule, string label, ValidationResult result)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(result);
        object?[] args = rule switch
        {
            SafeTextAttribute safe => [label, safe.MaxLength],
            StringLengthAttribute length => [label, length.MaximumLength, length.MinimumLength],
            MaxLengthAttribute max => [label, max.Length],
            MinLengthAttribute min => [label, min.Length],
            RangeAttribute range => [label, range.Minimum, range.Maximum],
            _ => [label],
        };
        if (rule is not SafeTextAttribute && rule.ErrorMessage is { } custom)
            return Context.Text.Format(custom, args);

        var template = rule switch
        {
            RequiredAttribute => "{0} is required.",
            SafeTextAttribute => "{0} must be at most {1} characters and must not contain angle brackets.",
            StringLengthAttribute { MinimumLength: > 0 } => "{0} must be between {2} and {1} characters.",
            StringLengthAttribute or MaxLengthAttribute => "{0} must be at most {1} characters.",
            MinLengthAttribute => "{0} must be at least {1} characters.",
            RangeAttribute => "{0} must be between {1} and {2}.",
            RegularExpressionAttribute => "{0} has the wrong format.",
            EmailAddressAttribute => "{0} isn't a valid email address.",
            PhoneAttribute => "{0} isn't a valid phone number.",
            UrlAttribute => "{0} isn't a valid URL.",
            _ => null,
        };
        return template is null ? result.ErrorMessage ?? Context.Text.Translate("Invalid value.") : Context.Text.Format(template, args);
    }

    /// <summary>
    /// Checks a lookup/parent value against the referenced page, <b>as the current caller</b>: the row must
    /// exist and be visible to them (tenant scope, fixed filters). Returns an error message, or null.
    /// </summary>
    protected virtual async Task<string?> ValidateReferenceAsync(PropertyMetadata property, object? value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (value is null)
            return property.Parent is not null ? Context.Text.Format("{0} is required.", Context.Text.Translate(property.Label)) : null;

        var target = Context.Registry.GetReferencedPage(property);
        var source = Context.Services.GetRequiredKeyedService<ICrudLookupSource>(target.Id);
        return await source.IsVisibleAsync(value, cancellationToken).ConfigureAwait(false)
            ? null
            : Context.Text.Format("{0} '{1}' doesn't exist.", Context.Text.Translate(property.Label), value);
    }

    /// <summary>
    /// Filters must name a searchable field (<c>name</c>, or <c>name.from</c> / <c>name.to</c> for a range), or a key a
    /// <c>Listing</c> handler accepted; otherwise 400, like an unknown sort. Off with
    /// <see cref="CrudEngineOptions.RejectUnknownFilters"/> = false.
    /// </summary>
    protected virtual void EnsureKnownFilters(PageQuery query, IReadOnlyCollection<string> accepted)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(accepted);
        if (!Context.Services.GetRequiredService<CrudEngineOptions>().RejectUnknownFilters) return;
        foreach (var key in query.Filters.Keys)
        {
            if (accepted.Contains(key, StringComparer.OrdinalIgnoreCase) || IsKnownFilter(key)) continue;
            throw new CrudValidationException(key, Context.Text.Format("'{0}' isn't a searchable field.", key));
        }
    }

    /// <summary>Whether a filter key names a searchable field of this page.</summary>
    protected virtual bool IsKnownFilter(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return PageMetadata.Properties.Any(p => p.Search is { } search && (search.Op == Op.Between
            ? string.Equals(key, p.JsonName + ".from", StringComparison.OrdinalIgnoreCase)
              || string.Equals(key, p.JsonName + ".to", StringComparison.OrdinalIgnoreCase)
            : string.Equals(key, p.JsonName, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>On child pages, listing needs the parent filter (unless the parent says otherwise).</summary>
    protected virtual void EnsureParentFilter(PageQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (PageMetadata.ParentProperty is not { Parent.RequiredForList: true } parent)
            return;

        var hasValue = query.Filters.Any(f => string.Equals(f.Key, parent.JsonName, StringComparison.OrdinalIgnoreCase)
                                              && !string.IsNullOrWhiteSpace(f.Value));
        if (!hasValue)
            throw new CrudValidationException(parent.JsonName,
                Context.Text.Format("Choose the {0} first (f.{1}=...).", Context.Text.Translate(Context.Registry.GetReferencedPage(parent).ItemTitle), parent.JsonName));
    }

    /// <summary>On child pages, a row can't move to another parent.</summary>
    protected virtual void EnsureParentUnchanged(TModel model, TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(entity);
        if (PageMetadata.ParentProperty is not { EntityPath: [var foreignKey] } parent)
            return;

        if (!Equals(foreignKey.GetValue(entity), parent.Property.GetValue(model)))
            throw new CrudValidationException(parent.JsonName, Context.Text.Format("{0} can't be changed.", Context.Text.Translate(parent.Label)));
    }

    /// <summary>True when another row (not <paramref name="excludeKey"/>) has this value.</summary>
    protected virtual Task<bool> ExistsWithValueAsync(PropertyMetadata property, object? value, object? excludeKey, CancellationToken cancellationToken) =>
        ExistsWithValueAsync(property, value, excludeKey, RowState.Active, cancellationToken);

    /// <summary>
    /// True when another row among <paramref name="rows"/> (not <paramref name="excludeKey"/>) has this value. For a
    /// <c>[Unique(Within = ...)]</c> field this overload can't see the scope value: the engine calls the one with
    /// <c>within</c>.
    /// </summary>
    protected virtual Task<bool> ExistsWithValueAsync(PropertyMetadata property, object? value, object? excludeKey, RowState rows, CancellationToken cancellationToken) =>
        ExistsWithValueAsync(property, value, within: null, excludeKey, rows, cancellationToken, scoped: false);

    /// <summary>
    /// True when another row among <paramref name="rows"/> (not <paramref name="excludeKey"/>) has this value; for a
    /// <c>[Unique(Within = ...)]</c> field, among rows whose scope property equals <paramref name="within"/>.
    /// </summary>
    protected virtual Task<bool> ExistsWithValueAsync(PropertyMetadata property, object? value, object? within, object? excludeKey, RowState rows,
        CancellationToken cancellationToken) =>
        ExistsWithValueAsync(property, value, within, excludeKey, rows, cancellationToken, scoped: true);

    /// <summary>The property a <c>[Unique(Within = ...)]</c> field is unique within, or null.</summary>
    protected virtual PropertyMetadata? UniqueScope(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return property.UniqueWithin is { } name ? PageMetadata.Find(name) : null;
    }

    private Task<bool> ExistsWithValueAsync(PropertyMetadata property, object? value, object? within, object? excludeKey, RowState rows,
        CancellationToken cancellationToken, bool scoped)
    {
        ArgumentNullException.ThrowIfNull(property);
        var source = property.UniquePerTenant
            ? Context.Query.ApplyTenantScope(Context.Writes.Query<TEntity>(rows), Context.Tenant, forWrite: false)
            : Context.Writes.QueryPastAppFilters<TEntity>(rows);   // unique for all: rows the app's own filters hide count too
        var query = Context.Query.ApplyFixedFilters(source, rows).Where(Context.Query.PropertyEquals(property, value));
        if (scoped && UniqueScope(property) is { } scope)
            query = query.Where(Context.Query.PropertyEquals(scope, within));
        if (excludeKey is not null)
            query = query.Where(Context.Query.KeyNotEquals(excludeKey));
        return Context.Writes.AnyAsync(query, cancellationToken);
    }

    /// <summary>Parses a text value for a field to its entity type.</summary>
    protected virtual object? ParseFieldValue(PropertyMetadata property, string? value)
    {
        ArgumentNullException.ThrowIfNull(property);
        return Context.Parser.Parse(value, property.EntityType!, property.JsonName);
    }

    /// <summary>Creates a new entity.</summary>
    protected virtual TEntity CreateEntity() => Context.Mapper.CreateEntity();

    private ICrudDomainAdapter<TModel, TEntity>? _adapter;
    private bool _adapterResolved;

    /// <summary>The page's domain adapter (rich entities write themselves), or null to copy fields.</summary>
    protected virtual ICrudDomainAdapter<TModel, TEntity>? DomainAdapter
    {
        get
        {
            if (!_adapterResolved)
            {
                _adapter = Context.Services.GetService<ICrudDomainAdapter<TModel, TEntity>>();
                _adapterResolved = true;
            }

            return _adapter;
        }
    }

    /// <summary>The entity for a new row: the domain adapter's factory, else a new instance with the fields copied.</summary>
    protected virtual async Task<TEntity> NewEntityAsync(TModel model, CancellationToken cancellationToken)
    {
        if (DomainAdapter is { } adapter)
            return await adapter.CreateAsync(model, cancellationToken).ConfigureAwait(false)
                   ?? throw new InvalidOperationException($"The domain adapter of '{PageMetadata.Id}' returned no entity.");
        var entity = CreateEntity();
        await MapToEntityAsync(model, entity, isNew: true, cancellationToken).ConfigureAwait(false);
        return entity;
    }

    /// <summary>Applies an edit: the domain adapter's methods, else the fields copied.</summary>
    protected virtual Task ApplyChangesAsync(TModel model, TEntity entity, CancellationToken cancellationToken) =>
        DomainAdapter is { } adapter
            ? adapter.UpdateAsync(model, entity, cancellationToken)
            : MapToEntityAsync(model, entity, isNew: false, cancellationToken);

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
        if (isNew) StampCreator(entity);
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

    /// <summary>Fills created at/by on a new row when empty (the EF interceptor does too; row rules need it before the save).</summary>
    protected virtual void StampCreator(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var resolver = Context.Services.GetRequiredService<AuditFieldResolver>();
        var f = resolver.Resolve(typeof(TEntity));
        if (f[AuditField.CreatedBy] is { } by && by.GetValue(entity) is null)
            by.SetValue(entity, resolver.ConvertUser(Context.Services.GetService<ICrudUser>()?.Id, by.PropertyType));
        if (f[AuditField.CreatedAt] is { } at && at.GetValue(entity) is null or DateTime { Ticks: 0 } or DateTimeOffset { Ticks: 0 })
        {
            var now = (Context.Services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
            at.SetValue(entity, (Nullable.GetUnderlyingType(at.PropertyType) ?? at.PropertyType) == typeof(DateTimeOffset) ? (object)now : now.UtcDateTime);
        }
    }

    /// <summary>Adds (when new) and saves.</summary>
    protected virtual Task PersistAsync(TEntity entity, bool isNew, CancellationToken cancellationToken)
    {
        if (isNew)
            Context.Writes.Add(entity);
        return Context.Writes.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Removes and saves; on soft-delete pages, marks the row deleted instead.</summary>
    protected virtual Task RemoveAsync(TEntity entity, CancellationToken cancellationToken)
    {
        if (PageMetadata.IsSoftDelete) MarkDeleted(entity, deleted: true);
        else Context.Writes.Remove(entity);
        return Context.Writes.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The saved row as a model: reloaded through the projection so computed values are current, or (ReadBackAfterSave = false) mapped from the entity in memory. No events.</summary>
    protected virtual async Task<TModel> MapToModelAsync(TEntity entity, CancellationToken cancellationToken)
    {
        if (!PageMetadata.ReadBackAfterSave)
            return Context.Mapper.ToModel(entity);   // opt-in: no SELECT, the page has nothing the database adds

        var key = Context.Mapper.GetEntityKey(entity);
        return await LoadModelAsync(key, consistent: true, cancellationToken).ConfigureAwait(false) ?? throw NotFound(key);
    }

    /// <summary>Creates the not-found error.</summary>
    protected virtual CrudNotFoundException NotFound(object id) => new(PageMetadata.Id, id);
}

/// <summary>Holds a key so EF Core sends it as a parameter (the reference check in soft deletes).</summary>
/// <typeparam name="T">Key type.</typeparam>
internal sealed class ReferenceKey<T>
{
    public T Value { get; set; } = default!;
}
