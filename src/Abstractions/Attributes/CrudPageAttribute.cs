namespace ArchitectureEngine.Abstractions;

/// <summary>
/// Marks a class as a CRUD page model. The engine generates the HTTP API, page schema and
/// persistence for it; no controller or service has to be written.
/// </summary>
/// <param name="id">Unique page id, used in routes (<c>/api/crud/{id}</c>) and permissions.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class CrudPageAttribute(string id) : Attribute
{
    /// <summary>Unique page id (route key).</summary>
    public string Id { get; } = id;

    /// <summary>The persisted entity type this page writes (and reads, unless <see cref="ReadEntity"/> is set). Required.</summary>
    public Type? Entity { get; set; }

    /// <summary>
    /// Optional read model (CQRS): list, get and lookups read from this type, e.g. a database view or a
    /// denormalized read table; creates, updates and deletes still go to <see cref="Entity"/>. Columns,
    /// search and sorting map to this type; form fields map to <see cref="Entity"/>.
    /// </summary>
    public Type? ReadEntity { get; set; }

    /// <summary>Plural title, e.g. "Nationalities". Defaults to the page id.</summary>
    public string? Title { get; set; }

    /// <summary>Singular title, e.g. "Nationality". Defaults to <see cref="Title"/>.</summary>
    public string? ItemTitle { get; set; }

    /// <summary>Menu group / breadcrumb parent.</summary>
    public string? Group { get; set; }

    /// <summary>Permission prefix. Defaults to the page id.</summary>
    public string? Permission { get; set; }

    /// <summary>Default sort, e.g. <c>"Name"</c> or <c>"Name desc"</c>. Defaults to the key.</summary>
    public string? DefaultSort { get; set; }

    /// <summary>
    /// The property shown as text when other pages look this page up. Defaults to a property named
    /// <c>Name</c>, else <c>Title</c>, else the first text column.
    /// </summary>
    public string? LookupText { get; set; }

    /// <summary>How the page relates to tenants. Default <see cref="TenantScope.Auto"/>.</summary>
    public TenantScope Tenancy { get; set; } = TenantScope.Auto;

    /// <summary>Hard or soft delete. Default <see cref="DeleteMode.Auto"/>: soft when the entity has the soft-delete flag.</summary>
    public DeleteMode Delete { get; set; } = DeleteMode.Auto;
}
