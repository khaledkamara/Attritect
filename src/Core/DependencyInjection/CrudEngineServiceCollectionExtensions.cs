using System.Reflection;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core;
using ArchitectureEngine.Core.Mapping;
using ArchitectureEngine.Core.Metadata;
using ArchitectureEngine.Core.Query;
using ArchitectureEngine.Core.Schema;
using ArchitectureEngine.Core.Security;
using ArchitectureEngine.Core.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

// Registration extensions live in the DI namespace (standard .NET convention), so no extra using is needed.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of the engine.</summary>
public static class CrudEngineServiceCollectionExtensions
{
    /// <summary>
    /// Adds the engine: scans the configured assemblies for <c>[CrudPage]</c> models and registers, per page,
    /// the most specific mapper, query builder and service (page-specific subclass, then app-wide base,
    /// then the engine default). No other registration is needed.
    /// </summary>
    public static CrudEngineBuilder AddCrudEngine(this IServiceCollection services, Action<CrudEngineOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new CrudEngineOptions();
        configure(options);
        if (options.Assemblies.Count == 0)
            throw new InvalidOperationException("AddCrudEngine: call o.AddPagesFrom(assembly) at least once.");

        // Top-level types (public or internal) and public nested types. Non-public nested types are ignored.
        var types = options.Assemblies.SelectMany(LoadableTypes)
            .Where(t => !t.IsNested || t.IsNestedPublic)
            .Distinct()
            .ToArray();
        var pages = types
            .Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false } && t.IsDefined(typeof(CrudPageAttribute), false))
            .Select(t => options.MetadataProvider.Build(t, options))
            .ToList();
        var registry = new PageRegistry(pages);

        services.AddSingleton(options);
        services.AddSingleton(registry);
        services.AddSingleton(options.MetadataProvider);
        services.TryAddSingleton<ValueParser>();
        services.TryAddSingleton<PageSchemaBuilder>();
        services.TryAddSingleton<ICrudPermissionProvider, AllowAllPermissionProvider>();
        services.TryAddScoped<ITenantContext, NoTenantContext>();
        services.TryAddSingleton<CrudQueryContext>();
        services.TryAddScoped(typeof(CrudServiceContext<,>));

        var concrete = types.Where(t => t is { IsClass: true, IsAbstract: false } && !t.ContainsGenericParameters).ToArray();
        foreach (var page in pages)
            RegisterPage(services, options, page, concrete);

        return new CrudEngineBuilder(services, options, registry);
    }

    private static void RegisterPage(IServiceCollection services, CrudEngineOptions options, PageMetadata page, Type[] candidates)
    {
        var (m, e) = (page.ModelType, page.EntityType);

        var mapperBase = typeof(PageMapper<,>).MakeGenericType(m, e);
        var mapperType = FindSubclass(candidates, mapperBase, page) ?? mapperBase;
        services.AddSingleton(mapperBase, sp =>
        {
            var mapper = (PageMapper)ActivatorUtilities.CreateInstance(sp, mapperType);
            mapper.Initialize(page);
            return mapper;
        });

        var queryBase = typeof(CrudQueryBuilder<,>).MakeGenericType(m, e);
        services.AddScoped(queryBase, FindSubclass(candidates, queryBase, page) ?? queryBase);

        var serviceBase = typeof(CrudService<,>).MakeGenericType(m, e);
        var serviceType = FindSubclass(candidates, serviceBase, page)
            ?? options.ServiceBase?.MakeGenericType(m, e)
            ?? serviceBase;
        services.AddScoped(serviceType);
        services.AddScoped(typeof(ICrudService<>).MakeGenericType(m), sp => sp.GetRequiredService(serviceType));
    }

    /// <summary>The single concrete subclass of <paramref name="baseType"/>, null if none, or a startup error if several.</summary>
    internal static Type? FindSubclass(Type[] candidates, Type baseType, PageMetadata page)
    {
        var matches = candidates.Where(t => t != baseType && baseType.IsAssignableFrom(t)).ToList();
        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new InvalidOperationException(
                $"Page '{page.Id}' has more than one {baseType.Name.Split('`')[0]} subclass: " +
                $"{string.Join(", ", matches.Select(t => t.FullName))}. Keep one."),
        };
    }

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t is not null)!; }
    }
}
