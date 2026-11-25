# Rules: events, behaviors and overrides

Three ways to add logic, from most to least common. All are found automatically.

## 1. Page events: `CrudPageEvents<TModel>`

One class per page with the moments you need; override only those (the rest cost nothing).

```csharp
public class CityEvents : CrudPageEvents<CityModel>
{
    protected override Task OnValidatingAsync(Validating<CityModel> e, CancellationToken ct)
    {
        if (e.Model.Population < 0) e.AddError("population", "Population can't be negative.");   // → 400
        return Task.CompletedTask;
    }

    protected override Task OnDeletingAsync(Deleting<CityModel> e, CancellationToken ct)
    {
        if (e.Model.IsCapital) e.Cancel("Capital cities can't be deleted.");                     // → 409
        return Task.CompletedTask;
    }
}
```

| Before (can add errors or cancel) | After |
|---|---|
| `OnListingAsync` (change the query, add model filters) | `OnListedAsync` |
| `OnViewingAsync` (cancel → 403) | `OnViewedAsync` |
| `OnValidatingAsync` | |
| `OnCreatingAsync` (change the model) | `OnCreatedAsync` |
| `OnUpdatingAsync` (`e.Original` holds the stored values) | `OnUpdatedAsync` |
| `OnDeletingAsync` | `OnDeletedAsync` |
| `OnRestoringAsync`, `OnPurgingAsync` (soft-delete pages) | `OnRestoredAsync`, `OnPurgedAsync` |

**After-events run after the commit** by default: a failure there is logged and the caller still gets success
(`o.ThrowOnAfterCommitFailure = true` to fail instead). Override `Phase => EventPhase.InTransaction` to run inside
the save's transaction, where a failure rolls the change back.

## 2. Handlers for many pages: `ICrudEventHandler<T>`

```csharp
public class AuditLog(ILogger<AuditLog> log) : ICrudEventHandler<ICreated>
{
    public Task HandleAsync(ICreated e, CancellationToken ct)
    {
        log.LogInformation("{Page} {Id} created", e.Page, e.Id);
        return Task.CompletedTask;
    }
}
```

Handle an interface (`ICreated`, `IUpdated`, `IDeleted`, `IPageEvent`, ...) for every page, or one page's event
(`Created<CityModel>`). Your own events work too: publish them with `ICrudEventPublisher`. **Domain events**: an
entity with a `DomainEvents` collection has them dispatched after the save (or in its transaction). Implement
`ICrudEventHandlerSettings` for `Order` and `Phase`.

## 3. Behaviors: wrap whole operations

```csharp
public class TimingBehavior<TModel>(ILogger<TimingBehavior<TModel>> log) : ICrudBehavior<TModel> where TModel : class
{
    public async Task<TModel> CreateAsync(TModel model, Func<TModel, CancellationToken, Task<TModel>> next, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await next(model, ct);
        log.LogInformation("Created in {Ms} ms", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }
}
```

A generic class covers every page; `ICrudBehavior<CityModel>` covers one. Wrap only what you need: list, get,
create, update, delete, create-with-key, the deleted list, restore, purge. Lower `Order` wraps outermost.

## Several saves as one: `CrudUnitOfWork`

```csharp
await using var unit = unitOfWork.Begin();          // CrudUnitOfWork, scoped
var order = await orders.CreateAsync(newOrder, ct);
await lines.CreateAsync(new LineModel { OrderId = order.Id, ... }, ct);
await unit.CommitAsync(ct);                          // or leave without it: everything is rolled back
```

While a unit is active, every save joins one transaction (per database), in-transaction handlers run as usual,
and **after-commit handlers wait** until `CommitAsync`. Without a commit they never run. A failing save throws as
usual and the unit stays usable, so the caller decides whether to go on. The pro import uses it: a check is the import,
rolled back.

## Overriding one method

Every engine class is non-sealed and every public/protected member is virtual. Subclass and override **one step**;
the rest keeps working. Subclasses are found automatically.

```csharp
public class NationalityService(CrudServiceContext<NationalityModel, Nationality> context)
    : CrudService<NationalityModel, Nationality>(context)
{
    protected override Task MapToEntityAsync(NationalityModel model, Nationality entity, bool isNew, CancellationToken ct)
    {
        model.Name = string.Join(' ', model.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries));   // tidy spaces
        return base.MapToEntityAsync(model, entity, isNew, ct);
    }
}
```

The same works for `CrudController<TModel>`, `PageMapper<,>`, `CrudQueryBuilder<,>`, `PageReader<,>` and every
provider and option class. App-wide bases: `o.UseServiceBase(typeof(AppCrudService<,>))`,
`AddHttpApi(o => o.UseControllerBase(typeof(AppCrudController<>)))`.

## Strict or pragmatic

- **Strict**: your Application layer references only `Abstractions`, so it uses events, handlers and behaviors.
- **Pragmatic**: it also references `Core`, so it can subclass services and mappers.

Both are supported; the examples' architecture tests show how to enforce either.
