namespace ArchitectureEngine.Abstractions;

/// <summary>When an after-event handler runs relative to the database transaction.</summary>
public enum EventPhase
{
    /// <summary>After the save was committed (default). A failure is logged; the caller still gets success.</summary>
    AfterCommit,

    /// <summary>Before commit, inside a transaction the engine opens. A failure rolls the save back.</summary>
    InTransaction,
}

/// <summary>
/// Handles one event type. Found automatically in the scanned assemblies (or register in DI yourself).
/// Handle an interface (<see cref="ICreated"/>, <see cref="IPageEvent"/>, ...) to cover every page.
/// </summary>
/// <typeparam name="TEvent">Event type: a page event, a page-event interface, a custom event or a domain event.</typeparam>
public interface ICrudEventHandler<in TEvent> where TEvent : class
{
    /// <summary>Handles the event.</summary>
    Task HandleAsync(TEvent e, CancellationToken cancellationToken);
}

/// <summary>Optional settings a handler can implement.</summary>
public interface ICrudEventHandlerSettings
{
    /// <summary>Lower runs first. Default 0; ties run in handler type name order.</summary>
    int Order => 0;

    /// <summary>For after-events: run after commit (default) or inside the transaction.</summary>
    EventPhase Phase => EventPhase.AfterCommit;
}

/// <summary>Publishes events to their handlers. Use it to publish your own custom events.</summary>
public interface ICrudEventPublisher
{
    /// <summary>True when at least one handler would receive this event type (optionally in one phase).</summary>
    bool HasHandlers(Type eventType, EventPhase? phase = null);

    /// <summary>Runs every handler of the event now, in order. Handler failures propagate.</summary>
    Task PublishAsync(object e, CancellationToken cancellationToken);
}

