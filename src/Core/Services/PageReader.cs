using System.Linq.Expressions;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Mapping;
using ArchitectureEngine.Core.Metadata;
using ArchitectureEngine.Core.Query;
using ArchitectureEngine.Core.Store;

namespace ArchitectureEngine.Core.Services;

/// <summary>
/// The read side of a page: lists, single rows and lookup options as page models. Built over the page's
/// entity, or over its <c>ReadEntity</c> (a view or read table) when it has one.
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
public interface IPageReader<TModel> where TModel : class
{
    /// <summary>The store that executes <see cref="List(PageQuery)"/> queries (the read side).</summary>
    ICrudReadStore Store { get; }

    /// <summary>Filtered, sorted, projected rows (no paging), from the read side.</summary>
    IQueryable<TModel> List(PageQuery query);

    /// <summary>The list query over active or soft-deleted rows.</summary>
    IQueryable<TModel> List(PageQuery query, RowState rows);

    /// <summary>One row as a page model, among active or soft-deleted rows.</summary>
    Task<TModel?> LoadAsync(object key, bool consistent, RowState rows, CancellationToken cancellationToken);

    /// <summary>
    /// One row as a page model, or null. <paramref name="consistent"/> reads from the write side (current
    /// state, e.g. right after the caller's own save); otherwise from the read side.
    /// </summary>
    Task<TModel?> LoadAsync(object key, bool consistent, CancellationToken cancellationToken);

    /// <summary>Lookup options for other pages, from the read side.</summary>
    Task<IReadOnlyList<LookupItem>> LookupAsync(string? search, IReadOnlyList<string>? ids, int take, CancellationToken cancellationToken);
}

/// <summary>Dependencies of <see cref="PageReader{TModel, TSource}"/>, bundled so subclass constructors stay stable.</summary>
public class PageReaderContext<TModel, TSource>(
    PageRegistry registry,
    ICrudStoreProvider stores,
    CrudQueryBuilder<TModel, TSource> query,
    PageMapper<TModel, TSource> mapper,
    ITenantContext tenant,
    CrudEngineOptions options,
    ArchitectureEngine.Core.Security.CrudAccess access)
    where TModel : class
    where TSource : class
{
    /// <summary>Field and row access of the current caller.</summary>
    public virtual ArchitectureEngine.Core.Security.CrudAccess Access { get; } = access;

    /// <summary>Engine options.</summary>
    public virtual CrudEngineOptions Options { get; } = options;

    /// <summary>The page.</summary>
    public virtual PageMetadata Page { get; } = (registry ?? throw new ArgumentNullException(nameof(registry))).GetByModel(typeof(TModel));

    /// <summary>Store selection.</summary>
    public virtual ICrudStoreProvider Stores { get; } = stores;

    /// <summary>Query building over <typeparamref name="TSource"/>.</summary>
    public virtual CrudQueryBuilder<TModel, TSource> Query { get; } = query;

    /// <summary>Projection from <typeparamref name="TSource"/>.</summary>
    public virtual PageMapper<TModel, TSource> Mapper { get; } = mapper;

    /// <summary>The caller's tenant.</summary>
    public virtual ITenantContext Tenant { get; } = tenant;
}

