using System.Linq.Expressions;

namespace ArchitectureEngine.Abstractions;

/// <summary>Marker for any event the engine can dispatch, including custom app events.</summary>
public interface ICrudEvent;

/// <summary>An event about one page. Handle <c>ICrudEventHandler&lt;IPageEvent&gt;</c> (or a narrower interface) to cover every page.</summary>
public interface IPageEvent : ICrudEvent
{
    /// <summary>Page id.</summary>
    string Page { get; }

    /// <summary>The page model type.</summary>
    Type ModelType { get; }

    /// <summary>The row id, when the event concerns one row.</summary>
    object? Id { get; }

    /// <summary>The page model, when available.</summary>
    object? Model { get; }

    /// <summary>The request's services.</summary>
    IServiceProvider Services { get; }
}

/// <summary>Before a list is read (any page).</summary>
public interface IListing : IPageEvent;
/// <summary>After a list was read (any page).</summary>
public interface IListed : IPageEvent;
/// <summary>Before one row is read (any page).</summary>
public interface IViewing : IPageEvent;
/// <summary>After one row was read (any page).</summary>
public interface IViewed : IPageEvent;
/// <summary>While a create or update is validated (any page).</summary>
public interface IValidating : IPageEvent;
/// <summary>Before a create is saved (any page).</summary>
public interface ICreating : IPageEvent;
/// <summary>After a create was saved (any page).</summary>
public interface ICreated : IPageEvent;
/// <summary>Before an update is saved (any page).</summary>
public interface IUpdating : IPageEvent;
/// <summary>After an update was saved (any page).</summary>
public interface IUpdated : IPageEvent;
/// <summary>Before a delete (any page).</summary>
public interface IDeleting : IPageEvent;
/// <summary>After a delete (any page).</summary>
public interface IDeleted : IPageEvent;
/// <summary>Before a soft-deleted row is restored (any page).</summary>
public interface IRestoring : IPageEvent;
/// <summary>After a soft-deleted row was restored (any page).</summary>
public interface IRestored : IPageEvent;
/// <summary>Before a soft-deleted row is purged (any page).</summary>
public interface IPurging : IPageEvent;
/// <summary>After a soft-deleted row was purged (any page).</summary>
public interface IPurged : IPageEvent;

/// <summary>Base class of the page events.</summary>
/// <typeparam name="TModel">Page model.</typeparam>
public abstract class PageEvent<TModel> : IPageEvent where TModel : class
{
    /// <summary>Creates the event.</summary>
    protected PageEvent(string page, object? id, TModel? model, IServiceProvider services)
    {
        Page = page;
        Id = id;
        Model = model!;
        Services = services;
    }

    /// <inheritdoc />
    public string Page { get; }

    /// <inheritdoc />
    public Type ModelType => typeof(TModel);

    /// <inheritdoc />
    public object? Id { get; }

    /// <summary>The page model. Before-events: the incoming model, which handlers may change.</summary>
    public TModel Model { get; }

    object? IPageEvent.Model => Model;

    /// <inheritdoc />
    public IServiceProvider Services { get; }
}

/// <summary>A before-event: handlers may add field errors (→ 400) or cancel (→ 409, or 403 for reads).</summary>
/// <typeparam name="TModel">Page model.</typeparam>
public abstract class BeforePageEvent<TModel> : PageEvent<TModel> where TModel : class
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    /// <summary>Creates the event.</summary>
    protected BeforePageEvent(string page, object? id, TModel? model, IServiceProvider services) : base(page, id, model, services) { }

    /// <summary>True once a handler called <see cref="Cancel"/>.</summary>
    public bool IsCanceled { get; private set; }

    /// <summary>Why the operation was canceled.</summary>
    public string? CancelReason { get; private set; }

    /// <summary>Field errors added by handlers, keyed by camelCase field name.</summary>
    public IReadOnlyDictionary<string, string[]> Errors => _errors.ToDictionary(e => e.Key, e => e.Value.ToArray());

    /// <summary>Stops the operation with a reason.</summary>
    public void Cancel(string reason)
    {
        IsCanceled = true;
        CancelReason = reason;
    }

    /// <summary>Adds a field error; the operation stops with 400 after all handlers ran.</summary>
    public void AddError(string field, string message)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
        list.Add(message);
    }
}

