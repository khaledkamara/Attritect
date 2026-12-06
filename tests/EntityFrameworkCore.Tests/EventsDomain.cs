using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;
using Attritect.Core.Mapping;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>Records what handlers and behaviors did, in order. Singleton in the fixture.</summary>
public sealed class EventLog
{
    public ConcurrentQueue<string> Entries { get; } = new();
    public bool DenyViews { get; set; }
    public void Add(string entry) => Entries.Enqueue(entry);
    public string[] Snapshot() => [.. Entries];
}

// ----------------------------------------------------------------- domain

public record TicketTitleChanged(int TicketId, string OldTitle, string NewTitle);

public class Ticket
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string? Status { get; set; }
    public int Priority { get; set; }

    /// <summary>Domain events by convention (no engine reference).</summary>
    public List<object> DomainEvents { get; } = [];
    public void ClearDomainEvents() => DomainEvents.Clear();
}

[CrudPage("tickets", Entity = typeof(Ticket))]
public class TicketModel
{
    public int Id { get; set; }

    [Grid, Search(Op.Contains), Field, Required]
    public string Title { get; set; } = "";

    [Grid, Field]
    public string? Status { get; set; }

    [Grid, Field]
    public int Priority { get; set; }
}

/// <summary>Raises a domain event when the title changes (as a domain method would).</summary>
public class TicketMapper : PageMapper<TicketModel, Ticket>
{
    public override async Task MapToEntityAsync(TicketModel model, Ticket entity, bool isNew, CancellationToken cancellationToken)
    {
        var old = entity.Title;
        await base.MapToEntityAsync(model, entity, isNew, cancellationToken);
        if (!isNew && old != entity.Title)
            entity.DomainEvents.Add(new TicketTitleChanged(entity.Id, old, entity.Title));
    }
}

// ----------------------------------------------------------------- page events (only some overridden)

public class TicketEvents(EventLog log) : CrudPageEvents<TicketModel>
{
    protected override Task OnListingAsync(Listing<TicketModel> e, CancellationToken cancellationToken)
    {
        e.AddFilter(m => m.Priority < 9); // filter on the page model, applied in SQL
        if (e.Query.Filters.TryGetValue("urgent", out var urgent))
        {
            e.AcceptFilter("urgent"); // a key this handler reads itself: the engine must not reject it
            if (urgent == "true") e.AddFilter(m => m.Priority >= 5);
        }

        return Task.CompletedTask;
    }

    protected override Task OnViewingAsync(Viewing<TicketModel> e, CancellationToken cancellationToken)
    {
        if (log.DenyViews) e.Cancel("Viewing is closed.");
        return Task.CompletedTask;
    }

    protected override Task OnValidatingAsync(Validating<TicketModel> e, CancellationToken cancellationToken)
    {
        if (e.Model.Title == "bad") e.AddError("title", "No bad titles.");
        return Task.CompletedTask;
    }

    protected override Task OnCreatingAsync(Creating<TicketModel> e, CancellationToken cancellationToken)
    {
        if (e.Model.Title == "veto") e.Cancel("Vetoed.");
        e.Model.Status ??= "new"; // handlers may change the model
        log.Add("creating");
        return Task.CompletedTask;
    }

    protected override Task OnUpdatingAsync(Updating<TicketModel> e, CancellationToken cancellationToken)
    {
        log.Add($"updating {e.Original.Title}->{e.Model.Title}");
        return Task.CompletedTask;
    }

    protected override Task OnDeletingAsync(Deleting<TicketModel> e, CancellationToken cancellationToken)
    {
        if (e.Model.Status == "locked") e.Cancel("Locked tickets can't be deleted.");
        return Task.CompletedTask;
    }
}

/// <summary>Runs before TicketEvents' Creating (lower order).</summary>
public class EarlyCreating(EventLog log) : ICrudEventHandler<Creating<TicketModel>>, ICrudEventHandlerSettings
{
    public int Order => -1;
    public Task HandleAsync(Creating<TicketModel> e, CancellationToken cancellationToken)
    {
        log.Add("early creating");
        return Task.CompletedTask;
    }
}

// ----------------------------------------------------------------- cross-page, transaction, custom, domain

/// <summary>One handler for every page.</summary>
public class AuditHandler(EventLog log) : ICrudEventHandler<ICreated>, ICrudEventHandler<IDeleted>
{
    public Task HandleAsync(ICreated e, CancellationToken cancellationToken)
    {
        log.Add($"audit created {e.Page} {e.Id}");
        return Task.CompletedTask;
    }

    public Task HandleAsync(IDeleted e, CancellationToken cancellationToken)
    {
        log.Add($"audit deleted {e.Page} {e.Id}");
        return Task.CompletedTask;
    }
}

/// <summary>Inside the transaction: failing rolls the save back.</summary>
public class TransactionalCheck : ICrudEventHandler<Created<TicketModel>>, ICrudEventHandlerSettings
{
    public EventPhase Phase => EventPhase.InTransaction;
    public Task HandleAsync(Created<TicketModel> e, CancellationToken cancellationToken) =>
        e.Model.Title == "rollback" ? throw new InvalidOperationException("rejected in transaction") : Task.CompletedTask;
}

/// <summary>After commit: failing is logged, the save stays.</summary>
public class FlakyNotifier : ICrudEventHandler<Created<TicketModel>>
{
    public Task HandleAsync(Created<TicketModel> e, CancellationToken cancellationToken) =>
        e.Model.Title == "boom" ? throw new InvalidOperationException("mail server down") : Task.CompletedTask;
}

public class TitleChangedHandler(EventLog log) : ICrudEventHandler<TicketTitleChanged>
{
    public Task HandleAsync(TicketTitleChanged e, CancellationToken cancellationToken)
    {
        log.Add($"domain title {e.OldTitle}->{e.NewTitle}");
        return Task.CompletedTask;
    }
}

public record TicketEscalated(int TicketId) : ICrudEvent;

public class EscalationHandler(EventLog log) : ICrudEventHandler<TicketEscalated>
{
    public Task HandleAsync(TicketEscalated e, CancellationToken cancellationToken)
    {
        log.Add($"escalated {e.TicketId}");
        return Task.CompletedTask;
    }
}

// ----------------------------------------------------------------- behaviors

/// <summary>Page behavior: trims titles before create, logs around it.</summary>
public class TrimTitleBehavior(EventLog log) : ICrudBehavior<TicketModel>
{
    public int Order => 1;

    public async Task<TicketModel> CreateAsync(TicketModel model, Func<TicketModel, CancellationToken, Task<TicketModel>> next, CancellationToken cancellationToken)
    {
        log.Add("trim before");
        model.Title = model.Title.Trim();
        var result = await next(model, cancellationToken);
        log.Add("trim after");
        return result;
    }
}

/// <summary>Generic behavior for every page (outermost: lower order).</summary>
public class TimingBehavior<TModel>(EventLog log) : ICrudBehavior<TModel> where TModel : class
{
    public int Order => 0;

    public async Task<TModel> CreateAsync(TModel model, Func<TModel, CancellationToken, Task<TModel>> next, CancellationToken cancellationToken)
    {
        log.Add($"timing before {typeof(TModel).Name}");
        var result = await next(model, cancellationToken);
        log.Add($"timing after {typeof(TModel).Name}");
        return result;
    }
}

public static class EventsRegistration
{
    public static IServiceCollection AddEventLog(this IServiceCollection services) => services.AddSingleton<EventLog>();
}
