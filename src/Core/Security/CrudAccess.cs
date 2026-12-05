using System.Linq.Expressions;
using System.Reflection;
using Attritect.Abstractions;
using Attritect.Core.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.Core.Security;

/// <summary>What the current caller may do with a page's restricted fields.</summary>
public sealed class PageFieldAccess
{
    /// <summary>Creates the result.</summary>
    public PageFieldAccess(IReadOnlySet<string> hidden, IReadOnlySet<string> readOnly)
    {
        Hidden = hidden;
        ReadOnly = readOnly;
    }

    /// <summary>No restrictions.</summary>
    public static PageFieldAccess None { get; } = new(new HashSet<string>(), new HashSet<string>());

    /// <summary>Model property names the caller may not see (values removed, no filter or sort on them).</summary>
    public IReadOnlySet<string> Hidden { get; }

    /// <summary>Model property names the caller may not change (the stored value is kept); includes the hidden ones.</summary>
    public IReadOnlySet<string> ReadOnly { get; }
}

/// <summary>
/// Field and row access for the current caller, worked out once per page per request (scoped):
/// <c>[Restricted]</c> fields (<c>crud:{page}:{name}:view</c> / <c>:edit</c>) and row rules (<c>[OwnRows]</c>,
/// <c>[ScopeBy]</c>, <c>ICrudRowRule&lt;T&gt;</c>; skipped with <c>crud:{page}:all</c>). The engine calls
/// <see cref="PrepareAsync"/> at the start of every operation and then reads the results synchronously while it
/// builds queries. Every method is virtual.
/// </summary>
public class CrudAccess(ICrudPermissionProvider permissions, ICrudUser user, AuditFieldResolver fields, IServiceProvider services)
{
    private static readonly MethodInfo CustomFilterMethod =
        typeof(CrudAccess).GetMethod(nameof(CustomFilterAsync), BindingFlags.Instance | BindingFlags.NonPublic)!;

