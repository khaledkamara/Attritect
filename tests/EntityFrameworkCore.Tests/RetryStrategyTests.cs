using Attritect.Abstractions;
using Attritect.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>A failure a retrying strategy treats as transient.</summary>
public sealed class TransientFailure : Exception
{
    public TransientFailure() : base("transient") { }
    public TransientFailure(string message) : base(message) { }
    public TransientFailure(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Like SqlServerRetryingExecutionStrategy (EnableRetryOnFailure): retries, so it refuses user transactions outside it.</summary>
public sealed class TestRetryingStrategy(ExecutionStrategyDependencies dependencies) : ExecutionStrategy(dependencies, 3, TimeSpan.FromMilliseconds(1))
{
    protected override bool ShouldRetryOn(Exception exception) => exception is TransientFailure || exception?.InnerException is TransientFailure;
}

/// <summary>Fails the next N saves with a transient error.</summary>
public sealed class FailingSaves : SaveChangesInterceptor
{
    public int Remaining { get; set; }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (Remaining > 0)
        {
            Remaining--;
            throw new TransientFailure();
        }
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

/// <summary>A retrying execution strategy (EnableRetryOnFailure) works with the engine's transactional saves.</summary>
public sealed class RetryStrategyTests : IAsyncDisposable
{
    private readonly FailingSaves _failing = new();
    private readonly EngineFixture _fx;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RetryStrategyTests() =>
        // Tickets have an in-transaction handler (TransactionalCheck), so their saves open a transaction.
        _fx = new EngineFixture(
            sqlite: x => x.ExecutionStrategy(d => new TestRetryingStrategy(d)),
            dbOptions: o => o.AddInterceptors(_failing));

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> Tickets<T>(Func<ICrudService<TicketModel>, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<TicketModel>>());
    }

    private async Task<string[]> Titles()
    {
        await using var scope = _fx.Scope();
        return await scope.ServiceProvider.GetRequiredService<TestDb>().Tickets.Select(t => t.Title).ToArrayAsync(Ct);
    }

    [Fact]
    public async Task Transactional_saves_work_under_a_retrying_strategy()
    {
        var created = await Tickets(s => s.CreateAsync(new TicketModel { Title = "with retries", Priority = 1 }, Ct));
        Assert.True(created.Id > 0);
    }

    [Fact]
    public async Task A_transient_failure_is_retried_once_without_duplicates()
    {
        _failing.Remaining = 1;
        await Tickets(s => s.CreateAsync(new TicketModel { Title = "retried", Priority = 1 }, Ct));
        Assert.Single(await Titles(), t => t == "retried");
    }

    [Fact]
    public async Task A_retried_update_keeps_its_changes()
    {
        var created = await Tickets(s => s.CreateAsync(new TicketModel { Title = "before", Priority = 1 }, Ct));
        _failing.Remaining = 1;
        var updated = await Tickets(s => s.UpdateAsync(created.Id, new TicketModel { Id = created.Id, Title = "after", Priority = 1 }, Ct));

        Assert.Equal("after", updated.Title);
        Assert.Contains("after", await Titles());
        Assert.DoesNotContain("before", await Titles());
    }
}
