using System.Text.Json;
using Attritect.Abstractions;
using Attritect.Core.Localization;
using Attritect.Core.Metadata;

namespace Attritect.Core.Schema;

/// <summary>Builds the renderer-neutral <see cref="PageSchema"/> from page metadata. Override any step.</summary>
public class PageSchemaBuilder(PageRegistry registry, CrudText text)
{
    /// <summary>All pages (for lookups, parents and children).</summary>
    protected virtual PageRegistry Registry { get; } = registry;

    /// <summary>Translation and culture hints for the current request.</summary>
    protected virtual CrudText Text { get; } = text;

    /// <summary>Translates a display text (attribute strings are resource keys).</summary>
    protected virtual string T(string value) => Text.Translate(value);

    /// <summary>Builds the schema for a page, given the caller's permissions.</summary>
    public virtual PageSchema Build(PageMetadata page, PermissionsSchema permissions) => Build(page, permissions, null);

    /// <summary>
    /// The schema for a caller: hidden restricted fields are left out (columns, search, form) and read-only ones are
    /// marked <c>ReadOnly</c>.
    /// </summary>
    public virtual PageSchema Build(PageMetadata page, PermissionsSchema permissions, Attritect.Core.Security.PageFieldAccess? access)
    {
        access ??= Attritect.Core.Security.PageFieldAccess.None;
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(permissions);

        return new PageSchema
        {
            Page = page.Id,
            Culture = Text.Culture,
            Direction = Text.Direction,
            Calendar = Text.Calendar,
            Title = T(page.Title),
            ItemTitle = T(page.ItemTitle),
            Group = page.Group is null ? null : T(page.Group),
            Key = page.Key.JsonName,
            Permissions = permissions,
            SoftDelete = page.IsSoftDelete,
            Columns = page.Properties.Where(p => p.Grid is not null && !access.Hidden.Contains(p.Name)).OrderBy(p => p.Grid!.Order).Select(BuildColumn).ToList(),
            Search = page.Properties.Where(p => p.Search is not null && !access.Hidden.Contains(p.Name)).Select(BuildSearch).ToList(),
            Fields = page.Properties.Where(p => p.Field is not null && p != page.Key && !access.Hidden.Contains(p.Name)).OrderBy(p => p.Field!.Order)
                .Select(p => BuildField(p) with { ReadOnly = access.ReadOnly.Contains(p.Name) }).ToList(),
            RowActions = BuildRowActions(page),
            DefaultSort = page.DefaultSort
                .Select(s => new SortSchema(page.Find(s.Field)!.JsonName, s.Descending ? "desc" : "asc"))
                .ToList(),
            Parent = page.ParentProperty is { } parent
                ? new ParentSchema(Registry.GetReferencedPage(parent).Id, parent.JsonName, parent.Parent!.RequiredForList)
                : null,
            Children = Registry.ChildrenOf(page)
                .Select(c => new ChildSchema(c.Page.Id, T(c.Page.Title), c.ForeignKey.JsonName))
                .ToList(),
        };
    }

    /// <summary>The lookup source of a lookup/parent property, or null.</summary>
    protected virtual LookupSchema? BuildLookup(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return property.ReferencedPageModel is null ? null : new LookupSchema(Registry.GetReferencedPage(property).Id);
    }

    /// <summary>One list column.</summary>
    protected virtual ColumnSchema BuildColumn(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return new ColumnSchema(property.JsonName, T(property.Grid!.Title ?? property.Label), TypeName(property.ClrType),
            property.Grid.Sortable, property.Grid.Format)
        {
            Choices = BuildChoices(property),
        };
    }

    /// <summary>One search input.</summary>
    protected virtual SearchSchema BuildSearch(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var op = property.Search!.Op;
        return new SearchSchema(property.JsonName, T(property.Search.Label ?? property.Label),
            JsonNamingPolicy.CamelCase.ConvertName(op.ToString()), InputFor(property, FieldType.Auto), TypeName(property.ClrType))
        {
            IgnoreCase = property.Search.Case switch
            {
                TextCase.Insensitive => true,
                TextCase.Sensitive => false,
                _ => null,
            },
            Choices = BuildChoices(property),
        };
    }

    /// <summary>One form field.</summary>
    protected virtual FieldSchema BuildField(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return new FieldSchema(property.JsonName, T(property.Label), InputFor(property, property.Field!.Type), TypeName(property.ClrType),
            property.IsRequired || property.Parent is not null || CannotBeEmpty(property), property.MaxLength, property.Pattern, property.IsUnique,
            property.Field.Placeholder is null ? null : T(property.Field.Placeholder))
        {
            Lookup = BuildLookup(property),
            Choices = BuildChoices(property),
            Default = DefaultValue(property),
        };
    }

