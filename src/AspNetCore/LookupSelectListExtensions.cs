using System.Globalization;
using ArchitectureEngine.Abstractions;

// In the namespace of SelectListItem (standard convention), so Razor views and MVC controllers need no extra using.
namespace Microsoft.AspNetCore.Mvc.Rendering;

/// <summary>Lookup options as MVC <see cref="SelectListItem"/>s, for Razor dropdowns.</summary>
public static class LookupSelectListExtensions
{
    /// <summary>
    /// Converts options to <see cref="SelectListItem"/>s, marking <paramref name="selected"/> and optionally
    /// adding an empty first item (e.g. "Choose...").
    /// </summary>
    public static List<SelectListItem> ToSelectList(this IEnumerable<LookupItem> items, object? selected = null, string? placeholder = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        var selectedText = selected is null ? null : Convert.ToString(selected, CultureInfo.InvariantCulture);

        var list = new List<SelectListItem>();
        if (placeholder is not null)
            list.Add(new SelectListItem(placeholder, string.Empty, selectedText is null));

        foreach (var item in items)
        {
            var value = Convert.ToString(item.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            list.Add(new SelectListItem(item.Text, value, value == selectedText));
        }

        return list;
    }
}
