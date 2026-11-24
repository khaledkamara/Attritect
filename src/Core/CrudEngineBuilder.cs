using ArchitectureEngine.Core.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.Core;

/// <summary>Returned by <c>AddCrudEngine</c>; integration packages add their own extension methods to it.</summary>
public class CrudEngineBuilder(IServiceCollection services, CrudEngineOptions options, PageRegistry registry)
{
    /// <summary>The service collection.</summary>
    public virtual IServiceCollection Services { get; } = services;

    /// <summary>The engine options.</summary>
    public virtual CrudEngineOptions Options { get; } = options;

    /// <summary>The page registry built at startup.</summary>
    public virtual PageRegistry Registry { get; } = registry;
}