/// <summary>Default reader over <typeparamref name="TSource"/> (the entity, or the page's read entity). Every step is virtual.</summary>
/// <typeparam name="TModel">Page model.</typeparam>
/// <typeparam name="TSource">The type read from.</typeparam>
public class PageReader<TModel, TSource>(PageReaderContext<TModel, TSource> context) : IPageReader<TModel>
    where TModel : class
    where TSource : class
{
    /// <summary>Dependencies.</summary>
    protected virtual PageReaderContext<TModel, TSource> Context { get; } = context ?? throw new ArgumentNullException(nameof(context));

    /// <inheritdoc />
    public virtual ICrudReadStore Store => Context.Stores.ReadStore(Context.Page);

    /// <inheritdoc />
    public virtual IQueryable<TModel> List(PageQuery query) => List(query, RowState.Active);

    /// <inheritdoc />
    public virtual IQueryable<TModel> List(PageQuery query, RowState rows) =>
        Context.Query.Apply(Source(consistent: false, rows), query, rows).Select(Context.Mapper.Projection);

    /// <inheritdoc />
    public virtual Task<TModel?> LoadAsync(object key, bool consistent, CancellationToken cancellationToken) =>
        LoadAsync(key, consistent, RowState.Active, cancellationToken);

    /// <inheritdoc />
    public virtual Task<TModel?> LoadAsync(object key, bool consistent, RowState rows, CancellationToken cancellationToken)
    {
        var query = Context.Query.ApplyFixedFilters(Source(consistent, rows), rows).Where(Context.Query.KeyEquals(key)).Select(Context.Mapper.Projection);
        return StoreFor(consistent).FirstOrDefaultAsync(query, cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<LookupItem>> LookupAsync(string? search, IReadOnlyList<string>? ids, int take, CancellationToken cancellationToken)
    {
        var page = Context.Page;
        var text = page.LookupText
            ?? throw new CrudValidationException("page", $"'{page.Id}' can't be used as a lookup (no text property).");
        var size = Math.Clamp(take, 1, Context.Options.MaxLookupItems); // lookups have their own, larger limit

        var query = Context.Query.ApplyFixedFilters(Source(consistent: false));
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(Context.Query.BuildComparison(text, Op.Contains, search));
        if (ids is { Count: > 0 })
            query = query.Where(Context.Query.BuildIn(page.Key, ids.Select(Context.Query.ParseKey).ToList<object?>()));

        query = Context.Query.ApplyOrder(query, text, descending: false, thenBy: false);
        query = Context.Query.ApplyOrder(query, page.Key, descending: false, thenBy: true);
        return ExecuteLookupAsync(Context.Query.ApplyPaging(query.Select(BuildLookupProjection()), 1, size), cancellationToken);
    }

    /// <summary>Runs the lookup query.</summary>
    protected virtual async Task<IReadOnlyList<LookupItem>> ExecuteLookupAsync(IQueryable<LookupItem> query, CancellationToken cancellationToken) =>
        await Store.ToListAsync(query, cancellationToken).ConfigureAwait(false);

    /// <summary>Rows the caller may read, from the read side or (consistent) the write side.</summary>
    protected virtual IQueryable<TSource> Source(bool consistent) => Source(consistent, RowState.Active);

    /// <summary>The tenant-scoped source, able to include soft-deleted rows when <paramref name="rows"/> asks for them.</summary>
    protected virtual IQueryable<TSource> Source(bool consistent, RowState rows)
    {
        var source = Context.Query.ApplyTenantScope(StoreFor(consistent).Query<TSource>(rows), Context.Tenant, forWrite: false);
        return Context.Access.RowFilter<TSource>(Context.Page) is { } rowFilter ? source.Where(rowFilter) : source;
    }

    /// <summary>The read store, or the write store for consistent reads.</summary>
    protected virtual ICrudReadStore StoreFor(bool consistent) =>
        consistent ? Context.Stores.WriteStore(Context.Page) : Context.Stores.ReadStore(Context.Page);

    /// <summary>Builds <c>s =&gt; new LookupItem(s.Key, s.Text)</c>, translated to SQL.</summary>
    protected virtual Expression<Func<TSource, LookupItem>> BuildLookupProjection()
    {
        var s = Expression.Parameter(typeof(TSource), "s");
        Expression Path(PropertyMetadata p) =>
            p.PathFor(typeof(TSource))!.Aggregate((Expression)s, Expression.Property);

        var constructor = typeof(LookupItem).GetConstructor([typeof(object), typeof(string)])!;
        var body = Expression.New(constructor,
            Expression.Convert(Path(Context.Page.Key), typeof(object)),
            Path(Context.Page.LookupText!));
        return Expression.Lambda<Func<TSource, LookupItem>>(body, s);
    }
}
