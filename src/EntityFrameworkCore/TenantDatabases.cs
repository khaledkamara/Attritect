using System.Globalization;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Metadata;
using ArchitectureEngine.Core.Store;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore;

/// <summary>
/// Tenant database configuration: a host database, a shared tenant database, and any number of tenants
/// with their own (dedicated) database. Set in <c>UseTenantDatabases(..., t =&gt; ...)</c>.
/// </summary>
public class TenantDatabaseOptions
{
    private readonly Dictionary<string, string> _dedicated = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Host database: global (shared) pages and untenanted pages.</summary>
    public virtual string? Host { get; set; }

    /// <summary>Shared tenant database: every tenant without a dedicated database, and "shared + tenant rows" pages.</summary>
    public virtual string? Shared { get; set; }

    /// <summary>Tenants with their own database, keyed by tenant id (as text).</summary>
    public virtual IReadOnlyDictionary<string, string> DedicatedDatabases => _dedicated;

    /// <summary>A resolver type to use instead of this configuration (e.g. a tenant directory table).</summary>
    public virtual Type? ResolverType { get; private set; }

    /// <summary>Gives one tenant its own database.</summary>
    public virtual TenantDatabaseOptions Dedicated(object tenantId, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _dedicated[Convert.ToString(tenantId, CultureInfo.InvariantCulture)!] = connectionString;
        return this;
    }

    /// <summary>Resolves connections with your own <see cref="ITenantConnectionResolver"/> (resolved from DI).</summary>
    public virtual TenantDatabaseOptions UseResolver<TResolver>() where TResolver : ITenantConnectionResolver
    {
        ResolverType = typeof(TResolver);
        return this;
    }
}

/// <summary>Default resolver: reads <see cref="TenantDatabaseOptions"/>.</summary>
public class ConfiguredTenantConnectionResolver(TenantDatabaseOptions options) : ITenantConnectionResolver
{
    /// <inheritdoc />
    public virtual string? HostConnection() => options.Host;

    /// <inheritdoc />
    public virtual string? TenantConnection(object tenantId)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        return options.DedicatedDatabases.TryGetValue(Convert.ToString(tenantId, CultureInfo.InvariantCulture)!, out var dedicated)
            ? dedicated
            : options.Shared;
    }

    /// <inheritdoc />
    public virtual string? SharedConnection() => options.Shared;
}

/// <summary>Creates a <typeparamref name="TContext"/> on a given connection string.</summary>
/// <typeparam name="TContext">The app's DbContext (needs a constructor taking <c>DbContextOptions&lt;TContext&gt;</c>).</typeparam>
public class TenantDbContextFactory<TContext>(IServiceProvider services, Action<DbContextOptionsBuilder<TContext>, string> configure)
    where TContext : DbContext
{
    /// <summary>Creates a context on <paramref name="connectionString"/>.</summary>
    public virtual TContext Create(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        configure(builder, connectionString);
        return ActivatorUtilities.CreateInstance<TContext>(services, builder.Options);
    }
}

/// <summary>
/// Routes each page to its database for the current request (design §9.5):
/// tenant pages → the tenant's database (dedicated or shared); "shared + tenant rows" pages → the shared
/// tenant database; global and untenanted pages → the host database. One context per database per request.
/// The tenant filter stays on in every database. Every step is virtual.
/// </summary>
public class TenantDatabaseStoreProvider<TContext>(
    IServiceProvider services,
    ITenantConnectionResolver resolver,
    ITenantContext tenant,
    TenantDbContextFactory<TContext> factory)
    : ICrudStoreProvider, IAsyncDisposable
    where TContext : DbContext
{
    private readonly Dictionary<string, (TContext Context, EfCrudStore<TContext> Store)> _open = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public virtual ICrudReadStore ReadStore(PageMetadata page) => WriteStore(page);

    /// <inheritdoc />
    public virtual ICrudWriteStore WriteStore(PageMetadata page) => StoreFor(ConnectionFor(page));

    /// <summary>The connection string a page uses for the current caller.</summary>
    protected virtual string ConnectionFor(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        switch (page.Tenancy)
        {
            case PageTenancy.Tenant:
                if (tenant.TenantId is { } tenantId)
                    return resolver.TenantConnection(tenantId)
                        ?? throw new CrudForbiddenException($"No database is configured for tenant '{tenantId}'.");
                // The host without a tenant can only browse the shared tenant database.
                return resolver.SharedConnection()
                    ?? throw new CrudForbiddenException($"'{page.Id}' needs an active tenant.");

            case PageTenancy.SharedWithTenantRows:
                return resolver.SharedConnection()
                    ?? throw new InvalidOperationException($"Page '{page.Id}' has shared + tenant rows, which live in the shared tenant database; configure Shared.");

            default:
                return resolver.HostConnection()
                    ?? throw new InvalidOperationException($"Page '{page.Id}' uses the host database; configure Host.");
        }
    }

    /// <summary>The store over the given database, created once per request.</summary>
    protected virtual EfCrudStore<TContext> StoreFor(string connectionString)
    {
        if (_open.TryGetValue(connectionString, out var open))
            return open.Store;

        var context = factory.Create(connectionString);
        var store = CreateStore(context);
        _open[connectionString] = (context, store);
        return store;
    }

    /// <summary>Creates the store for a context. Override to use your own <see cref="EfCrudStore{TContext}"/> subclass.</summary>
    protected virtual EfCrudStore<TContext> CreateStore(TContext context) =>
        ActivatorUtilities.CreateInstance<EfCrudStore<TContext>>(services, context);

    /// <summary>Disposes the contexts opened for this request.</summary>
    public virtual async ValueTask DisposeAsync()
    {
        foreach (var (context, _) in _open.Values)
            await context.DisposeAsync().ConfigureAwait(false);
        _open.Clear();
        GC.SuppressFinalize(this);
    }
}
