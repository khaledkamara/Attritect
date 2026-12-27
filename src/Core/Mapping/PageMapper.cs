using System.Linq.Expressions;
using System.Reflection;
using Attritect.Core.Metadata;
using Attritect.Core.Query;

namespace Attritect.Core.Mapping;

/// <summary>Non-generic base so the engine can initialize any mapper with its page.</summary>
public abstract class PageMapper
{
    private PageMetadata? _page;

    /// <summary>The page this mapper serves. Set by the engine before first use.</summary>
    public virtual PageMetadata PageMetadata =>
        _page ?? throw new InvalidOperationException($"{GetType().Name} hasn't been initialized by the engine.");

    /// <summary>Called by the engine once, right after construction.</summary>
    public virtual void Initialize(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _page = page;
    }

    /// <summary>Called by the engine with the generated field writer for this page's model and entity, if there is one.</summary>
    public virtual void UseFieldWriter(object writer)
    {
    }
}

/// <summary>
/// Maps entity ↔ page model. Reads are a SQL projection built once per page (convention:
/// same name, or flattened <c>CityName</c> → <c>City.Name</c>, plus <see cref="Compute{TValue}"/>
/// expressions). Writes copy <c>[Field]</c> properties onto the entity's public setters.
/// Subclass to add computed fields or change any step; subclasses are discovered automatically.
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
/// <typeparam name="TEntity">Entity.</typeparam>
public class PageMapper<TModel, TEntity> : PageMapper
    where TModel : class
    where TEntity : class
{
    private readonly Dictionary<string, LambdaExpression> _computed = new(StringComparer.Ordinal);
    private Expression<Func<TEntity, TModel>>? _projection;

    private Func<TEntity, TModel>? _inMemory;

    /// <inheritdoc />
    public override void Initialize(PageMetadata page)
    {
        base.Initialize(page);
        if (!page.ReadBackAfterSave && _computed.Count > 0)
            throw new InvalidOperationException(
                $"Page '{page.Id}': ReadBackAfterSave = false can't be used with Compute(...) in {GetType().Name}; the values come from SQL. " +
                "Remove ReadBackAfterSave = false, or the Compute calls.");
    }

    /// <summary>
    /// The model for an entity already in memory: the read projection run on the entity instead of in SQL. Only valid
    /// for pages with <c>ReadBackAfterSave = false</c>, whose properties are all plain entity properties.
    /// </summary>
    public virtual TModel ToModel(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return (_inMemory ??= Projection.Compile())(entity);
    }

    /// <summary>The read projection, built once and cached.</summary>
    public virtual Expression<Func<TEntity, TModel>> Projection => _projection ??= BuildProjection();

    /// <summary>
    /// Registers a computed value: <c>Compute(m =&gt; m.CanDelete, e =&gt; !e.Children.Any())</c>.
    /// Call from the subclass constructor. The expression must be translatable to SQL.
    /// </summary>
    protected virtual void Compute<TValue>(Expression<Func<TModel, TValue>> modelProperty, Expression<Func<TEntity, TValue>> value)
    {
        ArgumentNullException.ThrowIfNull(modelProperty);
        ArgumentNullException.ThrowIfNull(value);
        if (modelProperty.Body is not MemberExpression { Member: PropertyInfo property })
            throw new ArgumentException("Select a property, e.g. m => m.Total.", nameof(modelProperty));

        _computed[property.Name] = value;
        _projection = null;
    }

    /// <summary>Builds <c>e =&gt; new TModel { A = e.A, CityName = e.City.Name, ... }</c>.</summary>
    protected virtual Expression<Func<TEntity, TModel>> BuildProjection()
    {
        var entity = Expression.Parameter(typeof(TEntity), "e");
        var bindings = new List<MemberBinding>();

        foreach (var property in PageMetadata.Properties)
        {
            if (property.Property.SetMethod is not { IsPublic: true })
                continue;

            var value = BuildReadValue(entity, property);
            if (value is null)
                continue;

            if (value.Type != property.ClrType)
                value = Expression.Convert(value, property.ClrType);

            bindings.Add(Expression.Bind(property.Property, value));
        }

        var body = Expression.MemberInit(Expression.New(typeof(TModel)), bindings);
        return Expression.Lambda<Func<TEntity, TModel>>(body, entity);
    }

    /// <summary>The read expression for one property, or null to leave it unset.</summary>
    protected virtual Expression? BuildReadValue(ParameterExpression entity, PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (_computed.TryGetValue(property.Name, out var computed))
            return ParameterReplacer.Replace(computed.Body, computed.Parameters[0], entity);

        if (property.IsComputed)
            throw new InvalidOperationException(
                $"Page '{PageMetadata.Id}', property '{property.Name}' is [Computed] but no Compute(...) is registered " +
                $"for it. Add a PageMapper<{typeof(TModel).Name}, {typeof(TEntity).Name}> subclass that calls Compute.");

        return property.PathFor(typeof(TEntity))?.Aggregate((Expression)entity, Expression.Property);
    }

    /// <summary>The generated writer (direct assignments), or null: fields are then written with reflection.</summary>
    public virtual Attritect.Abstractions.ICrudFieldWriter<TModel, TEntity>? FieldWriter { get; protected set; }

    /// <inheritdoc />
    public override void UseFieldWriter(object writer) =>
        FieldWriter = writer as Attritect.Abstractions.ICrudFieldWriter<TModel, TEntity>
                      ?? throw new ArgumentException($"{writer?.GetType().Name} doesn't write {typeof(TModel).Name} to {typeof(TEntity).Name}.", nameof(writer));

    /// <summary>Creates a new entity instance (non-public parameterless constructors are allowed).</summary>
    public virtual TEntity CreateEntity() =>
        (TEntity?)Activator.CreateInstance(typeof(TEntity), nonPublic: true)
        ?? throw new InvalidOperationException($"Couldn't create '{typeof(TEntity).Name}'.");

    /// <summary>
    /// Copies <c>[Field]</c> and <c>[ServerSet]</c> properties (not key, not computed) onto the entity's <b>public</b> setters.
    /// Entities with private setters (DDD aggregates) must override this and call domain methods.
    /// </summary>
    public virtual Task MapToEntityAsync(TModel model, TEntity entity, bool isNew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(entity);

        foreach (var property in PageMetadata.Properties.Where(IsWritable))
        {
            if (FieldWriter?.TryWrite(property.Name, model, entity) == true) continue;   // generated: no reflection
            var target = property.EntityPath is [var single] && single.SetMethod is { IsPublic: true } ? single : null;
            if (target is null)
                throw new InvalidOperationException(
                    $"Page '{PageMetadata.Id}': field '{property.Name}' can't be written to '{typeof(TEntity).Name}' automatically " +
                    "(no matching public setter). Override MapToEntityAsync in a PageMapper or CrudService subclass.");

            target.SetValue(entity, ConvertForWrite(property.Property.GetValue(model), target.PropertyType));
        }

        return Task.CompletedTask;
    }

    /// <summary>Whether a model property is copied to the entity on save.</summary>
    protected virtual bool IsWritable(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        // Key, computed values and the tenant (engine-managed) are never copied from the request. [ServerSet] values
        // are copied: the service has already replaced what the caller sent, so they hold what the rules decided.
        return (property.Field is not null || property.IsServerSet) && property != PageMetadata.Key && !property.IsComputed
               && !IsTenantProperty(property);
    }

    /// <summary>True when the model property maps to the entity's tenant property.</summary>
    protected virtual bool IsTenantProperty(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return PageMetadata.TenantProperty is { } tenant && property.EntityPath is [var target] && target.Name == tenant.Name;
    }

    /// <summary>Converts a model value to the entity property type when they differ (e.g. int ↔ int?).</summary>
    protected virtual object? ConvertForWrite(object? value, Type targetType)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        if (value is null || targetType.IsInstanceOfType(value))
            return value;
        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        return underlying.IsEnum
            ? Enum.ToObject(underlying, value)
            : Convert.ChangeType(value, underlying, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Reads the key value from an entity.</summary>
    public virtual object GetEntityKey(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return PageMetadata.Key.EntityPath![0].GetValue(entity)
            ?? throw new InvalidOperationException($"'{typeof(TEntity).Name}' has no key value.");
    }
}
