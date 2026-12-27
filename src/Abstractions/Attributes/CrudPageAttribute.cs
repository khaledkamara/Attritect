namespace Attritect.Abstractions;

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

    /// <summary>
    /// True: the HTTP API only reads this page. Create, update, delete, restore and purge over HTTP answer 403 for
    /// everyone, the host role included, and the schema reports them as not allowed. Your own code (services, seed
    /// data, jobs) still writes it. For pages changed only by trusted code, such as role assignments.
    /// </summary>
    public bool ApiReadOnly { get; set; }

    /// <summary>
    /// True (default): after a create, update or restore the engine reads the saved row back through the page's
    /// projection, so the answer holds what the database stored (flattened columns, computed values, defaults,
    /// triggers, row versions). False: it maps the entity it already holds to the model and saves that SELECT,
    /// one round trip per write. Only for pages where every property is a plain property of the entity: no
    /// flattened column like <c>CityName</c>, no <c>[Computed]</c>, no <see cref="ReadEntity"/>, and nothing the
    /// database sets itself that the caller needs back. A page that can't be mapped that way fails at startup.
    /// </summary>
    public bool ReadBackAfterSave { get; set; } = true;
}
