using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Metadata;
using ArchitectureEngine.Core.Query;
using ArchitectureEngine.Core.Store;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.Core.Services;

/// <summary>
/// Dropdown options from app code (the successor of the earlier engine's <c>LookupManger&lt;T&gt;</c>).
/// Results are tenant-scoped and respect fixed filters. No permission check: this is server-side code,
/// like the old helper; the HTTP lookup endpoint checks permissions.
/// </summary>
public interface ICrudLookups
{
    /// <summary>All options of a page, ordered by text (up to <c>MaxLookupItems</c>). For small tables.</summary>
    Task<IReadOnlyList<LookupItem>> GetAsync<TModel>(CancellationToken cancellationToken = default) where TModel : class;

    /// <summary>Options of a page whose text contains <paramref name="search"/> (autocomplete).</summary>
    Task<IReadOnlyList<LookupItem>> GetAsync<TModel>(string? search, int take, CancellationToken cancellationToken = default) where TModel : class;

    /// <summary>Options of a page by id, e.g. <c>"cities"</c>.</summary>
    Task<IReadOnlyList<LookupItem>> GetAsync(string pageId, string? search = null, int? take = null, CancellationToken cancellationToken = default);

    /// <summary>The text for one stored value, or null if it doesn't exist or isn't visible.</summary>
    Task<string?> GetTextAsync<TModel>(object id, CancellationToken cancellationToken = default) where TModel : class;

    /// <summary>
    /// Options from any table, even one that isn't a page (like the old helper):
    /// <c>FromEntityAsync&lt;Country, int&gt;(c =&gt; c.Id, c =&gt; c.Name)</c>. If multi-tenancy is on and the
    /// entity has the tenant property, only the current tenant's rows (plus shared rows, when the property is
    /// nullable) are returned. Reads through the default read store.
    /// </summary>
    Task<IReadOnlyList<LookupItem>> FromEntityAsync<TEntity, TKey>(
        Expression<Func<TEntity, TKey>> value, Expression<Func<TEntity, string>> text, CancellationToken cancellationToken = default)
        where TEntity : class;
}

/// <summary>Default <see cref="ICrudLookups"/>. Every method is virtual.</summary>
public class CrudLookups(IServiceProvider services, PageRegistry registry, CrudEngineOptions options, ITenantContext tenant) : ICrudLookups
{
    /// <inheritdoc />
    public virtual Task<IReadOnlyList<LookupItem>> GetAsync<TModel>(CancellationToken cancellationToken = default) where TModel : class =>
        SourceFor(typeof(TModel)).LookupAsync(null, null, options.MaxLookupItems, cancellationToken);

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<LookupItem>> GetAsync<TModel>(string? search, int take, CancellationToken cancellationToken = default)
        where TModel : class =>
        SourceFor(typeof(TModel)).LookupAsync(search, null, take, cancellationToken);

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<LookupItem>> GetAsync(string pageId, string? search = null, int? take = null, CancellationToken cancellationToken = default)
    {
        var page = registry.FindById(pageId) ?? throw new ArgumentException($"'{pageId}' isn't a registered page.", nameof(pageId));
        return SourceFor(page.ModelType).LookupAsync(search, null, take ?? options.MaxLookupItems, cancellationToken);
    }

    /// <inheritdoc />
    public virtual async Task<string?> GetTextAsync<TModel>(object id, CancellationToken cancellationToken = default) where TModel : class
    {
        ArgumentNullException.ThrowIfNull(id);
        var text = Convert.ToString(id, CultureInfo.InvariantCulture)!;
        var items = await SourceFor(typeof(TModel)).LookupAsync(null, [text], 1, cancellationToken).ConfigureAwait(false);
        return items.Count > 0 ? items[0].Text : null;
    }

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<LookupItem>> FromEntityAsync<TEntity, TKey>(
        Expression<Func<TEntity, TKey>> value, Expression<Func<TEntity, string>> text, CancellationToken cancellationToken = default)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(text);

        var store = services.GetRequiredService<ICrudReadStore>();
        var query = ApplyTenantFilter(store.Query<TEntity>());

        var e = value.Parameters[0];
        var textBody = ParameterReplacer.Replace(text.Body, text.Parameters[0], e);
        var projection = Expression.Lambda<Func<TEntity, LookupItem>>(
            Expression.New(typeof(LookupItem).GetConstructor([typeof(object), typeof(string)])!,
                Expression.Convert(value.Body, typeof(object)), textBody),
            e);

        var ordered = query.OrderBy(Expression.Lambda<Func<TEntity, string>>(textBody, e)).Take(options.MaxLookupItems);
        return ExecuteAsync(store, ordered.Select(projection), cancellationToken);
    }

    /// <summary>Runs a lookup query.</summary>
    protected virtual async Task<IReadOnlyList<LookupItem>> ExecuteAsync(ICrudReadStore store, IQueryable<LookupItem> query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        return await store.ToListAsync(query, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tenant filter for tables that aren't pages: by convention on the tenant property. The host without a
    /// tenant sees all rows; others without a tenant are refused.
    /// </summary>
    protected virtual IQueryable<TEntity> ApplyTenantFilter<TEntity>(IQueryable<TEntity> query) where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!options.IsMultiTenant
            || typeof(TEntity).GetProperty(options.TenantPropertyName, BindingFlags.Public | BindingFlags.Instance) is not { } property)
            return query;

        if (tenant.TenantId is null)
            return tenant.IsHost ? query : throw new CrudForbiddenException($"Options from '{typeof(TEntity).Name}' need an active tenant.");

        var e = Expression.Parameter(typeof(TEntity), "e");
        var member = Expression.Property(e, property);
        var holder = Activator.CreateInstance(typeof(ValueHolder<>).MakeGenericType(member.Type), tenant.TenantId);
        Expression body = Expression.Equal(member, Expression.Property(Expression.Constant(holder), "Value"));
        if (!member.Type.IsValueType || Nullable.GetUnderlyingType(member.Type) is not null)
            body = Expression.OrElse(body, Expression.Equal(member, Expression.Constant(null, member.Type))); // shared rows
        return query.Where(Expression.Lambda<Func<TEntity, bool>>(body, e));
    }

    /// <summary>The lookup source (the page's service) for a page model.</summary>
    protected virtual ICrudLookupSource SourceFor(Type modelType)
    {
        ArgumentNullException.ThrowIfNull(modelType);
        var page = registry.GetByModel(modelType);
        return services.GetRequiredKeyedService<ICrudLookupSource>(page.Id);
    }
}
