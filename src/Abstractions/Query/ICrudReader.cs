namespace Attritect.Abstractions;

/// <summary>
/// Reads another page from rules and app code, as the current caller would see it: tenant scope, row rules,
/// soft-deleted rows hidden, restricted fields redacted. Read only; for writes use <c>ICrudService&lt;TModel&gt;</c>
/// in Attritect.Core. Lives in Abstractions so strict layers (a DDD Application) can use it.
/// Page permissions are checked by the HTTP API, not here, unless <c>EnforcePermissionsInService</c> is on.
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
public interface ICrudReader<TModel> where TModel : class
{
    /// <summary>Gets one row by id (typed, or text to parse). Throws <see cref="CrudNotFoundException"/> when the row doesn't exist or the caller can't see it.</summary>
    Task<TModel> GetAsync(object id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one row by id, or null when it doesn't exist or the caller can't see it. In a rule, leave the null case
    /// to the engine's lookup check, which reports it as a field error.
    /// </summary>
    Task<TModel?> FindAsync(object id, CancellationToken cancellationToken = default);

    /// <summary>Lists one page of rows (filters, sort and paging as in the HTTP API).</summary>
    Task<PagedResult<TModel>> ListAsync(PageQuery query, CancellationToken cancellationToken = default);
}
