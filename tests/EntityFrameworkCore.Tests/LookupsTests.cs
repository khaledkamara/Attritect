using ArchitectureEngine.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

/// <summary>ICrudLookups: the dropdown helper for app code (successor of LookupManger&lt;T&gt;).</summary>
public sealed class LookupsTests : IAsyncLifetime
{
    private EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> Lookups<T>(Func<ICrudLookups, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudLookups>());
    }

    [Fact]
    public async Task All_options_of_a_page_ordered_by_text()
    {
        var categories = await Lookups(l => l.GetAsync<CategoryModel>(Ct));
        Assert.Equal(["Empty", "Garden", "Tools"], categories.Select(c => c.Text));
    }

    [Fact]
    public async Task Search_and_by_page_id()
    {
        var found = await Lookups(l => l.GetAsync<ProductModel>("a", 10, Ct));
        var byId = await Lookups(l => l.GetAsync("categories", "ar", cancellationToken: Ct));

        Assert.Equal(["Hammer", "Rake", "Saw"], found.Select(p => p.Text)); // fixed filter still hides "Hidden"
        Assert.Equal(["Garden"], byId.Select(c => c.Text));
    }

    [Fact]
    public async Task Text_for_a_stored_value()
    {
        await using var scope = _fx.Scope();
        var toolsId = await scope.ServiceProvider.GetRequiredService<TestDb>().Categories.Where(c => c.Name == "Tools").Select(c => c.Id).SingleAsync(Ct);

        Assert.Equal("Tools", await Lookups(l => l.GetTextAsync<CategoryModel>(toolsId, Ct)));
        Assert.Null(await Lookups(l => l.GetTextAsync<CategoryModel>(999_999, Ct)));
    }

    [Fact]
    public async Task From_any_entity_like_the_old_helper()
    {
        var options = await Lookups(l => l.FromEntityAsync<Category, int>(c => c.Id, c => c.Name, Ct));

        Assert.Equal(["Empty", "Garden", "Tools"], options.Select(o => o.Text));
        Assert.All(options, o => Assert.IsType<int>(o.Value));
    }

    [Fact]
    public async Task Lookups_have_their_own_limit_not_the_page_size()
    {
        await _fx.DisposeAsync();
        _fx = new EngineFixture(o => { o.MaxPageSize = 2; o.MaxLookupItems = 3; });

        var products = await Lookups(l => l.GetAsync<ProductModel>(Ct));

        Assert.Equal(3, products.Count); // more than the page size (2), capped by MaxLookupItems (3)
    }
}