    private readonly Dictionary<string, PageFieldAccess> _fields = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Page, Type Type), LambdaExpression?> _rows = [];

    /// <summary>The right that skips row rules.</summary>
    public const string AllRows = "all";

    /// <summary>Works out field and row access for <paramref name="page"/> (once per request).</summary>
    public virtual async Task PrepareAsync(PageMetadata page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await FieldsAsync(page, cancellationToken).ConfigureAwait(false);
        foreach (var type in new[] { page.EntityType, page.ReadType }.Distinct())
        {
            if (!_rows.ContainsKey((page.Id, type)))
                _rows[(page.Id, type)] = await BuildRowFilterAsync(page, type, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The page's field access for the caller.</summary>
    public virtual async Task<PageFieldAccess> FieldsAsync(PageMetadata page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_fields.TryGetValue(page.Id, out var known)) return known;

        var restricted = page.Properties.Where(p => p.Restriction is not null).ToList();
        if (restricted.Count == 0) return _fields[page.Id] = PageFieldAccess.None;

        var hidden = new HashSet<string>(StringComparer.Ordinal);
        var readOnly = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in restricted)
        {
            var view = await permissions.IsAllowedAsync(page.Permission, $"{p.Restriction}:view", cancellationToken).ConfigureAwait(false);
            var edit = view && await permissions.IsAllowedAsync(page.Permission, $"{p.Restriction}:edit", cancellationToken).ConfigureAwait(false);
            if (!view) hidden.Add(p.Name);
            if (!edit) readOnly.Add(p.Name);
        }

        return _fields[page.Id] = new PageFieldAccess(hidden, readOnly);
    }

    /// <summary>The prepared field access (call <see cref="PrepareAsync"/> first).</summary>
    public virtual PageFieldAccess Fields(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _fields.TryGetValue(page.Id, out var access)
            ? access
            : throw new InvalidOperationException($"Access for page '{page.Id}' wasn't prepared.");
    }

    /// <summary>The prepared row filter of <typeparamref name="T"/> (entity or read entity) for the page, or null.</summary>
    public virtual Expression<Func<T, bool>>? RowFilter<T>(PageMetadata page) where T : class
    {
        ArgumentNullException.ThrowIfNull(page);
        return _rows.TryGetValue((page.Id, typeof(T)), out var filter)
            ? (Expression<Func<T, bool>>?)filter
            : throw new InvalidOperationException($"Access for page '{page.Id}' wasn't prepared.");
    }

    /// <summary>
    /// True when the page has any row rule (whether or not the caller is bound by it), including the parent page's
    /// rules that a child page follows (<see cref="ParentAttribute.InheritRowRules"/>).
    /// </summary>
    public virtual bool HasRowRules(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return HasOwnRowRules(page) || InheritedParent(page) is { } parent && HasRowRules(parent.Page);
    }

    /// <summary>True when the page itself has row rules (<c>[OwnRows]</c>, <c>[ScopeBy]</c>, row rule classes).</summary>
    protected virtual bool HasOwnRowRules(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.OwnRows || page.ScopeBy.Count > 0
            || new[] { page.EntityType, page.ReadType }.Any(t => services.GetServices(typeof(ICrudRowRule<>).MakeGenericType(t)).Any());
    }

    /// <summary>The parent page whose row rules this page follows, with the parent key, or null.</summary>
    protected virtual (PageMetadata Page, PropertyMetadata Property)? InheritedParent(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.ParentProperty is not { Parent.InheritRowRules: true } property) return null;
        var parent = services.GetService<PageRegistry>()?.FindByModel(property.Parent.PageModel);
        return parent is null || parent == page ? null : (parent, property);
    }

    /// <summary>The parent page's row filter for the caller (cached like the page's own), or null.</summary>
    protected virtual async Task<LambdaExpression?> ParentRowFilterAsync(PageMetadata parent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (!_rows.TryGetValue((parent.Id, parent.EntityType), out var filter))
            _rows[(parent.Id, parent.EntityType)] = filter = await BuildRowFilterAsync(parent, parent.EntityType, cancellationToken).ConfigureAwait(false);
        return filter;
    }

    /// <summary>Builds the combined row filter of one type for the caller (null: no restriction).</summary>
    protected virtual async Task<LambdaExpression?> BuildRowFilterAsync(PageMetadata page, Type type, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(type);
        if (!HasRowRules(page)) return null;
        if (await permissions.IsAllowedAsync(page.Permission, AllRows, cancellationToken).ConfigureAwait(false)) return null;

        var e = Expression.Parameter(type, "e");
        var parts = new List<Expression>();

        if (page.OwnRows)
        {
            var createdBy = fields.Resolve(page.EntityType)[AuditField.CreatedBy]!;
            var property = type.GetProperty(createdBy.Name)!;
            var id = fields.ConvertUser(user.Id, property.PropertyType);
            parts.Add(id is null
                ? Expression.Constant(false)
                : Expression.Equal(Expression.Property(e, property), Holder(id, property.PropertyType)));
        }

        foreach (var (propertyName, claimType) in page.ScopeBy)
        {
            var property = type.GetProperty(propertyName)!;
            var values = user.ClaimValues(claimType)
                .Select(v => fields.ConvertUser(v, property.PropertyType))
                .Where(v => v is not null)
                .ToList();
            parts.Add(values.Count == 0 ? Expression.Constant(false) : ContainsExpression(values, property, e));
        }

        if (InheritedParent(page) is { } inherited
            && await ParentRowFilterAsync(inherited.Page, cancellationToken).ConfigureAwait(false) is { } parentFilter)
        {
            var registry = services.GetRequiredService<PageRegistry>();
            var navigation = registry.FindParentNavigation(type, inherited.Property, inherited.Page)
                ?? throw registry.MissingParentNavigation(page, inherited.Property, inherited.Page, type);
            parts.Add(new NavigationReplacer(parentFilter.Parameters[0], Expression.Property(e, navigation)).Visit(parentFilter.Body));
        }

        foreach (var custom in await ((Task<List<LambdaExpression>>)CustomFilterMethod.MakeGenericMethod(type)
                     .Invoke(this, [page.Id, cancellationToken])!).ConfigureAwait(false))
            parts.Add(new ParameterReplacer(custom.Parameters[0], e).Visit(custom.Body));

        return parts.Count == 0 ? null : Expression.Lambda(parts.Aggregate(Expression.AndAlso), e);
    }

    /// <summary>The custom <c>ICrudRowRule&lt;T&gt;</c> filters for <typeparamref name="T"/>.</summary>
    protected virtual async Task<List<LambdaExpression>> CustomFilterAsync<T>(string page, CancellationToken cancellationToken) where T : class
    {
        var filters = new List<LambdaExpression>();
        foreach (var rule in services.GetServices<ICrudRowRule<T>>())
        {
            if (await rule.GetFilterAsync(page, cancellationToken).ConfigureAwait(false) is { } filter)
                filters.Add(filter);
        }

        return filters;
    }

    private static Expression ContainsExpression(List<object?> values, PropertyInfo property, ParameterExpression e)
    {
        var listType = typeof(List<>).MakeGenericType(property.PropertyType);
        var list = (System.Collections.IList)Activator.CreateInstance(listType)!;
        foreach (var value in values) list.Add(value);
        var contains = listType.GetMethod(nameof(List<int>.Contains))!;
        return Expression.Call(Holder(list, listType), contains, Expression.Property(e, property));
    }

    /// <summary>A value as a member of a closure object, so EF Core sends it as a parameter.</summary>
    private static Expression Holder(object value, Type type)
    {
        var holderType = typeof(ValueBox<>).MakeGenericType(type);
        var holder = Activator.CreateInstance(holderType)!;
        holderType.GetProperty("Value")!.SetValue(holder, value);
        return Expression.Property(Expression.Constant(holder), "Value");
    }

    private sealed class ValueBox<T>
    {
        public T Value { get; set; } = default!;
    }

    private sealed class NavigationReplacer(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
