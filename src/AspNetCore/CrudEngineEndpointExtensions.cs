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
        return endpoints.MapControllers();
    }
}
