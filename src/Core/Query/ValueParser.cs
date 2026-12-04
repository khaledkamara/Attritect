using System.Globalization;
using Attritect.Abstractions;

namespace Attritect.Core.Query;

/// <summary>
/// Converts text from requests (filters, ids) into typed values. Uses the invariant culture, so
/// numbers use '.' and dates use ISO 8601. Subclass to support more types or formats.
/// </summary>
public class ValueParser
{
    private readonly Localization.CrudText? _text;

    /// <summary>A parser with English messages.</summary>
    public ValueParser() { }

    /// <summary>A parser whose messages follow the request's language.</summary>
    public ValueParser(Localization.CrudText text) => _text = text;

    /// <summary>Translates and formats a message (English without a <see cref="Localization.CrudText"/>).</summary>
    protected virtual string Message(string template, params object?[] args) =>
        _text?.Format(template, args) ?? string.Format(CultureInfo.CurrentCulture, template, args);

    /// <summary>Translates a word of a message.</summary>
    protected virtual string Word(string word) => _text?.Translate(word) ?? word;

    /// <summary>Parses <paramref name="text"/> to <paramref name="targetType"/>, or throws a field validation error.</summary>
    /// <param name="text">The raw text.</param>
    /// <param name="targetType">The type to produce (nullable types allowed).</param>
    /// <param name="field">Field name for the error message (camelCase).</param>
    public virtual object? Parse(string? text, Type targetType, string field)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        var underlying = Nullable.GetUnderlyingType(targetType);

        if (string.IsNullOrEmpty(text))
        {
            if (targetType == typeof(string)) return text;
            if (underlying is not null || !targetType.IsValueType) return null;
            throw new CrudValidationException(field, Message("A value is required for '{0}'.", field));
        }

        // Numbers, dates and ids may be typed with Arabic-Indic or Persian digits; text is kept as typed.
        if ((underlying ?? targetType) != typeof(string))
            text = Attritect.Core.Localization.NativeDigits.ToLatin(text)!;

        if (TryParse(text, underlying ?? targetType, out var value))
            return value;

        throw new CrudValidationException(field, Message("'{0}' isn't a valid {1} for '{2}'.", text, Describe(underlying ?? targetType), field));
    }

    /// <summary>Converts a value from an attribute (e.g. <c>[Filter(1)]</c>) to the target type.</summary>
    public virtual object? Convert(object? value, Type targetType, string field)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        if (value is null) return null;

        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (underlying.IsInstanceOfType(value)) return value;
        if (underlying.IsEnum) return Enum.ToObject(underlying, value);

        return value is string s
            ? Parse(s, targetType, field)
            : System.Convert.ChangeType(value, underlying, CultureInfo.InvariantCulture);
    }

    /// <summary>Tries to parse a non-empty string to a non-nullable type.</summary>
    protected virtual bool TryParse(string text, Type type, out object? value)
    {
        ArgumentNullException.ThrowIfNull(type);
        var c = CultureInfo.InvariantCulture;
        value = null;
        bool ok;

        if (type == typeof(string)) { value = text; return true; }
        if (type.IsEnum)
        {
            ok = Enum.TryParse(type, text, ignoreCase: true, out var e) && Enum.IsDefined(type, e!);
            value = e;
            return ok;
        }

        switch (Type.GetTypeCode(type))
        {
            case TypeCode.Int32: ok = int.TryParse(text, NumberStyles.Integer, c, out var i); value = i; return ok;
            case TypeCode.Int64: ok = long.TryParse(text, NumberStyles.Integer, c, out var l); value = l; return ok;
            case TypeCode.Int16: ok = short.TryParse(text, NumberStyles.Integer, c, out var sh); value = sh; return ok;
            case TypeCode.Byte: ok = byte.TryParse(text, NumberStyles.Integer, c, out var b); value = b; return ok;
            case TypeCode.Decimal: ok = decimal.TryParse(text, NumberStyles.Number, c, out var m); value = m; return ok;
            case TypeCode.Double: ok = double.TryParse(text, NumberStyles.Float, c, out var d); value = d; return ok;
            case TypeCode.Single: ok = float.TryParse(text, NumberStyles.Float, c, out var f); value = f; return ok;
            case TypeCode.Boolean: ok = bool.TryParse(text, out var bo); value = bo; return ok;
            case TypeCode.DateTime: ok = DateTime.TryParse(text, c, DateTimeStyles.RoundtripKind, out var dt); value = dt; return ok;
        }

        if (type == typeof(Guid)) { ok = Guid.TryParse(text, out var g); value = g; return ok; }
        if (type == typeof(DateOnly)) { ok = DateOnly.TryParse(text, c, DateTimeStyles.None, out var dO); value = dO; return ok; }
        if (type == typeof(TimeOnly)) { ok = TimeOnly.TryParse(text, c, DateTimeStyles.None, out var tO); value = tO; return ok; }
        if (type == typeof(DateTimeOffset)) { ok = DateTimeOffset.TryParse(text, c, DateTimeStyles.RoundtripKind, out var dto); value = dto; return ok; }

        throw new NotSupportedException($"Parsing text to '{type.Name}' isn't supported. Override ValueParser.TryParse to add it.");
    }

    /// <summary>A readable type name for error messages.</summary>
    protected virtual string Describe(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.IsEnum ? $"{Word("value")} ({string.Join(", ", Enum.GetNames(type))})" : type.Name switch
        {
            "Int32" or "Int64" or "Int16" or "Byte" => Word("whole number"),
            "Decimal" or "Double" or "Single" => Word("number"),
            "Boolean" => Word("true/false value"),
            "DateTime" or "DateTimeOffset" or "DateOnly" => Word("date"),
            _ => type.Name,
        };
    }
}
