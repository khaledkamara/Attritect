namespace Attritect.Abstractions;

/// <summary>Renderer-neutral description of a page (the UI contract).</summary>
public sealed record PageSchema
{
    /// <summary>Schema format version.</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>UI culture the texts are in, e.g. <c>ar-SA</c>.</summary>
    public string? Culture { get; init; }

    /// <summary>Text direction for renderers: <c>rtl</c> or <c>ltr</c>.</summary>
    public string Direction { get; init; } = "ltr";

    /// <summary>Calendar to display and enter dates with: <c>gregorian</c> or <c>umAlQura</c> (values stay ISO/Gregorian).</summary>
    public string Calendar { get; init; } = "gregorian";

    /// <summary>Page id.</summary>
    public required string Page { get; init; }

    /// <summary>Plural title.</summary>
    public required string Title { get; init; }

    /// <summary>Singular title.</summary>
    public required string ItemTitle { get; init; }

    /// <summary>Menu group.</summary>
    public string? Group { get; init; }

    /// <summary>Key field name (camelCase).</summary>
    public required string Key { get; init; }

    /// <summary>What the current caller may do.</summary>
    public required PermissionsSchema Permissions { get; init; }

    /// <summary>True when deleting marks rows deleted (they can be listed, restored and purged).</summary>
    public bool SoftDelete { get; init; }

    /// <summary>List columns.</summary>
    public IReadOnlyList<ColumnSchema> Columns { get; init; } = [];

    /// <summary>Search inputs.</summary>
    public IReadOnlyList<SearchSchema> Search { get; init; } = [];

    /// <summary>Form fields.</summary>
    public IReadOnlyList<FieldSchema> Fields { get; init; } = [];

    /// <summary>Row actions.</summary>
    public IReadOnlyList<RowActionSchema> RowActions { get; init; } = [];

    /// <summary>Default sort.</summary>
    public IReadOnlyList<SortSchema> DefaultSort { get; init; } = [];

    /// <summary>The parent page, when this is a child (detail) page.</summary>
    public ParentSchema? Parent { get; init; }

    /// <summary>Child (detail) pages of this page.</summary>
    public IReadOnlyList<ChildSchema> Children { get; init; } = [];
}

/// <summary>The parent of a child page.</summary>
/// <param name="Page">Parent page id.</param>
/// <param name="Field">camelCase foreign key field on this page.</param>
/// <param name="Required">Whether listing needs the parent filter.</param>
public sealed record ParentSchema(string Page, string Field, bool Required);

/// <summary>A child page of this page.</summary>
/// <param name="Page">Child page id.</param>
/// <param name="Title">Child page title.</param>
/// <param name="Field">camelCase foreign key field on the child page (filter key: <c>f.{field}</c>).</param>
public sealed record ChildSchema(string Page, string Title, string Field);

/// <summary>Where a lookup field gets its options.</summary>
/// <param name="Page">Referenced page id (options from <c>GET {prefix}/{page}/lookup</c>).</param>
public sealed record LookupSchema(string Page)
{
    /// <summary>All options, when the lookup is preloaded (<c>[Lookup(Preload = true)]</c>) and the caller may view that page.</summary>
    public IReadOnlyList<LookupItem>? Options { get; init; }
}

/// <summary>One lookup option.</summary>
/// <param name="Value">The key.</param>
/// <param name="Text">Display text.</param>
public sealed record LookupItem(object Value, string Text);

/// <summary>Allowed actions for the current caller.</summary>
/// <param name="View">May list and read.</param>
/// <param name="Create">May create.</param>
/// <param name="Update">May update.</param>
/// <param name="Delete">May delete.</param>
public sealed record PermissionsSchema(bool View, bool Create, bool Update, bool Delete)
{
    /// <summary>May see and restore soft-deleted rows.</summary>
    public bool Restore { get; init; }

    /// <summary>May permanently delete soft-deleted rows.</summary>
    public bool Purge { get; init; }
}

/// <summary>A list column.</summary>
/// <param name="Name">camelCase field name.</param>
/// <param name="Title">Column title.</param>
/// <param name="Type">Data type name.</param>
/// <param name="Sortable">Whether sortable.</param>
/// <param name="Format">Display format hint.</param>
public sealed record ColumnSchema(string Name, string Title, string Type, bool Sortable, string? Format)
{
    /// <summary>For enum columns: the values (numbers, as the API sends them) and their labels.</summary>
    public IReadOnlyList<LookupItem>? Choices { get; init; }
}

/// <summary>A search input.</summary>
/// <param name="Name">camelCase field name (filter key).</param>
/// <param name="Label">Label.</param>
/// <param name="Op">Operator name.</param>
/// <param name="Input">Input type.</param>
/// <param name="Type">Data type name.</param>
public sealed record SearchSchema(string Name, string Label, string Op, string Input, string Type)
{
    /// <summary>True/false when the property sets its case handling explicitly; null when it uses the engine default.</summary>
    public bool? IgnoreCase { get; init; }

    /// <summary>For enum filters: the values and their labels.</summary>
    public IReadOnlyList<LookupItem>? Choices { get; init; }
}

/// <summary>A form field with its validation rules.</summary>
/// <param name="Name">camelCase field name.</param>
/// <param name="Label">Label.</param>
/// <param name="Input">Input type.</param>
/// <param name="Type">Data type name.</param>
/// <param name="Required">Required.</param>
/// <param name="MaxLength">Maximum length.</param>
/// <param name="Pattern">Regular expression.</param>
/// <param name="Unique">Must be unique (remote check available).</param>
/// <param name="Placeholder">Placeholder hint.</param>
public sealed record FieldSchema(
    string Name, string Label, string Input, string Type, bool Required,
    int? MaxLength, string? Pattern, bool Unique, string? Placeholder)
{
    /// <summary>Options source, for lookup and parent fields.</summary>
    public LookupSchema? Lookup { get; init; }

    /// <summary>
    /// The value a new row starts with: the page model's initial value (e.g. <c>Type = ProviderType.Academy</c>), or null
    /// when it starts empty. Forms prefill it.
    /// </summary>
    public object? Default { get; init; }

    /// <summary>For enum fields: the values (numbers, as the API expects them) and their labels.</summary>
    public IReadOnlyList<LookupItem>? Choices { get; init; }

    /// <summary>True when the caller may see but not change this field (a restricted field without edit rights).</summary>
    public bool ReadOnly { get; init; }
}

/// <summary>A row action.</summary>
/// <param name="Id">Action id (<c>edit</c>, <c>delete</c>, <c>child:{page}</c>, or custom).</param>
/// <param name="EnabledBy">camelCase boolean field that enables the action per row.</param>
public sealed record RowActionSchema(string Id, string? EnabledBy = null)
{
    /// <summary>Button label.</summary>
    public string? Label { get; init; }

    /// <summary>Icon name hint.</summary>
    public string? Icon { get; init; }

    /// <summary>Link template with <c>{field}</c> placeholders.</summary>
    public string? Navigate { get; init; }
}

/// <summary>A sort column.</summary>
/// <param name="Name">camelCase field name.</param>
/// <param name="Dir"><c>asc</c> or <c>desc</c>.</param>
public sealed record SortSchema(string Name, string Dir);
