namespace Attritect.Abstractions;

/// <summary>A list request: paging, sorting and search filters.</summary>
public sealed record PageQuery
{
    /// <summary>1-based page number. Null uses the default.</summary>
    public int? Page { get; init; }

    /// <summary>Page size. Null uses the default; capped by the configured maximum.</summary>
    public int? Size { get; init; }

    /// <summary>Sort columns, applied in order.</summary>
    public IReadOnlyList<SortSpec> Sort { get; init; } = [];

    /// <summary>Search filters keyed by property name (case-insensitive), e.g. <c>name</c>, <c>population.from</c>.</summary>
    public IReadOnlyDictionary<string, string> Filters { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The total, when the caller already has it (code that reads one page after another): the rows aren't counted again
    /// and the result carries this number. Not read from HTTP requests.
    /// </summary>
    public int? KnownTotal { get; init; }
}

/// <summary>One sort column.</summary>
/// <param name="Field">Property name (case-insensitive).</param>
/// <param name="Descending">Sort descending.</param>
public sealed record SortSpec(string Field, bool Descending = false);

/// <summary>One page of results.</summary>
/// <typeparam name="T">Item type.</typeparam>
/// <param name="Items">The items on this page.</param>
/// <param name="Total">Total number of matching items.</param>
/// <param name="Page">1-based page number.</param>
/// <param name="Size">Page size.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int Size);
