using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;
using ArchitectureEngine.Core.Store;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

public sealed class UnitOfWorkTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private EventLog Log => _fx.Services.GetRequiredService<EventLog>();

    private int AuditCreated() => Log.Snapshot().Count(e => e.StartsWith("audit created tickets", StringComparison.Ordinal));

    private async Task<int> CountRows(params string[] titles)
    {
        await using var scope = _fx.Scope();
        return await scope.ServiceProvider.GetRequiredService<TestDb>().Tickets.CountAsync(t => titles.Contains(t.Title), Ct);
    }

    [Fact]
    public async Task Without_commit_nothing_is_kept_and_after_commit_handlers_never_run()
    {
        await using (var scope = _fx.Scope())
        {
            var tickets = scope.ServiceProvider.GetRequiredService<ICrudService<TicketModel>>();
            await using var unit = scope.ServiceProvider.GetRequiredService<CrudUnitOfWork>().Begin();
            await tickets.CreateAsync(new TicketModel { Title = "draft 1", Priority = 1 }, Ct);
            await tickets.CreateAsync(new TicketModel { Title = "draft 2", Priority = 1 }, Ct);

            // Inside the unit the rows exist (later rows can refer to earlier ones)...
            Assert.Equal(2, (await tickets.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["title"] = "draft" } }, Ct)).Total);
        }

        // ...but leaving without a commit rolls them back.
        Assert.Equal(0, await CountRows("draft 1", "draft 2"));
        Assert.Equal(0, AuditCreated());
    }

    [Fact]
    public async Task Commit_keeps_everything_then_runs_after_commit_handlers()
    {
        await using (var scope = _fx.Scope())
        {
            var tickets = scope.ServiceProvider.GetRequiredService<ICrudService<TicketModel>>();
            await using var unit = scope.ServiceProvider.GetRequiredService<CrudUnitOfWork>().Begin();
            await tickets.CreateAsync(new TicketModel { Title = "kept 1", Priority = 1 }, Ct);

            // A failing row doesn't spoil the unit: the caller decides.
            await Assert.ThrowsAsync<CrudValidationException>(() => tickets.CreateAsync(new TicketModel { Title = "bad", Priority = 1 }, Ct));
            await tickets.CreateAsync(new TicketModel { Title = "kept 2", Priority = 1 }, Ct);
            Assert.Equal(0, AuditCreated());   // held until the commit

            await unit.CommitAsync(Ct);
            Assert.Equal(2, AuditCreated());
            Assert.False(scope.ServiceProvider.GetRequiredService<CrudUnitOfWork>().IsActive);
        }

        Assert.Equal(2, await CountRows("kept 1", "kept 2"));
    }

    [Fact]
    public async Task Only_one_unit_at_a_time()
    {
        await using var scope = _fx.Scope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<CrudUnitOfWork>();
        await using var unit = unitOfWork.Begin();
        Assert.Throws<InvalidOperationException>(() => unitOfWork.Begin());
    }

    [Fact]
    public async Task FindKey_returns_the_key_of_the_row_with_a_unique_value()
    {
        await using var scope = _fx.Scope();
        var products = scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>();
        var hammer = (await products.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["name"] = "Hammer" } }, Ct)).Items.Single();

        Assert.Equal(hammer.Id, await products.FindKeyAsync("name", "Hammer", Ct));
        Assert.Null(await products.FindKeyAsync("name", "Nope", Ct));
        Assert.Null(await products.FindKeyAsync("name", "", Ct));
        Assert.Null(await products.FindKeyAsync("name", "Hidden", Ct));   // filtered out of the page ([Filter])
        await Assert.ThrowsAsync<CrudValidationException>(() => products.FindKeyAsync("price", "10", Ct));
    }
}
