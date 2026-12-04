namespace Attritect.Core.Store;

/// <summary>
/// Groups page operations into one unit (one per request scope). While a unit is active, every write store the
/// operations touch gets one transaction, and after-commit event handlers wait until the unit commits.
/// Ending the unit without committing rolls everything back and drops those handlers, so nothing happened.
/// Imports use it; app code can too:
/// <code>
/// await using var unit = unitOfWork.Begin();
/// await orders.CreateAsync(order, ct);
/// await lines.CreateAsync(line, ct);
/// await unit.CommitAsync(ct);   // or leave without it: rolled back
/// </code>
/// Every member is virtual.
/// </summary>
public class CrudUnitOfWork
{
    private readonly List<(ICrudWriteStore Store, ICrudTransaction Transaction)> _transactions = [];
    private readonly List<Func<CancellationToken, Task>> _afterCommit = [];

    /// <summary>True between <see cref="Begin"/> and the end of the returned scope.</summary>
    public virtual bool IsActive { get; private set; }

    /// <summary>Starts a unit. Dispose the scope to end it; only <see cref="CrudUnitOfWorkScope.CommitAsync"/> keeps the changes.</summary>
    public virtual CrudUnitOfWorkScope Begin()
    {
        if (IsActive) throw new InvalidOperationException("A unit of work is already active in this scope.");
        IsActive = true;
        return new CrudUnitOfWorkScope(this);
    }

    /// <summary>Joins a write store: starts its transaction the first time the unit writes to it.</summary>
    public virtual async Task EnlistAsync(ICrudWriteStore store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (!IsActive || _transactions.Exists(t => ReferenceEquals(t.Store, store))) return;
        _transactions.Add((store, await store.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)));
    }

    /// <summary>Holds work (after-commit event handlers) until the unit commits; dropped on rollback.</summary>
    public virtual void AfterCommit(Func<CancellationToken, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _afterCommit.Add(action);
    }

    /// <summary>
    /// Commits every transaction, ends the unit, then runs the held work; when the unit joined a transaction the app
    /// opened itself, the work waits for that transaction's commit instead.
    /// </summary>
    protected internal virtual async Task CommitAsync(CancellationToken cancellationToken)
    {
        foreach (var (_, transaction) in _transactions)
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        var held = _afterCommit.ToList();
        var stores = _transactions.Select(t => t.Store).ToList();
        await EndAsync(committed: true).ConfigureAwait(false);
        if (held.Count == 0) return;

        async Task RunHeldAsync(CancellationToken ct)
        {
            foreach (var action in held)
                await action(ct).ConfigureAwait(false);
        }

        if (!stores.Any(s => s.DeferUntilOuterCommit(RunHeldAsync)))
            await RunHeldAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Ends the unit: disposes the transactions (rolling back what wasn't committed) and forgets the held work.</summary>
    protected internal virtual async ValueTask EndAsync(bool committed)
    {
        foreach (var (store, transaction) in _transactions)
        {
            await transaction.DisposeAsync().ConfigureAwait(false);
            if (!committed) store.DiscardChanges();
        }

        _transactions.Clear();
        _afterCommit.Clear();
        IsActive = false;
    }
}

/// <summary>An active <see cref="CrudUnitOfWork"/>: commit it, or dispose it to roll back.</summary>
public class CrudUnitOfWorkScope(CrudUnitOfWork unit) : IAsyncDisposable
{
    private bool _ended;

    /// <summary>Keeps every change of the unit and runs the held after-commit handlers.</summary>
    public virtual async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        if (_ended) throw new InvalidOperationException("The unit of work has already ended.");
        _ended = true;
        await unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Rolls back when <see cref="CommitAsync"/> wasn't called.</summary>
    public virtual async ValueTask DisposeAsync()
    {
        if (!_ended)
        {
            _ended = true;
            await unit.EndAsync(committed: false).ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }
}
