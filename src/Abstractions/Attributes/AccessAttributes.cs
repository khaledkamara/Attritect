using System.Linq.Expressions;

namespace ArchitectureEngine.Abstractions;

/// <summary>
/// A sensitive property (column or field), e.g. a salary. Seeing it needs the claim <c>crud:{page}:{name}:view</c>,
/// changing it <c>crud:{page}:{name}:edit</c> (exact claims or the host role; wildcards don't grant it). Callers
/// without view don't get the value (null/default), can't filter or sort on it, and don't see it in the schema;
/// callers without edit keep the stored value when they save. Use a nullable type so hidden values read as null.
/// </summary>
/// <param name="name">The restriction name, used in the claims (letters, digits, <c>-</c>).</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RestrictedAttribute(string name) : Attribute
{
    /// <summary>The restriction name.</summary>
    public string Name { get; } = name;
}

/// <summary>
/// Users see and change only the rows they created (the entity's <c>CreatedBy</c>, see the audit fields), unless they
/// have <c>crud:{page}:all</c> (exact claim or the host role). Other rows behave like another tenant's: hidden, 404.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class OwnRowsAttribute : Attribute;

/// <summary>
/// Users see and change only rows whose <paramref name="property"/> is one of their <paramref name="claimType"/> claim
/// values, e.g. <c>[ScopeBy(nameof(Order.BranchId), "branch_id")]</c>, unless they have <c>crud:{page}:all</c>. Several
/// apply together. New and changed rows must stay inside the scope (403).
/// </summary>
/// <param name="property">The entity (and read entity) property.</param>
/// <param name="claimType">The user claim holding the allowed values.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class ScopeByAttribute(string property, string claimType) : Attribute
{
    /// <summary>The entity property.</summary>
    public string Property { get; } = property;

    /// <summary>The claim type.</summary>
    public string ClaimType { get; } = claimType;
}

/// <summary>
/// A custom row rule for an entity (or read entity): the rows the current caller may see and change. Found
/// automatically; applied by the engine to every read and write of every page over that type, together with the
/// other rules. Callers with <c>crud:{page}:all</c> skip it.
/// </summary>
/// <typeparam name="TEntity">The entity or read entity.</typeparam>
public interface ICrudRowRule<TEntity> where TEntity : class
{
    /// <summary>The filter for the current caller, or null for no restriction. Must be translatable to SQL.</summary>
    ValueTask<Expression<Func<TEntity, bool>>?> GetFilterAsync(string page, CancellationToken cancellationToken);
}
