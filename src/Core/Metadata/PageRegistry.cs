using System.Collections.Frozen;

namespace Attritect.Core.Metadata;

/// <summary>A child page and the foreign key that links it to its parent.</summary>
/// <param name="Page">The child page.</param>
/// <param name="ForeignKey">The child's parent key property.</param>
public sealed record ChildPage(PageMetadata Page, PropertyMetadata ForeignKey);

/// <summary>All pages known to the engine, looked up by id or model type.</summary>
public class PageRegistry
{
    /// <summary>Page ids the engine reserves for its own routes.</summary>
    public static readonly IReadOnlySet<string> ReservedIds =
        new HashSet<string>(["pages"], StringComparer.OrdinalIgnoreCase);

    private readonly FrozenDictionary<string, PageMetadata> _byId;
    private readonly FrozenDictionary<Type, PageMetadata> _byModel;

    /// <summary>Creates the registry and validates that ids are unique and not reserved.</summary>
    public PageRegistry(IEnumerable<PageMetadata> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var list = pages.ToList();

        var duplicate = list.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException(
                $"Page id '{duplicate.Key}' is used by more than one model: {string.Join(", ", duplicate.Select(p => p.ModelType.Name))}.");

        var reserved = list.FirstOrDefault(p => ReservedIds.Contains(p.Id));
        if (reserved is not null)
            throw new InvalidOperationException($"Page id '{reserved.Id}' on '{reserved.ModelType.Name}' is reserved.");

        _byId = list.ToFrozenDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        _byModel = list.ToFrozenDictionary(p => p.ModelType);
        PageList = list;

        var children = new Dictionary<PageMetadata, List<ChildPage>>();
        foreach (var page in list)
        {
            if (page.Properties.Count(p => p.Parent is not null) > 1)
                throw new InvalidOperationException($"Page '{page.Id}' has more than one [Parent]. A page has one parent.");

            foreach (var property in page.Properties.Where(p => p.ReferencedPageModel is not null))
            {
                var target = ValidateReference(page, property);
                if (property.Parent is not null)
                {
                    if (!children.TryGetValue(target, out var kids)) children[target] = kids = [];
                    kids.Add(new ChildPage(page, property));
                    ValidateInheritedRowRules(page, property, target);
                }
            }
        }

        _children = children.ToFrozenDictionary(c => c.Key, c => (IReadOnlyList<ChildPage>)c.Value);
    }

    private readonly FrozenDictionary<PageMetadata, IReadOnlyList<ChildPage>> _children;

    private IReadOnlyList<PageMetadata> PageList { get; }

    /// <summary>Child (detail) pages of a page.</summary>
    public virtual IReadOnlyList<ChildPage> ChildrenOf(PageMetadata page) => _children.GetValueOrDefault(page) ?? [];

    /// <summary>The page a lookup or parent property points to.</summary>
    public virtual PageMetadata GetReferencedPage(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return GetByModel(property.ReferencedPageModel ?? throw new ArgumentException($"'{property.Name}' references no page.", nameof(property)));
    }

    /// <summary>Checks a lookup/parent: target registered, key types compatible, lookup text available.</summary>
    protected virtual PageMetadata ValidateReference(PageMetadata page, PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(property);
        var where = $"Page '{page.Id}', property '{property.Name}'";

        var target = FindByModel(property.ReferencedPageModel!)
            ?? throw new InvalidOperationException($"{where}: '{property.ReferencedPageModel!.Name}' isn't a registered page model.");
        if (!property.IsMapped)
            throw new InvalidOperationException($"{where}: a lookup/parent key needs a matching entity property.");

        var keyType = Nullable.GetUnderlyingType(target.Key.EntityType!) ?? target.Key.EntityType!;
        var fkType = Nullable.GetUnderlyingType(property.EntityType!) ?? property.EntityType!;
        if (keyType != fkType)
            throw new InvalidOperationException($"{where}: is {fkType.Name}, but '{target.Id}' keys are {keyType.Name}.");
        if (property.Lookup is not null && target.LookupText is null)
            throw new InvalidOperationException(
                $"{where}: '{target.Id}' has no text to show. Set [CrudPage(LookupText = ...)] on '{target.ModelType.Name}'.");
        return target;
    }

