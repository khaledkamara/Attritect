namespace ArchitectureEngine.Abstractions;

/// <summary>Renderer-neutral description of a page (the UI contract).</summary>
public sealed record PageSchema
{
    /// <summary>Schema format version.</summary>
    public int SchemaVersion { get; init; } = 1;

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
}

/// <summary>Allowed actions for the current caller.</summary>
/// <param name="View">May list and read.</param>
/// <param name="Create">May create.</param>
/// <param name="Update">May update.</param>
/// <param name="Delete">May delete.</param>
public sealed record PermissionsSchema(bool View, bool Create, bool Update, bool Delete);

/// <summary>A list column.</summary>
/// <param name="Name">camelCase field name.</param>
/// <param name="Title">Column title.</param>
/// <param name="Type">Data type name.</param>
/// <param name="Sortable">Whether sortable.</param>
/// <param name="Format">Display format hint.</param>
public sealed record ColumnSchema(string Name, string Title, string Type, bool Sortable, string? Format);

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
    int? MaxLength, string? Pattern, bool Unique, string? Placeholder);

/// <summary>A row action.</summary>
/// <param name="Id">Action id (<c>edit</c>, <c>delete</c>, ...).</param>
/// <param name="EnabledBy">camelCase boolean field that enables the action per row.</param>
public sealed record RowActionSchema(string Id, string? EnabledBy = null);

/// <summary>A sort column.</summary>
/// <param name="Name">camelCase field name.</param>
/// <param name="Dir"><c>asc</c> or <c>desc</c>.</param>
public sealed record SortSchema(string Name, string Dir);