    /// <summary>
    /// Row actions: edit and delete (enabled per row by <c>CanEdit</c>/<c>CanDelete</c> when present), one
    /// <c>child:{page}</c> action per child page, then the page's <c>[RowAction]</c>s.
    /// </summary>
    protected virtual IReadOnlyList<RowActionSchema> BuildRowActions(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var actions = new List<RowActionSchema>
        {
            new("edit", page.Find("CanEdit") is { ClrType: var e } && e == typeof(bool) ? "canEdit" : null),
            new("delete", page.Find("CanDelete") is { ClrType: var d } && d == typeof(bool) ? "canDelete" : null),
        };

        actions.AddRange(Registry.ChildrenOf(page).Select(c => new RowActionSchema($"child:{c.Page.Id}")
        {
            Label = T(c.Page.Title),
            Navigate = $"/{c.Page.Id}?f.{c.ForeignKey.JsonName}={{{page.Key.JsonName}}}",
        }));

        actions.AddRange(page.RowActions.Select(a => new RowActionSchema(a.Id, a.EnabledBy)
        {
            Label = T(a.Label ?? a.Id),
            Icon = a.Icon,
            Navigate = a.Navigate,
        }));
        return actions;
    }

    /// <summary>
    /// True for a non-nullable value type other than bool (a number, enum, date): it always has a value, so a form must
    /// not offer "empty". A bool is a checkbox, where unticked is a value.
    /// </summary>
    protected virtual bool CannotBeEmpty(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var type = property.ClrType;
        return type.IsValueType && Nullable.GetUnderlyingType(type) is null && type != typeof(bool);
    }

    /// <summary>
    /// The page model's initial value for a field (a fresh instance, read once per page), or null when it starts empty
    /// (null, empty text, or the type's default such as 0).
    /// </summary>
    protected virtual object? DefaultValue(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var modelType = property.Property.ReflectedType ?? property.Property.DeclaringType!;   // the page model, not a base class
        var model = _fresh.GetOrAdd(modelType, static t =>
        {
            try { return Activator.CreateInstance(t); }
            catch (MissingMethodException) { return null; }
        });
        if (model is null) return null;
        var value = property.Property.GetValue(model);
        if (value is null || value is string { Length: 0 }) return null;
        var type = value.GetType();
        return type.IsValueType && value.Equals(Activator.CreateInstance(type)) ? null : value;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<Type, object?> _fresh = new();

    /// <summary>
    /// For enum properties: each value as its number (how the API sends and accepts it) with a translated label
    /// (<c>[Display(Name = ...)]</c> on the member, else its name). Null for other types.
    /// </summary>
    protected virtual IReadOnlyList<LookupItem>? BuildChoices(PropertyMetadata property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var t = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (!t.IsEnum) return null;
        var underlying = Enum.GetUnderlyingType(t);
        return Enum.GetNames(t).Select(name =>
        {
            var member = t.GetField(name)!;
            var label = member.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.DisplayAttribute), false)
                .OfType<System.ComponentModel.DataAnnotations.DisplayAttribute>().FirstOrDefault()?.GetName() ?? name;
            return new LookupItem(Convert.ChangeType(member.GetValue(null)!, underlying, System.Globalization.CultureInfo.InvariantCulture), T(label));
        }).ToList();
    }

    /// <summary>The input type for a property.</summary>
    protected virtual string InputFor(PropertyMetadata property, FieldType declared)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (declared != FieldType.Auto)
            return JsonNamingPolicy.CamelCase.ConvertName(declared.ToString());

        var t = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        return t switch
        {
            _ when t == typeof(bool) => "checkbox",
            _ when t == typeof(DateOnly) => "date",
            _ when t == typeof(DateTime) || t == typeof(DateTimeOffset) => "dateTime",
            _ when t.IsEnum => "select",
            _ when IsNumeric(t) => "number",
            _ when property.MaxLength > 500 => "textArea",
            _ => "text",
        };
    }

    /// <summary>A portable type name for renderers.</summary>
    protected virtual string TypeName(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return t switch
        {
            _ when t == typeof(string) => "string",
            _ when t == typeof(bool) => "boolean",
            _ when t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte) => "integer",
            _ when IsNumeric(t) => "number",
            _ when t == typeof(DateOnly) => "date",
            _ when t == typeof(DateTime) || t == typeof(DateTimeOffset) => "dateTime",
            _ when t == typeof(Guid) => "uuid",
            _ when t.IsEnum => "enum",
            _ => JsonNamingPolicy.CamelCase.ConvertName(t.Name),
        };
    }

    private static bool IsNumeric(Type t) =>
        t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte)
        || t == typeof(decimal) || t == typeof(double) || t == typeof(float);
}
