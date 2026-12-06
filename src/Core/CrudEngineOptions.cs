using System.Reflection;
using Attritect.Core.Metadata;
using Attritect.Core.Services;

namespace Attritect.Core;

/// <summary>Engine configuration, set in <c>AddCrudEngine(o =&gt; ...)</c>.</summary>
public class CrudEngineOptions
{
    private readonly List<Assembly> _assemblies = [];
    private readonly HashSet<string> _apiReadOnlyPages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Read the source generator's <c>[assembly: CrudPageCatalog(...)]</c> list instead of scanning every type of an
    /// assembly. Default true; set false to force scanning (e.g. while checking the generator).
    /// </summary>
    public virtual bool UseGeneratedCatalog { get; set; } = true;

    /// <summary>
    /// Save form fields with the source generator's per-page writers (direct assignments) instead of reflection, where it
    /// generated one. Default true; fields a writer doesn't cover still use reflection.
    /// </summary>
    public virtual bool UseGeneratedWriters { get; set; } = true;

    /// <summary>Assemblies scanned for <c>[CrudPage]</c> models and for service, mapper and query-builder subclasses.</summary>
    public virtual IReadOnlyList<Assembly> Assemblies => _assemblies;

    /// <summary>Page ids the HTTP API only reads, besides those marked <c>[CrudPage(ApiReadOnly = true)]</c>.</summary>
    public virtual IReadOnlyCollection<string> ApiReadOnlyPages => _apiReadOnlyPages;

