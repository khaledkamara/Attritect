---
name: attritect-rules
description: Add business logic to Attritect pages - page events (validate, cancel, change values), handlers for many pages, behaviors, several saves in one transaction, overriding one engine step. Use when a CRUD page needs rules beyond attributes.
---

# Business rules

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

- Field names in `AddError` are the JSON names (camelCase). Messages are translation keys (`attritect-localization`).
- After-events run **after the commit**: a failure is logged and the caller still gets success. Override
  `Phase => EventPhase.InTransaction` when the after-event must roll the change back on failure.
- Services: use constructor injection in the events class.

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

- **No retries.** A deadlock or concurrency conflict fails the unit; retry the whole unit yourself if needed. EF's
  `EnableRetryOnFailure` can't be used with the engine's transactional saves yet.
- **It only sees engine saves made through it.** A transaction your own code opens (`Database.BeginTransaction`) isn't
  detected: after-commit events of engine saves inside it then run **before** your commit, even if you roll back.
  Use `CrudUnitOfWork` for engine saves, or the project's own operation mechanism if it has one.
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
