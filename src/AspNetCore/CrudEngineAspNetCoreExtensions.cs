using ArchitectureEngine.AspNetCore;
using ArchitectureEngine.Core;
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
        services.AddProblemDetails();
        services.AddControllers(mvc =>
            {
                mvc.Conventions.Add(new CrudRouteConvention(builder.Registry, options));
                mvc.Filters.Add<CrudExceptionFilter>();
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
}
