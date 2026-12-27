using System.Reflection;
using System.Text.Json;
using Attritect.Abstractions;

namespace Attritect.Core.Metadata;

/// <summary>Everything the engine knows about one page, built once at startup.</summary>
public sealed class PageMetadata
{
    private readonly Dictionary<string, PropertyMetadata> _byName;

    /// <summary>Creates page metadata.</summary>
    public PageMetadata(
        string id, Type modelType, Type entityType, string title, string itemTitle, string? group,
        string permission, PropertyMetadata key, IReadOnlyList<PropertyMetadata> properties,
        IReadOnlyList<SortSpec> defaultSort, PageTenancy tenancy = PageTenancy.None, PropertyInfo? tenantProperty = null,
        PropertyMetadata? lookupText = null, IReadOnlyList<RowActionAttribute>? rowActions = null, Type? readEntityType = null)
    {
        ReadEntityType = readEntityType;
        Tenancy = tenancy;
        TenantProperty = tenantProperty;
        LookupText = lookupText;
        RowActions = rowActions ?? [];
        ArgumentNullException.ThrowIfNull(properties);
        Id = id;
        ModelType = modelType;
        EntityType = entityType;
        Title = title;
        ItemTitle = itemTitle;
        Group = group;
        Permission = permission;
        Key = key;
        Properties = properties;
        DefaultSort = defaultSort;
        _byName = properties.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Page id (route key).</summary>
    public string Id { get; }

    /// <summary>The page model type (the class with <see cref="CrudPageAttribute"/>).</summary>
    public Type ModelType { get; }

    /// <summary>The persisted (write) entity type.</summary>
    public Type EntityType { get; }

    /// <summary>The read model type (CQRS), when the page reads from a different type than it writes.</summary>
    public Type? ReadEntityType { get; }

    /// <summary>The type list, get and lookups read from: <see cref="ReadEntityType"/> or <see cref="EntityType"/>.</summary>
    public Type ReadType => ReadEntityType ?? EntityType;

    /// <summary>Plural title.</summary>
    public string Title { get; }

    /// <summary>Singular title.</summary>
    public string ItemTitle { get; }

    /// <summary>Menu group.</summary>
    public string? Group { get; }

    /// <summary>Permission prefix.</summary>
    public string Permission { get; }

    /// <summary>The key property.</summary>
    public PropertyMetadata Key { get; }

    /// <summary>All readable model properties, in declaration order.</summary>
    public IReadOnlyList<PropertyMetadata> Properties { get; }

    /// <summary>Default sort when the request specifies none.</summary>
    public IReadOnlyList<SortSpec> DefaultSort { get; }

    /// <summary>How the page is scoped to tenants (resolved at startup).</summary>
    public PageTenancy Tenancy { get; }

    /// <summary>The entity's tenant property, when the page has tenant rows.</summary>
    public PropertyInfo? TenantProperty { get; }

    /// <summary>The entity's soft-delete flag (<c>bool</c>) when deletes are soft, else null (hard deletes).</summary>
    public PropertyInfo? SoftDeleteProperty { get; init; }

    /// <summary>The entity property stamped with the deletion time on soft delete, if any.</summary>
    public PropertyInfo? DeletedAtProperty { get; init; }

    /// <summary>The entity property stamped with the deleting user on soft delete, if any.</summary>
    public PropertyInfo? DeletedByProperty { get; init; }

    /// <summary>
    /// The HTTP API only reads this page (<c>[CrudPage(ApiReadOnly = true)]</c> or <c>o.MakeApiReadOnly(id)</c>); code
    /// still writes it.
    /// </summary>
    public bool ApiReadOnly { get; init; }

    /// <summary>
    /// False: a saved row is mapped from the entity in memory instead of being read back with a SELECT
    /// (<c>[CrudPage(ReadBackAfterSave = false)]</c>). Only valid for pages whose properties are all plain entity properties.
    /// </summary>
    public bool ReadBackAfterSave { get; init; } = true;

    /// <summary><c>[OwnRows]</c>: callers see only rows they created (unless <c>crud:{page}:all</c>).</summary>
    public bool OwnRows { get; init; }

    /// <summary><c>[ScopeBy]</c> rules: entity property and the claim type holding the allowed values.</summary>
    public IReadOnlyList<(string Property, string ClaimType)> ScopeBy { get; init; } = [];

    /// <summary>Startup warnings about this page (e.g. a misspelled soft-delete flag).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>True when deleting marks rows deleted instead of removing them.</summary>
    public bool IsSoftDelete => SoftDeleteProperty is not null;

    /// <summary>The text shown when other pages look this page up, or null if the page can't be looked up.</summary>
    public PropertyMetadata? LookupText { get; }

    /// <summary>Extra row actions declared with <see cref="RowActionAttribute"/>.</summary>
    public IReadOnlyList<RowActionAttribute> RowActions { get; }

    /// <summary>The parent foreign key, when this is a child page.</summary>
    public PropertyMetadata? ParentProperty => Properties.FirstOrDefault(p => p.Parent is not null);

    /// <summary>Finds a property by name (case-insensitive).</summary>
    public PropertyMetadata? Find(string name) => _byName.GetValueOrDefault(name);
}

/// <summary>Resolved tenancy of a page.</summary>
public enum PageTenancy
{
    /// <summary>Not scoped to tenants.</summary>
    None,
    /// <summary>Every row belongs to one tenant.</summary>
    Tenant,
    /// <summary>Global data: everyone reads, only the host writes.</summary>
    Shared,
    /// <summary>Shared rows (tenant null) plus each tenant's own rows.</summary>
    SharedWithTenantRows,
}

/// <summary>What the engine knows about one model property.</summary>
public sealed class PropertyMetadata
{
    private readonly IReadOnlyDictionary<Type, IReadOnlyList<PropertyInfo>?> _sourcePaths;

