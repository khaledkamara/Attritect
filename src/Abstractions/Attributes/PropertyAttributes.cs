using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace Attritect.Abstractions;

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

    /// <summary>
    /// How text is normalized before comparing (e.g. <see cref="TextNormalization.Arabic"/>: "احمد" finds "أحمد").
    /// <see cref="TextNormalization.Default"/> uses the engine-wide <c>TextNormalization</c> option.
    /// </summary>
    public TextNormalization Normalization { get; set; } = TextNormalization.Default;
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

    /// <summary>
    /// Unique only among rows with the same value of this other property: <c>[Unique(Within = nameof(BuildingId))]</c>
    /// lets two buildings each have a unit "12". Null (default): unique in the whole table.
    /// </summary>
    public string? Within { get; set; }
}

/// <summary>
/// A read-only value computed from the entity by an expression registered in a page mapper
/// (<c>Compute(m =&gt; m.Prop, e =&gt; ...)</c>). Computed in SQL, never written.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ComputedAttribute : Attribute;

/// <summary>
/// A value only the server sets: page events (<c>OnCreatingAsync</c>, <c>OnUpdatingAsync</c>) write it, and the engine
/// saves it to the entity. Whatever a caller sends is ignored: new rows start with the default, updates keep the stored
/// value, so rules see the stored value and decide. Not a form field (don't add <c>[Field]</c>); show it with <c>[Grid]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ServerSetAttribute : Attribute;

/// <summary>
/// A foreign key chosen from another page (a dropdown / autocomplete fed by that page's lookup endpoint).
/// On save, the value must be a row the current caller can see on that page (tenant-safe).
/// Also makes the property filterable with equality.
/// </summary>
/// <param name="pageModel">The page model of the referenced page, e.g. <c>typeof(CityModel)</c>.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class LookupAttribute(Type pageModel) : Attribute
{
    /// <summary>The referenced page model.</summary>
    public Type PageModel { get; } = pageModel;

    /// <summary>
    /// Embed all options in the page schema (for small tables), so renderers need no extra request.
    /// Leave false for large tables; renderers then search the lookup endpoint.
    /// </summary>
    public bool Preload { get; set; }
}

/// <summary>
/// Makes this page a child (detail) of another page through this foreign key: lists need the parent
/// (<c>f.{name}=parentId</c>), the parent must be a row the caller can see, and it can't change on update.
/// The parent page's schema lists this page as a child, with a row action to open it.
/// </summary>
/// <param name="parentPageModel">The parent page model, e.g. <c>typeof(PackageModel)</c>.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ParentAttribute(Type parentPageModel) : Attribute
{
    /// <summary>The parent page model.</summary>
    public Type PageModel { get; } = parentPageModel;

    /// <summary>When true (default), listing this page requires the parent filter.</summary>
    public bool RequiredForList { get; set; } = true;

    /// <summary>
    /// When true (default), rows follow the parent page's row rules (<c>[OwnRows]</c>, <c>[ScopeBy]</c>, row rule
    /// classes): a caller sees and changes only children of parents they can see. Needs a navigation from this
    /// page's entity to the parent's entity (e.g. <c>Activity.Deal</c>). Set false when the children are meant to be
    /// visible on their own.
    /// </summary>
    public bool InheritRowRules { get; set; } = true;
}

/// <summary>An extra action on each row, described in the page schema for renderers.</summary>
/// <param name="id">Action id, unique on the page.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class RowActionAttribute(string id) : Attribute
{
    /// <summary>Action id.</summary>
    public string Id { get; } = id;

    /// <summary>Button label. Defaults to the id.</summary>
    public string? Label { get; set; }

    /// <summary>Icon name hint.</summary>
    public string? Icon { get; set; }

    /// <summary>Link template; <c>{field}</c> placeholders take the row's values, e.g. <c>/reports?city={id}</c>.</summary>
    public string? Navigate { get; set; }

    /// <summary>camelCase boolean field that enables the action per row.</summary>
    public string? EnabledBy { get; set; }
}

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
