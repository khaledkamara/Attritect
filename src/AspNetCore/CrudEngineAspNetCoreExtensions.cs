using Attritect.Abstractions;
using Attritect.AspNetCore;
using Attritect.Core;
using Attritect.Core.Security;
using Microsoft.AspNetCore.Mvc.ApplicationParts;

// Registration extensions live in the DI namespace (standard .NET convention), so no extra using is needed.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>ASP.NET Core registration.</summary>
public static class CrudEngineAspNetCoreExtensions
{
    /// <summary>Adds the HTTP API: generic controllers, routes, error mapping and ProblemDetails.</summary>
    public static CrudEngineBuilder AddHttpApi(this CrudEngineBuilder builder, Action<CrudHttpOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new CrudHttpOptions();
        configure?.Invoke(options);

        var services = builder.Services;
        services.AddSingleton(options);
        services.AddScoped(typeof(CrudControllerContext<>));
        services.AddHttpContextAccessor();

        // Replace the engine's framework-free defaults with request-aware ones, but never an app's own registration.
        ReplaceDefault<ITenantContext, NoTenantContext>(services, ServiceDescriptor.Scoped<ITenantContext, HttpTenantContext>());
        ReplaceDefault<ICrudUser, NoCrudUser>(services, ServiceDescriptor.Singleton<ICrudUser, HttpCrudUser>());
        if (!options.AllowAllPermissions)
            ReplaceDefault<ICrudPermissionProvider, AllowAllPermissionProvider>(
                services, ServiceDescriptor.Singleton<ICrudPermissionProvider, ClaimsPermissionProvider>());
        services.AddProblemDetails();
        services.AddControllers(mvc =>
            {
                mvc.Conventions.Add(new CrudRouteConvention(builder.Registry, options));
                mvc.Filters.Add<CrudExceptionFilter>();
                mvc.ModelMetadataDetailsProviders.Add(new InvariantRangeMetadataProvider());
            })
            .ConfigureApplicationPartManager(apm =>
            {
                var engineAssembly = typeof(CrudController<>).Assembly;
                if (!apm.ApplicationParts.OfType<AssemblyPart>().Any(p => p.Assembly == engineAssembly))
                    apm.ApplicationParts.Add(new AssemblyPart(engineAssembly));
                apm.FeatureProviders.Add(new CrudControllerFeatureProvider(builder.Registry, options));
            });

        return builder;
    }

    /// <summary>
    /// Blazor Server: makes every event of a circuit act as the circuit's signed-in user and chosen tenant (see
    /// <see cref="CircuitActingHandler"/>). Inject the handler to set <c>ChosenTenant</c> from a tenant switcher.
    /// </summary>
    public static CrudEngineBuilder AddCircuitActing(this CrudEngineBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddScoped<CircuitActingHandler>();
        builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler>(sp => sp.GetRequiredService<CircuitActingHandler>());
        return builder;
    }

    private static void ReplaceDefault<TService, TDefault>(IServiceCollection services, ServiceDescriptor replacement)
    {
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(TService));
        if (existing is null || existing.ImplementationType == typeof(TDefault))
        {
            if (existing is not null) services.Remove(existing);
            services.Add(replacement);
        }
    }
}
