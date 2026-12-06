using Attritect.Abstractions;
using Attritect.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

public sealed class EventsAndBehaviorsTests : IAsyncLifetime
{
    private EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private EventLog Log => _fx.Services.GetRequiredService<EventLog>();

    private async Task<T> Tickets<T>(Func<ICrudService<TicketModel>, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<TicketModel>>());
    }

    private Task<TicketModel> Create(string title, int priority = 1, string? status = null) =>
        Tickets(s => s.CreateAsync(new TicketModel { Title = title, Priority = priority, Status = status }, Ct));

    private async Task<int> CountRows(string title)
    {
        await using var scope = _fx.Scope();
        return await scope.ServiceProvider.GetRequiredService<TestDb>().Tickets.CountAsync(t => t.Title == title, Ct);
    }

    // ------------------------------------------------------------ page events (CrudPageEvents)

    [Fact]
    public async Task Creating_can_change_the_model_and_handlers_run_in_order()
    {
        var created = await Create("first");

        Assert.Equal("new", created.Status); // set by OnCreatingAsync
        var log = Log.Snapshot();
        Assert.True(Array.IndexOf(log, "early creating") < Array.IndexOf(log, "creating")); // Order -1 before 0
    }

    [Fact]
    public async Task Creating_can_cancel_with_409()
    {
        await Assert.ThrowsAsync<CrudConflictException>(() => Create("veto"));
        Assert.Equal(0, await CountRows("veto"));
    }

    [Fact]
    public async Task Validating_adds_field_errors_with_400()
    {
        var ex = await Assert.ThrowsAsync<CrudValidationException>(() => Create("bad"));
        Assert.Equal("No bad titles.", ex.Errors["title"][0]);
    }

    [Fact]
    public async Task Updating_sees_the_original_values()
    {
        var created = await Create("before");
        await Tickets(s => s.UpdateAsync(created.Id, new TicketModel { Title = "after", Priority = 1 }, Ct));

        Assert.Contains("updating before->after", Log.Snapshot());
    }

    [Fact]
    public async Task Deleting_can_veto()
    {
        var locked = await Create("locked one", status: "locked");

        await Assert.ThrowsAsync<CrudConflictException>(() => Tickets(async s => { await s.DeleteAsync(locked.Id, Ct); return 0; }));
        Assert.Equal(1, await CountRows("locked one"));
    }

    [Fact]
    public async Task Listing_adds_model_filters_applied_in_SQL()
    {
        await Create("visible", priority: 1);
        await Create("secret", priority: 9);

        var list = await Tickets(s => s.ListAsync(new PageQuery(), Ct));

        Assert.Contains(list.Items, t => t.Title == "visible");
        Assert.DoesNotContain(list.Items, t => t.Title == "secret");
        Assert.Equal(list.Items.Count, list.Total); // the count respects the handler filter too
    }

    [Fact]
    public async Task Listing_can_accept_its_own_filter_key()
    {
        await Create("calm", priority: 1);
        await Create("hot", priority: 6);

        var list = await Tickets(s => s.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["urgent"] = "true" } }, Ct));

        Assert.Equal(["hot"], list.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Viewing_cancel_is_403()
    {
        var created = await Create("private");
        Log.DenyViews = true;

        await Assert.ThrowsAsync<CrudForbiddenException>(() => Tickets(s => s.GetAsync(created.Id, Ct)));
    }

    [Fact]
    public void Only_overridden_page_events_are_registered()
    {
        var isService = _fx.Services.GetRequiredService<IServiceProviderIsService>();

        Assert.True(isService.IsService(typeof(ICrudEventHandler<Creating<TicketModel>>)));
        Assert.False(isService.IsService(typeof(ICrudEventHandler<Viewed<TicketModel>>)));   // not overridden: costs nothing
        Assert.False(isService.IsService(typeof(ICrudEventHandler<Listed<TicketModel>>)));
    }

    // ------------------------------------------------------------ cross-page, phases, custom, domain

    [Fact]
    public async Task One_handler_covers_every_page()
    {
        var ticket = await Create("audited");
        await using (var scope = _fx.Scope())
        {
            var categories = scope.ServiceProvider.GetRequiredService<ICrudService<CategoryModel>>();
            await categories.CreateAsync(new CategoryModel { Name = "Audited category" }, Ct);
        }

        var log = Log.Snapshot();
        Assert.Contains($"audit created tickets {ticket.Id}", log);
        Assert.Contains(log, e => e.StartsWith("audit created categories ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task In_transaction_handler_failure_rolls_the_save_back()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Create("rollback"));
        Assert.Equal(0, await CountRows("rollback"));
    }

    [Fact]
    public async Task After_commit_handler_failure_is_logged_and_the_save_stays()
    {
        var created = await Create("boom");

        Assert.True(created.Id > 0);
        Assert.Equal(1, await CountRows("boom"));
    }

    [Fact]
    public async Task After_commit_failure_can_be_returned_by_option()
    {
        await _fx.DisposeAsync();
        _fx = new EngineFixture(o => o.ThrowOnAfterCommitFailure = true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create("boom"));
        Assert.Equal(1, await CountRows("boom")); // still saved: it failed after commit
    }

    [Fact]
    public async Task Domain_events_are_dispatched_after_save_by_convention()
    {
        var created = await Create("old title");
        await Tickets(s => s.UpdateAsync(created.Id, new TicketModel { Title = "new title", Priority = 1 }, Ct));

        Assert.Contains("domain title old title->new title", Log.Snapshot());
    }

    [Fact]
    public async Task Custom_events_are_published_to_their_handlers()
    {
        await using var scope = _fx.Scope();
        var publisher = scope.ServiceProvider.GetRequiredService<ICrudEventPublisher>();

        await publisher.PublishAsync(new TicketEscalated(42), Ct);

        Assert.Contains("escalated 42", Log.Snapshot());
        Assert.True(publisher.HasHandlers(typeof(TicketEscalated)));
    }

    // ------------------------------------------------------------ behaviors

    [Fact]
    public async Task Behaviors_wrap_in_order_and_can_change_input()
    {
        var created = await Create("   padded   ");

        Assert.Equal("padded", created.Title);
        var log = Log.Snapshot().Where(e => e.Contains("before", StringComparison.Ordinal) || e.Contains("after", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["timing before TicketModel", "trim before", "trim after", "timing after TicketModel"], log);
    }

    [Fact]
    public async Task Generic_behavior_applies_to_every_page()
    {
        await using var scope = _fx.Scope();
        await scope.ServiceProvider.GetRequiredService<ICrudService<CategoryModel>>()
            .CreateAsync(new CategoryModel { Name = "Behaved" }, Ct);

        Assert.Contains("timing before CategoryModel", Log.Snapshot());
    }
}
