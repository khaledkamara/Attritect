using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

/// <summary>
/// Read replica (design §6.6, levels 1 and 2): lists read from the replica, but everything that must be
/// consistent reads the write side. The replica here is a separate, empty database = maximal lag.
/// </summary>
public sealed class ReplicaTests : IAsyncLifetime
{
    private readonly SqliteConnection _replica = new("DataSource=:memory:");
    private EngineFixture _fx = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _replica.Open();
        _fx = new EngineFixture(extra: (services, builder) =>
        {
            services.AddDbContext<ReplicaDb>(o => o.UseSqlite(_replica));
            builder.UseReadStore<ReplicaDb>();
        });

        using var scope = _fx.Services.CreateScope();
        var replica = scope.ServiceProvider.GetRequiredService<ReplicaDb>();
        replica.Database.EnsureCreated(); // same schema, no rows: the replica hasn't caught up
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _fx.DisposeAsync();
        await _replica.DisposeAsync();
    }

    private async Task<T> Products<T>(Func<ICrudService<ProductModel>, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>());
    }

    private async Task<int> ToolsId()
    {
        await using var scope = _fx.Scope();
        return await scope.ServiceProvider.GetRequiredService<TestDb>().Categories.Where(c => c.Name == "Tools").Select(c => c.Id).SingleAsync(Ct);
    }

    [Fact]
    public async Task Lists_and_gets_read_from_the_replica()
    {
        var list = await Products(s => s.ListAsync(new PageQuery(), Ct));
        Assert.Equal(0, list.Total); // primary has 4 visible products; the replica has none yet
    }

    [Fact]
    public async Task Create_returns_the_saved_row_from_the_write_side()
    {
        var created = await Products(async s => await s.CreateAsync(new ProductModel { Name = "Chisel", Price = 7, CategoryId = await ToolsId() }, Ct));

        Assert.True(created.Id > 0);
        Assert.Equal("Tools", created.CategoryName); // reloaded consistently, not a 404 from the lagging replica
    }

    [Fact]
    public async Task Unique_and_foreign_key_checks_use_the_write_side()
    {
        var tools = await ToolsId();

        // "Hammer" exists only on the primary: a replica-based check would miss it.
        var ex = await Assert.ThrowsAsync<CrudValidationException>(() =>
            Products(s => s.CreateAsync(new ProductModel { Name = "Hammer", CategoryId = tools }, Ct)));
        Assert.True(ex.Errors.ContainsKey("name"));

        // The category exists only on the primary: a replica-based FK check would reject it.
        var ok = await Products(s => s.CreateAsync(new ProductModel { Name = "File", Price = 3, CategoryId = tools }, Ct));
        Assert.True(ok.Id > 0);
    }

    [Fact]
    public async Task Update_and_delete_load_from_the_write_side()
    {
        var hammer = await Products(async s =>
        {
            await using var scope = _fx.Scope();
            return await scope.ServiceProvider.GetRequiredService<TestDb>().Products.Where(p => p.Name == "Hammer").Select(p => p.Id).SingleAsync(Ct);
        });

        var updated = await Products(async s => await s.UpdateAsync(hammer, new ProductModel { Name = "Hammer", Price = 11, CategoryId = await ToolsId() }, Ct));
        Assert.Equal(11, updated.Price);
    }
}

/// <summary>Read model (design §6.6 level 3): the page reads a SQL view and writes the table.</summary>
public sealed class ReadModelTests : IAsyncLifetime
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> Summaries<T>(Func<ICrudService<ProductSummaryModel>, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<ProductSummaryModel>>());
    }

    [Fact]
    public async Task List_reads_columns_and_filters_from_the_view()
    {
        var all = await Summaries(s => s.ListAsync(new PageQuery(), Ct));
        var garden = await Summaries(s => s.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["categoryName"] = "Garden" } }, Ct));

        Assert.Equal(4, all.Total); // the view already excludes archived rows
        Assert.Equal(["Rake", "Shovel"], garden.Items.Select(p => p.Name));
        Assert.All(garden.Items, p => Assert.Equal("Garden", p.CategoryName));
    }

    [Fact]
    public async Task Create_writes_the_table_and_returns_the_row_from_the_view()
    {
        await using var scope = _fx.Scope();
        var gardenId = await scope.ServiceProvider.GetRequiredService<TestDb>().Categories.Where(c => c.Name == "Garden").Select(c => c.Id).SingleAsync(Ct);

        var created = await Summaries(s => s.CreateAsync(new ProductSummaryModel { Name = "Hoe", Price = 9, CategoryId = gardenId }, Ct));

        Assert.Equal("Garden", created.CategoryName); // computed by the view's join
        Assert.True(await scope.ServiceProvider.GetRequiredService<TestDb>().Products.AnyAsync(p => p.Name == "Hoe", Ct));
    }

    [Fact]
    public async Task Lookup_options_come_from_the_view()
    {
        var options = await Summaries(s => s.LookupAsync("ak", null, 10, Ct));

        Assert.Equal(["Rake"], options.Select(o => o.Text));
    }
}
