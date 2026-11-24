using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using ArchitectureEngine.Contracts;

namespace ArchitectureEngine.Core.Metadata;

/// <summary>The engine-managed fields an entity can have.</summary>
public enum AuditField
{
    /// <summary>Soft-delete flag (<c>bool</c>).</summary>
    IsDeleted,
    /// <summary>Deletion time.</summary>
    DeletedAt,
    /// <summary>Who deleted.</summary>
    DeletedBy,
    /// <summary>Creation time.</summary>
    CreatedAt,
    /// <summary>Who created.</summary>
    CreatedBy,
    /// <summary>Last change time.</summary>
    ModifiedAt,
    /// <summary>Who changed last.</summary>
    ModifiedBy,
}

/// <summary>The engine-managed properties found on one entity type.</summary>
public sealed class EntityAuditFields
{
    private readonly Dictionary<AuditField, PropertyInfo> _properties;

    /// <summary>Creates the result.</summary>
    public EntityAuditFields(Type entityType, IReadOnlyDictionary<AuditField, PropertyInfo> properties, IReadOnlyList<string> warnings)
    {
        EntityType = entityType;
        _properties = new Dictionary<AuditField, PropertyInfo>(properties);
        Warnings = warnings;
    }

    /// <summary>The entity type.</summary>
    public Type EntityType { get; }

    /// <summary>Possible misspellings found (e.g. <c>IsDelete</c>), for startup logs.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The property for a field, or null.</summary>
    public PropertyInfo? this[AuditField field] => _properties.GetValueOrDefault(field);

    /// <summary>True when the entity has any managed field.</summary>
    public bool Any => _properties.Count > 0;
}

/// <summary>Maps an app's own interface to the engine-managed fields ("bring your own interface").</summary>
/// <typeparam name="TInterface">The app's interface, e.g. <c>IMySoftDelete</c> in its Domain.</typeparam>
public sealed class AuditFieldMap<TInterface>
{
    internal Dictionary<AuditField, string> Names { get; } = [];

    /// <summary>The soft-delete flag.</summary>
    public AuditFieldMap<TInterface> IsDeleted(Expression<Func<TInterface, bool>> property) => Set(AuditField.IsDeleted, property);

    /// <summary>The deletion time.</summary>
    public AuditFieldMap<TInterface> DeletedAt<T>(Expression<Func<TInterface, T>> property) => Set(AuditField.DeletedAt, property);

    /// <summary>Who deleted.</summary>
    public AuditFieldMap<TInterface> DeletedBy<T>(Expression<Func<TInterface, T>> property) => Set(AuditField.DeletedBy, property);

    /// <summary>The creation time.</summary>
    public AuditFieldMap<TInterface> CreatedAt<T>(Expression<Func<TInterface, T>> property) => Set(AuditField.CreatedAt, property);

    /// <summary>Who created.</summary>
    public AuditFieldMap<TInterface> CreatedBy<T>(Expression<Func<TInterface, T>> property) => Set(AuditField.CreatedBy, property);

    /// <summary>The last change time.</summary>
    public AuditFieldMap<TInterface> ModifiedAt<T>(Expression<Func<TInterface, T>> property) => Set(AuditField.ModifiedAt, property);

    /// <summary>Who changed last.</summary>
    public AuditFieldMap<TInterface> ModifiedBy<T>(Expression<Func<TInterface, T>> property) => Set(AuditField.ModifiedBy, property);

    private AuditFieldMap<TInterface> Set(AuditField field, LambdaExpression property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var body = property.Body is UnaryExpression { NodeType: ExpressionType.Convert } u ? u.Operand : property.Body;
        Names[field] = body is MemberExpression { Member: PropertyInfo p }
            ? p.Name
            : throw new ArgumentException("Pass a property, e.g. x => x.Removed.", nameof(property));
        return this;
    }
}

