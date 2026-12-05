using System.Reflection;
using Attritect.Abstractions;
using Attritect.Core;
using Attritect.Core.Events;
using Attritect.Core.Mapping;
using Attritect.Core.Metadata;
using Attritect.Core.Query;
using Attritect.Core.Schema;
using Attritect.Core.Security;
using Attritect.Core.Services;
using Attritect.Core.Store;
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
        var types = options.Assemblies.SelectMany(a => CandidateTypes(a, options))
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
        services.TryAddSingleton<ICrudUser, Attritect.Core.Security.NoCrudUser>();
        services.TryAddSingleton(options.AuditFields);
        services.TryAddScoped<Attritect.Core.Security.CrudAccess>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<ITenantContext, NoTenantContext>();
        services.TryAddSingleton<CrudQueryContext>();
        services.TryAddScoped(typeof(CrudServiceContext<,>));
        services.TryAddScoped(typeof(PageReaderContext<,>));
        services.TryAddScoped<ICrudStoreProvider, CrudStoreProvider>();
        services.TryAddScoped<CrudUnitOfWork>();
        services.TryAddScoped<ICrudLookups, CrudLookups>();
        services.TryAddSingleton<Attritect.Core.Localization.CrudText>();
        services.TryAddSingleton<CrudEventCatalog>();
        services.TryAddScoped<CrudEventPublisher>();
        services.TryAddScoped<ICrudEventPublisher>(sp => sp.GetRequiredService<CrudEventPublisher>());

        var concrete = types.Where(t => t is { IsClass: true, IsAbstract: false } && !t.ContainsGenericParameters).ToArray();
        foreach (var page in pages)
            RegisterPage(services, options, page, concrete);

        RegisterEventHandlers(services, concrete);
        RegisterRowRules(services, concrete);
        RegisterBehaviors(services, types);

        return new CrudEngineBuilder(services, options, registry);
    }

    /// <summary>
    /// Registers every <c>ICrudEventHandler&lt;T&gt;</c> found. For <c>CrudPageEvents&lt;TModel&gt;</c> subclasses,
    /// only the events whose <c>On...Async</c> method is overridden are registered, so unused events stay free.
    /// </summary>
    private static void RegisterEventHandlers(IServiceCollection services, Type[] candidates)
    {
        foreach (var type in candidates)
        {
            var handled = type.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICrudEventHandler<>))
                .Where(i => !IsPageEventsClass(type) || OverridesPageEvent(type, i.GetGenericArguments()[0]))
                .ToList();
            if (handled.Count == 0)
                continue;

            services.TryAddScoped(type);
            foreach (var serviceType in handled)
                services.AddScoped(serviceType, sp => sp.GetRequiredService(type));
        }
    }

    /// <summary>Registers every <c>ICrudRowRule&lt;T&gt;</c> found (scoped).</summary>
    private static void RegisterRowRules(IServiceCollection services, Type[] candidates)
    {
        foreach (var type in candidates)
        {
            foreach (var serviceType in type.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICrudRowRule<>)))
                services.AddScoped(serviceType, type);
        }
    }

    private static bool IsPageEventsClass(Type type)
    {
        for (var t = type.BaseType; t is not null; t = t.BaseType)
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(CrudPageEvents<>))
                return true;
        return false;
    }

    private static bool OverridesPageEvent(Type type, Type eventType)
    {
        if (!eventType.IsGenericType)
            return true; // an extra handler interface implemented directly
        var name = $"On{eventType.Name.Split('`')[0]}Async";
        var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [eventType, typeof(CancellationToken)]);
        return method is null || method.DeclaringType != method.GetBaseDefinition().DeclaringType;
    }

    /// <summary>Registers behaviors: closed ones for their page, open generic ones (<c>X&lt;TModel&gt;</c>) for every page.</summary>
    private static void RegisterBehaviors(IServiceCollection services, Type[] types)
    {
        foreach (var type in types.Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            if (type.IsGenericTypeDefinition)
            {
                var isOpenBehavior = type.GetGenericArguments().Length == 1 && type.GetInterfaces().Any(i =>
                    i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICrudBehavior<>) && i.GetGenericArguments()[0].IsGenericParameter);
                if (isOpenBehavior)
                    services.AddScoped(typeof(ICrudBehavior<>), type);
                continue;
            }

            foreach (var serviceType in type.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICrudBehavior<>)))
                services.AddScoped(serviceType, type);
        }
    }

    private static void RegisterPage(IServiceCollection services, CrudEngineOptions options, PageMetadata page, Type[] candidates)
    {
        var (m, e) = (page.ModelType, page.EntityType);

        // Mapper and query builder for the entity (writes) and, if the page has one, the read entity (reads).
        foreach (var source in new[] { e, page.ReadEntityType }.OfType<Type>().Distinct())
        {
            var mapperBase = typeof(PageMapper<,>).MakeGenericType(m, source);
            var mapperType = FindSubclass(candidates, mapperBase, page) ?? mapperBase;
            var writerType = options.UseGeneratedWriters && source == e ? FindWriter(candidates, m, e) : null;
            services.AddSingleton(mapperBase, sp =>
            {
                var mapper = (PageMapper)ActivatorUtilities.CreateInstance(sp, mapperType);
                mapper.Initialize(page);
                if (writerType is not null) mapper.UseFieldWriter(Activator.CreateInstance(writerType, nonPublic: true)!);
                return mapper;
            });

            var queryBase = typeof(CrudQueryBuilder<,>).MakeGenericType(m, source);
            services.AddScoped(queryBase, FindSubclass(candidates, queryBase, page) ?? queryBase);
        }

        // The reader serves lists, gets and lookups from the read side.
        var readerBase = typeof(PageReader<,>).MakeGenericType(m, page.ReadType);
        services.AddScoped(typeof(IPageReader<>).MakeGenericType(m), FindSubclass(candidates, readerBase, page) ?? readerBase);

        var serviceBase = typeof(CrudService<,>).MakeGenericType(m, e);
        var serviceType = FindSubclass(candidates, serviceBase, page)
            ?? options.ServiceBase?.MakeGenericType(m, e)
            ?? serviceBase;
        services.AddScoped(serviceType);
        services.AddScoped(typeof(ICrudService<>).MakeGenericType(m), sp => sp.GetRequiredService(serviceType));
        // Read-only access for rules in strict layers (Abstractions only), through the service above.
        var crudReaderBase = typeof(CrudReader<>).MakeGenericType(m);
        services.AddScoped(typeof(ICrudReader<>).MakeGenericType(m), FindSubclass(candidates, crudReaderBase, page) ?? crudReaderBase);
        // A domain adapter (rich entities write themselves), if the app has one for this page.
        var adapterType = typeof(ICrudDomainAdapter<,>).MakeGenericType(m, e);
        var adapters = candidates.Where(t => t is { IsClass: true, IsAbstract: false } && adapterType.IsAssignableFrom(t)).ToList();
        if (adapters.Count > 1)
            throw new InvalidOperationException($"Page '{page.Id}' has several domain adapters ({string.Join(", ", adapters.Select(t => t.Name))}); keep one.");
        if (adapters.Count == 1) services.AddScoped(adapterType, adapters[0]);

        // Lets other pages validate foreign keys and fetch lookup options by page id.
        services.AddKeyedScoped<ICrudLookupSource>(page.Id, (sp, _) => (ICrudLookupSource)sp.GetRequiredService(serviceType));
    }

    /// <summary>The generated field writer for a model and entity, or null.</summary>
    internal static Type? FindWriter(Type[] candidates, Type model, Type entity)
    {
        var writer = typeof(ICrudFieldWriter<,>).MakeGenericType(model, entity);
        return candidates.FirstOrDefault(t => t is { IsClass: true, IsAbstract: false } && writer.IsAssignableFrom(t));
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

    /// <summary>The generated catalog of the assembly when there is one (and it's allowed), else every type.</summary>
    private static IEnumerable<Type> CandidateTypes(Assembly assembly, CrudEngineOptions options) =>
        options.UseGeneratedCatalog && assembly.GetCustomAttribute<CrudPageCatalogAttribute>() is { } catalog
            ? catalog.Types
            : LoadableTypes(assembly);

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t is not null)!; }
    }
}