/// <summary>
/// One class with every event of a page: override only the ones you need (the rest do nothing and cost
/// nothing). Found automatically; several per page are allowed, ordered by <see cref="Order"/>.
/// Needs only the Abstractions package (works in Strict mode).
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
public abstract class CrudPageEvents<TModel> :
    ICrudEventHandlerSettings,
    ICrudEventHandler<Listing<TModel>>, ICrudEventHandler<Listed<TModel>>,
    ICrudEventHandler<Viewing<TModel>>, ICrudEventHandler<Viewed<TModel>>,
    ICrudEventHandler<Validating<TModel>>,
    ICrudEventHandler<Creating<TModel>>, ICrudEventHandler<Created<TModel>>,
    ICrudEventHandler<Updating<TModel>>, ICrudEventHandler<Updated<TModel>>,
    ICrudEventHandler<Deleting<TModel>>, ICrudEventHandler<Deleted<TModel>>,
    ICrudEventHandler<Restoring<TModel>>, ICrudEventHandler<Restored<TModel>>,
    ICrudEventHandler<Purging<TModel>>, ICrudEventHandler<Purged<TModel>>
    where TModel : class
{
    /// <summary>Lower runs first. Default 0.</summary>
    public virtual int Order => 0;

    /// <summary>Phase for this class's after-events (Created, Updated, Deleted, Restored, Purged). Default after commit.</summary>
    public virtual EventPhase Phase => EventPhase.AfterCommit;

    /// <summary>Before a list is read: change the query, add model filters, or cancel (403).</summary>
    protected virtual Task OnListingAsync(Listing<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After a list was read.</summary>
    protected virtual Task OnListedAsync(Listed<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Before one row is read: cancel to refuse (403).</summary>
    protected virtual Task OnViewingAsync(Viewing<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After one row was read.</summary>
    protected virtual Task OnViewedAsync(Viewed<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>During validation of a create or update: add field errors.</summary>
    protected virtual Task OnValidatingAsync(Validating<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Before a create is saved: change the model, add errors or cancel (409).</summary>
    protected virtual Task OnCreatingAsync(Creating<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After a create was saved.</summary>
    protected virtual Task OnCreatedAsync(Created<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Before an update is saved: compare with <c>e.Original</c>, change the model, add errors or cancel (409).</summary>
    protected virtual Task OnUpdatingAsync(Updating<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After an update was saved.</summary>
    protected virtual Task OnUpdatedAsync(Updated<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Before a delete: cancel to veto (409).</summary>
    protected virtual Task OnDeletingAsync(Deleting<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After a delete.</summary>
    protected virtual Task OnDeletedAsync(Deleted<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Before a soft-deleted row is restored: cancel to veto (409).</summary>
    protected virtual Task OnRestoringAsync(Restoring<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After a soft-deleted row was restored.</summary>
    protected virtual Task OnRestoredAsync(Restored<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Before a soft-deleted row is purged: cancel to veto (409).</summary>
    protected virtual Task OnPurgingAsync(Purging<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After a soft-deleted row was purged.</summary>
    protected virtual Task OnPurgedAsync(Purged<TModel> e, CancellationToken cancellationToken) => Task.CompletedTask;

    Task ICrudEventHandler<Listing<TModel>>.HandleAsync(Listing<TModel> e, CancellationToken ct) => OnListingAsync(e, ct);
    Task ICrudEventHandler<Listed<TModel>>.HandleAsync(Listed<TModel> e, CancellationToken ct) => OnListedAsync(e, ct);
    Task ICrudEventHandler<Viewing<TModel>>.HandleAsync(Viewing<TModel> e, CancellationToken ct) => OnViewingAsync(e, ct);
    Task ICrudEventHandler<Viewed<TModel>>.HandleAsync(Viewed<TModel> e, CancellationToken ct) => OnViewedAsync(e, ct);
    Task ICrudEventHandler<Validating<TModel>>.HandleAsync(Validating<TModel> e, CancellationToken ct) => OnValidatingAsync(e, ct);
    Task ICrudEventHandler<Creating<TModel>>.HandleAsync(Creating<TModel> e, CancellationToken ct) => OnCreatingAsync(e, ct);
    Task ICrudEventHandler<Created<TModel>>.HandleAsync(Created<TModel> e, CancellationToken ct) => OnCreatedAsync(e, ct);
    Task ICrudEventHandler<Updating<TModel>>.HandleAsync(Updating<TModel> e, CancellationToken ct) => OnUpdatingAsync(e, ct);
    Task ICrudEventHandler<Updated<TModel>>.HandleAsync(Updated<TModel> e, CancellationToken ct) => OnUpdatedAsync(e, ct);
    Task ICrudEventHandler<Deleting<TModel>>.HandleAsync(Deleting<TModel> e, CancellationToken ct) => OnDeletingAsync(e, ct);
    Task ICrudEventHandler<Deleted<TModel>>.HandleAsync(Deleted<TModel> e, CancellationToken ct) => OnDeletedAsync(e, ct);
    Task ICrudEventHandler<Restoring<TModel>>.HandleAsync(Restoring<TModel> e, CancellationToken ct) => OnRestoringAsync(e, ct);
    Task ICrudEventHandler<Restored<TModel>>.HandleAsync(Restored<TModel> e, CancellationToken ct) => OnRestoredAsync(e, ct);
    Task ICrudEventHandler<Purging<TModel>>.HandleAsync(Purging<TModel> e, CancellationToken ct) => OnPurgingAsync(e, ct);
    Task ICrudEventHandler<Purged<TModel>>.HandleAsync(Purged<TModel> e, CancellationToken ct) => OnPurgedAsync(e, ct);
}

/// <summary>
/// Wraps whole operations of a page (mediator-style pipeline): do work before/after, transform the result,
/// or skip <c>next</c>. Implement only the operations you need. Make the class generic
/// (<c>MyBehavior&lt;TModel&gt; : ICrudBehavior&lt;TModel&gt;</c>) to cover every page. Found automatically.
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
public interface ICrudBehavior<TModel> where TModel : class
{
    /// <summary>Lower wraps outermost. Default 0.</summary>
    int Order => 0;

    /// <summary>Wraps List.</summary>
    Task<PagedResult<TModel>> ListAsync(PageQuery query, Func<PageQuery, CancellationToken, Task<PagedResult<TModel>>> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(query, cancellationToken);
    }

    /// <summary>Wraps Get.</summary>
    Task<TModel> GetAsync(object id, Func<object, CancellationToken, Task<TModel>> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(id, cancellationToken);
    }

    /// <summary>Wraps Create.</summary>
    Task<TModel> CreateAsync(TModel model, Func<TModel, CancellationToken, Task<TModel>> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(model, cancellationToken);
    }

    /// <summary>Wraps Update.</summary>
    Task<TModel> UpdateAsync(object id, TModel model, Func<object, TModel, CancellationToken, Task<TModel>> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(id, model, cancellationToken);
    }

    /// <summary>Wraps Delete.</summary>
    Task DeleteAsync(object id, Func<object, CancellationToken, Task> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(id, cancellationToken);
    }

    /// <summary>Wraps CreateWithKey (a create under a chosen key, e.g. restoring a hard-deleted row).</summary>
    Task<TModel> CreateWithKeyAsync(TModel model, object key, Func<TModel, object, CancellationToken, Task<TModel>> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(model, key, cancellationToken);
    }

    /// <summary>Wraps ListDeleted (soft-delete pages).</summary>
    Task<PagedResult<TModel>> ListDeletedAsync(PageQuery query, Func<PageQuery, CancellationToken, Task<PagedResult<TModel>>> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(query, cancellationToken);
    }

    /// <summary>Wraps Restore (soft-delete pages).</summary>
    Task<TModel> RestoreAsync(object id, Func<object, CancellationToken, Task<TModel>> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(id, cancellationToken);
    }

    /// <summary>Wraps Purge (soft-delete pages).</summary>
    Task PurgeAsync(object id, Func<object, CancellationToken, Task> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        return next(id, cancellationToken);
    }
}
