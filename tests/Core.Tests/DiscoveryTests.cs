using ArchitectureEngine.Core.Mapping;
using ArchitectureEngine.Core.Metadata;
using ArchitectureEngine.Core.Query;
using ArchitectureEngine.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.Core.Tests;

/// <summary>§7.1: the most specific class wins — page-specific subclass, then app-wide base, then engine default.</summary>
public class DiscoveryTests
{
    private static IServiceCollection AddEngine(Action<CrudEngineOptions>? extra = null)
    {
        var services = new ServiceCollection();
        services.AddCrudEngine(o =>
        {
            o.AddPagesFrom(typeof(DiscoveryTests).Assembly);
            extra?.Invoke(o);
        });
        return services;
    }

    [Fact]
    public void Page_without_a_subclass_gets_the_engine_default_service()
    {
        var services = AddEngine();

        Assert.Contains(services, d => d.ServiceType == typeof(CrudService<ProductModel, Product>));
    }

    [Fact]
    public void Page_specific_service_subclass_is_used_without_registration()
    {
        var services = AddEngine();

        Assert.Contains(services, d => d.ServiceType == typeof(OrderService));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(CrudService<OrderModel, Order>));
    }

    [Fact]
    public void App_wide_base_applies_to_pages_without_their_own_service()
    {
        var services = AddEngine(o => o.UseServiceBase(typeof(AppCrudService<,>)));

        Assert.Contains(services, d => d.ServiceType == typeof(AppCrudService<ProductModel, Product>));
        Assert.Contains(services, d => d.ServiceType == typeof(OrderService)); // page-specific still wins
    }

    [Fact]
    public void App_wide_base_must_be_a_two_parameter_CrudService_generic()
    {
        var options = new CrudEngineOptions();

        Assert.Throws<ArgumentException>(() => options.UseServiceBase(typeof(OrderService)));
        Assert.Throws<ArgumentException>(() => options.UseServiceBase(typeof(List<>)));
    }

    [Fact]
    public void Two_subclasses_for_one_page_is_a_clear_startup_error()
    {
        var page = new PageMetadataProvider().Build(typeof(OrderModel));
        Type[] candidates = [typeof(OrderService), typeof(SecondOrderService)];

        var ex = Assert.Throws<InvalidOperationException>(() =>
            CrudEngineServiceCollectionExtensions.FindSubclass(candidates, typeof(CrudService<OrderModel, Order>), page));

        Assert.Contains("more than one CrudService subclass", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_page_gets_a_mapper_and_query_builder()
    {
        var services = AddEngine();

        Assert.Contains(services, d => d.ServiceType == typeof(PageMapper<ProductModel, Product>));
        Assert.Contains(services, d => d.ServiceType == typeof(CrudQueryBuilder<ProductModel, Product>));
        Assert.Contains(services, d => d.ServiceType == typeof(ICrudService<ProductModel>));
    }

    [Fact]
    public void AddCrudEngine_requires_an_assembly()
    {
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddCrudEngine(_ => { }));
    }

    // Not in the scanned set on purpose: only passed explicitly to FindSubclass above.
    private sealed class SecondOrderService(CrudServiceContext<OrderModel, Order> context) : CrudService<OrderModel, Order>(context);
}
