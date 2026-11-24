using ArchitectureEngine.Core;
using ArchitectureEngine.Core.Store;
using ArchitectureEngine.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

// Registration extensions live in the DI namespace (standard .NET convention), so no extra using is needed.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>EF Core registration.</summary>
public static class CrudEngineEntityFrameworkCoreExtensions
{
    /// <summary>
    /// Uses EF Core with the app's <typeparamref name="TContext"/> (which must already be registered,
    /// e.g. with <c>AddDbContext</c>) for writes and, unless <see cref="UseReadStore{TReadContext}"/> is called, for reads.
    /// To customize persistence, pass your own <see cref="EfCrudStore{TContext}"/> subclass.
    /// </summary>
    public static CrudEngineBuilder UseEntityFrameworkCore<TContext>(this CrudEngineBuilder builder, Type? storeType = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        var type = storeType ?? typeof(EfCrudStore<TContext>);
        if (!typeof(EfCrudStore<TContext>).IsAssignableFrom(type))
            throw new ArgumentException($"'{type.Name}' must derive from EfCrudStore<{typeof(TContext).Name}>.", nameof(storeType));

        builder.Services.RemoveAll<ICrudWriteStore>();
        builder.Services.AddScoped(typeof(ICrudWriteStore), type);
        builder.Services.TryAddScoped<ICrudReadStore>(sp => sp.GetRequiredService<ICrudWriteStore>());
        return builder;
    }

    /// <summary>
    /// Routes pages to tenant databases: any tenant can have its own database while the others share one;
    /// global pages use the host database (design §9.5). Needs <c>UseMultiTenancy</c>. The app's
    /// <typeparamref name="TContext"/> is created per database with <paramref name="configureProvider"/>
    /// (e.g. <c>(o, cs) =&gt; o.UseSqlServer(cs)</c>).
    /// </summary>
    public static CrudEngineBuilder UseTenantDatabases<TContext>(
        this CrudEngineBuilder builder,
        Action<DbContextOptionsBuilder<TContext>, string> configureProvider,
        Action<TenantDatabaseOptions> configure)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configureProvider);
        ArgumentNullException.ThrowIfNull(configure);
        if (!builder.Options.IsMultiTenant)
            throw new InvalidOperationException("UseTenantDatabases needs o.UseMultiTenancy<TKey>() in AddCrudEngine.");

        var options = new TenantDatabaseOptions();
        configure(options);
        if (options.ResolverType is null && options.Shared is null
            && builder.Registry.Pages.Any(p => p.Tenancy == ArchitectureEngine.Core.Metadata.PageTenancy.SharedWithTenantRows))
            throw new InvalidOperationException("Pages with shared + tenant rows live in the shared tenant database: set Shared.");

        var services = builder.Services;
        services.AddSingleton(options);
        if (options.ResolverType is { } resolverType)
        {
            services.TryAddScoped(resolverType);
            services.AddScoped(typeof(ITenantConnectionResolver), sp => sp.GetRequiredService(resolverType));
        }
        else
        {
            services.AddSingleton<ITenantConnectionResolver>(new ConfiguredTenantConnectionResolver(options));
        }

        services.AddScoped(sp => new TenantDbContextFactory<TContext>(sp, configureProvider));
        services.RemoveAll<ICrudStoreProvider>();
        services.AddScoped<ICrudStoreProvider, TenantDatabaseStoreProvider<TContext>>();
        return builder;
    }

    /// <summary>
    /// Reads (list, get, lookup options) from another context, e.g. a read replica. Its model must match
    /// the write context. The engine still uses the write side wherever a read must be consistent
    /// (reloading a row it just saved, unique and foreign-key checks, loading rows to change).
    /// </summary>
    public static CrudEngineBuilder UseReadStore<TReadContext>(this CrudEngineBuilder builder, Type? storeType = null)
        where TReadContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        var type = storeType ?? typeof(EfCrudStore<TReadContext>);
        if (!typeof(EfCrudStore<TReadContext>).IsAssignableFrom(type))
            throw new ArgumentException($"'{type.Name}' must derive from EfCrudStore<{typeof(TReadContext).Name}>.", nameof(storeType));

        builder.Services.RemoveAll<ICrudReadStore>();
        builder.Services.TryAddScoped(type);
        builder.Services.AddScoped(typeof(ICrudReadStore), sp => sp.GetRequiredService(type));
        return builder;
    }
}
