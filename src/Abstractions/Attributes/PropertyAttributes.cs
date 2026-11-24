using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace ArchitectureEngine.Abstractions;

/// <summary>Shows the property as a column in the page's list.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class GridAttribute : Attribute
{
    /// <summary>Column title. Defaults to the field label or property name.</summary>
    public string? Title { get; set; }

    /// <summary>Column order (ascending). Ties keep declaration order.</summary>
    public int Order { get; set; }

    /// <summary>Whether the list can be sorted by this column.</summary>
    public bool Sortable { get; set; }

    /// <summary>Display format hint for renderers, e.g. <c>"yyyy-MM-dd"</c> or <c>"N2"</c>.</summary>
    public string? Format { get; set; }
}

/// <summary>
/// Shows the property on the add/edit form. Only <c>[Field]</c> properties are written to the entity,
/// which prevents over-posting.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class FieldAttribute : Attribute
{
    /// <summary>Field label. Defaults to the property name.</summary>
    public string? Label { get; set; }

    /// <summary>Input type. <see cref="FieldType.Auto"/> picks one from the property type.</summary>
    public FieldType Type { get; set; } = FieldType.Auto;

    /// <summary>Form order (ascending). Ties keep declaration order.</summary>
    public int Order { get; set; }

    /// <summary>Placeholder text hint for renderers.</summary>
    public string? Placeholder { get; set; }
}

/// <summary>
/// Makes the property searchable with the given operator. Filter values arrive as
/// <c>f.{name}=value</c>; <see cref="Op.Between"/> uses <c>f.{name}.from</c> and <c>f.{name}.to</c>;
/// <see cref="Op.In"/> takes comma-separated values.
/// </summary>
/// <param name="op">The comparison operator.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SearchAttribute(Op op = Op.Eq) : Attribute
{
    /// <summary>The comparison operator.</summary>
    public Op Op { get; } = op;

    /// <summary>Label on the search form. Defaults to the field label.</summary>
    public string? Label { get; set; }

    /// <summary>
    /// Case handling for text comparisons on this property. <see cref="TextCase.Default"/> uses the
    /// engine-wide setting (<c>CaseInsensitiveText</c>), which by default follows the database collation.
    /// </summary>
    public TextCase Case { get; set; } = TextCase.Default;
}

/// <summary>
/// A fixed filter that is always applied to the page's queries (property equals <see cref="Value"/>).
/// Several on one property are ORed; filters on different properties are ANDed.
/// </summary>
/// <param name="value">The required value.</param>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = true)]
public sealed class FilterAttribute(object? value) : Attribute
{
    /// <summary>The required value.</summary>
    public object? Value { get; } = value;
}

/// <summary>
/// The value must be unique within the page's table (excluding the row being edited).
/// Checked on save, and exposed as a remote-check endpoint for forms.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class UniqueAttribute : Attribute
{
    /// <summary>
    /// On tenant pages, uniqueness is checked among the rows the current tenant can see (default true).
    /// Set false to require uniqueness across all tenants.
    /// </summary>
    public bool PerTenant { get; set; } = true;
}

/// <summary>
/// A read-only value computed from the entity by an expression registered in a page mapper
/// (<c>Compute(m =&gt; m.Prop, e =&gt; ...)</c>). Computed in SQL, never written.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ComputedAttribute : Attribute;

/// <summary>Text up to <see cref="MaxLength"/> characters that contains no angle brackets.</summary>
/// <param name="maxLength">Maximum length.</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class SafeTextAttribute(int maxLength)
    : ValidationAttribute("{0} must be at most {1} characters and must not contain angle brackets.")
{
    /// <summary>The regular expression renderers can use for client-side validation.</summary>
    public const string Pattern = "^[^<>]*$";

    private static readonly char[] Forbidden = ['<', '>'];

    /// <summary>Maximum length.</summary>
    public int MaxLength { get; } = maxLength;

    /// <inheritdoc />
    public override bool IsValid(object? value) =>
        value is null || (value is string s && s.Length <= MaxLength && s.IndexOfAny(Forbidden) < 0);

    /// <inheritdoc />
    public override string FormatErrorMessage(string name) =>
        string.Format(CultureInfo.CurrentCulture, ErrorMessageString, name, MaxLength);
}
