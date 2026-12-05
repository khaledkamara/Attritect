using Microsoft.CodeAnalysis;

namespace Attritect.Analyzers;

/// <summary>The checks, each the compile-time twin of a startup rule (same meaning, same wording where possible).</summary>
public static class Diagnostics
{
    private const string Category = "CrudPages";

    private static DiagnosticDescriptor Rule(string id, string title, string message, DiagnosticSeverity severity, params string[] tags) =>
        new(id, title, message, Category, severity, isEnabledByDefault: true, customTags: tags);

    /// <summary>CRUD001: the page has no entity.</summary>
    public static readonly DiagnosticDescriptor MissingEntity = Rule("CRUD001", "Page without an entity",
        "Page '{0}' needs Entity = typeof(...)", DiagnosticSeverity.Error);

    /// <summary>CRUD002: no key, or more than one.</summary>
    public static readonly DiagnosticDescriptor Key = Rule("CRUD002", "Page model key",
        "Page model '{0}' {1}", DiagnosticSeverity.Error);

    /// <summary>CRUD003: a property doesn't map where it must.</summary>
    public static readonly DiagnosticDescriptor Unmapped = Rule("CRUD003", "Property doesn't map to the entity",
        "Property '{0}': {1}", DiagnosticSeverity.Error);

    /// <summary>CRUD004: Contains / StartsWith on a non-text property.</summary>
    public static readonly DiagnosticDescriptor TextOnlySearch = Rule("CRUD004", "Text search on a non-text property",
        "Property '{0}': {1} works on text properties only", DiagnosticSeverity.Error);

    /// <summary>CRUD005: a [Parent] key that isn't a [Field].</summary>
    public static readonly DiagnosticDescriptor ParentNotField = Rule("CRUD005", "Parent key must be a field",
        "Property '{0}': a [Parent] key must also be a [Field], so new rows can be given their parent", DiagnosticSeverity.Error);

    /// <summary>CRUD006: DefaultSort names a field that doesn't map.</summary>
    public static readonly DiagnosticDescriptor DefaultSort = Rule("CRUD006", "Unknown default sort field",
        "Page '{0}': DefaultSort field '{1}' doesn't map to '{2}'", DiagnosticSeverity.Error);

    /// <summary>CRUD007: LookupText isn't a mapped text property.</summary>
    public static readonly DiagnosticDescriptor LookupText = Rule("CRUD007", "Lookup text isn't a text property",
        "Page '{0}': LookupText '{1}' must be a text property that maps to the entity", DiagnosticSeverity.Error);

    /// <summary>CRUD008: [Lookup]/[Parent] points at a type that isn't a page.</summary>
    public static readonly DiagnosticDescriptor NotAPage = Rule("CRUD008", "Lookup or parent target isn't a page",
        "Property '{0}': '{1}' isn't a [CrudPage] model", DiagnosticSeverity.Error);

    /// <summary>CRUD009: the model can't be created.</summary>
    public static readonly DiagnosticDescriptor NoConstructor = Rule("CRUD009", "Page model needs a parameterless constructor",
        "Page model '{0}' needs a public parameterless constructor", DiagnosticSeverity.Error);