    /// <summary>
    /// A child page that follows its parent's row rules needs a navigation to the parent's entity. Checked here when
    /// the parent's rules are known at startup (<c>[OwnRows]</c>, <c>[ScopeBy]</c>); row rule classes are checked on
    /// first use.
    /// </summary>
    protected virtual void ValidateInheritedRowRules(PageMetadata page, PropertyMetadata parentProperty, PageMetadata parent)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(parentProperty);
        ArgumentNullException.ThrowIfNull(parent);
        if (parentProperty.Parent is not { InheritRowRules: true } || !(parent.OwnRows || parent.ScopeBy.Count > 0)) return;
        foreach (var type in new[] { page.EntityType, page.ReadType }.Distinct())
        {
            if (FindParentNavigation(type, parentProperty, parent) is null)
                throw MissingParentNavigation(page, parentProperty, parent, type);
        }
    }

    /// <summary>
    /// The navigation from a child type to the parent's entity: the property of that type named after the parent key
    /// without "Id" (<c>DealId</c> → <c>Deal</c>), else the only property of that type. Null when there's none.
    /// </summary>
    public virtual System.Reflection.PropertyInfo? FindParentNavigation(Type childType, PropertyMetadata parentProperty, PageMetadata parent)
    {
        ArgumentNullException.ThrowIfNull(childType);
        ArgumentNullException.ThrowIfNull(parentProperty);
        ArgumentNullException.ThrowIfNull(parent);
        var candidates = childType.GetProperties().Where(p => p.PropertyType == parent.EntityType && p.CanRead).ToList();
        var foreignKey = parentProperty.EntityPath is [var fk] ? fk.Name : parentProperty.Name;
        var byName = foreignKey.EndsWith("Id", StringComparison.Ordinal) ? foreignKey[..^2] : null;
        return candidates.FirstOrDefault(p => p.Name == byName) ?? (candidates.Count == 1 ? candidates[0] : null);
    }

    /// <summary>The error for a child page that must follow its parent's row rules but can't reach the parent.</summary>
    public virtual InvalidOperationException MissingParentNavigation(PageMetadata page, PropertyMetadata parentProperty, PageMetadata parent, Type childType)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(parentProperty);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(childType);
        return new InvalidOperationException(
            $"Page '{page.Id}': its rows follow the row rules of parent page '{parent.Id}', so '{childType.Name}' needs a navigation " +
            $"to '{parent.EntityType.Name}' (e.g. public {parent.EntityType.Name}? {parent.EntityType.Name} {{ get; set; }}). " +
            $"Or set [Parent(typeof({parent.ModelType.Name}), InheritRowRules = false)] on '{parentProperty.Name}' if the children are meant to be visible on their own.");
    }

    /// <summary>All pages.</summary>
    public virtual IReadOnlyList<PageMetadata> Pages => PageList;

    /// <summary>Startup warnings of all pages (hosts log them, e.g. <c>MapCrudEngine</c>).</summary>
    public virtual IReadOnlyList<string> Warnings => PageList.SelectMany(p => p.Warnings).Distinct().ToList();

    /// <summary>Finds a page by id.</summary>
    public virtual PageMetadata? FindById(string id) => _byId.GetValueOrDefault(id);

    /// <summary>Finds a page by model type.</summary>
    public virtual PageMetadata? FindByModel(Type modelType) => _byModel.GetValueOrDefault(modelType);

    /// <summary>Gets a page by model type or throws.</summary>
    public virtual PageMetadata GetByModel(Type modelType) =>
        FindByModel(modelType) ?? throw new InvalidOperationException($"'{modelType?.Name}' isn't a registered page model.");
}
