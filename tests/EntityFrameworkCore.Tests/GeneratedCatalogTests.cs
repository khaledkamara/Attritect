using System.Reflection;
using ArchitectureEngine.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

/// <summary>The generated catalog must make the engine register exactly what scanning every type would.</summary>
public class GeneratedCatalogTests
{
    private static List<string> Registrations(bool useCatalog)
    {
        var services = new ServiceCollection();
        services.AddCrudEngine(o =>
        {
            o.AddPagesFrom(typeof(GeneratedCatalogTests).Assembly);
            o.UseGeneratedCatalog = useCatalog;
        });
        return services.Select(d => $"{d.ServiceType.FullName}|{d.ServiceKey}|{d.Lifetime}|{d.ImplementationType?.FullName ?? (d.ImplementationFactory is null ? "instance" : "factory")}")
            .Order(StringComparer.Ordinal).ToList();
    }

    [Fact]
    public void This_assembly_has_a_generated_catalog()
    {
        var catalog = typeof(GeneratedCatalogTests).Assembly.GetCustomAttribute<CrudPageCatalogAttribute>();
        Assert.NotNull(catalog);
        Assert.Contains(typeof(ProductModel), catalog.Types);
        Assert.Contains(typeof(BrandEvents), catalog.Types);
        Assert.Contains(typeof(TimingBehavior<>), catalog.Types);
        Assert.DoesNotContain(typeof(Product), catalog.Types);   // entities aren't registered
    }

    [Fact]
    public void The_catalog_gives_the_same_registrations_as_scanning()
    {
        var scanned = Registrations(useCatalog: false);
        var generated = Registrations(useCatalog: true);
        Assert.Equal(scanned, generated);
        Assert.True(generated.Count > 20);
    }
}
