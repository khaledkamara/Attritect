using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Attritect.Analyzers.Tests;

/// <summary>Each quick fix: applied the way the IDE does, then the result must compile and the diagnostic must be gone.</summary>
public class CodeFixTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly CSharpCompilationOptions Options =
        new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);

    /// <summary>A solution with the page project (and, optionally, a separate Domain project it references).</summary>
    private static (Solution Solution, DocumentId Page, DocumentId? Domain) Create(string pageSource, string? domainSource = null)
    {
        var workspace = new AdhocWorkspace();
        var solution = workspace.CurrentSolution;
        ProjectId? domainProject = null;
        DocumentId? domainDocument = null;
        if (domainSource is not null)
        {
            domainProject = ProjectId.CreateNewId();
            solution = solution.AddProject(ProjectInfo.Create(domainProject, VersionStamp.Create(), "Domain", "Domain", LanguageNames.CSharp,
                compilationOptions: Options, metadataReferences: CrudPageAnalyzerTests.References));
            domainDocument = DocumentId.CreateNewId(domainProject);
            solution = solution.AddDocument(domainDocument, "Domain.cs", SourceText.From(CrudPageAnalyzerTests.Usings + domainSource));
        }

        var pageProject = ProjectId.CreateNewId();
        solution = solution.AddProject(ProjectInfo.Create(pageProject, VersionStamp.Create(), "Pages", "Pages", LanguageNames.CSharp,
            compilationOptions: Options, metadataReferences: CrudPageAnalyzerTests.References,
            projectReferences: domainProject is null ? [] : [new ProjectReference(domainProject)]));
        var pageDocument = DocumentId.CreateNewId(pageProject);
        solution = solution.AddDocument(pageDocument, "Pages.cs", SourceText.From(CrudPageAnalyzerTests.Usings + pageSource));
        return (solution, pageDocument, domainDocument);
    }

    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(Project project)
    {
        var compilation = (await project.GetCompilationAsync(Ct))!;
        return await compilation.WithAnalyzers([new CrudPageAnalyzer()]).GetAnalyzerDiagnosticsAsync(Ct);
    }

    /// <summary>Applies the one fix offered for the first <paramref name="id"/> diagnostic; checks the outcome.</summary>
    private static async Task<(Solution Solution, string Title)> Apply(Solution solution, DocumentId page, string id)
    {
        var document = solution.GetDocument(page)!;
        var diagnostic = (await Diagnostics(document.Project)).First(d => d.Id == id);
        var actions = new List<CodeAction>();
        await new CrudPageCodeFixProvider().RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), Ct));
        var action = Assert.Single(actions);
        var operations = await action.GetOperationsAsync(Ct);
        var fixedSolution = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;

        foreach (var project in fixedSolution.Projects)
        {
            var errors = (await project.GetCompilationAsync(Ct))!.GetDiagnostics(Ct).Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            Assert.True(errors.Count == 0, $"'{action.Title}' broke the build: " + string.Join("; ", errors));
        }

        Assert.DoesNotContain(await Diagnostics(fixedSolution.GetDocument(page)!.Project), d => d.Id == id);
        return (fixedSolution, action.Title);
    }

    private static async Task<string> Text(Solution solution, DocumentId id) => (await solution.GetDocument(id)!.GetTextAsync(Ct)).ToString();

    private const string Category = """
        public class Category { public int Id { get; set; } public string Name { get; set; } = ""; }
        [CrudPage("categories", Entity = typeof(Category))] public class CategoryModel { public int Id { get; set; } }
        """;

    [Fact]
    public async Task Parent_key_gets_Field()
    {
        var (solution, page, _) = Create(Category + """
            public class Item { public int Id { get; set; } public int CategoryId { get; set; } }
            [CrudPage("items", Entity = typeof(Item))]
            public class ItemModel
            {
                public int Id { get; set; }
                [Parent(typeof(CategoryModel))] public int CategoryId { get; set; }
            }
            """);
        var (fixedSolution, title) = await Apply(solution, page, "CRUD005");
        Assert.Equal("Add [Field]", title);
        Assert.Contains("[Parent(typeof(CategoryModel)), Field] public int CategoryId", await Text(fixedSolution, page), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Page_model_gets_a_public_parameterless_constructor()
    {
        var (solution, page, _) = Create("""
            public class Thing { public int Id { get; set; } }
            [CrudPage("things", Entity = typeof(Thing))]
            public class ThingModel
            {
                public ThingModel(int id) { Id = id; }
                public int Id { get; set; }
            }
            """);
        var text = await Text((await Apply(solution, page, "CRUD009")).Solution, page);
        Assert.Contains("public ThingModel()", text, StringComparison.Ordinal);
        Assert.Contains("public ThingModel(int id)", text, StringComparison.Ordinal);

        // An existing private one is made public instead.
        (solution, page, _) = Create("""
            public class Thing { public int Id { get; set; } }
            [CrudPage("things", Entity = typeof(Thing))]
            public class ThingModel
            {
                private ThingModel() { }
                public int Id { get; set; }
            }
            """);
        text = await Text((await Apply(solution, page, "CRUD009")).Solution, page);
        Assert.Contains("public ThingModel() { }", text, StringComparison.Ordinal);
        Assert.DoesNotContain("private", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Soft_delete_flag_is_added_to_the_entity_in_its_own_project()
    {
        var (solution, page, domain) = Create(
            """
            [CrudPage("notes", Entity = typeof(Note), Delete = DeleteMode.Soft)]
            public class NoteModel { public int Id { get; set; } }
            """,
            """
            public class Note
            {
                public int Id { get; set; }
            }
            """);
        var (fixedSolution, title) = await Apply(solution, page, "CRUD011");
        Assert.Equal("Add 'bool IsDeleted' to Note", title);
        Assert.Contains("public bool IsDeleted { get; set; }", await Text(fixedSolution, domain!), StringComparison.Ordinal);
        Assert.DoesNotContain("IsDeleted", await Text(fixedSolution, page), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Misspelled_flag_is_renamed_everywhere()
    {
        var (solution, page, _) = Create("""
            public class Note
            {
                public int Id { get; set; }
                public bool IsDelete { get; set; }
                public void Archive() => IsDelete = true;
            }
            [CrudPage("notes", Entity = typeof(Note))] public class NoteModel { public int Id { get; set; } }
            """);
        var (fixedSolution, title) = await Apply(solution, page, "CRUD012");
        Assert.Equal("Rename 'IsDelete' to 'IsDeleted'", title);
        var text = await Text(fixedSolution, page);
        Assert.Contains("public bool IsDeleted { get; set; }", text, StringComparison.Ordinal);
        Assert.Contains("Archive() => IsDeleted = true", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Flag_used_as_a_field_loses_Field()
    {
        var (solution, page, _) = Create("""
            public class Note : ISoftDelete { public int Id { get; set; } public bool IsDeleted { get; set; } }
            [CrudPage("notes", Entity = typeof(Note))]
            public class NoteModel
            {
                public int Id { get; set; }
                [Field] public bool IsDeleted { get; set; }
            }
            """);
        var text = await Text((await Apply(solution, page, "CRUD013")).Solution, page);
        Assert.DoesNotContain("[Field]", text, StringComparison.Ordinal);
        Assert.Contains("    public bool IsDeleted { get; set; }", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Own_rows_get_a_creator_on_the_entity()
    {
        var (solution, page, _) = Create("""
            public class Order { public int Id { get; set; } }
            [CrudPage("orders", Entity = typeof(Order)), OwnRows]
            public class OrderModel { public int Id { get; set; } }
            """);
        var text = await Text((await Apply(solution, page, "CRUD014")).Solution, page);
        Assert.Contains("public string? CreatedBy { get; set; }", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restricted_misuse_and_non_nullable_are_fixed()
    {
        const string Entity = "public class Order { public int Id { get; set; } public decimal Total { get; set; } public string? Note { get; set; } }\n";

        var (solution, page, _) = Create(Entity + """
            [CrudPage("orders", Entity = typeof(Order))]
            public class OrderModel { [Restricted("id")] public int Id { get; set; } }
            """);
        var (fixedSolution, title) = await Apply(solution, page, "CRUD016");
        Assert.Equal("Remove [Restricted]", title);
        Assert.Contains("public class OrderModel { public int Id", await Text(fixedSolution, page), StringComparison.Ordinal);

        (solution, page, _) = Create(Entity + """
            [CrudPage("orders", Entity = typeof(Order))]
            public class OrderModel { public int Id { get; set; } [Field, Restricted("my note!")] public string? Note { get; set; } }
            """);
        (fixedSolution, title) = await Apply(solution, page, "CRUD016");
        Assert.Equal("Use [Restricted(\"my-note\")]", title);
        Assert.Contains("[Field, Restricted(\"my-note\")]", await Text(fixedSolution, page), StringComparison.Ordinal);

        (solution, page, _) = Create(Entity + """
            [CrudPage("orders", Entity = typeof(Order))]
            public class OrderModel { public int Id { get; set; } [Field, Restricted("total")] public decimal Total { get; set; } }
            """);
        (fixedSolution, title) = await Apply(solution, page, "CRUD017");
        Assert.Equal("Make it 'decimal?'", title);
        Assert.Contains("public decimal? Total { get; set; }", await Text(fixedSolution, page), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("my note", "my-note")]
    [InlineData("  sal  ary!! ", "sal-ary")]
    [InlineData("a_b", "a-b")]
    [InlineData("راتب", "")]
    public void Safe_restriction_names(string name, string expected) => Assert.Equal(expected, CrudPageAnalyzer.SafeName(name));

    [Fact]
    public async Task Sortable_is_removed_from_a_computed_column()
    {
        const string Entity = "public class Product { public int Id { get; set; } }\n";

        var (solution, page, _) = Create(Entity + """
            [CrudPage("products", Entity = typeof(Product))]
            public class ProductModel { public int Id { get; set; } [Grid(Sortable = true), Computed] public int OnHand { get; set; } }
            """);
        var (fixedSolution, title) = await Apply(solution, page, "CRUD003");
        Assert.Equal("Remove Sortable", title);
        Assert.Contains("[Grid, Computed] public int OnHand", await Text(fixedSolution, page), StringComparison.Ordinal);

        (solution, page, _) = Create(Entity + """
            [CrudPage("products", Entity = typeof(Product))]
            public class ProductModel { public int Id { get; set; } [Grid(Sortable = true, Title = "On hand"), Computed] public int OnHand { get; set; } }
            """);
        (fixedSolution, _) = await Apply(solution, page, "CRUD003");
        Assert.Contains("[Grid(Title = \"On hand\"), Computed]", await Text(fixedSolution, page), StringComparison.Ordinal);
    }
}
