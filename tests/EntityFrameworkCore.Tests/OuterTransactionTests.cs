using Attritect.Abstractions;
using Attritect.Core.Services;
using Attritect.Core.Store;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>
/// After the "kept" ticket is created (after commit), saves a region: a handler that writes once the change is final.
/// Found automatically like any handler; it ignores every other ticket, so other tests aren't affected.
/// </summary>
public sealed class RegionWritingHandler(TestDb db) : ICrudEventHandler<Created<TicketModel>>
{
    public async Task HandleAsync(Created<TicketModel> e, CancellationToken cancellationToken)
    {
        if (e.Model.Title != "kept") return;
        db.Regions.Add(new Region { Code = $"T{e.Model.Id}" });
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// The app opens its own EF Core transaction and engine saves run inside it: after-commit handlers must wait for that
/// transaction to commit, and never run if it rolls back.
/// </summary>
public sealed class OuterTransactionTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private int AuditCreated() =>
        _fx.Services.GetRequiredService<EventLog>().Snapshot().Count(e => e.StartsWith("audit created tickets", StringComparison.Ordinal));

    private async Task<int> Regions(string code)
    {
        await using var scope = _fx.Scope();
        return await scope.ServiceProvider.GetRequiredService<TestDb>().Regions.CountAsync(r => r.Code == code, Ct);
    }

    [Fact]
    public async Task A_rolled_back_outer_transaction_runs_no_after_commit_handler()
    {
        await using (var scope = _fx.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TestDb>();
            await using var outer = await db.Database.BeginTransactionAsync(Ct);
            await scope.ServiceProvider.GetRequiredService<ICrudService<TicketModel>>().CreateAsync(new TicketModel { Title = "rolled back", Priority = 1 }, Ct);
            await outer.RollbackAsync(Ct);
        }

        Assert.Equal(0, AuditCreated());
    }

    [Fact]
    public async Task After_commit_handlers_wait_for_the_outer_commit_and_may_write()
    {
        int id;
        await using (var scope = _fx.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TestDb>();
            await using var outer = await db.Database.BeginTransactionAsync(Ct);
            id = (await scope.ServiceProvider.GetRequiredService<ICrudService<TicketModel>>().CreateAsync(new TicketModel { Title = "kept", Priority = 1 }, Ct)).Id;
            Assert.Equal(0, AuditCreated());              // not yet: the app hasn't committed

            await outer.CommitAsync(Ct);
            Assert.Equal(1, AuditCreated());              // now, once
        }

        Assert.Equal(1, await Regions($"T{id}"));        // the handler's own save went through after the commit
    }

    [Fact]
    public async Task A_unit_of_work_inside_an_outer_transaction_waits_for_it_too()
    {
        await using (var scope = _fx.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TestDb>();
            await using var outer = await db.Database.BeginTransactionAsync(Ct);
            await using (var unit = scope.ServiceProvider.GetRequiredService<CrudUnitOfWork>().Begin())
            {
                await scope.ServiceProvider.GetRequiredService<ICrudService<TicketModel>>().CreateAsync(new TicketModel { Title = "in unit", Priority = 1 }, Ct);
                await unit.CommitAsync(Ct);
            }

            Assert.Equal(0, AuditCreated());              // the unit committed, but the app's transaction hasn't
            await outer.RollbackAsync(Ct);
        }

        Assert.Equal(0, AuditCreated());
    }
}
