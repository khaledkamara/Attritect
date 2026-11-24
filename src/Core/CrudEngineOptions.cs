using System.Reflection;
using ArchitectureEngine.Core.Metadata;
using ArchitectureEngine.Core.Services;

namespace ArchitectureEngine.Core;

/// <summary>Engine configuration, set in <c>AddCrudEngine(o =&gt; ...)</c>.</summary>
public class CrudEngineOptions
{
    private readonly List<Assembly> _assemblies = [];

    /// <summary>Assemblies scanned for <c>[CrudPage]</c> models and for service, mapper and query-builder subclasses.</summary>
    public virtual IReadOnlyList<Assembly> Assemblies => _assemblies;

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
    public virtual ArchitectureEngine.Abstractions.DeleteMode DefaultDeleteMode { get; set; } = ArchitectureEngine.Abstractions.DeleteMode.Auto;

    /// <summary>The entity's soft-delete flag (a <c>bool</c>). Default <c>IsDeleted</c>.</summary>
    public virtual string SoftDeletePropertyName { get; set; } = "IsDeleted";

    /// <summary>Optional entity property stamped when a row is soft-deleted (<c>DateTime?</c> or <c>DateTimeOffset?</c>). Default <c>DeletedAt</c>.</summary>
    public virtual string DeletedAtPropertyName { get; set; } = "DeletedAt";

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