    /// <summary>
    /// Makes pages read-only over the HTTP API (for everyone, the host role included); code still writes them. For
    /// pages you don't own, such as the role pages of a package.
    /// </summary>
    public virtual CrudEngineOptions MakeApiReadOnly(params string[] pageIds)
    {
        ArgumentNullException.ThrowIfNull(pageIds);
        foreach (var id in pageIds)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            _apiReadOnlyPages.Add(id);
        }
        return this;
    }

    /// <summary>Default page size for lists. Default 20.</summary>
    public virtual int DefaultPageSize { get; set; } = 20;

    /// <summary>Maximum page size for lists. Default 100.</summary>
    public virtual int MaxPageSize { get; set; } = 100;

    /// <summary>
    /// Maximum number of lookup options in one request (dropdowns load small tables completely).
    /// Default 1,000. Larger tables should use search (autocomplete).
    /// </summary>
    public virtual int MaxLookupItems { get; set; } = 1000;

    /// <summary>
    /// Text search (<c>Eq</c>, <c>Contains</c>, <c>StartsWith</c>) ignores case by comparing lower-cased values.
    /// Default false: the database collation decides (SQL Server is usually case-insensitive; SQLite and
    /// PostgreSQL are case-sensitive). Turning it on prevents index use for text comparisons.
    /// </summary>
    public virtual bool CaseInsensitiveText { get; set; }

    /// <summary>
    /// True (default): a list request with an <c>f.*</c> filter on a field that isn't searchable answers 400, like an
    /// unknown sort. A <c>Listing</c> handler that reads its own filter key accepts it with
    /// <c>e.AcceptFilter("key")</c>. False: unknown filter keys are ignored (the behavior before 0.3.2).
    /// </summary>
    public virtual bool RejectUnknownFilters { get; set; } = true;

    /// <summary>
    /// True: <c>ICrudService</c> checks the caller's page permission itself (list, get, create, update, delete,
    /// restore, purge, lookups), so code that calls the service directly is protected like the HTTP API. Default false:
    /// only the HTTP API checks, and code that calls the service (jobs, seed data, use cases) must check first.
    /// Turn it on when your own code calls the service on behalf of users. Code that runs without a user (seeding,
    /// background jobs) then needs a permission provider that allows it.
    /// </summary>
    public virtual bool EnforcePermissionsInService { get; set; }

    /// <summary>
    /// How text searches (and lookup searches) normalize text by default, e.g. <c>TextNormalization.Arabic</c>.
    /// A property's <c>[Search(Normalization = ...)]</c> wins. Default: none.
    /// </summary>
    public virtual Attritect.Abstractions.TextNormalization TextNormalization { get; set; } = Attritect.Abstractions.TextNormalization.None;

    /// <summary>
    /// When an after-commit event handler fails, return the error to the caller instead of logging it.
    /// Default false: the data is already saved, so the caller gets success and the failure is logged.
    /// </summary>
    public virtual bool ThrowOnAfterCommitFailure { get; set; }

    /// <summary>The resource type for translating titles, labels and messages (see <see cref="UseLocalization{TResource}"/>).</summary>
    public virtual Type? LocalizationResource { get; private set; }

    /// <summary>Calendar hint for renderers. Default: from the request culture (ar-SA → Umm al-Qura).</summary>
    public virtual Localization.DisplayCalendar DisplayCalendar { get; set; } = Localization.DisplayCalendar.FromCulture;

    /// <summary>
    /// Translates page titles, labels and engine messages with <c>IStringLocalizer&lt;TResource&gt;</c> for the
    /// request culture. The texts in attributes are the keys. Needs <c>services.AddLocalization()</c>.
    /// </summary>
    public virtual CrudEngineOptions UseLocalization<TResource>()
    {
        LocalizationResource = typeof(TResource);
        return this;
    }

    /// <summary>The tenant id type when multi-tenancy is on (<see cref="UseMultiTenancy{TKey}"/>), else null.</summary>
    public virtual Type? TenantKeyType { get; private set; }

    /// <summary>The entity property holding the tenant id. Default <c>TenantId</c>.</summary>
    public virtual string TenantPropertyName { get; private set; } = "TenantId";

    /// <summary>
    /// Delete behavior for pages left on <c>DeleteMode.Auto</c>. Default Auto: soft when the entity has
    /// <see cref="SoftDeletePropertyName"/>, hard otherwise. Set Hard or Soft to force one app-wide.
    /// </summary>
    public virtual Attritect.Abstractions.DeleteMode DefaultDeleteMode { get; set; } = Attritect.Abstractions.DeleteMode.Auto;

    /// <summary>The entity's soft-delete flag (a <c>bool</c>). Default <c>IsDeleted</c>.</summary>
    public virtual string SoftDeletePropertyName { get; set; } = "IsDeleted";

    /// <summary>Optional entity property stamped when a row is soft-deleted (<c>DateTime?</c> or <c>DateTimeOffset?</c>). Default <c>DeletedAt</c>.</summary>
    public virtual string DeletedAtPropertyName { get; set; } = "DeletedAt";

    private readonly Dictionary<Type, Dictionary<Metadata.AuditField, string>> _auditFieldMaps = [];
    private readonly Dictionary<Metadata.AuditField, string> _auditFieldNames = [];
    private Metadata.AuditFieldResolver? _auditFields;

    /// <summary>
    /// Maps the app's own interface to the engine-managed fields, so a Domain layer can stay free of engine references:
    /// <c>o.MapAuditFields&lt;IMyAudited&gt;(m =&gt; m.IsDeleted(x =&gt; x.Removed).CreatedBy(x =&gt; x.Author))</c>.
    /// </summary>
    public virtual CrudEngineOptions MapAuditFields<TInterface>(Action<Metadata.AuditFieldMap<TInterface>> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var fields = new Metadata.AuditFieldMap<TInterface>();
        map(fields);
        _auditFieldMaps[typeof(TInterface)] = fields.Names;
        return this;
    }

    /// <summary>Interfaces mapped with <see cref="MapAuditFields{TInterface}"/>.</summary>
    public virtual IReadOnlyDictionary<Type, Dictionary<Metadata.AuditField, string>> AuditFieldMaps => _auditFieldMaps;

    /// <summary>Changes the property name the engine looks for (case-insensitive) when an entity uses no interface.</summary>
    public virtual CrudEngineOptions AuditFieldNameFor(Metadata.AuditField field, string propertyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        _auditFieldNames[field] = propertyName;
        return this;
    }

    /// <summary>The property name looked for by convention (e.g. <c>IsDeleted</c>, <c>CreatedBy</c>).</summary>
    public virtual string AuditFieldName(Metadata.AuditField field) => _auditFieldNames.TryGetValue(field, out var name) ? name : field switch
    {
        Metadata.AuditField.IsDeleted => SoftDeletePropertyName,
        Metadata.AuditField.DeletedAt => DeletedAtPropertyName,
        _ => field.ToString(),
    };

    /// <summary>Finds entities' engine-managed fields (soft delete, created/modified/deleted at and by).</summary>
    public virtual Metadata.AuditFieldResolver AuditFields => _auditFields ??= new Metadata.AuditFieldResolver(this);

    /// <summary>True when multi-tenancy is on.</summary>
    public virtual bool IsMultiTenant => TenantKeyType is not null;

    /// <summary>
    /// Turns on multi-tenancy: pages whose entity has <paramref name="propertyName"/> become tenant-owned
    /// (see <c>TenantScope</c>). The engine filters, stamps and checks the tenant on every operation.
    /// </summary>
    /// <typeparam name="TKey">Tenant id type, e.g. <c>int</c> or <c>Guid</c>.</typeparam>
    /// <param name="propertyName">Entity property holding the tenant id.</param>
    public virtual CrudEngineOptions UseMultiTenancy<TKey>(string propertyName = "TenantId") where TKey : notnull
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        TenantKeyType = typeof(TKey);
        TenantPropertyName = propertyName;
        return this;
    }

    /// <summary>Open generic app-wide service base (e.g. <c>typeof(AppCrudService&lt;,&gt;)</c>), or null.</summary>
    public virtual Type? ServiceBase { get; private set; }

    /// <summary>The metadata provider. Replace to change how attributes are read.</summary>
    public virtual PageMetadataProvider MetadataProvider { get; set; } = new();

    /// <summary>Scans an assembly for page models and extension subclasses.</summary>
    public virtual CrudEngineOptions AddPagesFrom(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        if (!_assemblies.Contains(assembly))
            _assemblies.Add(assembly);
        return this;
    }

    /// <summary>
    /// Uses an app-wide service base for every page that has no page-specific service.
    /// Must be an open generic with two type parameters deriving from <see cref="CrudService{TModel, TEntity}"/>.
    /// </summary>
    public virtual CrudEngineOptions UseServiceBase(Type openGenericServiceType)
    {
        ArgumentNullException.ThrowIfNull(openGenericServiceType);
        if (!openGenericServiceType.IsGenericTypeDefinition || openGenericServiceType.GetGenericArguments().Length != 2
            || !InheritsOpenGeneric(openGenericServiceType, typeof(CrudService<,>)))
            throw new ArgumentException(
                $"'{openGenericServiceType.Name}' must be an open generic like AppCrudService<TModel, TEntity> deriving from CrudService<TModel, TEntity>.",
                nameof(openGenericServiceType));

        ServiceBase = openGenericServiceType;
        return this;
    }

    private static bool InheritsOpenGeneric(Type type, Type openGeneric)
    {
        for (var t = type; t is not null; t = t.BaseType)
            if (t.IsGenericType && t.GetGenericTypeDefinition() == openGeneric)
                return true;
        return false;
    }
}
