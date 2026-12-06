using System.Linq.Expressions;

namespace Attritect.Abstractions;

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
    private readonly Dictionary<string, List<CrudMessage>> _errors = new(StringComparer.Ordinal);

    /// <summary>Creates the event.</summary>
    protected BeforePageEvent(string page, object? id, TModel? model, IServiceProvider services) : base(page, id, model, services) { }

    /// <summary>True once a handler called <see cref="Cancel(string)"/>.</summary>
    public bool IsCanceled { get; private set; }

    /// <summary>Why the operation was canceled, in English with its values filled in.</summary>
    public string? CancelReason => CancelMessage?.ToString();

    /// <summary>Why the operation was canceled, as given: the text (a translation key) and its values.</summary>
    public CrudMessage? CancelMessage { get; private set; }

    /// <summary>Field errors added by handlers, keyed by camelCase field name, in English with their values filled in.</summary>
    public IReadOnlyDictionary<string, string[]> Errors =>
        _errors.ToDictionary(e => e.Key, e => e.Value.Select(m => m.ToString()).ToArray());

    /// <summary>Field errors as given: each text (a translation key) and its values. The engine translates them.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<CrudMessage>> ErrorMessages =>
        _errors.ToDictionary(e => e.Key, e => (IReadOnlyList<CrudMessage>)e.Value.ToArray());

    /// <summary>Stops the operation with a reason. The reason is translated like every other text.</summary>
    public void Cancel(string reason) => Cancel(reason, []);

    /// <summary>
    /// Stops the operation with a reason that has values: <c>e.Cancel("Order {0} is shipped.", order.Number)</c>.
    /// The reason is translated first, then the values are filled in for the request's culture.
    /// </summary>
    public void Cancel(string reason, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(reason);
        IsCanceled = true;
        CancelMessage = new CrudMessage(reason, args ?? []);
    }

    /// <summary>
    /// Adds a field error; the operation stops with 400 after all handlers ran. The message is translated like every
    /// other text.
    /// </summary>
    public void AddError(string field, string message) => AddError(field, message, []);

    /// <summary>
    /// Adds a field error with values: <c>e.AddError("quantity", "Only {0} on hand.", onHand)</c>. The message is
    /// translated first, then the values are filled in for the request's culture.
    /// </summary>
    public void AddError(string field, string message, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(message);
        if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
        list.Add(new CrudMessage(message, args ?? []));
    }
}

/// <summary>
/// A message from a rule: the text, which is a translation key with an English fallback, and the values for its
/// <c>{0}</c> placeholders. A message without values is never formatted, so braces in it stay as written.
/// </summary>
/// <param name="Text">The English text, used as the translation key.</param>
/// <param name="Arguments">The values for the placeholders, if any.</param>
public record CrudMessage(string Text, IReadOnlyList<object?> Arguments)
{
    /// <summary>The English text with its values filled in (invariant culture).</summary>
    public override string ToString() =>
        Arguments.Count == 0 ? Text : string.Format(System.Globalization.CultureInfo.InvariantCulture, Text, [.. Arguments]);
}

/// <summary>Before a list is read. Change <see cref="Query"/> or add filters on the page model (applied in SQL).</summary>
public sealed class Listing<TModel>(string page, PageQuery query, IServiceProvider services)
    : BeforePageEvent<TModel>(page, null, null, services), IListing
    where TModel : class
{
    private readonly List<Expression<Func<TModel, bool>>> _filters = [];
    private readonly HashSet<string> _acceptedFilters = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>Filter keys (without <c>f.</c>) that handlers read themselves, so the engine doesn't reject them.</summary>
    public IReadOnlyCollection<string> AcceptedFilters => _acceptedFilters;

    /// <summary>
    /// Accepts a filter key this handler reads itself, e.g. <c>e.AcceptFilter("overdue")</c> for <c>?f.overdue=true</c>.
    /// Without it the engine answers 400 for a filter on a field that isn't searchable.
    /// </summary>
    public void AcceptFilter(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        _acceptedFilters.Add(key);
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
