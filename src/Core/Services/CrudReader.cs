using Attritect.Abstractions;

namespace Attritect.Core.Services;

/// <summary>
/// The engine's <see cref="ICrudReader{TModel}"/>: passes every call to the page's <see cref="ICrudService{TModel}"/>,
/// so a customized service (overrides, row rules, redaction, <c>Viewing</c> handlers) reads the same way.
/// Subclass it in your assembly to change how a page is read from rules; the engine picks the subclass up.
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
public class CrudReader<TModel>(ICrudService<TModel> service) : ICrudReader<TModel> where TModel : class
{
    /// <summary>The page's service.</summary>
    protected virtual ICrudService<TModel> Service { get; } = service;

    /// <inheritdoc />
    public virtual Task<TModel> GetAsync(object id, CancellationToken cancellationToken = default) =>
        Service.GetAsync(id, cancellationToken);

    /// <inheritdoc />
    public virtual async Task<TModel?> FindAsync(object id, CancellationToken cancellationToken = default)
    {
        try
        {
            return await Service.GetAsync(id, cancellationToken).ConfigureAwait(false);
        }
        catch (CrudNotFoundException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public virtual Task<PagedResult<TModel>> ListAsync(PageQuery query, CancellationToken cancellationToken = default) =>
        Service.ListAsync(query, cancellationToken);
}
