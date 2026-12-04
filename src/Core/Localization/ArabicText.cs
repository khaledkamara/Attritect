using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace Attritect.Core.Localization;

/// <summary>
/// Arabic text normalization for search: the alef forms (أ إ آ ٱ) become ا, ة becomes ه, ى becomes ي, and diacritics
/// (tashkeel) and tatweel are removed. The same rules run in C# (<see cref="Normalize"/>) and in SQL
/// (<see cref="NormalizeExpression"/>, nested REPLACE calls that EF Core translates on every database).
/// </summary>
public static class ArabicText
{
    /// <summary>Each character and what it becomes (empty: removed).</summary>
    public static IReadOnlyList<(string From, string To)> Replacements { get; } =
    [
        ("أ", "ا"), ("إ", "ا"), ("آ", "ا"), ("ٱ", "ا"),   // أ إ آ ٱ → ا
        ("ة", "ه"),                                                                    // ة → ه
        ("ى", "ي"),                                                                    // ى → ي
        ("ً", ""), ("ٌ", ""), ("ٍ", ""), ("َ", ""), ("ُ", ""),          // tanween, fatha, damma
        ("ِ", ""), ("ّ", ""), ("ْ", ""), ("ٰ", ""),                          // kasra, shadda, sukun, superscript alef
        ("ـ", ""),                                                                          // tatweel ـ
    ];

    private static readonly MethodInfo StringReplace = typeof(string).GetMethod(nameof(string.Replace), [typeof(string), typeof(string)])!;

    /// <summary>The normalized form of <paramref name="text"/> (null stays null).</summary>
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var builder = new StringBuilder(text);
        foreach (var (from, to) in Replacements)
            builder.Replace(from, to);
        return builder.ToString();
    }

    /// <summary>The same normalization as an expression over a text column, for SQL.</summary>
    public static Expression NormalizeExpression(Expression text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Type != typeof(string)) throw new ArgumentException("Only text can be normalized.", nameof(text));
        foreach (var (from, to) in Replacements)
            text = Expression.Call(text, StringReplace, Expression.Constant(from), Expression.Constant(to));
        return text;
    }
}
