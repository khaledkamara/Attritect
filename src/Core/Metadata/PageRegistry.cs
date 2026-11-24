using System.Collections.Frozen;

namespace ArchitectureEngine.Core.Metadata;

/// <summary>All pages known to the engine, looked up by id or model type.</summary>
public class PageRegistry
{
    /// <summary>Page ids the engine reserves for its own routes.</summary>
    public static readonly IReadOnlySet<string> ReservedIds =
        new HashSet<string>(["pages"], StringComparer.OrdinalIgnoreCase);

    private readonly FrozenDictionary<string, PageMetadata> _byId;
    private readonly FrozenDictionary<Type, PageMetadata> _byModel;

    /// <summary>Creates the registry and validates that ids are unique and not reserved.</summary>
    public PageRegistry(IEnumerable<PageMetadata> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var list = pages.ToList();

        var duplicate = list.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException(
                $"Page id '{duplicate.Key}' is used by more than one model: {string.Join(", ", duplicate.Select(p => p.ModelType.Name))}.");

        var reserved = list.FirstOrDefault(p => ReservedIds.Contains(p.Id));
        if (reserved is not null)
            throw new InvalidOperationException($"Page id '{reserved.Id}' on '{reserved.ModelType.Name}' is reserved.");

        _byId = list.ToFrozenDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        _byModel = list.ToFrozenDictionary(p => p.ModelType);
        PageList = list;
    }

    private IReadOnlyList<PageMetadata> PageList { get; }

    /// <summary>All pages.</summary>
    public virtual IReadOnlyList<PageMetadata> Pages => PageList;

    /// <summary>Finds a page by id.</summary>
    public virtual PageMetadata? FindById(string id) => _byId.GetValueOrDefault(id);

    /// <summary>Finds a page by model type.</summary>
    public virtual PageMetadata? FindByModel(Type modelType) => _byModel.GetValueOrDefault(modelType);

    /// <summary>Gets a page by model type or throws.</summary>
    public virtual PageMetadata GetByModel(Type modelType) =>
        FindByModel(modelType) ?? throw new InvalidOperationException($"'{modelType?.Name}' isn't a registered page model.");
}