/// <summary>Before a list is read. Change <see cref="Query"/> or add filters on the page model (applied in SQL).</summary>
public sealed class Listing<TModel>(string page, PageQuery query, IServiceProvider services)
    : BeforePageEvent<TModel>(page, null, null, services), IListing
    where TModel : class
{
    private readonly List<Expression<Func<TModel, bool>>> _filters = [];

    /// <summary>The request; handlers may replace it.</summary>
    public PageQuery Query { get; set; } = query;

    /// <summary>Extra filters added by handlers.</summary>
    public IReadOnlyList<Expression<Func<TModel, bool>>> Filters => _filters;

    /// <summary>Adds a filter written on the page model, e.g. <c>m =&gt; m.IsActive</c>. Must be translatable to SQL.</summary>
    public void AddFilter(Expression<Func<TModel, bool>> filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        _filters.Add(filter);
    }
}

/// <summary>After a list was read.</summary>
public sealed class Listed<TModel>(string page, PageQuery query, PagedResult<TModel> result, IServiceProvider services)
    : PageEvent<TModel>(page, null, null, services), IListed
    where TModel : class
{
    /// <summary>The request.</summary>
    public PageQuery Query { get; } = query;

    /// <summary>The result.</summary>
    public PagedResult<TModel> Result { get; } = result;
}

/// <summary>Before one row is read. Cancel to refuse (403).</summary>
public sealed class Viewing<TModel>(string page, object id, IServiceProvider services)
    : BeforePageEvent<TModel>(page, id, null, services), IViewing
    where TModel : class;

/// <summary>After one row was read.</summary>
public sealed class Viewed<TModel>(string page, object id, TModel model, IServiceProvider services)
    : PageEvent<TModel>(page, id, model, services), IViewed
    where TModel : class;

/// <summary>During validation of a create (<see cref="IsNew"/>) or update. Add field errors with <c>AddError</c>.</summary>
public sealed class Validating<TModel>(string page, object? id, TModel model, IServiceProvider services)
    : BeforePageEvent<TModel>(page, id, model, services), IValidating
    where TModel : class
{
    /// <summary>True for a create.</summary>
    public bool IsNew => Id is null;
}

/// <summary>Before a create is saved. Handlers may change <c>Model</c>, add errors or cancel.</summary>
public sealed class Creating<TModel>(string page, TModel model, IServiceProvider services)
    : BeforePageEvent<TModel>(page, null, model, services), ICreating
    where TModel : class;

/// <summary>After a create was saved. <c>Model</c> is the row as stored.</summary>
public sealed class Created<TModel>(string page, object id, TModel model, IServiceProvider services)
    : PageEvent<TModel>(page, id, model, services), ICreated
    where TModel : class;

/// <summary>Before an update is saved. <see cref="Original"/> holds the stored values; <c>Model</c> the new ones.</summary>
public sealed class Updating<TModel>(string page, object id, TModel model, TModel original, IServiceProvider services)
    : BeforePageEvent<TModel>(page, id, model, services), IUpdating
    where TModel : class
{
    /// <summary>The row as currently stored.</summary>
    public TModel Original { get; } = original;
}

/// <summary>After an update was saved. <c>Model</c> is the row as stored.</summary>
public sealed class Updated<TModel>(string page, object id, TModel model, IServiceProvider services)
    : PageEvent<TModel>(page, id, model, services), IUpdated
    where TModel : class;

/// <summary>Before a delete. <c>Model</c> is the row being deleted. Cancel to veto (409).</summary>
public sealed class Deleting<TModel>(string page, object id, TModel model, IServiceProvider services)
    : BeforePageEvent<TModel>(page, id, model, services), IDeleting
    where TModel : class;

/// <summary>After a delete. <c>Model</c> is the row as it was.</summary>
public sealed class Deleted<TModel>(string page, object id, TModel model, IServiceProvider services)
    : PageEvent<TModel>(page, id, model, services), IDeleted
    where TModel : class;

/// <summary>Before a soft-deleted row is restored. <c>Model</c> is the row as stored. Cancel to veto (409).</summary>
public sealed class Restoring<TModel>(string page, object id, TModel model, IServiceProvider services)
    : BeforePageEvent<TModel>(page, id, model, services), IRestoring
    where TModel : class;

/// <summary>After a soft-deleted row was restored. <c>Model</c> is the row as stored.</summary>
public sealed class Restored<TModel>(string page, object id, TModel model, IServiceProvider services)
    : PageEvent<TModel>(page, id, model, services), IRestored
    where TModel : class;

/// <summary>Before a soft-deleted row is removed for good. <c>Model</c> is the row. Cancel to veto (409).</summary>
public sealed class Purging<TModel>(string page, object id, TModel model, IServiceProvider services)
    : BeforePageEvent<TModel>(page, id, model, services), IPurging
    where TModel : class;

/// <summary>After a soft-deleted row was removed for good. <c>Model</c> is the row as it was.</summary>
public sealed class Purged<TModel>(string page, object id, TModel model, IServiceProvider services)
    : PageEvent<TModel>(page, id, model, services), IPurged
    where TModel : class;
