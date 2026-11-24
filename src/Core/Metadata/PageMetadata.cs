using System.Reflection;
using System.Text.Json;
using ArchitectureEngine.Abstractions;

namespace ArchitectureEngine.Core.Metadata;

/// <summary>Everything the engine knows about one page, built once at startup.</summary>
public sealed class PageMetadata
{
    private readonly Dictionary<string, PropertyMetadata> _byName;

    /// <summary>Creates page metadata.</summary>
    public PageMetadata(
        string id, Type modelType, Type entityType, string title, string itemTitle, string? group,
        string permission, PropertyMetadata key, IReadOnlyList<PropertyMetadata> properties,
        IReadOnlyList<SortSpec> defaultSort, PageTenancy tenancy = PageTenancy.None, PropertyInfo? tenantProperty = null)
    {
        Tenancy = tenancy;
        TenantProperty = tenantProperty;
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

    /// <summary>The persisted entity type.</summary>
    public Type EntityType { get; }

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
    /// <summary>Creates property metadata.</summary>
    public PropertyMetadata(PropertyInfo property, IReadOnlyList<PropertyInfo>? entityPath)
    {
        ArgumentNullException.ThrowIfNull(property);
        Property = property;
        EntityPath = entityPath;

        IsKey = property.IsDefined(typeof(System.ComponentModel.DataAnnotations.KeyAttribute), true);
        Grid = property.GetCustomAttribute<GridAttribute>();
        Field = property.GetCustomAttribute<FieldAttribute>();
        Search = property.GetCustomAttribute<SearchAttribute>();
        Filters = property.GetCustomAttributes<FilterAttribute>().Select(f => f.Value).ToArray();
        var unique = property.GetCustomAttribute<UniqueAttribute>();
        IsUnique = unique is not null;
        UniquePerTenant = unique?.PerTenant ?? true;
        IsComputed = property.IsDefined(typeof(ComputedAttribute), true);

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

    /// <summary>Is the key.</summary>
    public bool IsKey { get; internal set; }

    /// <summary>Grid settings, if shown in the list.</summary>
    public GridAttribute? Grid { get; }

    /// <summary>Field settings, if on the form (writable).</summary>
    public FieldAttribute? Field { get; }

    /// <summary>Search settings, if searchable.</summary>
    public SearchAttribute? Search { get; }

    /// <summary>Fixed filter values.</summary>
    public IReadOnlyList<object?> Filters { get; }

    /// <summary>Must be unique.</summary>
    public bool IsUnique { get; }

    /// <summary>On tenant pages, uniqueness is checked among the rows the current tenant can see.</summary>
    public bool UniquePerTenant { get; }

    /// <summary>Computed by a mapper expression.</summary>
    public bool IsComputed { get; }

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