    /// <summary>Creates property metadata.</summary>
    /// <param name="property">The model property.</param>
    /// <param name="entityPath">Member chain on the (write) entity.</param>
    /// <param name="sourcePaths">Member chains on other source types, e.g. the page's read entity.</param>
    public PropertyMetadata(PropertyInfo property, IReadOnlyList<PropertyInfo>? entityPath,
        IReadOnlyDictionary<Type, IReadOnlyList<PropertyInfo>?>? sourcePaths = null)
    {
        ArgumentNullException.ThrowIfNull(property);
        Property = property;
        EntityPath = entityPath;
        _sourcePaths = sourcePaths ?? new Dictionary<Type, IReadOnlyList<PropertyInfo>?>();

        IsKey = property.IsDefined(typeof(System.ComponentModel.DataAnnotations.KeyAttribute), true);
        Grid = property.GetCustomAttribute<GridAttribute>();
        Field = property.GetCustomAttribute<FieldAttribute>();
        Lookup = property.GetCustomAttribute<LookupAttribute>();
        Parent = property.GetCustomAttribute<ParentAttribute>();
        // Lookup and parent keys are filterable by equality unless the property says otherwise.
        Search = property.GetCustomAttribute<SearchAttribute>() ?? (Lookup is not null || Parent is not null ? new SearchAttribute(Op.Eq) : null);
        Filters = property.GetCustomAttributes<FilterAttribute>().Select(f => f.Value).ToArray();
        var unique = property.GetCustomAttribute<UniqueAttribute>();
        IsUnique = unique is not null;
        UniquePerTenant = unique?.PerTenant ?? true;
        UniqueWithin = unique?.Within;
        IsComputed = property.IsDefined(typeof(ComputedAttribute), true);
        IsServerSet = property.IsDefined(typeof(ServerSetAttribute), true);
        Restriction = property.GetCustomAttribute<RestrictedAttribute>()?.Name;

        var stringLength = property.GetCustomAttribute<System.ComponentModel.DataAnnotations.StringLengthAttribute>();
        var maxLength = property.GetCustomAttribute<System.ComponentModel.DataAnnotations.MaxLengthAttribute>();
        var safeText = property.GetCustomAttribute<SafeTextAttribute>();
        var regex = property.GetCustomAttribute<System.ComponentModel.DataAnnotations.RegularExpressionAttribute>();

        IsRequired = property.IsDefined(typeof(System.ComponentModel.DataAnnotations.RequiredAttribute), true);
        MaxLength = safeText?.MaxLength ?? stringLength?.MaximumLength ?? (maxLength?.Length > 0 ? maxLength.Length : null);
        Pattern = regex?.Pattern ?? (safeText is null ? null : SafeTextAttribute.Pattern);

        var display = property.GetCustomAttribute<System.ComponentModel.DataAnnotations.DisplayAttribute>()?.GetName();
        Label = Field?.Label ?? display ?? Grid?.Title ?? property.Name;
        JsonName = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
    }

