using Attritect.Core.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.Core.Store;

/// <summary>
/// The read side: no-tracking queries and their execution. May point at a read replica, which can lag
/// behind the write side. Implemented by <c>EfCrudStore</c>; Core never references EF Core.
/// </summary>
public interface ICrudReadStore
{
    /// <summary>A no-tracking query over an entity set (or view).</summary>
    IQueryable<TEntity> Query<TEntity>() where TEntity : class;

    /// <summary>
    /// A no-tracking query that may also need soft-deleted rows (<paramref name="rows"/> other than Active): stores
    /// with their own soft-delete filter (EF's named filter) switch it off; the engine applies the row state itself.
    /// </summary>
    IQueryable<TEntity> Query<TEntity>(Query.RowState rows) where TEntity : class => Query<TEntity>();

    /// <summary>Executes a count.</summary>
    Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);

    /// <summary>Executes and returns a list.</summary>
    Task<List<T>> ToListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);

    /// <summary>Executes and returns the first item, or default.</summary>
    Task<T?> FirstOrDefaultAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);

    /// <summary>Executes an existence check.</summary>
    Task<bool> AnyAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);
}

/// <summary>
/// The write side: tracked loads, changes, saves and transactions. Its <see cref="ICrudReadStore.Query{TEntity}()"/>
/// reads the current state, which the engine uses where reads must be consistent (reloading a row it just
/// saved, unique checks, foreign-key checks).
/// </summary>
public interface ICrudWriteStore : ICrudReadStore
{
    /// <summary>A tracking query, for loading entities that will be changed.</summary>
    IQueryable<TEntity> QueryForUpdate<TEntity>() where TEntity : class;

    /// <summary>A tracking query that may also need soft-deleted rows (restore, purge).</summary>
    IQueryable<TEntity> QueryForUpdate<TEntity>(Query.RowState rows) where TEntity : class => QueryForUpdate<TEntity>();

    /// <summary>
    /// Every row, past the app's own query filters (such as an app-level tenant filter), for checks that must see all
    /// rows: global unique checks. Soft-deleted rows still follow <paramref name="rows"/>. Default: <see cref="ICrudReadStore.Query{TEntity}(Query.RowState)"/>.
    /// </summary>
    IQueryable<TEntity> QueryPastAppFilters<TEntity>(Query.RowState rows) where TEntity : class => Query<TEntity>(rows);

    /// <summary>
    /// When the store's writes are inside a transaction the engine didn't open (the app's own), holds
    /// <paramref name="work"/> (after-commit handlers) until that transaction commits, drops it on rollback, and returns
    /// true. Returns false when there's no such transaction: the caller runs the work now. Default: false.
    /// </summary>
    bool DeferUntilOuterCommit(Func<CancellationToken, Task> work) => false;

    /// <summary>
    /// Runs a whole write operation (load, validate, apply, save) so the database's retry policy can repeat it after a
    /// transient failure (EF Core's <c>EnableRetryOnFailure</c>). Default: runs it once.
    /// </summary>
    Task<T> ExecuteResilientAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) =>
        operation(cancellationToken);

    /// <summary>Marks a new entity for insertion.</summary>
    void Add<TEntity>(TEntity entity) where TEntity : class;

    /// <summary>Marks an entity for deletion.</summary>
    void Remove<TEntity>(TEntity entity) where TEntity : class;

    /// <summary>Marks an entity for a real (hard) delete, even if the store would otherwise soft-delete it (purge).</summary>
    void RemovePermanently<TEntity>(TEntity entity) where TEntity : class => Remove(entity);

    /// <summary>Saves pending changes. Translates database conflicts to <c>CrudConflictException</c>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Starts a transaction for one save (used when an event handler runs inside the transaction). If a
    /// transaction is already active (e.g. opened by the app), returns one that commits nothing.
    /// </summary>
    Task<ICrudTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Inserts a new entity whose key is set by the caller, and saves. Stores whose database refuses explicit
    /// identity values (SQL Server) allow them for this one save.
    /// </summary>
    async Task AddWithKeyAsync<TEntity>(TEntity entity, CancellationToken cancellationToken) where TEntity : class
    {
        Add(entity);
        await SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Forgets tracked changes and loaded rows (after a rollback, so nothing stale is saved or read later).</summary>
    void DiscardChanges()
    {
    }
}

/// <summary>A transaction started by <see cref="ICrudWriteStore.BeginTransactionAsync"/>. Disposing without commit rolls back.</summary>
public interface ICrudTransaction : IAsyncDisposable
{
    /// <summary>Commits.</summary>
    Task CommitAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Chooses the stores for a page. The default uses the registered <see cref="ICrudReadStore"/> and
/// <see cref="ICrudWriteStore"/> for every page; tenant-database routing replaces it to send each page
/// to the right database.
/// </summary>
public interface ICrudStoreProvider
{
    /// <summary>The read side for a page (list, get, lookup options).</summary>
    ICrudReadStore ReadStore(PageMetadata page);

    /// <summary>The write side for a page (changes and consistent reads).</summary>
    ICrudWriteStore WriteStore(PageMetadata page);
}

/// <summary>
/// Maps tenants to databases, for tenant-database routing (design §9.5). Any tenant can have its own
/// (dedicated) database while the others share one.
/// </summary>
public interface ITenantConnectionResolver
{
    /// <summary>The host database: global (shared) pages and untenanted pages. Null if not configured.</summary>
    string? HostConnection();

    /// <summary>The tenant's database (dedicated, else the shared tenant database), or null if the tenant has none.</summary>
    string? TenantConnection(object tenantId);

    /// <summary>The shared tenant database (also holds "shared + tenant rows" pages), or null if every tenant is dedicated.</summary>
    string? SharedConnection();
}

/// <summary>Default: the same registered stores for every page.</summary>
public class CrudStoreProvider(IServiceProvider services) : ICrudStoreProvider
{
    /// <inheritdoc />
    public virtual ICrudReadStore ReadStore(PageMetadata page) => services.GetRequiredService<ICrudReadStore>();

    /// <inheritdoc />
    public virtual ICrudWriteStore WriteStore(PageMetadata page) => services.GetRequiredService<ICrudWriteStore>();
}
