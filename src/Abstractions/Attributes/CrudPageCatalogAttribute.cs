namespace ArchitectureEngine.Abstractions;

/// <summary>
/// Written by the engine's source generator: the types of this assembly the engine registers (page models, their
/// service/mapper/query/reader subclasses, event handlers and behaviors). With it, <c>AddPagesFrom(assembly)</c>
/// reads this list instead of scanning every type, and the types are referenced in code, so trimming keeps them.
/// Not meant to be written by hand.
/// </summary>
/// <param name="types">The listed types.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class CrudPageCatalogAttribute(params Type[] types) : Attribute
{
    /// <summary>The listed types.</summary>
    public IReadOnlyList<Type> Types { get; } = types;
}
