using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Rename;

namespace Attritect.Analyzers;

/// <summary>
/// Light-bulb fixes for the page checks. The analyzer puts the fix to apply (and its data) in each diagnostic's
/// properties (<see cref="FixKinds"/>); diagnostics without that data have no automatic fix.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CrudPageCodeFixProvider)), Shared]
public sealed class CrudPageCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create(
        Diagnostics.ParentNotField.Id, Diagnostics.NoConstructor.Id, Diagnostics.SoftWithoutFlag.Id, Diagnostics.MisspelledFlag.Id,
        Diagnostics.FlagMisuse.Id, Diagnostics.OwnRowsWithoutCreator.Id, Diagnostics.RestrictedMisuse.Id, Diagnostics.RestrictedNotNullable.Id,
        Diagnostics.Unmapped.Id);

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null) return;

        foreach (var diagnostic in context.Diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue(FixKinds.Kind, out var kind) || kind is null) continue;
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            var property = node.FirstAncestorOrSelf<PropertyDeclarationSyntax>();
            var document = context.Document;
            diagnostic.Properties.TryGetValue(FixKinds.Entity, out var entity);
            diagnostic.Properties.TryGetValue(FixKinds.Property, out var entityProperty);
            diagnostic.Properties.TryGetValue(FixKinds.Name, out var name);

            switch (kind)
            {
                case FixKinds.AddField when property is not null && FindAttribute(property, "Parent") is { } parent:
                    Register(context, diagnostic, "Add [Field]", kind, ct => Replace(document, root, property, AddAttributeNextTo(property, parent, "Field")));
                    break;

                case FixKinds.RemoveField when property is not null && FindAttribute(property, "Field") is { } field:
                    Register(context, diagnostic, "Remove [Field]", kind, ct => Replace(document, root, property, RemoveAttribute(property, field)));
                    break;

                case FixKinds.RemoveSortable when property is not null && FindAttribute(property, "Grid") is { ArgumentList: { } arguments } grid
                                                 && arguments.Arguments.FirstOrDefault(a => a.NameEquals?.Name.Identifier.ValueText == "Sortable") is { } sortable:
                {
                    var newGrid = arguments.Arguments.Count == 1
                        ? grid.WithArgumentList(null)
                        : grid.WithArgumentList(arguments.WithArguments(arguments.Arguments.Remove(sortable)));
                    Register(context, diagnostic, "Remove Sortable", kind, ct => Replace(document, root, property, property.ReplaceNode(grid, newGrid)));
                    break;
                }

                case FixKinds.RemoveRestricted when property is not null && FindAttribute(property, "Restricted") is { } restricted:
                    Register(context, diagnostic, "Remove [Restricted]", kind, ct => Replace(document, root, property, RemoveAttribute(property, restricted)));
                    break;

                case FixKinds.RenameRestriction when property is not null && name is not null
                                                    && FindAttribute(property, "Restricted") is { ArgumentList.Arguments.Count: > 0 } restricted:
                {
                    var argument = restricted.ArgumentList!.Arguments[0];
                    var renamed = property.ReplaceNode(argument, argument.WithExpression(
                        SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(name))
                            .WithTriviaFrom(argument.Expression)));
                    Register(context, diagnostic, $"Use [Restricted(\"{name}\")]", kind + name, ct => Replace(document, root, property, renamed));
                    break;
                }

                case FixKinds.MakeNullable when property is not null && property.Type is not NullableTypeSyntax:
                {
                    var nullable = property.WithType(SyntaxFactory.NullableType(property.Type.WithoutTrailingTrivia())
                        .WithTrailingTrivia(property.Type.GetTrailingTrivia()));
                    Register(context, diagnostic, $"Make it '{property.Type.WithoutTrivia()}?'", kind, ct => Replace(document, root, property, nullable));
                    break;
                }

                case FixKinds.AddConstructor when node.FirstAncestorOrSelf<ClassDeclarationSyntax>() is { ParameterList: null } type:
                    Register(context, diagnostic, "Add a public parameterless constructor", kind,
                        ct => Replace(document, root, type, AddConstructor(type)));
                    break;

                case FixKinds.AddFlag when entity is not null:
                    context.RegisterCodeFix(CodeAction.Create($"Add 'bool IsDeleted' to {Short(entity)}",
                        ct => AddEntityPropertyAsync(document, entity, "public bool IsDeleted { get; set; }", ct), kind), diagnostic);
                    break;

                case FixKinds.AddCreator when entity is not null:
                    context.RegisterCodeFix(CodeAction.Create($"Add 'string? CreatedBy' to {Short(entity)}",
                        ct => AddEntityPropertyAsync(document, entity, "public string? CreatedBy { get; set; }", ct), kind), diagnostic);
                    break;

                case FixKinds.RenameFlag when entity is not null && entityProperty is not null:
                    context.RegisterCodeFix(CodeAction.Create($"Rename '{entityProperty}' to 'IsDeleted'",
                        ct => RenameEntityPropertyAsync(document, entity, entityProperty, "IsDeleted", ct), kind + entityProperty), diagnostic);
                    break;
            }
        }
    }

    private static void Register(CodeFixContext context, Diagnostic diagnostic, string title, string key, Func<CancellationToken, Task<Document>> fix) =>
        context.RegisterCodeFix(CodeAction.Create(title, fix, key), diagnostic);

    private static Task<Document> Replace(Document document, SyntaxNode root, SyntaxNode oldNode, SyntaxNode newNode) =>
        Formatter.FormatAsync(document.WithSyntaxRoot(root.ReplaceNode(oldNode, newNode.WithAdditionalAnnotations(Formatter.Annotation))),
            Formatter.Annotation);

    // ------------------------------------------------------------ attributes

    /// <summary>The attribute named <paramref name="name"/> (or <c>nameAttribute</c>, possibly qualified) on the property.</summary>
    private static AttributeSyntax? FindAttribute(PropertyDeclarationSyntax property, string name) =>
        property.AttributeLists.SelectMany(l => l.Attributes).FirstOrDefault(a => SimpleName(a.Name) is { } n && (n == name || n == name + "Attribute"));

    private static string? SimpleName(NameSyntax name) => name switch
    {
        QualifiedNameSyntax q => q.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
        SimpleNameSyntax s => s.Identifier.ValueText,
        _ => null,
    };

    /// <summary>Adds <c>[name]</c> to the list holding <paramref name="sibling"/>, qualified the same way.</summary>
    private static PropertyDeclarationSyntax AddAttributeNextTo(PropertyDeclarationSyntax property, AttributeSyntax sibling, string name)
    {
        NameSyntax newName = sibling.Name is QualifiedNameSyntax q
            ? q.WithRight(SyntaxFactory.IdentifierName(name))
            : SyntaxFactory.IdentifierName(name);
        var list = (AttributeListSyntax)sibling.Parent!;
        return property.ReplaceNode(list, list.AddAttributes(SyntaxFactory.Attribute(newName.WithoutTrivia())));
    }

    /// <summary>Removes the attribute, and its list when it was the only one there (keeping the property's leading trivia).</summary>
    private static PropertyDeclarationSyntax RemoveAttribute(PropertyDeclarationSyntax property, AttributeSyntax attribute)
    {
        var list = (AttributeListSyntax)attribute.Parent!;
        if (list.Attributes.Count > 1)
            return property.ReplaceNode(list, list.WithAttributes(list.Attributes.Remove(attribute)));

        var index = property.AttributeLists.IndexOf(list);
        var lists = property.AttributeLists.RemoveAt(index);
        var updated = property.WithAttributeLists(lists);
        // The removed list carried the property's indentation (first list) or its own line break: keep the first one's.
        return index == 0 ? updated.WithLeadingTrivia(list.GetLeadingTrivia()) : updated;
    }

    // ------------------------------------------------------------ constructor

    private static ClassDeclarationSyntax AddConstructor(ClassDeclarationSyntax type)
    {
        var existing = type.Members.OfType<ConstructorDeclarationSyntax>()
            .FirstOrDefault(c => c.ParameterList.Parameters.Count == 0 && !c.Modifiers.Any(SyntaxKind.StaticKeyword));
        if (existing is not null)
        {
            // Make the existing one public.
            var modifiers = SyntaxFactory.TokenList(existing.Modifiers.Where(m => !m.IsKind(SyntaxKind.PrivateKeyword)
                && !m.IsKind(SyntaxKind.ProtectedKeyword) && !m.IsKind(SyntaxKind.InternalKeyword)))
                .Insert(0, SyntaxFactory.Token(SyntaxKind.PublicKeyword).WithTrailingTrivia(SyntaxFactory.Space));
            return type.ReplaceNode(existing, existing.WithModifiers(modifiers).WithLeadingTrivia(existing.GetLeadingTrivia()));
        }

        var constructor = SyntaxFactory.ConstructorDeclaration(type.Identifier.WithoutTrivia())
            .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.PublicKeyword)))
            .WithBody(SyntaxFactory.Block())
            .WithAdditionalAnnotations(Formatter.Annotation);
        var firstNonField = type.Members.FirstOrDefault(m => m is not FieldDeclarationSyntax);
        return firstNonField is null ? type.AddMembers(constructor) : type.InsertNodesBefore(firstNonField, [constructor]);
    }

    // ------------------------------------------------------------ entity changes (possibly in another project)

    private static string Short(string metadataName)
    {
        var start = Math.Max(metadataName.LastIndexOf('.'), metadataName.LastIndexOf('+')) + 1;
        return metadataName.Substring(start);
    }

    /// <summary>The entity's declaration in source (any project of the solution), or null when it comes from a package.</summary>
    private static async Task<(INamedTypeSymbol Symbol, TypeDeclarationSyntax Syntax, Document Document)?> FindEntityAsync(
        Document document, string metadataName, CancellationToken ct)
    {
        var compilation = await document.Project.GetCompilationAsync(ct).ConfigureAwait(false);
        if (compilation?.GetTypeByMetadataName(metadataName) is not { } symbol) return null;
        var source = await SymbolFinder.FindSourceDefinitionAsync(symbol, document.Project.Solution, ct).ConfigureAwait(false) as INamedTypeSymbol
                     ?? symbol;
        foreach (var reference in source.DeclaringSyntaxReferences)
        {
            if (await reference.GetSyntaxAsync(ct).ConfigureAwait(false) is not TypeDeclarationSyntax syntax) continue;
            if (document.Project.Solution.GetDocument(syntax.SyntaxTree) is { } target) return (source, syntax, target);
        }

        return null;
    }

    private static async Task<Solution> AddEntityPropertyAsync(Document document, string entity, string member, CancellationToken ct)
    {
        var solution = document.Project.Solution;
        if (await FindEntityAsync(document, entity, ct).ConfigureAwait(false) is not { } found) return solution;

        var property = SyntaxFactory.ParseMemberDeclaration(member)!.WithAdditionalAnnotations(Formatter.Annotation);
        var root = await found.Document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        var updated = found.Document.WithSyntaxRoot(root!.ReplaceNode(found.Syntax, found.Syntax.AddMembers(property)));
        updated = await Formatter.FormatAsync(updated, Formatter.Annotation, cancellationToken: ct).ConfigureAwait(false);
        return updated.Project.Solution;
    }

    private static async Task<Solution> RenameEntityPropertyAsync(Document document, string entity, string from, string to, CancellationToken ct)
    {
        var solution = document.Project.Solution;
        if (await FindEntityAsync(document, entity, ct).ConfigureAwait(false) is not { } found) return solution;
        var property = found.Symbol.GetMembers(from).OfType<IPropertySymbol>().FirstOrDefault();
        return property is null
            ? solution
            : await Renamer.RenameSymbolAsync(solution, property, new SymbolRenameOptions(), to, ct).ConfigureAwait(false);
    }
}
