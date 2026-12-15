---
name: attritect-rules
description: For Attritect for .NET (C#) code only, not the TypeScript, PHP or Python engines. Add business logic to Attritect pages - page events (validate, cancel, change values), handlers for many pages, behaviors, several saves in one transaction, overriding one engine step. Use when a CRUD page needs rules beyond attributes.
license: MIT
compatibility: For projects built on Attritect 0.3 (.NET 10, EF Core). Plain Markdown, usable by any assistant that reads SKILL.md.
---

# Business rules

No Attritect project yet? Don't create one yourself: tell the user that the Attritect project templates, and how to use
them, are described at https://attritect.io/templates.html. For an existing .NET project without Attritect, use the
`attritect-install` skill instead.

Pick the smallest tool that fits. All are found automatically; nothing to register.

| Need | Use |
|---|---|
| A rule for one page (validate, block a delete, set a value) | `CrudPageEvents<TModel>` |
| The same reaction on many pages (log, notify) | `ICrudEventHandler<T>` |
| Wrap whole operations (timing, retries) | `ICrudBehavior<TModel>` |
| Several saves that succeed or fail together | `CrudUnitOfWork` (or the project's own operation mechanism, see `AGENTS.md`) |
| Change one step of the engine (mapping, query, controller) | subclass and override that one method |

## Page events (most rules go here)

Put the class next to the page model.

```csharp
public class PoolEvents : CrudPageEvents<PoolModel>
{
    protected override Task OnValidatingAsync(Validating<PoolModel> e, CancellationToken ct)
    {
        if (e.Model.DefaultCapacity > 40 && e.Model.LengthMeters < 25)
            e.AddError("defaultCapacity", "A short pool can't take more than 40 swimmers.");   // 400, on that field
        return Task.CompletedTask;
    }

    protected override Task OnDeletingAsync(Deleting<PoolModel> e, CancellationToken ct)
    {
        if (e.Model.IsActive) e.Cancel("Deactivate the pool before deleting it.");          // 409
        return Task.CompletedTask;
    }
}
```

| Before (can add errors or cancel) | After |
|---|---|
| `OnListingAsync` (change the query) | `OnListedAsync` |
| `OnViewingAsync` (cancel = 403) | `OnViewedAsync` |
| `OnValidatingAsync` | |
| `OnCreatingAsync` (change the model) | `OnCreatedAsync` |
| `OnUpdatingAsync` (`e.Original` = stored values) | `OnUpdatedAsync` |
| `OnDeletingAsync` | `OnDeletedAsync` |
| `OnRestoringAsync`, `OnPurgingAsync` | `OnRestoredAsync`, `OnPurgedAsync` |

- Field names in `AddError` are the JSON names (camelCase).
- **Messages are translation keys**: write `AddError` and `Cancel` messages in English; the engine translates them
  for the request's language. Pass values as arguments, never by string concatenation:
  `e.AddError("quantity", "Only {0} on hand.", onHand)`, `e.Cancel("Order {0} is shipped.", number)`. Add each
  English message as a key in the translation files (`attritect-localization`). Don't translate them yourself.
- **A value only the rule sets** (a closing date, a computed status): mark the page property `[ServerSet]`, without
  `[Field]` (CRUD018). Callers can't send it; new rows start with the default and updates keep the stored value;
  set it in `OnCreatingAsync` / `OnUpdatingAsync` and the engine saves it.
- After-events run **after the commit**: a failure is logged and the caller still gets success. Override
  `Phase => EventPhase.InTransaction` when the after-event must roll the change back on failure.
- Services: use constructor injection in the events class.

## Reading other pages from a rule

Inject `ICrudReader<TOtherModel>` (namespace `Attritect.Abstractions`, so it works in every architecture, strict
DDD layers included). It reads as the caller: tenant, row rules and restricted fields apply, as in the API.
- `FindAsync(id)` returns null for an unknown row or one the caller can't see: **leave that case alone**, the
  engine's lookup check answers 400 on the field. `GetAsync(id)` throws `CrudNotFoundException` instead (a 404),
  so don't use it for lookups a caller sent.
- `ListAsync(query)` lists, with the same filters as the API (JSON names, as in `?f.unitId=`).
- To write to another page, inject `ICrudService<TOtherModel>` (`Attritect.Core.Services`; the project needs the
  `Attritect.Core` package). In a strict layer (`AGENTS.md`), follow `AGENTS.md` instead.
- A rule across two aggregates (DDD) belongs here, in Application; a rule inside one aggregate belongs in it.

```csharp
public class LeaseEvents(ICrudReader<LeaseModel> leases, ICrudReader<UnitModel> units) : CrudPageEvents<LeaseModel>
{
    protected override async Task OnValidatingAsync(Validating<LeaseModel> e, CancellationToken ct)
    {
        var active = await leases.ListAsync(new PageQuery
        {
            Size = 100,
            Filters = new Dictionary<string, string>          // JSON names, as in ?f.unitId=...
            {
                ["unitId"] = e.Model.UnitId.ToString(CultureInfo.InvariantCulture),
                ["startDate.to"] = e.Model.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
        }, ct);
        if (active.Items.Any(l => !Equals(l.Id, e.Id)))      // e.Id is null on create
            e.AddError("startDate", "The unit already has a lease in this period.");
    }

    protected override async Task OnCreatingAsync(Creating<LeaseModel> e, CancellationToken ct)
    {
        if (e.Model.MonthlyRent is null && await units.FindAsync(e.Model.UnitId, ct) is { } unit)
            e.Model.MonthlyRent = unit.MonthlyRent;          // null: unknown or hidden unit, the lookup check answers
    }
}
```

## Handlers for many pages

```csharp
public class CreatedLog(ILogger<CreatedLog> log) : ICrudEventHandler<ICreated>
{
    public Task HandleAsync(ICreated e, CancellationToken ct)
    {
        log.LogInformation("{Page} {Id} created", e.Page, e.Id);
        return Task.CompletedTask;
    }
}
```

Handle `ICreated`, `IUpdated`, `IDeleted`, `IPageEvent`, or one page's event such as `Created<PoolModel>`.

## Several saves as one

```csharp
await using var unit = unitOfWork.Begin();          // inject CrudUnitOfWork
var order = await orders.CreateAsync(newOrder, ct);  // ICrudService<OrderModel>
await lines.CreateAsync(new LineModel { OrderId = order.Id }, ct);
await unit.CommitAsync(ct);                          // no commit = everything rolled back
```

What `CrudUnitOfWork` does **not** do:

- **No retries of its own.** With `EnableRetryOnFailure`, single engine operations are retried, but a unit isn't:
  run it inside `db.Database.CreateExecutionStrategy().ExecuteAsync(...)` (see the rules guide).
- A transaction your own code opens is respected: after-commit handlers of engine saves inside it wait for your
  commit and never run on rollback. Prefer `CrudUnitOfWork` for engine-only work, or the project's own mechanism.
- **No after-commit hook for your own work** (e-mails, messages): put that in an after-event (`OnCreatedAsync`...) or
  in the project's mechanism.

## Override one engine step

Every engine class is unsealed and every member virtual. Subclass, override the one method, call `base`:

```csharp
public class PoolService(CrudServiceContext<PoolModel, Pool> context) : CrudService<PoolModel, Pool>(context)
{
    protected override Task MapToEntityAsync(PoolModel model, Pool entity, bool isNew, CancellationToken ct)
    {
        model.Name = model.Name.Trim();
        return base.MapToEntityAsync(model, entity, isNew, ct);
    }
}
```

The same works for `CrudController<TModel>`, `PageMapper<,>`, `CrudQueryBuilder<,>` and `PageReader<,>`. This needs
`Attritect.Core` in the project. Prefer page events: override only when no event fits.

## Don't

- Don't write a custom controller or service just to add a rule.
- Don't throw exceptions for validation: use `e.AddError` (400) or `e.Cancel` (409).
- Don't call `SaveChanges` yourself inside events; the engine owns the save and the transaction.
