using System.Text;

namespace Attritect.Core.Localization;

/// <summary>
/// Turns digits typed in Arabic-Indic (٠-٩) or Persian (۰-۹) form into 0-9, the Arabic decimal sign (٫) into '.', and
/// drops the Arabic thousands sign (٬), so "١٢٫٥" reads as 12.5. Used for numbers, dates and ids; text is never changed.
/// </summary>
public static class NativeDigits
{
    /// <summary>The value with Latin digits (null stays null; text without native digits comes back unchanged).</summary>
    public static string? ToLatin(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Any(IsNative)) return text;
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            switch (c)
            {
                case >= '٠' and <= '٩': builder.Append((char)('0' + (c - '٠'))); break;   // Arabic-Indic
                case >= '۰' and <= '۹': builder.Append((char)('0' + (c - '۰'))); break;   // Persian
                case '٫': builder.Append('.'); break;                                              // Arabic decimal separator
                case '٬': break;                                                                   // Arabic thousands separator
                default: builder.Append(c); break;
            }
        }
        return builder.ToString();
    }

    private static bool IsNative(char c) => c is >= '٠' and <= '٬' or >= '۰' and <= '۹';
}
