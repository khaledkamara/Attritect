using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Attritect.EntityFrameworkCore;

/// <summary>
/// Holds the engine's after-commit work (after-commit event handlers) for engine saves that ran inside a transaction
/// the app opened itself, until that transaction commits; drops it on rollback. Added to the app's DbContext by
/// <c>UseEntityFrameworkCore&lt;TContext&gt;()</c>. Every member is virtual.
/// </summary>
public class CrudTransactionInterceptor : DbTransactionInterceptor
{
    private readonly ConditionalWeakTable<DbTransaction, List<Func<CancellationToken, Task>>> _pending = [];

    /// <summary>Holds <paramref name="work"/> until <paramref name="transaction"/> commits (dropped on rollback).</summary>
    public virtual void Defer(DbTransaction transaction, Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(work);
        var list = _pending.GetOrCreateValue(transaction);
        lock (list) list.Add(work);
    }

    /// <inheritdoc />
    public override async Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await base.TransactionCommittedAsync(transaction, eventData, cancellationToken).ConfigureAwait(false);
        await RunAsync(transaction, eventData, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        base.TransactionCommitted(transaction, eventData);
        RunAsync(transaction, eventData, CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <inheritdoc />
    public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Drop(transaction);
        return base.TransactionRolledBackAsync(transaction, eventData, cancellationToken);
    }

    /// <inheritdoc />
    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
    {
        Drop(transaction);
        base.TransactionRolledBack(transaction, eventData);
    }

    /// <summary>Forgets the held work of a transaction.</summary>
    protected virtual void Drop(DbTransaction transaction) => _pending.Remove(transaction);

    /// <summary>
    /// Runs the held work of a committed transaction. The context is detached from the finished transaction first, so
    /// handlers can save through it (EF Core would otherwise still point at the completed transaction).
    /// </summary>
    protected virtual async Task RunAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (!_pending.TryGetValue(transaction, out var list)) return;
        _pending.Remove(transaction);
        Func<CancellationToken, Task>[] work;
        lock (list) work = [.. list];
        if (eventData.Context?.Database.CurrentTransaction?.GetDbTransaction() == transaction)
            await eventData.Context.Database.UseTransactionAsync(null, cancellationToken).ConfigureAwait(false);
        foreach (var item in work)
            await item(cancellationToken).ConfigureAwait(false);   // the engine's after-commit publishing tolerates handler failures
    }
}
