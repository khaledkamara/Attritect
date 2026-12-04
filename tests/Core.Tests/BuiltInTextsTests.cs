using System.Globalization;
using Attritect.Core.Localization;

namespace Attritect.Core.Tests;

public sealed class BuiltInTextsTests
{
    [Fact]
    public void Arabic_ships_with_the_engine_and_is_found_from_a_regional_culture()
    {
        Assert.Contains("ar", BuiltInTexts.Languages);
        Assert.Equal("{0} مطلوب.", BuiltInTexts.Find("{0} is required.", CultureInfo.GetCultureInfo("ar-SA")));   // ar-SA → ar
        Assert.Equal("الأدوار", BuiltInTexts.Find("Roles", CultureInfo.GetCultureInfo("ar-EG")));               // the role pages
        Assert.Null(BuiltInTexts.Find("{0} is required.", CultureInfo.GetCultureInfo("fr-FR")));                  // no French yet
        Assert.Null(BuiltInTexts.Find("Not an engine text", CultureInfo.GetCultureInfo("ar")));
    }

    [Fact]
    public void Every_arabic_translation_keeps_the_placeholders_of_its_template()
    {
        var ar = CultureInfo.GetCultureInfo("ar");
        foreach (var template in new[]
                 {
                     "{0} is required.", "{0} '{1}' is already used.", "{0} must be between {1} and {2}.",
                     "{0} must be between {2} and {1} characters.", "{0} '{1}' is now used by another {2}; change or delete that one before restoring.",
                     "Choose the {0} first (f.{1}=...).", "You don't have permission for this action on '{0}'.",
                 })
        {
            var translated = BuiltInTexts.Find(template, ar)!;
            foreach (var placeholder in System.Text.RegularExpressions.Regex.Matches(template, @"\{\d\}").Select(m => m.Value))
                Assert.Contains(placeholder, translated, StringComparison.Ordinal);
            _ = string.Format(ar, translated, "a", "b", "c");   // a valid format string
        }
    }
}