/// <summary>
/// Finds an entity's engine-managed fields, in this order: the <c>ArchitectureEngine.Contracts</c> interfaces
/// (<see cref="ISoftDelete"/>, <c>IFullAudited</c>, ...), the app's own mapped interfaces
/// (<c>o.MapAuditFields&lt;T&gt;()</c>), then property names (case-insensitive, configurable). Properties that look
/// like a soft-delete flag but aren't recognized produce a warning. Cached per type; every method is virtual.
/// </summary>
public class AuditFieldResolver(CrudEngineOptions options)
{
    private readonly ConcurrentDictionary<Type, EntityAuditFields> _cache = new();

    /// <summary>The fields of <paramref name="entityType"/>.</summary>
    public virtual EntityAuditFields Resolve(Type entityType)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        return _cache.GetOrAdd(entityType, Build);
    }

    /// <summary>Converts the current user's id to a "by" property's type (string, Guid, int, ...); null when it doesn't fit.</summary>
    public virtual object? ConvertUser(string? userId, Type propertyType)
    {
        ArgumentNullException.ThrowIfNull(propertyType);
        if (string.IsNullOrEmpty(userId)) return null;
        var target = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        if (target == typeof(string)) return userId;
        if (target == typeof(Guid)) return Guid.TryParse(userId, out var g) ? g : null;
        try
        {
            return Convert.ChangeType(userId, target, CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Resolves the fields of one type.</summary>
    protected virtual EntityAuditFields Build(Type entityType)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        var found = new Dictionary<AuditField, PropertyInfo>();
        var properties = entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        void Take(AuditField field, string name)
        {
            if (found.ContainsKey(field)) return;
            var property = properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (property is { CanRead: true, CanWrite: true } && Fits(field, property.PropertyType)) found[field] = property;
        }

        // 1. Contracts interfaces.
        var interfaces = entityType.GetInterfaces();
        bool Implements(Type contract) => interfaces.Any(i => i == contract || i.IsGenericType && i.GetGenericTypeDefinition() == contract);
        if (Implements(typeof(ISoftDelete))) Take(AuditField.IsDeleted, nameof(ISoftDelete.IsDeleted));
        if (Implements(typeof(IDeletionAudited<>))) { Take(AuditField.DeletedAt, "DeletedAt"); Take(AuditField.DeletedBy, "DeletedBy"); }
        if (Implements(typeof(ICreationAudited<>))) { Take(AuditField.CreatedAt, "CreatedAt"); Take(AuditField.CreatedBy, "CreatedBy"); }
        if (Implements(typeof(IModificationAudited<>))) { Take(AuditField.ModifiedAt, "ModifiedAt"); Take(AuditField.ModifiedBy, "ModifiedBy"); }

        // 2. The app's own interfaces.
        foreach (var (contract, names) in options.AuditFieldMaps.Where(m => m.Key.IsAssignableFrom(entityType)))
            foreach (var (field, name) in names)
                Take(field, name);

        // 3. Names (case-insensitive).
        foreach (var field in Enum.GetValues<AuditField>())
            Take(field, options.AuditFieldName(field));

        var warnings = new List<string>();
        if (!found.ContainsKey(AuditField.IsDeleted))
        {
            foreach (var look in properties.Where(p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) == typeof(bool)
                                                      && p.Name.Contains("delet", StringComparison.OrdinalIgnoreCase)))
                warnings.Add($"'{entityType.Name}.{look.Name}' looks like a soft-delete flag but isn't used as one: implement ISoftDelete, " +
                             $"map it with o.MapAuditFields<T>(), or rename it to '{options.AuditFieldName(AuditField.IsDeleted)}' (a settable bool).");
        }

        return new EntityAuditFields(entityType, found, warnings);
    }

    /// <summary>True when a property type suits the field.</summary>
    protected virtual bool Fits(AuditField field, Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plain = Nullable.GetUnderlyingType(type) ?? type;
        return field switch
        {
            AuditField.IsDeleted => type == typeof(bool),
            AuditField.CreatedAt or AuditField.ModifiedAt or AuditField.DeletedAt => plain == typeof(DateTime) || plain == typeof(DateTimeOffset),
            _ => true,
        };
    }
}