    /// <summary>CRUD010: two pages share an id.</summary>
    public static readonly DiagnosticDescriptor DuplicateId = Rule("CRUD010", "Duplicate page id",
        "Page id '{0}' is used by more than one page model", DiagnosticSeverity.Error, WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>CRUD011: Delete = Soft without a flag the analyzer can see.</summary>
    public static readonly DiagnosticDescriptor SoftWithoutFlag = Rule("CRUD011", "Soft delete without a flag",
        "Page '{0}': Delete = Soft, but '{1}' has no soft-delete flag; implement ISoftDelete or add 'bool IsDeleted' (ignore this if you map your own interface with MapAuditFields)",
        DiagnosticSeverity.Warning);

    /// <summary>CRUD012: a property that looks like a misspelled soft-delete flag.</summary>
    public static readonly DiagnosticDescriptor MisspelledFlag = Rule("CRUD012", "Looks like a soft-delete flag",
        "'{0}.{1}' looks like a soft-delete flag but isn't used as one; implement ISoftDelete, map it with MapAuditFields, or rename it to 'IsDeleted' (a settable bool)",
        DiagnosticSeverity.Warning);

    /// <summary>CRUD014: [OwnRows] without a visible CreatedBy.</summary>
    public static readonly DiagnosticDescriptor OwnRowsWithoutCreator = Rule("CRUD014", "Own rows without a creator",
        "Page '{0}': [OwnRows] needs a 'CreatedBy' on '{1}'; implement ICreationAudited or add 'CreatedBy' (ignore this if you map your own interface with MapAuditFields)",
        DiagnosticSeverity.Warning);

    /// <summary>CRUD015: [ScopeBy] names a property the entity or read entity doesn't have.</summary>
    public static readonly DiagnosticDescriptor ScopeByUnknown = Rule("CRUD015", "Scope property doesn't exist",
        "Page '{0}': [ScopeBy(\"{1}\", ...)] needs '{1}' on '{2}'", DiagnosticSeverity.Error);

    /// <summary>CRUD016: [Restricted] misuse (key, bad name).</summary>
    public static readonly DiagnosticDescriptor RestrictedMisuse = Rule("CRUD016", "Restricted field misuse",
        "Property '{0}': {1}", DiagnosticSeverity.Error);

    /// <summary>CRUD017: a restricted value type that can't be null, so hidden values read as 0/false.</summary>
    public static readonly DiagnosticDescriptor RestrictedNotNullable = Rule("CRUD017", "Restricted field isn't nullable",
        "Property '{0}': make it nullable ({1}?) so a hidden value reads as null instead of a misleading default", DiagnosticSeverity.Warning);

    /// <summary>CRUD018: [ServerSet] on the key, on a form field or on a computed value.</summary>
    public static readonly DiagnosticDescriptor ServerSetMisuse = Rule("CRUD018", "Server-set value misuse",
        "Property '{0}': {1}", DiagnosticSeverity.Error);

    /// <summary>CRUD019: a child page follows its parent's row rules but its entity can't reach the parent.</summary>
    public static readonly DiagnosticDescriptor ParentNavigation = Rule("CRUD019", "Child page can't reach its parent",
        "Page '{0}': its rows follow the row rules of parent page '{1}', so '{2}' needs a navigation to '{3}' (or set InheritRowRules = false on [Parent])",
        DiagnosticSeverity.Error);

    /// <summary>CRUD013: the soft-delete flag has the wrong type, or is a form field, or is missing on the read entity.</summary>
    public static readonly DiagnosticDescriptor FlagMisuse = Rule("CRUD013", "Soft-delete flag misuse",
        "Page '{0}': {1}", DiagnosticSeverity.Error);
}

/// <summary>Keys of the data a diagnostic carries for its code fix (in <see cref="Diagnostic.Properties"/>).</summary>
public static class FixKinds
{
    /// <summary>Which fix: one of the constants below.</summary>
    public const string Kind = "fix";

    /// <summary>The entity to change (metadata name).</summary>
    public const string Entity = "entity";

    /// <summary>An entity property name.</summary>
    public const string Property = "property";

    /// <summary>A replacement name.</summary>
    public const string Name = "name";

    /// <summary>CRUD009: add a public parameterless constructor.</summary>
    public const string AddConstructor = "add-constructor";

    /// <summary>CRUD005: add [Field] next to [Parent].</summary>
    public const string AddField = "add-field";

    /// <summary>CRUD011: add <c>bool IsDeleted</c> to the entity.</summary>
    public const string AddFlag = "add-flag";

    /// <summary>CRUD012: rename the entity property to IsDeleted.</summary>
    public const string RenameFlag = "rename-flag";

    /// <summary>CRUD013: remove [Field] from the soft-delete flag.</summary>
    public const string RemoveField = "remove-field";

    /// <summary>CRUD014: add <c>string? CreatedBy</c> to the entity.</summary>
    public const string AddCreator = "add-creator";

    /// <summary>CRUD016: remove [Restricted] from the key.</summary>
    public const string RemoveRestricted = "remove-restricted";

    /// <summary>CRUD016: use a valid restriction name.</summary>
    public const string RenameRestriction = "rename-restriction";

    /// <summary>CRUD017: make the property type nullable.</summary>
    public const string MakeNullable = "make-nullable";

    /// <summary>CRUD003: remove <c>Sortable = true</c> from a computed column's [Grid].</summary>
    public const string RemoveSortable = "remove-sortable";
}
