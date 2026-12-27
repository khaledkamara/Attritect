using System.Reflection;
using Attritect.Abstractions;

namespace Attritect.Core.Metadata;

/// <summary>
/// Reads <see cref="CrudPageAttribute"/> models into <see cref="PageMetadata"/>.
/// Subclass and override any step to change how attributes are interpreted.
/// </summary>
public class PageMetadataProvider
{
    /// <summary>Builds metadata for a page model type with default options (no multi-tenancy).</summary>
    public virtual PageMetadata Build(Type modelType) => Build(modelType, new CrudEngineOptions());

    /// <summary>Builds metadata for a page model type.</summary>
    public virtual PageMetadata Build(Type modelType, CrudEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(modelType);
        ArgumentNullException.ThrowIfNull(options);

        var page = modelType.GetCustomAttribute<CrudPageAttribute>()
            ?? throw new InvalidOperationException($"'{modelType.Name}' has no [CrudPage] attribute.");
        var entityType = page.Entity
            ?? throw new InvalidOperationException($"[CrudPage(\"{page.Id}\")] on '{modelType.Name}' must set Entity = typeof(...).");

        if (modelType.GetConstructor(Type.EmptyTypes) is null)
            throw new InvalidOperationException($"Page model '{modelType.Name}' needs a public parameterless constructor.");

        var readEntityType = page.ReadEntity;
        var properties = GetModelProperties(modelType)
            .Select(p => BuildProperty(p, entityType, readEntityType))
            .ToList();

        var key = ResolveKey(modelType, properties);
        var title = page.Title ?? page.Id;
        var (tenancy, tenantProperty) = ResolveTenancy(page, entityType, options);

        if (readEntityType is not null && tenantProperty is not null
            && readEntityType.GetProperty(tenantProperty.Name, BindingFlags.Public | BindingFlags.Instance) is null)
            throw new InvalidOperationException(
                $"Page '{page.Id}': the read entity '{readEntityType.Name}' needs '{tenantProperty.Name}' too, so reads stay tenant-scoped.");

        var (softDelete, deletedAt, deletedBy) = ResolveDelete(page, entityType, options);
        if (softDelete is not null && readEntityType is not null
            && readEntityType.GetProperty(softDelete.Name, BindingFlags.Public | BindingFlags.Instance)?.PropertyType != typeof(bool))
            throw new InvalidOperationException(
                $"Page '{page.Id}': the read entity '{readEntityType.Name}' needs 'bool {softDelete.Name}' too, so deleted rows stay hidden (or set Delete = DeleteMode.Hard).");
        if (softDelete is not null && properties.FirstOrDefault(p => p.Name == softDelete.Name) is { Field: not null })
            throw new InvalidOperationException($"Page '{page.Id}': '{softDelete.Name}' is managed by the engine (soft delete) and can't be a [Field].");

        var metadata = new PageMetadata(
            page.Id, modelType, entityType, title, page.ItemTitle ?? title, page.Group,
            page.Permission ?? page.Id, key, properties, ParseDefaultSort(page.DefaultSort, key),
            tenancy, tenantProperty, ResolveLookupText(page, properties), modelType.GetCustomAttributes<RowActionAttribute>().ToList(),
            readEntityType)
        {
            SoftDeleteProperty = softDelete,
            DeletedAtProperty = deletedAt,
            DeletedByProperty = deletedBy,
            ApiReadOnly = page.ApiReadOnly || options.ApiReadOnlyPages.Contains(page.Id),
            ReadBackAfterSave = page.ReadBackAfterSave,
            OwnRows = modelType.IsDefined(typeof(OwnRowsAttribute), false),
            ScopeBy = modelType.GetCustomAttributes<ScopeByAttribute>(false).Select(s => (s.Property, s.ClaimType)).ToList(),
            Warnings = options.AuditFields.Resolve(entityType).Warnings.Select(w => $"Page '{page.Id}': {w}").ToList(),
        };

        Validate(metadata);
        ValidateAccess(metadata, options);
        ValidateNoReadBack(metadata);
        return metadata;
    }

    /// <summary>Builds metadata for one property, with its paths on the entity and (if any) the read entity.</summary>
    public virtual PropertyMetadata BuildProperty(PropertyInfo property, Type entityType, Type? readEntityType)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (readEntityType is null)
            return BuildProperty(property, entityType);

