using System.Linq.Expressions;
using Attritect.Abstractions;
using Attritect.Core.Query;
using Attritect.Core.Store;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;

namespace Attritect.EntityFrameworkCore;

/// <summary>
/// EF Core implementation of <see cref="ICrudWriteStore"/> (which is also an <see cref="ICrudReadStore"/>) over the app's own <typeparamref name="TContext"/>,
/// so the app's interceptors, conventions and query filters all apply. Every member is virtual.
/// </summary>
/// <typeparam name="TContext">The app's DbContext.</typeparam>
public class EfCrudStore<TContext>(TContext context) : ICrudWriteStore
    where TContext : DbContext
{
    /// <summary>The DbContext.</summary>
    protected virtual TContext DbContext { get; } = context ?? throw new ArgumentNullException(nameof(context));

    /// <inheritdoc />
    public virtual IQueryable<TEntity> Query<TEntity>() where TEntity : class => DbContext.Set<TEntity>().AsNoTracking();

    /// <inheritdoc />
    public virtual IQueryable<TEntity> QueryForUpdate<TEntity>() where TEntity : class => DbContext.Set<TEntity>();

    /// <summary>
    /// Like <see cref="Query{TEntity}()"/>; for deleted rows the named <c>"SoftDelete"</c> filter is switched off
    /// (the engine applies the row state itself). Other query filters stay on.
    /// </summary>
    public virtual IQueryable<TEntity> Query<TEntity>(RowState rows) where TEntity : class =>
        rows == RowState.Active ? Query<TEntity>() : Query<TEntity>().IgnoreQueryFilters([CrudConventions.SoftDeleteFilter]);

    /// <summary>
    /// Every row past the app's own query filters (global unique checks): all filters are ignored, then the engine's
    /// soft-delete filter is put back for active rows, so deleted rows still free their values.
    /// </summary>
    public virtual IQueryable<TEntity> QueryPastAppFilters<TEntity>(RowState rows) where TEntity : class
    {
        var query = Query<TEntity>().IgnoreQueryFilters();
        if (rows != RowState.Active) return query;   // deleted or any: the caller narrows to the rows it wants
        var entityType = DbContext.Model.FindEntityType(typeof(TEntity));
        var softDelete = entityType?.GetRootType().FindDeclaredQueryFilter(CrudConventions.SoftDeleteFilter)?.Expression;
        if (softDelete is null) return query;
        var e = Expression.Parameter(typeof(TEntity), "e");
        var body = ReplacingExpressionVisitor.Replace(softDelete.Parameters[0], Expression.Convert(e, softDelete.Parameters[0].Type), softDelete.Body);
        return query.Where(Expression.Lambda<Func<TEntity, bool>>(body, e));
    }

    /// <summary>Like <see cref="QueryForUpdate{TEntity}()"/>, able to load soft-deleted rows (restore, purge).</summary>
    public virtual IQueryable<TEntity> QueryForUpdate<TEntity>(RowState rows) where TEntity : class =>
        rows == RowState.Active ? QueryForUpdate<TEntity>() : QueryForUpdate<TEntity>().IgnoreQueryFilters([CrudConventions.SoftDeleteFilter]);

    /// <inheritdoc />
    public virtual void Add<TEntity>(TEntity entity) where TEntity : class => DbContext.Set<TEntity>().Add(entity);

    /// <inheritdoc />
    public virtual void Remove<TEntity>(TEntity entity) where TEntity : class => DbContext.Set<TEntity>().Remove(entity);

    /// <summary>Removes the row for real: marks it so the save interceptor doesn't turn it into a soft delete.</summary>
    public virtual void RemovePermanently<TEntity>(TEntity entity) where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        CrudHardDelete.Mark(entity);
        Remove(entity);
    }

    /// <inheritdoc />
    public virtual async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await DbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex)
        {
            // The failed changes stay pending in EF otherwise, and the next save (e.g. the next row of an import) would retry them.
            foreach (var entry in ex.Entries)
                entry.State = EntityState.Detached;
            throw TranslateSaveException(ex);
        }
    }

    /// <inheritdoc />
    public virtual void DiscardChanges() => DbContext.ChangeTracker.Clear();

    /// <summary>
    /// Inserts with an explicit key. On SQL Server, when the key is an identity column, the save runs between
    /// <c>SET IDENTITY_INSERT table ON</c> and <c>OFF</c>, inside a transaction (the caller's, or its own).
    /// </summary>
    public virtual async Task AddWithKeyAsync<TEntity>(TEntity entity, CancellationToken cancellationToken) where TEntity : class
    {
        Add(entity);
        if (IdentityInsertTable<TEntity>() is not { } table)
        {
            await SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await AdvanceKeySequenceAsync(entity, cancellationToken).ConfigureAwait(false);
            return;
        }

        var database = DbContext.Database;
#pragma warning disable EF1003 // The table name comes from the EF model (not from input) and is bracket-quoted; it can't be a parameter.
        var own = database.CurrentTransaction is null ? await database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;
        try
        {
            await database.ExecuteSqlRawAsync("SET IDENTITY_INSERT " + table + " ON", cancellationToken).ConfigureAwait(false);
            try
            {
                await SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await database.ExecuteSqlRawAsync("SET IDENTITY_INSERT " + table + " OFF", CancellationToken.None).ConfigureAwait(false);
            }

            if (own is not null) await own.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (own is not null) await own.DisposeAsync().ConfigureAwait(false);
        }
    }
