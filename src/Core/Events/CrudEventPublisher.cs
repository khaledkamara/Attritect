using System.Collections.Concurrent;
using System.Linq.Expressions;
using ArchitectureEngine.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArchitectureEngine.Core.Events;

/// <summary>
/// Knows, per event type, which handler service types are registered, and caches a fast invoker for each.
/// Singleton. An event type with no handlers is answered from the cache, so unused events cost nothing.
/// </summary>
public class CrudEventCatalog(IServiceProviderIsService isService)
{
    private readonly ConcurrentDictionary<Type, Type[]> _handlerTypes = new();
    private readonly ConcurrentDictionary<Type, Func<object, object, CancellationToken, Task>> _invokers = new();

    /// <summary>The registered <c>ICrudEventHandler&lt;X&gt;</c> service types that receive <paramref name="eventType"/>.</summary>
    public virtual IReadOnlyList<Type> HandlerServiceTypes(Type eventType) =>
        _handlerTypes.GetOrAdd(eventType, t => DispatchTypes(t)
            .Select(x => typeof(ICrudEventHandler<>).MakeGenericType(x))
            .Where(isService.IsService)
            .ToArray());

    /// <summary>
    /// The types an event is dispatched as: its own type, its base classes and its interfaces. So a handler of
    /// <see cref="ICreated"/> receives <c>Created&lt;AnyModel&gt;</c>.
    /// </summary>
    protected virtual IEnumerable<Type> DispatchTypes(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        for (var t = eventType; t is not null && t != typeof(object); t = t.BaseType)
            yield return t;
        foreach (var i in eventType.GetInterfaces())
            yield return i;
    }

    /// <summary>A compiled <c>(handler, event, ct) =&gt; handler.HandleAsync(event, ct)</c> for one handler service type.</summary>
    public virtual Func<object, object, CancellationToken, Task> Invoker(Type handlerServiceType) =>
        _invokers.GetOrAdd(handlerServiceType, static serviceType =>
        {
            var eventType = serviceType.GetGenericArguments()[0];
            var handler = Expression.Parameter(typeof(object), "h");
            var e = Expression.Parameter(typeof(object), "e");
            var ct = Expression.Parameter(typeof(CancellationToken), "ct");
            var call = Expression.Call(Expression.Convert(handler, serviceType),
                serviceType.GetMethod(nameof(ICrudEventHandler<object>.HandleAsync))!, Expression.Convert(e, eventType), ct);
            return Expression.Lambda<Func<object, object, CancellationToken, Task>>(call, handler, e, ct).Compile();
        });
}

/// <summary>
/// Runs event handlers in order (<see cref="ICrudEventHandlerSettings.Order"/>, then type name). Scoped.
/// After-commit failures are logged instead of failing the request, unless
/// <see cref="CrudEngineOptions.ThrowOnAfterCommitFailure"/> is set.
/// </summary>
public class CrudEventPublisher(IServiceProvider services, CrudEventCatalog catalog, CrudEngineOptions options, ILogger<CrudEventPublisher> logger)
    : ICrudEventPublisher
{
    /// <inheritdoc />
    public virtual bool HasHandlers(Type eventType, EventPhase? phase = null)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        if (catalog.HandlerServiceTypes(eventType).Count == 0)
            return false;
        return phase is null || ResolveHandlers(eventType).Any(h => PhaseOf(h.Instance) == phase);
    }

    /// <inheritdoc />
    public virtual Task PublishAsync(object e, CancellationToken cancellationToken) =>
        PublishAsync(e, phase: null, tolerateFailures: false, cancellationToken);

    /// <summary>
    /// Runs the handlers of <paramref name="e"/>. <paramref name="phase"/> null runs all of them; otherwise only
    /// handlers in that phase. With <paramref name="tolerateFailures"/>, a failing handler is logged and the rest still run.
    /// </summary>
    public virtual async Task PublishAsync(object e, EventPhase? phase, bool tolerateFailures, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(e);
        var eventType = e.GetType();
        if (catalog.HandlerServiceTypes(eventType).Count == 0)
            return;

        var handlers = ResolveHandlers(eventType)
            .Where(h => phase is null || PhaseOf(h.Instance) == phase)
            .OrderBy(h => OrderOf(h.Instance))
            .ThenBy(h => h.Instance.GetType().FullName, StringComparer.Ordinal)
            .ToList();

        foreach (var (instance, invoke) in handlers)
        {
            if (!tolerateFailures || options.ThrowOnAfterCommitFailure)
            {
                await invoke(instance, e, cancellationToken).ConfigureAwait(false);
                continue;
            }

            try
            {
                await invoke(instance, e, cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // deliberately tolerant: the data is already saved
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                OnHandlerFailed(e, instance, ex);
            }
        }
    }

    /// <summary>Logs a tolerated handler failure.</summary>
    protected virtual void OnHandlerFailed(object e, object handler, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(handler);
        logger.LogError(exception, "Event handler {Handler} failed for {Event}; the save was already committed.",
            handler.GetType().Name, e.GetType().Name);
    }

    /// <summary>Resolves the handler instances for an event type, with their invokers.</summary>
    protected virtual IEnumerable<(object Instance, Func<object, object, CancellationToken, Task> Invoke)> ResolveHandlers(Type eventType) =>
        catalog.HandlerServiceTypes(eventType)
            .SelectMany(serviceType => services.GetServices(serviceType)
                .Where(h => h is not null)
                .Select(h => (h!, catalog.Invoker(serviceType))));

    /// <summary>The handler's phase (default after commit).</summary>
    protected virtual EventPhase PhaseOf(object handler) => handler is ICrudEventHandlerSettings s ? s.Phase : EventPhase.AfterCommit;

    /// <summary>The handler's order (default 0).</summary>
    protected virtual int OrderOf(object handler) => handler is ICrudEventHandlerSettings s ? s.Order : 0;
}
