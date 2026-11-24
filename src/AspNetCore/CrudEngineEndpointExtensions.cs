using Microsoft.AspNetCore.Routing;

// Endpoint extensions live in the builder namespace (standard .NET convention), so no extra using is needed.
namespace Microsoft.AspNetCore.Builder;

/// <summary>Endpoint mapping.</summary>
public static class CrudEngineEndpointExtensions
{
    /// <summary>
    /// Maps the engine's endpoints (all controllers). Call this instead of <c>MapControllers()</c>,
    /// not in addition to it.
    /// </summary>
    public static ControllerActionEndpointConventionBuilder MapCrudEngine(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        LogStartupWarnings(endpoints.ServiceProvider);
        return endpoints.MapControllers();
    }

    /// <summary>Logs the pages' startup warnings once (e.g. a property that looks like a misspelled soft-delete flag).</summary>
    private static void LogStartupWarnings(IServiceProvider services)
    {
        var registry = services.GetService(typeof(ArchitectureEngine.Core.Metadata.PageRegistry)) as ArchitectureEngine.Core.Metadata.PageRegistry;
        var factory = services.GetService(typeof(Microsoft.Extensions.Logging.ILoggerFactory)) as Microsoft.Extensions.Logging.ILoggerFactory;
        if (registry is null || factory is null) return;
        var logger = factory.CreateLogger("ArchitectureEngine");
        foreach (var warning in registry.Warnings)
            Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(logger, "{Warning}", warning);
    }
}

