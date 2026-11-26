using System.ComponentModel.DataAnnotations;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

// ----------------------------------------------------------------- a rich aggregate: no public setters

public record AccountClosed(int AccountId, string Owner);

public class Account
{
    private Account() { }   // for EF

    public int Id { get; private set; }
    public string Owner { get; private set; } = "";
    public decimal Limit { get; private set; }
    public List<object> DomainEvents { get; } = [];

    public static Account Open(string owner, decimal limit)
    {
        var account = new Account { Owner = owner.Trim() };
        account.ChangeLimit(limit);
        return account;
    }

    public void Rename(string owner) => Owner = owner.Trim();

    public void ChangeLimit(decimal limit) =>
        Limit = limit < 0 ? throw new InvalidOperationException("A limit can't be negative.") : limit;

    public void Close()
    {
        if (Limit > 1000) throw new InvalidOperationException("Lower the limit before closing.");
        DomainEvents.Add(new AccountClosed(Id, Owner));
    }
}

[CrudPage("accounts", Entity = typeof(Account))]
public class AccountModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Owner { get; set; } = "";

    [Grid, Field]
    public decimal Limit { get; set; }
}

/// <summary>The engine calls the aggregate's own methods instead of setting properties.</summary>
public class AccountAdapter(EventLog log) : ICrudDomainAdapter<AccountModel, Account>
{
    public Task<Account> CreateAsync(AccountModel model, CancellationToken cancellationToken) =>
        Task.FromResult(Account.Open(model.Owner, model.Limit));

    public Task UpdateAsync(AccountModel model, Account entity, CancellationToken cancellationToken)
    {
        entity.Rename(model.Owner);
        entity.ChangeLimit(model.Limit);
        return Task.CompletedTask;
    }

    public Task DeletingAsync(Account entity, CancellationToken cancellationToken)
    {
        entity.Close();
        log.Add($"closing {entity.Owner}");
        return Task.CompletedTask;
    }
}

public class AccountClosedHandler(EventLog log) : ICrudEventHandler<AccountClosed>
{
    public Task HandleAsync(AccountClosed e, CancellationToken cancellationToken)
    {
        log.Add($"closed {e.Owner}");
        return Task.CompletedTask;
    }
}

// ----------------------------------------------------------------- tests

public sealed class DomainAdapterTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> Accounts<T>(Func<ICrudService<AccountModel>, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<AccountModel>>());
    }

    private EventLog Log => _fx.Services.GetRequiredService<EventLog>();

    [Fact]
    public async Task Creates_and_updates_go_through_the_domain_methods()
    {
        var created = await Accounts(s => s.CreateAsync(new AccountModel { Owner = "  Amal ", Limit = 500 }, Ct));
        Assert.Equal(("Amal", 500m), (created.Owner, created.Limit));   // Open() trimmed the name

        var updated = await Accounts(s => s.UpdateAsync(created.Id, new AccountModel { Id = created.Id, Owner = "Amal B. ", Limit = 800 }, Ct));
        Assert.Equal(("Amal B.", 800m), (updated.Owner, updated.Limit));

        // The aggregate's own rule holds: the engine never set Limit directly.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Accounts(s => s.UpdateAsync(created.Id, new AccountModel { Id = created.Id, Owner = "Amal", Limit = -1 }, Ct)));
        await using var scope = _fx.Scope();
        Assert.Equal(800m, (await scope.ServiceProvider.GetRequiredService<TestDb>().Accounts.SingleAsync(a => a.Id == created.Id, Ct)).Limit);
    }

    [Fact]
    public async Task Deletes_run_the_domain_method_and_dispatch_its_events()
    {
        var small = await Accounts(s => s.CreateAsync(new AccountModel { Owner = "Basel", Limit = 100 }, Ct));
        await Accounts(async s => { await s.DeleteAsync(small.Id, Ct); return 0; });
        Assert.Contains("closing Basel", Log.Snapshot());
        Assert.Contains("closed Basel", Log.Snapshot());   // the domain event reached its handler

        var big = await Accounts(s => s.CreateAsync(new AccountModel { Owner = "Dana", Limit = 5000 }, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Accounts(async s => { await s.DeleteAsync(big.Id, Ct); return 0; }));
        await using var scope = _fx.Scope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<TestDb>().Accounts.AnyAsync(a => a.Id == big.Id, Ct));
    }
}