#pragma warning restore EF1003

    /// <summary>
    /// After an insert with an explicit key on PostgreSQL, moves the key's sequence past that key, so a later normal
    /// insert doesn't get a key that is already used. The sequence is never moved back. Other providers: nothing.
    /// </summary>
    protected virtual async Task AdvanceKeySequenceAsync<TEntity>(TEntity entity, CancellationToken cancellationToken) where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (DbContext.Database.ProviderName != "Npgsql.EntityFrameworkCore.PostgreSQL") return;
        var type = DbContext.Model.FindEntityType(typeof(TEntity));
        if (type?.FindPrimaryKey() is not { Properties: [var key] } || key.ValueGenerated != Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAdd)
            return;
        var clr = Nullable.GetUnderlyingType(key.ClrType) ?? key.ClrType;
        if (clr != typeof(int) && clr != typeof(long) && clr != typeof(short)) return;
        if (type.GetTableName() is not { } name) return;

        var column = key.GetColumnName(Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(name, type.GetSchema()));
        static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        var table = type.GetSchema() is { } schema ? Quote(schema) + "." + Quote(name) : Quote(name);
        var value = Convert.ToInt64(DbContext.Entry(entity).Property(key.Name).CurrentValue, System.Globalization.CultureInfo.InvariantCulture);

        // nextval keeps the sequence from moving back: it is at least as far as it already was.
        await DbContext.Database.ExecuteSqlAsync(
            $"SELECT setval(pg_get_serial_sequence({table}, {column}), GREATEST({value}, nextval(pg_get_serial_sequence({table}, {column}))))",
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The quoted table name when explicit keys need <c>IDENTITY_INSERT</c>: SQL Server and a single-column key
    /// generated as an identity column. Null otherwise.
    /// </summary>
    protected virtual string? IdentityInsertTable<TEntity>() where TEntity : class
    {
        if (DbContext.Database.ProviderName != "Microsoft.EntityFrameworkCore.SqlServer") return null;
        var type = DbContext.Model.FindEntityType(typeof(TEntity));
        if (type?.FindPrimaryKey() is not { Properties: [var key] } || key.ValueGenerated != Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAdd)
            return null;

        // Identity unless configured otherwise (sequence, HiLo): the property's strategy, else the model's default.
        var strategy = key.FindAnnotation("SqlServer:ValueGenerationStrategy")?.Value ?? DbContext.Model.FindAnnotation("SqlServer:ValueGenerationStrategy")?.Value;
        if (strategy is not null && strategy.ToString() != "IdentityColumn") return null;
        if (type.GetTableName() is not { } name) return null;

        static string Quote(string identifier) => "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
        return type.GetSchema() is { } schema ? Quote(schema) + "." + Quote(name) : Quote(name);
    }

    /// <summary>Turns database save errors into engine errors (HTTP 409). Override for provider-specific messages.</summary>
    protected virtual Exception TranslateSaveException(DbUpdateException exception) => exception switch
    {
        DbUpdateConcurrencyException => new CrudConflictException("The row was changed by someone else. Reload and try again.", exception),
        _ => new CrudConflictException(
            "The change conflicts with existing data (for example a duplicate value, or the row is referenced by other rows).", exception),
    };

    /// <inheritdoc />
    public virtual Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) => query.CountAsync(cancellationToken);

    /// <inheritdoc />
    public virtual Task<List<T>> ToListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) => query.ToListAsync(cancellationToken);

    /// <inheritdoc />
    public virtual Task<T?> FirstOrDefaultAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) =>
        query.FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public virtual Task<bool> AnyAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) => query.AnyAsync(cancellationToken);

    /// <inheritdoc />
    public virtual Task<T> ExecuteResilientAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var database = DbContext.Database;
        var strategy = database.CreateExecutionStrategy();
        // No retries configured, or inside the app's transaction or a unit of work: whoever owns that transaction decides.
        if (!strategy.RetriesOnFailure || database.CurrentTransaction is not null)
            return operation(cancellationToken);

        var attempt = 0;
        return strategy.ExecuteAsync(async ct =>
        {
            if (attempt++ > 0) DiscardChanges();   // the failed attempt's changes; the operation loads and applies again
            return await operation(ct).ConfigureAwait(false);
        }, cancellationToken);
    }

    /// <inheritdoc />
    public virtual bool DeferUntilOuterCommit(Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        // By the time the engine publishes, its own transactions are committed; one still open is the app's.
        if (DbContext.Database.CurrentTransaction is not { } outer) return false;
        var interceptor = DbContext.GetService<IDbContextOptions>().FindExtension<Microsoft.EntityFrameworkCore.Infrastructure.CoreOptionsExtension>()
            ?.Interceptors?.OfType<CrudTransactionInterceptor>().FirstOrDefault();
        if (interceptor is null) return false;   // a context built without UseEntityFrameworkCore: run now, as before
        interceptor.Defer(outer.GetDbTransaction(), work);
        return true;
    }

    /// <inheritdoc />
    public virtual async Task<ICrudTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        if (DbContext.Database.CurrentTransaction is not null)
            return new EfCrudTransaction(null); // the app's own transaction is in charge

        var transaction = await DbContext.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        return new EfCrudTransaction(transaction);
    }
}

/// <summary>Wraps an EF Core transaction; null means "joined an existing transaction" (nothing to commit).</summary>
public class EfCrudTransaction(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction) : ICrudTransaction
{
    /// <inheritdoc />
    public virtual Task CommitAsync(CancellationToken cancellationToken) =>
        transaction?.CommitAsync(cancellationToken) ?? Task.CompletedTask;

    /// <inheritdoc />
    public virtual async ValueTask DisposeAsync()
    {
        if (transaction is not null)
            await transaction.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}

