using System.Globalization;
using Microsoft.Extensions.Localization;

namespace Attritect.Core.Localization;

/// <summary>Which calendar renderers should use to display and enter dates.</summary>
public enum DisplayCalendar
{
    /// <summary>The request culture's calendar (e.g. <c>ar-SA</c> → Umm al-Qura).</summary>
    FromCulture,
    /// <summary>Always Gregorian.</summary>
    Gregorian,
    /// <summary>Always Hijri (Umm al-Qura).</summary>
    UmAlQura,
}

/// <summary>
/// Text and culture for the current request. Attribute strings (titles, labels) and engine messages are
/// resource keys: translated through <see cref="IStringLocalizer"/> when the app calls
/// <c>o.UseLocalization&lt;TResource&gt;()</c>, otherwise used as written. Every member is virtual.
/// </summary>
public class CrudText(CrudEngineOptions options, IStringLocalizerFactory? localizerFactory = null)
{
    private readonly IStringLocalizer? _localizer =
        options?.LocalizationResource is { } resource && localizerFactory is not null ? localizerFactory.Create(resource) : null;

    /// <summary>
    /// Translates a key for the current UI culture: the app's resources first, then the engine's built-in translations
    /// (<see cref="BuiltInTexts"/>), else the text unchanged.
    /// </summary>
    public virtual string Translate(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_localizer?[text] is { ResourceNotFound: false } found) return found.Value;
        return BuiltInTexts.Find(text, CultureInfo.CurrentUICulture) ?? text;
    }

    /// <summary>Translates a message template, then formats it with the current culture.</summary>
    public virtual string Format(string template, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Translate(template), args);

    /// <summary>The current UI culture name, e.g. <c>ar-SA</c>.</summary>
    public virtual string Culture => CultureInfo.CurrentUICulture.Name;

    /// <summary><c>rtl</c> or <c>ltr</c>, from the current UI culture.</summary>
    public virtual string Direction => CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft ? "rtl" : "ltr";

    /// <summary><c>umAlQura</c> or <c>gregorian</c>: the calendar renderers should display.</summary>
    public virtual string Calendar => options.DisplayCalendar switch
    {
        DisplayCalendar.Gregorian => "gregorian",
        DisplayCalendar.UmAlQura => "umAlQura",
        _ => UsesUmAlQura(CultureInfo.CurrentCulture) ? "umAlQura" : "gregorian",
    };

    /// <summary>
    /// Whether a culture displays the Umm al-Qura calendar. Windows makes it the default for Saudi cultures,
    /// but ICU (Linux, macOS, containers) defaults them to Gregorian, so the region is checked too and the
    /// answer is the same on every OS.
    /// </summary>
    protected virtual bool UsesUmAlQura(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (culture.Calendar is UmAlQuraCalendar) return true;
        return culture.Name.EndsWith("-SA", StringComparison.OrdinalIgnoreCase);
    }
}
