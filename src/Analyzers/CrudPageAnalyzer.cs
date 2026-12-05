using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Attritect.Analyzers;

/// <summary>
/// Checks every <c>[CrudPage]</c> model at compile time with the same rules the engine applies at startup
/// (<c>PageMetadataProvider.Validate</c> and friends), so mistakes show up in the editor instead of when the app starts.
/// Attributes are recognized by name in a namespace ending in <c>.Abstractions</c> (and <c>.Contracts</c> for
/// <c>ISoftDelete</c>), so a product rename doesn't break the checks.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CrudPageAnalyzer : DiagnosticAnalyzer
{
    // Op and DeleteMode values, as declared in the Abstractions enums.
    private const int OpContains = 2;
    private const int OpStartsWith = 3;
    private const int DeleteHard = 1;
    private const int DeleteSoft = 2;

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Diagnostics.MissingEntity, Diagnostics.Key, Diagnostics.Unmapped, Diagnostics.TextOnlySearch, Diagnostics.ParentNotField,
        Diagnostics.DefaultSort, Diagnostics.LookupText, Diagnostics.NotAPage, Diagnostics.NoConstructor, Diagnostics.DuplicateId,
        Diagnostics.SoftWithoutFlag, Diagnostics.MisspelledFlag, Diagnostics.FlagMisuse,
        Diagnostics.OwnRowsWithoutCreator, Diagnostics.ScopeByUnknown, Diagnostics.RestrictedMisuse, Diagnostics.RestrictedNotNullable,
        Diagnostics.ServerSetMisuse, Diagnostics.ParentNavigation);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var ids = new ConcurrentDictionary<string, ConcurrentBag<Location>>(StringComparer.Ordinal);
            start.RegisterSymbolAction(c => AnalyzeType(c, ids), SymbolKind.NamedType);
            start.RegisterCompilationEndAction(end =>
            {
                foreach (var pair in ids.Where(p => p.Value.Count > 1))
                    foreach (var location in pair.Value)
                        end.ReportDiagnostic(Diagnostic.Create(Diagnostics.DuplicateId, location, pair.Key));
            });
        });
    }

    private static void AnalyzeType(SymbolAnalysisContext context, ConcurrentDictionary<string, ConcurrentBag<Location>> ids)
    {
        var model = (INamedTypeSymbol)context.Symbol;
        if (model.TypeKind != TypeKind.Class || model.IsAbstract || model.IsGenericType) return;
        var page = Find(model.GetAttributes(), "CrudPageAttribute");
        if (page is null) return;

        var report = context.ReportDiagnostic;
        var pageLocation = page.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation() ?? model.Locations[0];
        var id = page.ConstructorArguments.Length > 0 ? page.ConstructorArguments[0].Value as string ?? model.Name : model.Name;
        ids.GetOrAdd(id, _ => []).Add(pageLocation);

        if (!model.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public))
            report(Diagnostic.Create(Diagnostics.NoConstructor, model.Locations[0], null, Fix(FixKinds.AddConstructor), model.Name));

        if (Named(page, "Entity") is not INamedTypeSymbol entity)
        {
            report(Diagnostic.Create(Diagnostics.MissingEntity, pageLocation, id));
            return;
        }

        var read = Named(page, "ReadEntity") as INamedTypeSymbol ?? entity;
        var readName = read.Name;
        var properties = ModelProperties(model).ToList();

        // Key: one [Key], or a property named Id; it must map to the entity and the read entity.
        var keys = properties.Where(p => Has(p, "KeyAttribute", "System.ComponentModel.DataAnnotations")).ToList();
        var key = keys.Count > 1 ? null : keys.FirstOrDefault() ?? properties.FirstOrDefault(p => string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase));
        if (keys.Count > 1)
            report(Diagnostic.Create(Diagnostics.Key, keys[1].Locations[0], model.Name, "has more than one [Key]; composite keys aren't supported"));
        else if (key is null)
            report(Diagnostic.Create(Diagnostics.Key, model.Locations[0], model.Name, "needs a [Key] property (or one named Id)"));
        else if (Path(key.Name, entity) is null)
            report(Diagnostic.Create(Diagnostics.Unmapped, key.Locations[0], key.Name, $"the key has no matching property on entity '{entity.Name}'"));
        else if (Path(key.Name, read) is null)
            report(Diagnostic.Create(Diagnostics.Unmapped, key.Locations[0], key.Name, $"the key has no matching property on read entity '{readName}'"));

        foreach (var p in properties)
        {
            var attributes = p.GetAttributes();
            var onRead = Path(p.Name, read);
            var onEntity = Path(p.Name, entity);
            var where = p.Locations[0];

            if (Find(attributes, "SearchAttribute") is { } search)
            {
                if (onRead is null)
                    report(Diagnostic.Create(Diagnostics.Unmapped, where, p.Name, $"[Search] needs a matching property on '{readName}'"));
                else if (search.ConstructorArguments.Length > 0 && search.ConstructorArguments[0].Value is int op
                         && op is OpContains or OpStartsWith && !IsString(onRead[onRead.Count - 1].Type))
                    report(Diagnostic.Create(Diagnostics.TextOnlySearch, where, p.Name, op == OpContains ? "Contains" : "StartsWith"));
            }

            if (Find(attributes, "GridAttribute") is { } grid && Named(grid, "Sortable") is true)
            {
                if (Find(attributes, "ComputedAttribute") is not null)
                    report(Diagnostic.Create(Diagnostics.Unmapped, where, null, Fix(FixKinds.RemoveSortable), p.Name, "computed columns can't be sorted; remove Sortable"));
                else if (onRead is null)
                    report(Diagnostic.Create(Diagnostics.Unmapped, where, p.Name, $"sortable columns need a matching property on '{readName}'"));
            }
            if (Find(attributes, "FilterAttribute") is not null && (onRead is null || onEntity is null))
                report(Diagnostic.Create(Diagnostics.Unmapped, where, p.Name, $"[Filter] needs a matching property on '{readName}' and on the entity"));
            if (Find(attributes, "UniqueAttribute") is { } unique)
            {
                if (onEntity is null)
                    report(Diagnostic.Create(Diagnostics.Unmapped, where, p.Name, "[Unique] needs a matching entity property"));
                else if (Named(unique, "Within") is string within
                         && (within == p.Name || properties.FirstOrDefault(o => o.Name == within) is not { } scope || Path(scope.Name, entity) is not { Count: 1 }))
                    report(Diagnostic.Create(Diagnostics.Unmapped, where, p.Name, $"[Unique(Within = \"{within}\")] must name another page property mapped to an entity column"));
            }
            if (Find(attributes, "ServerSetAttribute") is not null)
            {
                if (key is not null && SymbolEqualityComparer.Default.Equals(p, key))
                    report(Diagnostic.Create(Diagnostics.ServerSetMisuse, where, p.Name, "the key can't be [ServerSet]"));
                else if (Find(attributes, "FieldAttribute") is not null)
                    report(Diagnostic.Create(Diagnostics.ServerSetMisuse, where, p.Name, "remove [Field]: callers can't set a [ServerSet] value, only page events do"));
                else if (Find(attributes, "ComputedAttribute") is not null)
                    report(Diagnostic.Create(Diagnostics.ServerSetMisuse, where, p.Name, "a [Computed] value is never written; remove [ServerSet]"));
                else if (onEntity is null)
                    report(Diagnostic.Create(Diagnostics.Unmapped, where, p.Name, $"[ServerSet] needs a matching property on entity '{entity.Name}'"));
            }

            var parent = Find(attributes, "ParentAttribute");
            if (parent is not null && Find(attributes, "FieldAttribute") is null)
                report(Diagnostic.Create(Diagnostics.ParentNotField, where, null, Fix(FixKinds.AddField), p.Name));
            if (parent is not null && Named(parent, "InheritRowRules") is not false
                && parent.ConstructorArguments.Length > 0 && parent.ConstructorArguments[0].Value is INamedTypeSymbol parentModel
                && Find(parentModel.GetAttributes(), "CrudPageAttribute") is { } parentPage
                && Named(parentPage, "Entity") is INamedTypeSymbol parentEntity
                && (Find(parentModel.GetAttributes(), "OwnRowsAttribute") is not null || Find(parentModel.GetAttributes(), "ScopeByAttribute") is not null))
            {
                var parentId = parentPage.ConstructorArguments.Length > 0 ? parentPage.ConstructorArguments[0].Value as string ?? parentModel.Name : parentModel.Name;
                foreach (var type in new[] { entity, read }.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default))
                    if (!HasPropertyOfType(type, parentEntity))
                        report(Diagnostic.Create(Diagnostics.ParentNavigation, where, id, parentId, type.Name, parentEntity.Name));
            }
            foreach (var target in new[] { parent, Find(attributes, "LookupAttribute") })
            {
                if (target?.ConstructorArguments.Length > 0 && target.ConstructorArguments[0].Value is INamedTypeSymbol targetType
                    && Find(targetType.GetAttributes(), "CrudPageAttribute") is null)
                    report(Diagnostic.Create(Diagnostics.NotAPage, where, p.Name, targetType.Name));
            }
        }

        // DefaultSort ("Name desc, Id").
        if (Named(page, "DefaultSort") is string defaultSort)
        {
            foreach (var part in defaultSort.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var field = part.Trim().Split(' ')[0];
                var property = properties.FirstOrDefault(p => string.Equals(p.Name, field, StringComparison.OrdinalIgnoreCase));
                if (field.Length > 0 && (property is null || Path(property.Name, read) is null))
                    report(Diagnostic.Create(Diagnostics.DefaultSort, pageLocation, id, field, readName));
            }
        }

        // LookupText: a mapped text property.
        if (Named(page, "LookupText") is string lookupText)
        {
            var property = properties.FirstOrDefault(p => string.Equals(p.Name, lookupText, StringComparison.OrdinalIgnoreCase));
            var path = property is null ? null : Path(property.Name, read);
            if (path is null || !IsString(path[path.Count - 1].Type))
                report(Diagnostic.Create(Diagnostics.LookupText, pageLocation, id, lookupText));
        }

        AnalyzeDelete(report, page, pageLocation, id, model, properties, entity, read);
        AnalyzeAccess(report, model, pageLocation, id, properties, key, entity, read);
    }

    private static void AnalyzeDelete(
        Action<Diagnostic> report, AttributeData page, Location pageLocation, string id,
        INamedTypeSymbol model, List<IPropertySymbol> properties, INamedTypeSymbol entity, INamedTypeSymbol read)
    {
        var mode = Named(page, "Delete") is int m ? m : 0;
        if (mode == DeleteHard) return;

        var entityProperties = AllProperties(entity).ToList();
        var implementsContract = entity.AllInterfaces.Any(i => i.Name == "ISoftDelete" && EndsWith(i.ContainingNamespace, "Contracts"));
        var named = entityProperties.FirstOrDefault(p => string.Equals(p.Name, "IsDeleted", StringComparison.OrdinalIgnoreCase));

        if (!implementsContract && named is not null && (named.Type.SpecialType != SpecialType.System_Boolean || named.SetMethod is null))
        {
            report(Diagnostic.Create(Diagnostics.FlagMisuse, pageLocation, id,
                $"'{entity.Name}.{named.Name}' must be a settable bool to be the soft-delete flag (or set Delete = DeleteMode.Hard)"));
            return;
        }

        var flag = implementsContract ? entityProperties.FirstOrDefault(p => p.Name == "IsDeleted") : named;
        if (flag is null)
        {
            if (mode == DeleteSoft)
                report(Diagnostic.Create(Diagnostics.SoftWithoutFlag, pageLocation, null,
                    Fix(FixKinds.AddFlag, (FixKinds.Entity, MetadataName(entity))), id, entity.Name));
            foreach (var look in entityProperties.Where(p => IsBool(p.Type) && p.Name.IndexOf("delet", StringComparison.OrdinalIgnoreCase) >= 0))
                report(Diagnostic.Create(Diagnostics.MisspelledFlag, pageLocation, null,
                    Fix(FixKinds.RenameFlag, (FixKinds.Entity, MetadataName(entity)), (FixKinds.Property, look.Name)), entity.Name, look.Name));
            return;
        }

        if (properties.FirstOrDefault(p => p.Name == flag.Name) is { } asField && Find(asField.GetAttributes(), "FieldAttribute") is not null)
            report(Diagnostic.Create(Diagnostics.FlagMisuse, asField.Locations[0], null, Fix(FixKinds.RemoveField), id,
                $"'{flag.Name}' is managed by the engine (soft delete) and can't be a [Field]"));

        if (!SymbolEqualityComparer.Default.Equals(read, entity)
            && AllProperties(read).FirstOrDefault(p => p.Name == flag.Name) is not { Type.SpecialType: SpecialType.System_Boolean })
            report(Diagnostic.Create(Diagnostics.FlagMisuse, pageLocation, id,
                $"the read entity '{read.Name}' needs 'bool {flag.Name}' too, so deleted rows stay hidden (or set Delete = DeleteMode.Hard)"));
    }

    private static void AnalyzeAccess(
        Action<Diagnostic> report, INamedTypeSymbol model, Location pageLocation, string id,
        List<IPropertySymbol> properties, IPropertySymbol? key, INamedTypeSymbol entity, INamedTypeSymbol read)
    {
        var attributes = model.GetAttributes();
        if (Find(attributes, "OwnRowsAttribute") is not null)
        {
            var creator = entity.AllInterfaces.Any(i => i.Name == "ICreationAudited" && EndsWith(i.ContainingNamespace, "Contracts"))
                          || AllProperties(entity).Any(p => string.Equals(p.Name, "CreatedBy", StringComparison.OrdinalIgnoreCase));
            if (!creator)
                report(Diagnostic.Create(Diagnostics.OwnRowsWithoutCreator, pageLocation, null,
                    Fix(FixKinds.AddCreator, (FixKinds.Entity, MetadataName(entity))), id, entity.Name));
        }

        foreach (var scope in attributes.Where(a => a.AttributeClass?.Name == "ScopeByAttribute" && EndsWith(a.AttributeClass.ContainingNamespace, "Abstractions")))
        {
            if (scope.ConstructorArguments.Length == 0 || scope.ConstructorArguments[0].Value is not string property) continue;
            var location = scope.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? pageLocation;
            foreach (var type in new[] { entity, read }.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default))
                if (!AllProperties(type).Any(p => p.Name == property))
                    report(Diagnostic.Create(Diagnostics.ScopeByUnknown, location, id, property, type.Name));
        }

        foreach (var p in properties)
        {
            var restricted = Find(p.GetAttributes(), "RestrictedAttribute");
            if (restricted is null) continue;
            var name = restricted.ConstructorArguments.Length > 0 ? restricted.ConstructorArguments[0].Value as string : null;
            if (key is not null && SymbolEqualityComparer.Default.Equals(p, key))
                report(Diagnostic.Create(Diagnostics.RestrictedMisuse, p.Locations[0], null, Fix(FixKinds.RemoveRestricted),
                    p.Name, "the key can't be [Restricted]"));
            else if (string.IsNullOrEmpty(name) || name!.Any(ch => !IsNameChar(ch)))
                report(Diagnostic.Create(Diagnostics.RestrictedMisuse, p.Locations[0], null,
                    SafeName(name) is { Length: > 0 } safe ? Fix(FixKinds.RenameRestriction, (FixKinds.Name, safe)) : null,
                    p.Name, $"[Restricted(\"{name}\")] may use letters, digits and '-' only"));
            else if (p.Type.IsValueType && p.Type is not INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
                report(Diagnostic.Create(Diagnostics.RestrictedNotNullable, p.Locations[0], null, Fix(FixKinds.MakeNullable),
                    p.Name, p.Type.ToDisplayString()));
        }
    }

    // ------------------------------------------------------------ fixes

    /// <summary>Tells the code-fix provider which fix applies (and its data), so it doesn't repeat the analysis.</summary>
    private static ImmutableDictionary<string, string?> Fix(string kind, params (string Key, string Value)[] data)
    {
        var builder = ImmutableDictionary.CreateBuilder<string, string?>(StringComparer.Ordinal);
        builder[FixKinds.Kind] = kind;
        foreach (var (key, value) in data) builder[key] = value;
        return builder.ToImmutable();
    }

    /// <summary>The name <c>Compilation.GetTypeByMetadataName</c> finds (<c>Ns.Outer+Inner</c>).</summary>
    private static string MetadataName(INamedTypeSymbol type) =>
        type.ContainingType is { } outer
            ? MetadataName(outer) + "+" + type.MetadataName
            : (type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." : "") + type.MetadataName;

    private static bool IsNameChar(char ch) => char.IsLetterOrDigit(ch) && ch < 128 || ch == '-';

    /// <summary>A restriction name with every run of other characters turned into one '-' ("my note" becomes "my-note").</summary>
    internal static string SafeName(string? name)
    {
        var result = new System.Text.StringBuilder();
        foreach (var ch in name ?? "")
        {
            if (IsNameChar(ch) && ch != '-') result.Append(ch);
            else if (result.Length > 0 && result[result.Length - 1] != '-') result.Append('-');
        }

        return result.ToString().TrimEnd('-');
    }

    // ------------------------------------------------------------ helpers (mirror PageMetadataProvider)

    /// <summary>The entity path of a model property: same name, or a navigation prefix + the rest (e.g. CategoryName → Category.Name).</summary>
    private static List<IPropertySymbol>? Path(string name, ITypeSymbol type)
    {
        var direct = AllProperties(type).FirstOrDefault(p => p.Name == name);
        if (direct is not null) return [direct];

        for (var i = 1; i < name.Length; i++)
        {
            if (!char.IsUpper(name[i])) continue;
            var navigation = AllProperties(type).FirstOrDefault(p => p.Name == name.Substring(0, i));
            if (navigation is null || IsScalar(navigation.Type)) continue;
            var rest = Path(name.Substring(i), navigation.Type);
            if (rest is not null) return [navigation, .. rest];
        }

        return null;
    }

    private static IEnumerable<IPropertySymbol> ModelProperties(INamedTypeSymbol model) =>
        AllProperties(model).Where(p => p.GetMethod is not null);

    private static IEnumerable<IPropertySymbol> AllProperties(ITypeSymbol type)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
            foreach (var p in t.GetMembers().OfType<IPropertySymbol>())
                if (!p.IsStatic && !p.IsIndexer && p.DeclaredAccessibility == Accessibility.Public && seen.Add(p.Name))
                    yield return p;
    }

    private static bool IsScalar(ITypeSymbol type)
    {
        var t = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n ? n.TypeArguments[0] : type;
        if (t.SpecialType != SpecialType.None || t.TypeKind == TypeKind.Enum) return true;   // primitives, string, decimal, DateTime
        if (t is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte }) return true;
        return t.ContainingNamespace?.ToDisplayString() == "System" && t.Name is "Guid" or "DateTimeOffset" or "DateOnly" or "TimeOnly" or "TimeSpan";
    }

    private static bool IsString(ITypeSymbol type) => type.SpecialType == SpecialType.System_String;

    private static bool IsBool(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_Boolean
        || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n && n.TypeArguments[0].SpecialType == SpecialType.System_Boolean;

    private static AttributeData? Find(ImmutableArray<AttributeData> attributes, string name) =>
        attributes.FirstOrDefault(a => a.AttributeClass?.Name == name && EndsWith(a.AttributeClass.ContainingNamespace, "Abstractions"));

    private static bool HasPropertyOfType(INamedTypeSymbol type, ITypeSymbol target)
    {
        for (var t = (ITypeSymbol?)type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
            if (t.GetMembers().OfType<IPropertySymbol>().Any(p => !p.IsStatic && SymbolEqualityComparer.Default.Equals(p.Type.WithNullableAnnotation(NullableAnnotation.None), target.WithNullableAnnotation(NullableAnnotation.None))))
                return true;
        return false;
    }

    private static bool Has(IPropertySymbol property, string name, string ns) =>
        property.GetAttributes().Any(a => a.AttributeClass?.Name == name && a.AttributeClass.ContainingNamespace?.ToDisplayString() == ns);

    private static object? Named(AttributeData attribute, string name)
    {
        foreach (var pair in attribute.NamedArguments)
            if (pair.Key == name) return pair.Value.Value;
        return null;
    }

    private static bool EndsWith(INamespaceSymbol? ns, string last) =>
        ns is not null && (ns.Name == last || ns.ToDisplayString().EndsWith("." + last, StringComparison.Ordinal));
}
