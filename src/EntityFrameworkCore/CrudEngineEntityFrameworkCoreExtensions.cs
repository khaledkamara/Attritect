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
    /// e.g. with <c>AddDbContext</c>). To customize persistence, pass your own <see cref="EfCrudStore{TContext}"/> subclass.
    /// </summary>
    public static CrudEngineBuilder UseEntityFrameworkCore<TContext>(this CrudEngineBuilder builder, Type? storeType = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        var type = storeType ?? typeof(EfCrudStore<TContext>);
        if (!typeof(EfCrudStore<TContext>).IsAssignableFrom(type))
            throw new ArgumentException($"'{type.Name}' must derive from EfCrudStore<{typeof(TContext).Name}>.", nameof(storeType));

        builder.Services.RemoveAll<ICrudStore>();
        builder.Services.AddScoped(typeof(ICrudStore), type);
        return builder;
    }
}
