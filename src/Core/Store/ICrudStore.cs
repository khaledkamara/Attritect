namespace ArchitectureEngine.Core.Store;

/// <summary>
/// The persistence port. Core builds queries; the store executes them. Implemented by
/// <c>ArchitectureEngine.EntityFrameworkCore</c> (<c>EfCrudStore</c>), so Core never references EF Core.
/// </summary>
public interface ICrudStore
{
    /// <summary>A read-only (no-tracking) query over an entity set.</summary>
    IQueryable<TEntity> Query<TEntity>() where TEntity : class;

    /// <summary>A tracking query, for loading entities that will be changed.</summary>
    IQueryable<TEntity> QueryForUpdate<TEntity>() where TEntity : class;

    /// <summary>Marks a new entity for insertion.</summary>
    void Add<TEntity>(TEntity entity) where TEntity : class;

    /// <summary>Marks an entity for deletion.</summary>
    void Remove<TEntity>(TEntity entity) where TEntity : class;

    /// <summary>Saves pending changes. Translates database conflicts to <c>CrudConflictException</c>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Executes a count.</summary>
    Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);

    /// <summary>Executes and returns a list.</summary>
    Task<List<T>> ToListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);

    /// <summary>Executes and returns the first item, or default.</summary>
    Task<T?> FirstOrDefaultAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);

    /// <summary>Executes an existence check.</summary>
    Task<bool> AnyAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);

    /// <summary>
    /// Starts a transaction for one save (used when an event handler runs inside the transaction). If a
    /// transaction is already active (e.g. opened by the app), returns one that commits nothing.
    /// </summary>
    Task<ICrudTransaction> BeginTransactionAsync(CancellationToken cancellationToken);
}

/// <summary>A transaction started by <see cref="ICrudStore.BeginTransactionAsync"/>. Disposing without commit rolls back.</summary>
public interface ICrudTransaction : IAsyncDisposable
{
    /// <summary>Commits.</summary>
    Task CommitAsync(CancellationToken cancellationToken);
}
