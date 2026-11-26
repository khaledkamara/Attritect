namespace ArchitectureEngine.Abstractions;

/// <summary>
/// Writes one page model field onto its entity without reflection. The source generator emits one per page (direct
/// assignments for fields that map to a public setter of a compatible type); the engine uses it when saving and falls
/// back to reflection for any field it doesn't handle. You don't implement this yourself.
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
/// <typeparam name="TEntity">Entity.</typeparam>
public interface ICrudFieldWriter<in TModel, in TEntity>
    where TModel : class
    where TEntity : class
{
    /// <summary>Copies <paramref name="property"/> (the model property name) and returns true, or returns false to let the engine do it.</summary>
    bool TryWrite(string property, TModel model, TEntity entity);
}
