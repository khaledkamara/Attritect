using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using Attritect.Abstractions;
using Attritect.Core.Metadata;

namespace Attritect.Core.Query;

/// <summary>Dependencies of <see cref="CrudQueryBuilder{TModel, TEntity}"/>, bundled so subclass constructors stay stable.</summary>
public class CrudQueryContext(PageRegistry registry, ValueParser parser, CrudEngineOptions options)
{
    /// <summary>Page registry.</summary>
    public virtual PageRegistry Registry { get; } = registry;

    /// <summary>Value parser.</summary>
    public virtual ValueParser Parser { get; } = parser;

    /// <summary>Engine options.</summary>
    public virtual CrudEngineOptions Options { get; } = options;
}

/// <summary>Which rows of a soft-delete page a query sees.</summary>
public enum RowState
{
    /// <summary>Rows not deleted (everything normal operations see).</summary>
    Active,
    /// <summary>Soft-deleted rows only (the "deleted items" list, restore, purge).</summary>
    Deleted,
    /// <summary>Both (e.g. unique checks: a deleted row still holds its unique values).</summary>
    Any,
}

/// <summary>
/// Turns a <see cref="PageQuery"/> into SQL-translatable LINQ: fixed filters, search, sorting and paging.
/// Everything stays <see cref="IQueryable{T}"/>; values are parameterized. Override any step.
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
/// <typeparam name="TEntity">Entity.</typeparam>
public class CrudQueryBuilder<TModel, TEntity>
    where TModel : class
    where TEntity : class
{
    private static readonly MethodInfo StringContains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
    private static readonly MethodInfo StringStartsWith = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;
    private static readonly MethodInfo StringToLower = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;
    private static readonly MethodInfo EnumerableContains = typeof(Enumerable).GetMethods()
        .Single(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2);

    /// <summary>Creates the builder.</summary>
    public CrudQueryBuilder(CrudQueryContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Context = context;
        PageMetadata = context.Registry.GetByModel(typeof(TModel));
    }

    /// <summary>Dependencies.</summary>
    protected virtual CrudQueryContext Context { get; }

    /// <summary>The page.</summary>
    protected virtual PageMetadata PageMetadata { get; }

    /// <summary>Applies fixed filters, search and sorting (not paging), over active rows.</summary>
    public virtual IQueryable<TEntity> Apply(IQueryable<TEntity> query, PageQuery pageQuery) => Apply(query, pageQuery, RowState.Active);

    /// <summary>Applies fixed filters, search and sorting (not paging), over the given rows (active or soft-deleted).</summary>
    public virtual IQueryable<TEntity> Apply(IQueryable<TEntity> query, PageQuery pageQuery, RowState rows)
    {
        ArgumentNullException.ThrowIfNull(pageQuery);
        query = ApplyFixedFilters(query, rows);
        query = ApplySearch(query, pageQuery.Filters);
        return ApplySort(query, pageQuery.Sort);
    }

    /// <summary>
    /// Restricts a query to the rows the caller may <paramref name="forWrite"/> (change) or read:
    /// <list type="bullet">
    /// <item>Tenant pages: rows of the active tenant. The host without an active tenant sees all.</item>
    /// <item>Shared + tenant rows: reads see shared rows (tenant null) and own rows; writes only own rows
    /// (the host without a tenant writes shared rows).</item>
    /// <item>Shared and untenanted pages: no restriction (write rights are checked by the service).</item>
    /// </list>
    /// Throws <see cref="CrudForbiddenException"/> when a tenant page is used without an active tenant.
    /// </summary>
    public virtual IQueryable<TEntity> ApplyTenantScope(IQueryable<TEntity> query, ITenantContext tenant, bool forWrite)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(tenant);

        switch (PageMetadata.Tenancy)
        {
            case PageTenancy.Tenant:
                if (tenant.TenantId is null)
                    return tenant.IsHost ? query : throw NoActiveTenant();
                return query.Where(TenantEquals(tenant.TenantId));

            case PageTenancy.SharedWithTenantRows:
                if (tenant.TenantId is null)
                    return !tenant.IsHost ? throw NoActiveTenant() : forWrite ? query.Where(TenantEquals(null)) : query;
                return forWrite
                    ? query.Where(TenantEquals(tenant.TenantId))
                    : query.Where(OrElse(TenantEquals(tenant.TenantId), TenantEquals(null)));

            default:
                return query;
        }
    }

    /// <summary>Predicate: the entity's tenant property equals <paramref name="tenantId"/> (null = shared row).</summary>
    public virtual Expression<Func<TEntity, bool>> TenantEquals(object? tenantId)
    {
        var tenantName = PageMetadata.TenantProperty?.Name
            ?? throw new InvalidOperationException($"Page '{PageMetadata.Id}' has no tenant property.");
        var tenantProperty = typeof(TEntity).GetProperty(tenantName)
            ?? throw new InvalidOperationException($"'{typeof(TEntity).Name}' has no '{tenantName}'.");
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var member = Expression.Property(parameter, tenantProperty);
        var body = tenantId is null
            ? Expression.Equal(member, Expression.Constant(null, member.Type))
            : Expression.Equal(member, Parameterize(tenantId, member.Type));
        return Expression.Lambda<Func<TEntity, bool>>(body, parameter);
    }

    /// <summary>The error for a tenant page used without an active tenant.</summary>
    protected virtual CrudForbiddenException NoActiveTenant() =>
        new($"'{PageMetadata.Id}' needs an active tenant. Select a tenant and try again.");

    /// <summary>Applies <c>[Filter]</c> values and hides soft-deleted rows.</summary>
    public virtual IQueryable<TEntity> ApplyFixedFilters(IQueryable<TEntity> query) => ApplyFixedFilters(query, RowState.Active);

    /// <summary>Applies <c>[Filter]</c> values (ORed within a property, ANDed across) and the soft-delete state.</summary>
    public virtual IQueryable<TEntity> ApplyFixedFilters(IQueryable<TEntity> query, RowState rows)
    {
        query = ApplyRowState(query, rows);
        foreach (var property in PageMetadata.Properties.Where(p => p.Filters.Count > 0))
        {
            Expression<Func<TEntity, bool>>? combined = null;
            foreach (var raw in property.Filters)
            {
                var value = Context.Parser.Convert(raw, TypeOf(property), property.JsonName);
                var predicate = BuildComparison(property, Op.Eq, value);
                combined = combined is null ? predicate : OrElse(combined, predicate);
            }

            query = query.Where(combined!);
        }

        return query;
    }

    /// <summary>
    /// On soft-delete pages, keeps active rows, deleted rows or both. Other pages have no deleted rows: asking
    /// for <see cref="RowState.Deleted"/> there returns nothing.
    /// </summary>
    public virtual IQueryable<TEntity> ApplyRowState(IQueryable<TEntity> query, RowState rows)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (rows == RowState.Any) return query;
        if (PageMetadata.SoftDeleteProperty is not { } flag)
            return rows == RowState.Active ? query : query.Where(_ => false);

        var property = typeof(TEntity).GetProperty(flag.Name)
            ?? throw new InvalidOperationException($"'{typeof(TEntity).Name}' has no '{flag.Name}' (soft delete).");
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var body = Expression.Equal(Expression.Property(parameter, property), Expression.Constant(rows == RowState.Deleted));
        return query.Where(Expression.Lambda<Func<TEntity, bool>>(body, parameter));
    }

    /// <summary>Applies search filters for properties marked <c>[Search]</c>. Empty values and keys it doesn't know are skipped here (the service rejects unknown keys first).</summary>
    public virtual IQueryable<TEntity> ApplySearch(IQueryable<TEntity> query, IReadOnlyDictionary<string, string> filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        var lookup = new Dictionary<string, string>(filters, StringComparer.OrdinalIgnoreCase);

        foreach (var property in PageMetadata.Properties.Where(p => p.Search is not null))
        {
            var predicate = BuildSearchPredicate(property, property.Search!.Op, lookup);
            if (predicate is not null)
                query = query.Where(predicate);
        }

        return query;
    }

    /// <summary>Builds the predicate for one searchable property, or null when the request has no value for it.</summary>
    public virtual Expression<Func<TEntity, bool>>? BuildSearchPredicate(
        PropertyMetadata property, Op op, IReadOnlyDictionary<string, string> filters)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(filters);
        var name = property.JsonName;
        var type = TypeOf(property);

        if (op == Op.Between)
        {
            var from = filters.GetValueOrDefault($"{name}.from");
            var to = filters.GetValueOrDefault($"{name}.to");
            Expression<Func<TEntity, bool>>? range = null;
            if (!string.IsNullOrEmpty(from))
                range = BuildComparison(property, Op.Gte, Context.Parser.Parse(from, type, name));
            if (!string.IsNullOrEmpty(to))
            {
                var upper = BuildComparison(property, Op.Lte, Context.Parser.Parse(to, type, name));
                range = range is null ? upper : AndAlso(range, upper);
            }

            return range;
        }

        var text = filters.GetValueOrDefault(name);
        if (string.IsNullOrEmpty(text))
            return null;

        return op switch
        {
            Op.In => BuildIn(property, text.Split([',', '،'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)   // , or the Arabic comma ،
                .Select(v => Context.Parser.Parse(v, type, name)).ToList()),
            Op.IsNull => BuildIsNull(property, (bool)Context.Parser.Parse(text, typeof(bool), name)!),
            Op.Contains or Op.StartsWith => BuildComparison(property, op, text),
            _ => BuildComparison(property, op, Context.Parser.Parse(text, type, name)),
        };
    }

    /// <summary>Applies the requested sort (sortable columns only), the default sort if none, then the key as a tie-break.</summary>
    public virtual IQueryable<TEntity> ApplySort(IQueryable<TEntity> query, IReadOnlyList<SortSpec> sort)
    {
        ArgumentNullException.ThrowIfNull(sort);
        var ordered = false;

        IEnumerable<(PropertyMetadata Property, bool Descending)> specs;
        if (sort.Count > 0)
        {
            specs = sort.Select(s =>
            {
                var p = PageMetadata.Find(s.Field);
                if (p is null || !IsSortable(p) || PathOf(p) is null)
                    throw new CrudValidationException("sort", $"'{s.Field}' isn't a sortable column.");
                return (p, s.Descending);
            }).ToList();
        }
        else
        {
            specs = PageMetadata.DefaultSort.Select(s => (PageMetadata.Find(s.Field)!, s.Descending)).ToList();
        }

        foreach (var (property, descending) in specs)
        {
            query = ApplyOrder(query, property, descending, ordered);
            ordered = true;
        }

        if (!specs.Any(s => s.Property == PageMetadata.Key))
            query = ApplyOrder(query, PageMetadata.Key, false, ordered);

        return query;
    }

    /// <summary>
    /// Whether a property may be requested as a sort: sortable columns, plus the key and the page's default-sort
    /// fields (the engine orders by those anyway, and renderers echo the schema's default sort back).
    /// </summary>
    protected virtual bool IsSortable(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return property.Grid?.Sortable == true
               || property == PageMetadata.Key
               || PageMetadata.DefaultSort.Any(d => string.Equals(d.Field, property.Name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Adds one OrderBy/ThenBy clause.</summary>
    public virtual IQueryable<TEntity> ApplyOrder(IQueryable<TEntity> query, PropertyMetadata property, bool descending, bool thenBy)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(property);
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var member = BuildMemberAccess(parameter, property);
        var method = (thenBy, descending) switch
        {
            (false, false) => nameof(Queryable.OrderBy),
            (false, true) => nameof(Queryable.OrderByDescending),
            (true, false) => nameof(Queryable.ThenBy),
            (true, true) => nameof(Queryable.ThenByDescending),
        };

        var call = Expression.Call(typeof(Queryable), method, [typeof(TEntity), member.Type],
            query.Expression, Expression.Quote(Expression.Lambda(member, parameter)));
        return query.Provider.CreateQuery<TEntity>(call);
    }

    /// <summary>Normalizes paging: page ≥ 1, 1 ≤ size ≤ the configured maximum.</summary>
    public virtual (int Page, int Size) NormalizePaging(int? page, int? size)
    {
        var p = page ?? 1;
        var s = size ?? Context.Options.DefaultPageSize;
        if (p < 1) throw new CrudValidationException("page", "Page must be 1 or greater.");
        if (s < 1) throw new CrudValidationException("size", "Size must be 1 or greater.");
        return (p, Math.Min(s, Context.Options.MaxPageSize));
    }

    /// <summary>Applies Skip/Take for a 1-based page.</summary>
    public virtual IQueryable<TResult> ApplyPaging<TResult>(IQueryable<TResult> query, int page, int size) =>
        query.Skip((int)Math.Min((page - 1L) * size, int.MaxValue)).Take(size);   // long: a huge page number must not wrap around

    /// <summary>Predicate: key equals <paramref name="key"/>.</summary>
    public virtual Expression<Func<TEntity, bool>> KeyEquals(object key) => BuildComparison(PageMetadata.Key, Op.Eq, key);

    /// <summary>Predicate: key differs from <paramref name="key"/>.</summary>
    public virtual Expression<Func<TEntity, bool>> KeyNotEquals(object key) => BuildComparison(PageMetadata.Key, Op.NotEq, key);

    /// <summary>Predicate: property equals a typed value (used for unique checks).</summary>
    public virtual Expression<Func<TEntity, bool>> PropertyEquals(PropertyMetadata property, object? value) =>
        BuildComparison(property, Op.Eq, value);

    /// <summary>Parses an id (from a route or caller) to the key's entity type.</summary>
    public virtual object ParseKey(object id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var keyType = TypeOf(PageMetadata.Key);
        return (id is string s
            ? Context.Parser.Parse(s, keyType, PageMetadata.Key.JsonName)
            : Context.Parser.Convert(id, keyType, PageMetadata.Key.JsonName))
            ?? throw new CrudValidationException(PageMetadata.Key.JsonName, "An id is required.");
    }

    /// <summary>Builds a single comparison <c>e =&gt; e.Path op value</c>, with the value parameterized.</summary>
    public virtual Expression<Func<TEntity, bool>> BuildComparison(PropertyMetadata property, Op op, object? value)
    {
        ArgumentNullException.ThrowIfNull(property);
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var member = BuildMemberAccess(parameter, property);

        if (member.Type == typeof(string) && IgnoreCase(property) && op is Op.Eq or Op.NotEq or Op.Contains or Op.StartsWith)
        {
            member = Expression.Call(member, StringToLower);
            value = (value as string)?.ToLowerInvariant();
        }

        if (member.Type == typeof(string) && Normalization(property) == TextNormalization.Arabic && op is Op.Eq or Op.NotEq or Op.Contains or Op.StartsWith)
        {
            member = Attritect.Core.Localization.ArabicText.NormalizeExpression(member);
            value = Attritect.Core.Localization.ArabicText.Normalize(value as string);
        }

        var constant = Parameterize(value, member.Type);

        Expression body = op switch
        {
            Op.Eq => Expression.Equal(member, constant),
            Op.NotEq => Expression.NotEqual(member, constant),
            Op.Gt or Op.Gte or Op.Lt or Op.Lte when member.Type == typeof(string) =>
                throw new InvalidOperationException($"Page '{PageMetadata.Id}', property '{property.Name}': {op} isn't supported on text."),
            Op.Gt => Expression.GreaterThan(member, constant),
            Op.Gte => Expression.GreaterThanOrEqual(member, constant),
            Op.Lt => Expression.LessThan(member, constant),
            Op.Lte => Expression.LessThanOrEqual(member, constant),
            Op.Contains => Expression.Call(member, StringContains, constant),
            Op.StartsWith => Expression.Call(member, StringStartsWith, constant),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Use BuildIn / BuildIsNull / BuildSearchPredicate for this operator."),
        };

        return Expression.Lambda<Func<TEntity, bool>>(body, parameter);
    }

    /// <summary>
    /// How text comparisons on this property normalize text: the property's <c>[Search(Normalization = ...)]</c> wins;
    /// otherwise the engine-wide <c>TextNormalization</c> option.
    /// </summary>
    protected virtual TextNormalization Normalization(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return property.Search?.Normalization is { } n and not TextNormalization.Default ? n : Context.Options.TextNormalization;
    }

    /// <summary>
    /// Whether text comparisons on this property ignore case: the property's <c>[Search(Case = ...)]</c>
    /// setting wins; otherwise the engine-wide <c>CaseInsensitiveText</c> option.
    /// </summary>
    protected virtual bool IgnoreCase(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return property.Search?.Case switch
        {
            TextCase.Insensitive => true,
            TextCase.Sensitive => false,
            _ => Context.Options.CaseInsensitiveText,
        };
    }

    /// <summary>Builds <c>e =&gt; values.Contains(e.Path)</c> (SQL IN).</summary>
    public virtual Expression<Func<TEntity, bool>> BuildIn(PropertyMetadata property, IReadOnlyList<object?> values)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(values);
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var member = BuildMemberAccess(parameter, property);

        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(member.Type))!;
        foreach (var v in values) list.Add(v);

        var body = Expression.Call(EnumerableContains.MakeGenericMethod(member.Type), Parameterize(list, list.GetType()), member);
        return Expression.Lambda<Func<TEntity, bool>>(body, parameter);
    }

    /// <summary>Builds <c>e =&gt; e.Path == null</c> or <c>!= null</c>.</summary>
    public virtual Expression<Func<TEntity, bool>> BuildIsNull(PropertyMetadata property, bool isNull)
    {
        ArgumentNullException.ThrowIfNull(property);
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var member = BuildMemberAccess(parameter, property);
        if (member.Type.IsValueType && Nullable.GetUnderlyingType(member.Type) is null)
            throw new InvalidOperationException($"Page '{PageMetadata.Id}', property '{property.Name}': IsNull needs a nullable property.");

        var nullValue = Expression.Constant(null, member.Type);
        Expression body = isNull ? Expression.Equal(member, nullValue) : Expression.NotEqual(member, nullValue);
        return Expression.Lambda<Func<TEntity, bool>>(body, parameter);
    }

    /// <summary>The property's member chain on <typeparamref name="TEntity"/> (the entity or the page's read entity).</summary>
    protected virtual IReadOnlyList<PropertyInfo>? PathOf(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return property.PathFor(typeof(TEntity));
    }

    /// <summary>The property's type on <typeparamref name="TEntity"/>.</summary>
    protected virtual Type TypeOf(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return property.TypeFor(typeof(TEntity))
            ?? throw new InvalidOperationException($"Page '{PageMetadata.Id}', property '{property.Name}' doesn't map to '{typeof(TEntity).Name}'.");
    }

    /// <summary>Builds <c>e.A.B</c> for the property's path on <typeparamref name="TEntity"/>.</summary>
    protected virtual Expression BuildMemberAccess(ParameterExpression parameter, PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var path = PathOf(property)
            ?? throw new InvalidOperationException($"Page '{PageMetadata.Id}', property '{property.Name}' doesn't map to the entity.");
        return path.Aggregate((Expression)parameter, Expression.Property);
    }

    /// <summary>
    /// Wraps a value so EF Core sends it as a SQL parameter (not an inlined literal), which keeps
    /// query plans reusable.
    /// </summary>
    protected virtual Expression Parameterize(object? value, Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var holderType = typeof(ValueHolder<>).MakeGenericType(type);
        var holder = Activator.CreateInstance(holderType, value);
        return Expression.Property(Expression.Constant(holder), nameof(ValueHolder<object>.Value));
    }

    /// <summary>Combines two predicates with AND.</summary>
    protected virtual Expression<Func<TEntity, bool>> AndAlso(Expression<Func<TEntity, bool>> left, Expression<Func<TEntity, bool>> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var body = Expression.AndAlso(left.Body, ParameterReplacer.Replace(right.Body, right.Parameters[0], left.Parameters[0]));
        return Expression.Lambda<Func<TEntity, bool>>(body, left.Parameters);
    }

    /// <summary>Combines two predicates with OR.</summary>
    protected virtual Expression<Func<TEntity, bool>> OrElse(Expression<Func<TEntity, bool>> left, Expression<Func<TEntity, bool>> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var body = Expression.OrElse(left.Body, ParameterReplacer.Replace(right.Body, right.Parameters[0], left.Parameters[0]));
        return Expression.Lambda<Func<TEntity, bool>>(body, left.Parameters);
    }
}

/// <summary>Holds a captured value so LINQ providers treat it as a parameter.</summary>
internal sealed class ValueHolder<T>(T value)
{
    public T Value { get; } = value;
}

/// <summary>Replaces one parameter with another inside an expression.</summary>
internal sealed class ParameterReplacer(ParameterExpression from, Expression to) : ExpressionVisitor
{
    public static Expression Replace(Expression body, ParameterExpression from, Expression to) =>
        new ParameterReplacer(from, to).Visit(body);

    protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
}
