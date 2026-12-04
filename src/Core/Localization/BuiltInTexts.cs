using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace Attritect.Core.Localization;

/// <summary>
/// Translations the engine ships for its own texts (messages, validation, the role pages), one JSON file per language
/// embedded in this assembly (<c>Localization/Texts/{culture}.json</c>, English text → translation). The app's own
/// resources win over them. To add a language, add a file: e.g. <c>fr.json</c>.
/// </summary>
public static class BuiltInTexts
{
    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The engine's translation of <paramref name="text"/> for <paramref name="culture"/> (or its parent), or null.</summary>
    public static string? Find(string text, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (var c = culture; c is not null && !string.IsNullOrEmpty(c.Name); c = c.Parent)
            if (Load(c.Name).TryGetValue(text, out var translated))
                return translated;
        return null;
    }

    /// <summary>The languages shipped, e.g. <c>ar</c>.</summary>
    public static IReadOnlyList<string> Languages { get; } =
        [.. typeof(BuiltInTexts).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .Select(n => n[Prefix.Length..^".json".Length])];

    private const string Prefix = "Localization.Texts.";

    private static IReadOnlyDictionary<string, string> Load(string culture) => Cache.GetOrAdd(culture, static name =>
    {
        using var stream = typeof(BuiltInTexts).Assembly.GetManifestResourceStream(Prefix + name + ".json");
        if (stream is null) return new Dictionary<string, string>();
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new Dictionary<string, string>();
    });
}