        var sourcePaths = new Dictionary<Type, IReadOnlyList<PropertyInfo>?>
        {
            [readEntityType] = ResolveEntityPath(property.Name, readEntityType),
        };
        return new PropertyMetadata(property, ResolveEntityPath(property.Name, entityType), sourcePaths);
    }

    /// <summary>
    /// The text other pages show when looking this page up: <see cref="CrudPageAttribute.LookupText"/>, else a
    /// mapped text property named Name or Title, else the first mapped text column. Null = not lookup-able.
    /// </summary>
    public virtual PropertyMetadata? ResolveLookupText(CrudPageAttribute page, IReadOnlyList<PropertyMetadata> properties)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(properties);
        var source = page.ReadEntity ?? page.Entity!; // lookups read from the read side
        bool IsText(PropertyMetadata p) => p.TypeFor(source) == typeof(string);

        if (page.LookupText is { } name)
        {
            var explicitText = properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (explicitText is null || !IsText(explicitText))
                throw new InvalidOperationException($"Page '{page.Id}': LookupText '{name}' must be a text property that maps to the entity.");
            return explicitText;
        }

        return properties.FirstOrDefault(p => IsText(p) && p.Name is "Name" or "Title")
            ?? properties.FirstOrDefault(p => IsText(p) && p.Grid is not null);
    }

    /// <summary>Checks <c>[Restricted]</c>, <c>[OwnRows]</c> and <c>[ScopeBy]</c> against the entity (and read entity).</summary>
    public virtual void ValidateAccess(PageMetadata page, CrudEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(options);
        foreach (var p in page.Properties.Where(p => p.Restriction is not null))
        {
            if (p == page.Key)
                throw new InvalidOperationException($"Page '{page.Id}': the key '{p.Name}' can't be [Restricted].");
            if (!System.Text.RegularExpressions.Regex.IsMatch(p.Restriction!, "^[A-Za-z0-9-]+$"))
                throw new InvalidOperationException($"Page '{page.Id}', property '{p.Name}': [Restricted(\"{p.Restriction}\")] may use letters, digits and '-' only.");
        }

        foreach (var p in page.Properties.Where(p => p.UniqueWithin is not null))
        {
            var scope = page.Find(p.UniqueWithin!);
            if (scope is null || scope == p || scope.EntityPath is not [_])
                throw new InvalidOperationException(
                    $"Page '{page.Id}', property '{p.Name}': [Unique(Within = \"{p.UniqueWithin}\")] needs another property of the page that maps to the entity.");
        }

        foreach (var p in page.Properties.Where(p => p.IsServerSet))
        {
            if (p == page.Key || p.Field is not null || p.IsComputed)
                throw new InvalidOperationException(
                    $"Page '{page.Id}', property '{p.Name}': [ServerSet] can't be the key, a [Field] or [Computed] (the server sets it; callers never do).");
        }

        var types = new[] { page.EntityType, page.ReadType }.Distinct().ToList();
        if (page.OwnRows)
        {
            var createdBy = options.AuditFields.Resolve(page.EntityType)[AuditField.CreatedBy]
                ?? throw new InvalidOperationException(
                    $"Page '{page.Id}': [OwnRows] needs a 'CreatedBy' on '{page.EntityType.Name}' (implement ICreationAudited, or map your own interface).");
            if (types.Any(t => t.GetProperty(createdBy.Name) is null))
                throw new InvalidOperationException($"Page '{page.Id}': [OwnRows] needs '{createdBy.Name}' on the read entity '{page.ReadType.Name}' too.");
        }

        foreach (var (property, claim) in page.ScopeBy)
        {
            if (string.IsNullOrWhiteSpace(claim))
                throw new InvalidOperationException($"Page '{page.Id}': [ScopeBy(\"{property}\")] needs a claim type.");
            if (types.FirstOrDefault(t => t.GetProperty(property) is null) is { } missing)
                throw new InvalidOperationException($"Page '{page.Id}': [ScopeBy(\"{property}\", ...)] needs '{property}' on '{missing.Name}'.");
        }
    }

    /// <summary>
    /// Resolves hard or soft delete from <see cref="CrudPageAttribute.Delete"/>, else
    /// <see cref="CrudEngineOptions.DefaultDeleteMode"/>; Auto means soft when the entity has the flag (an
    /// <c>ISoftDelete</c> interface, a mapped interface, or the property name, case-insensitive).
    /// Returns the flag (null = hard delete) and the optional deletion time and user properties.
    /// </summary>
    public virtual (PropertyInfo? Flag, PropertyInfo? DeletedAt, PropertyInfo? DeletedBy) ResolveDelete(CrudPageAttribute page, Type entityType, CrudEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(entityType);
        ArgumentNullException.ThrowIfNull(options);
        var mode = page.Delete == DeleteMode.Auto ? options.DefaultDeleteMode : page.Delete;
        if (mode == DeleteMode.Hard) return (null, null, null);

        var fields = options.AuditFields.Resolve(entityType);
        var flag = fields[Metadata.AuditField.IsDeleted];
        if (flag is null)
        {
            var name = options.AuditFieldName(Metadata.AuditField.IsDeleted);
            var wrong = entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (wrong is not null)
                throw new InvalidOperationException(
                    $"Page '{page.Id}': '{entityType.Name}.{wrong.Name}' must be a settable bool to be the soft-delete flag (or set Delete = DeleteMode.Hard).");
            return mode == DeleteMode.Soft
                ? throw new InvalidOperationException(
                    $"Page '{page.Id}': Delete = Soft, but '{entityType.Name}' has no soft-delete flag: implement ISoftDelete, map your own interface " +
                    $"with o.MapAuditFields<T>(), or add 'bool {name}'.")
                : (null, null, null);
        }

        var deletedAt = fields[Metadata.AuditField.DeletedAt] is { } at && (at.PropertyType == typeof(DateTime?) || at.PropertyType == typeof(DateTimeOffset?)) ? at : null;
        return (flag, deletedAt, fields[Metadata.AuditField.DeletedBy]);
    }

    /// <summary>Resolves the page's tenancy from <see cref="CrudPageAttribute.Tenancy"/> and the entity.</summary>
    public virtual (PageTenancy Tenancy, PropertyInfo? TenantProperty) ResolveTenancy(
        CrudPageAttribute page, Type entityType, CrudEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(entityType);
        ArgumentNullException.ThrowIfNull(options);
        var where = $"Page '{page.Id}'";

        if (!options.IsMultiTenant)
        {
            if (page.Tenancy is TenantScope.Tenant or TenantScope.SharedWithTenantRows)
                throw new InvalidOperationException($"{where}: Tenancy = {page.Tenancy} needs o.UseMultiTenancy<TKey>().");
            return (PageTenancy.None, null);
        }

        var property = entityType.GetProperty(options.TenantPropertyName, BindingFlags.Public | BindingFlags.Instance);
        var keyType = options.TenantKeyType!;
        if (property is not null && (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) != keyType)
            throw new InvalidOperationException(
                $"{where}: '{entityType.Name}.{property.Name}' is {property.PropertyType.Name}, but tenants use {keyType.Name}.");

        switch (page.Tenancy)
        {
            case TenantScope.Shared:
                return (PageTenancy.Shared, null);

            case TenantScope.SharedWithTenantRows:
                if (property is null || Nullable.GetUnderlyingType(property.PropertyType) is null && property.PropertyType.IsValueType)
                    throw new InvalidOperationException(
                        $"{where}: SharedWithTenantRows needs a nullable '{options.TenantPropertyName}' on '{entityType.Name}' (null = shared row).");
                return (PageTenancy.SharedWithTenantRows, property);

            case TenantScope.Tenant:
                if (property is null)
                    throw new InvalidOperationException($"{where}: Tenancy = Tenant, but '{entityType.Name}' has no '{options.TenantPropertyName}'.");
                return (PageTenancy.Tenant, property);

            default:
                return property is null ? (PageTenancy.None, null) : (PageTenancy.Tenant, property);
        }
    }

    /// <summary>The model properties the engine considers (public, readable, non-indexed).</summary>
    public virtual IEnumerable<PropertyInfo> GetModelProperties(Type modelType)
    {
        ArgumentNullException.ThrowIfNull(modelType);
        return modelType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .OrderBy(p => p.MetadataToken);
    }

    /// <summary>Builds metadata for one property.</summary>
    public virtual PropertyMetadata BuildProperty(PropertyInfo property, Type entityType)
    {
        ArgumentNullException.ThrowIfNull(property);
        return new PropertyMetadata(property, ResolveEntityPath(property.Name, entityType));
    }

    /// <summary>
    /// Finds the entity member chain for a model property name: an exact match, or a flattened
    /// navigation (<c>CityName</c> → <c>City.Name</c>).
    /// </summary>
    public virtual IReadOnlyList<PropertyInfo>? ResolveEntityPath(string modelPropertyName, Type entityType)
    {
        ArgumentNullException.ThrowIfNull(modelPropertyName);
        ArgumentNullException.ThrowIfNull(entityType);

        var direct = entityType.GetProperty(modelPropertyName, BindingFlags.Public | BindingFlags.Instance);
        if (direct is not null)
            return [direct];

        for (var i = 1; i < modelPropertyName.Length; i++)
        {
            if (!char.IsUpper(modelPropertyName[i]))
                continue;

            var navigation = entityType.GetProperty(modelPropertyName[..i], BindingFlags.Public | BindingFlags.Instance);
            if (navigation is null || IsScalar(navigation.PropertyType))
                continue;

            var rest = ResolveEntityPath(modelPropertyName[i..], navigation.PropertyType);
            if (rest is not null)
                return [navigation, .. rest];
        }

        return null;
    }

    /// <summary>Picks the key: the <c>[Key]</c> property, else a property named <c>Id</c>.</summary>
    public virtual PropertyMetadata ResolveKey(Type modelType, IReadOnlyList<PropertyMetadata> properties)
    {
        ArgumentNullException.ThrowIfNull(modelType);
        ArgumentNullException.ThrowIfNull(properties);

        var keys = properties.Where(p => p.IsKey).ToList();
        if (keys.Count > 1)
            throw new InvalidOperationException($"Page model '{modelType.Name}' has more than one [Key]. Composite keys aren't supported.");

        var key = keys.SingleOrDefault()
            ?? properties.FirstOrDefault(p => string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Page model '{modelType.Name}' needs a [Key] property (or one named Id).");

        key.IsKey = true;
        return key;
    }

    /// <summary>Parses <c>"Name"</c>, <c>"Name desc"</c> or <c>"Name desc, Id"</c>.</summary>
    public virtual IReadOnlyList<SortSpec> ParseDefaultSort(string? defaultSort, PropertyMetadata key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (string.IsNullOrWhiteSpace(defaultSort))
            return [new SortSpec(key.Name)];

        return defaultSort.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part =>
            {
                var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var descending = tokens.Length > 1 && tokens[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
                return new SortSpec(tokens[0], descending);
            })
            .ToList();
    }

    /// <summary>
    /// <c>ReadBackAfterSave = false</c> maps the saved entity in memory, so every property must be a plain property of the
    /// entity itself. Anything else needs the SELECT, and the page fails at startup instead of returning blanks.
    /// </summary>
    public virtual void ValidateNoReadBack(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.ReadBackAfterSave)
            return;

        string Why(string reason) =>
            $"Page '{page.Id}': ReadBackAfterSave = false {reason} Remove it, or use the default (the saved row is read back).";

        if (page.ReadEntityType is not null)
            throw new InvalidOperationException(Why("can't be used with a ReadEntity (the model is built from the read type)."));

        foreach (var property in page.Properties)
        {
            if (property.IsComputed)
                throw new InvalidOperationException(Why($"can't be used: '{property.Name}' is [Computed] and only the database can compute it."));
            if (property.EntityPath is { Count: > 1 })
                throw new InvalidOperationException(Why($"can't be used: '{property.Name}' is a flattened column ({string.Join('.', property.EntityPath.Select(p => p.Name))}) that needs the join."));
        }
    }

    /// <summary>Checks the page is consistent; throws a clear startup error otherwise.</summary>
    public virtual void Validate(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        string Where(PropertyMetadata p) => $"Page '{page.Id}', property '{p.Name}'";

        // Reads (columns, search, sort) use the read type; writes (fields, unique) use the entity.
        var read = page.ReadType;
        var readName = read.Name;
        bool OnRead(PropertyMetadata p) => p.PathFor(read) is not null;

        if (!page.Key.IsMapped)
            throw new InvalidOperationException($"{Where(page.Key)}: the key has no matching property on entity '{page.EntityType.Name}'.");
        if (!OnRead(page.Key))
            throw new InvalidOperationException($"{Where(page.Key)}: the key has no matching property on read entity '{readName}'.");

        foreach (var p in page.Properties)
        {
            if (p.Search is not null && !OnRead(p))
                throw new InvalidOperationException($"{Where(p)}: [Search] needs a matching property on '{readName}'.");
            if (p.Grid?.Sortable == true && !OnRead(p))
                throw new InvalidOperationException($"{Where(p)}: sortable columns need a matching property on '{readName}'.");
            if (p.Filters.Count > 0 && (!OnRead(p) || !p.IsMapped))
                throw new InvalidOperationException($"{Where(p)}: [Filter] needs a matching property on '{readName}' and on the entity.");
            if (p.IsUnique && !p.IsMapped)
                throw new InvalidOperationException($"{Where(p)}: [Unique] needs a matching entity property.");
            if (p.Parent is not null && p.Field is null)
                throw new InvalidOperationException($"{Where(p)}: a [Parent] key must also be a [Field], so new rows can be given their parent.");
            if (p.Search?.Op is Op.Contains or Op.StartsWith && p.TypeFor(read) != typeof(string))
                throw new InvalidOperationException($"{Where(p)}: {p.Search.Op} works on text properties only.");
        }

        foreach (var sort in page.DefaultSort)
        {
            if (page.Find(sort.Field) is not { } p || !OnRead(p))
                throw new InvalidOperationException($"Page '{page.Id}': DefaultSort field '{sort.Field}' doesn't map to '{readName}'.");
        }
    }

    /// <summary>True for types treated as values rather than navigations.</summary>
    protected virtual bool IsScalar(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(Guid)
            || t == typeof(DateTime) || t == typeof(DateTimeOffset) || t == typeof(DateOnly) || t == typeof(TimeOnly)
            || t == typeof(TimeSpan) || t == typeof(byte[]);
    }
}
