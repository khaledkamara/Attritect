namespace ArchitectureEngine.Abstractions;

/// <summary>
/// Lets a rich domain entity (private setters, factory and behavior methods) handle its own writes. With an adapter
/// for a page's model and entity, the engine calls it instead of copying form fields onto setters: the domain's own
/// methods run, so its invariants hold. Everything else stays the engine's: validation, events, tenant stamping,
/// audit, transactions. Domain events the entity collects are dispatched as usual. Found automatically (one per page);
/// no engine class to inherit, so it works in Strict mode.
/// <code>
/// public class CourseAdapter : ICrudDomainAdapter&lt;CourseModel, Course&gt;
/// {
///     public Task&lt;Course&gt; CreateAsync(CourseModel m, CancellationToken ct) =&gt; Task.FromResult(Course.Create(m.Name, m.DurationWeeks));
///     public Task UpdateAsync(CourseModel m, Course c, CancellationToken ct) { c.Rename(m.Name); c.ChangeDuration(m.DurationWeeks); return Task.CompletedTask; }
/// }
/// </code>
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
/// <typeparam name="TEntity">Entity.</typeparam>
public interface ICrudDomainAdapter<in TModel, TEntity>
    where TModel : class
    where TEntity : class
{
    /// <summary>A new entity from the (validated) model, typically through a factory method.</summary>
    Task<TEntity> CreateAsync(TModel model, CancellationToken cancellationToken);

    /// <summary>Applies an edit to the loaded entity, typically through behavior methods.</summary>
    Task UpdateAsync(TModel model, TEntity entity, CancellationToken cancellationToken);

    /// <summary>Before a delete, e.g. to run a domain method that raises an event or refuses (throw). Default: nothing.</summary>
    Task DeletingAsync(TEntity entity, CancellationToken cancellationToken) => Task.CompletedTask;
}