    /// <summary>The model property.</summary>
    public PropertyInfo Property { get; }

    /// <summary>The <c>[Restricted]</c> name (claims <c>crud:{page}:{name}:view/edit</c>), or null.</summary>
    public string? Restriction { get; }

    /// <summary>Property name.</summary>
    public string Name => Property.Name;

    /// <summary>camelCase name used in JSON, filters and error keys.</summary>
    public string JsonName { get; }

    /// <summary>The model property's type.</summary>
    public Type ClrType => Property.PropertyType;

    /// <summary>
    /// The entity member chain this property maps to (<c>Name</c>, or <c>City</c> → <c>Name</c> for
    /// a flattened <c>CityName</c>). Null when nothing matches.
    /// </summary>
    public IReadOnlyList<PropertyInfo>? EntityPath { get; }

    /// <summary>The type at the end of <see cref="EntityPath"/>.</summary>
    public Type? EntityType => EntityPath?[^1].PropertyType;

    /// <summary>The member chain on a given source type: the read entity's own chain, otherwise <see cref="EntityPath"/>.</summary>
    public IReadOnlyList<PropertyInfo>? PathFor(Type source) =>
        _sourcePaths.TryGetValue(source, out var path) ? path : EntityPath;

    /// <summary>The type at the end of <see cref="PathFor"/>.</summary>
    public Type? TypeFor(Type source) => PathFor(source)?[^1].PropertyType;

    /// <summary>Is the key.</summary>
    public bool IsKey { get; internal set; }

    /// <summary>Grid settings, if shown in the list.</summary>
    public GridAttribute? Grid { get; }

    /// <summary>Field settings, if on the form (writable).</summary>
    public FieldAttribute? Field { get; }

    /// <summary>Search settings, if searchable.</summary>
    public SearchAttribute? Search { get; }

    /// <summary>Lookup settings, if this is a foreign key chosen from another page.</summary>
    public LookupAttribute? Lookup { get; }

    /// <summary>Parent settings, if this foreign key makes the page a child page.</summary>
    public ParentAttribute? Parent { get; }

    /// <summary>The page this foreign key points to (lookup or parent), if any.</summary>
    public Type? ReferencedPageModel => Parent?.PageModel ?? Lookup?.PageModel;

    /// <summary>Fixed filter values.</summary>
    public IReadOnlyList<object?> Filters { get; }

    /// <summary>Must be unique.</summary>
    public bool IsUnique { get; }

    /// <summary>On tenant pages, uniqueness is checked among the rows the current tenant can see.</summary>
    public bool UniquePerTenant { get; }

    /// <summary>The model property name the value is unique within (<c>[Unique(Within = ...)]</c>), or null.</summary>
    public string? UniqueWithin { get; }

    /// <summary>Computed by a mapper expression.</summary>
    public bool IsComputed { get; }

    /// <summary>Set only by the server (<c>[ServerSet]</c>): written by page events, never taken from the caller.</summary>
    public bool IsServerSet { get; }

    /// <summary>Required.</summary>
    public bool IsRequired { get; }

    /// <summary>Maximum length, from <c>[SafeText]</c>, <c>[StringLength]</c> or <c>[MaxLength]</c>.</summary>
    public int? MaxLength { get; }

    /// <summary>Validation regular expression.</summary>
    public string? Pattern { get; }

    /// <summary>Display label.</summary>
    public string Label { get; }

    /// <summary>True when the property maps to an entity member (directly or flattened).</summary>
    public bool IsMapped => EntityPath is not null;
}
