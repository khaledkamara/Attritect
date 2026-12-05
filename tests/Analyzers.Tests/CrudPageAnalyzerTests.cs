using System.Globalization;
using System.Collections.Immutable;
using Attritect.Abstractions;
using Attritect.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Attritect.Analyzers.Tests;

public class CrudPageAnalyzerTests
{
    internal const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.ComponentModel.DataAnnotations;
        using Attritect.Abstractions;
        using Attritect.Contracts;
        """;

    internal static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
        .Append(MetadataReference.CreateFromFile(typeof(CrudPageAttribute).Assembly.Location))
        .Append(MetadataReference.CreateFromFile(typeof(ISoftDelete).Assembly.Location))
        .ToArray();

    /// <summary>Compiles <paramref name="source"/> (it must compile) and returns the analyzer's diagnostic ids.</summary>
    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source)
    {
        var compilation = CSharpCompilation.Create("Sample", [CSharpSyntaxTree.ParseText(Usings + source)], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, "The sample doesn't compile: " + string.Join("; ", errors));
        return await compilation.WithAnalyzers([new CrudPageAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<string[]> Ids(string source) => (await Analyze(source)).Select(d => d.Id).OrderBy(i => i, StringComparer.Ordinal).ToArray();

    private const string Domain = """
        public class Category { public int Id { get; set; } public string Name { get; set; } = ""; }
        public class Product
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
            public decimal Price { get; set; }
            public int CategoryId { get; set; }
            public Category? Category { get; set; }
        }
        [CrudPage("categories", Entity = typeof(Category))]
        public class CategoryModel { public int Id { get; set; } [Grid, Field] public string Name { get; set; } = ""; }
        """;

    [Fact]
    public async Task A_valid_page_has_no_diagnostics()
    {
        Assert.Empty(await Ids(Domain + """
            [CrudPage("products", Entity = typeof(Product), DefaultSort = "Name desc", LookupText = "Name")]
            public class ProductModel
            {
                [Key] public int Id { get; set; }
                [Grid(Sortable = true), Search(Op.Contains), Field, Unique] public string Name { get; set; } = "";
                [Grid(Sortable = true), Search(Op.Between), Field] public decimal Price { get; set; }
                [Lookup(typeof(CategoryModel)), Field] public int CategoryId { get; set; }
                [Grid(Sortable = true), Search(Op.StartsWith)] public string? CategoryName { get; set; }   // flattened: Category.Name
                [Computed] public bool CanDelete { get; set; }
            }
            """));
    }

    [Fact]
    public async Task Startup_rules_are_reported_in_the_editor()
    {
        var diagnostics = await Analyze(Domain + """
            [CrudPage("products", Entity = typeof(Product), DefaultSort = "Nope", LookupText = "Price")]
            public class ProductModel
            {
                public int Id { get; set; }
                [Search(Op.Contains)] public decimal Price { get; set; }                     // CRUD004: text search on a number
                [Grid(Sortable = true)] public string? Colour { get; set; }                  // CRUD003: sortable, but unmapped
                [Unique] public string? Sku { get; set; }                                    // CRUD003: unique, but unmapped
                [Parent(typeof(CategoryModel))] public int CategoryId { get; set; }          // CRUD005: parent without [Field]
                [Lookup(typeof(Product)), Field] public int Other { get; set; }              // CRUD008 (+ unmapped is fine: no rule)
            }
            """);
        var ids = diagnostics.Select(d => d.Id).ToList();

        Assert.Contains("CRUD004", ids);
        Assert.Equal(2, ids.Count(i => i == "CRUD003"));
        Assert.Contains("CRUD005", ids);
        Assert.Contains("CRUD008", ids);
        Assert.Contains("CRUD006", ids);   // DefaultSort "Nope"
        Assert.Contains("CRUD007", ids);   // LookupText on a number
        Assert.All(diagnostics.Where(d => d.Id is "CRUD003" or "CRUD004"), d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.Contains(diagnostics, d => d.Id == "CRUD004" && d.GetMessage().Contains("Price", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Page_level_problems()
    {
        Assert.Equal(["CRUD001"], await Ids("""
            [CrudPage("orphans")] public class OrphanModel { public int Id { get; set; } }
            """));
        Assert.Equal(["CRUD002"], await Ids("""
            public class Thing { public int Code { get; set; } }
            [CrudPage("things", Entity = typeof(Thing))] public class ThingModel { public int Code { get; set; } }
            """));
        Assert.Equal(["CRUD009"], await Ids("""
            public class Thing { public int Id { get; set; } }
            [CrudPage("things", Entity = typeof(Thing))] public class ThingModel { public ThingModel(int id) { Id = id; } public int Id { get; set; } }
            """));
        Assert.Equal(["CRUD010", "CRUD010"], await Ids("""
            public class Thing { public int Id { get; set; } }
            [CrudPage("same", Entity = typeof(Thing))] public class FirstModel { public int Id { get; set; } }
            [CrudPage("same", Entity = typeof(Thing))] public class SecondModel { public int Id { get; set; } }
            """));
    }

    [Fact]
    public async Task Soft_delete_rules()
    {
        // A misspelled flag is a warning (the page would silently delete hard).
        var misspelled = await Analyze("""
            public class Note { public int Id { get; set; } public bool IsDelete { get; set; } }
            [CrudPage("notes", Entity = typeof(Note))] public class NoteModel { public int Id { get; set; } }
            """);
        var warning = Assert.Single(misspelled);
        Assert.Equal(("CRUD012", DiagnosticSeverity.Warning), (warning.Id, warning.Severity));

        // Soft without any flag.
        Assert.Equal(["CRUD011"], await Ids("""
            public class Note { public int Id { get; set; } }
            [CrudPage("notes", Entity = typeof(Note), Delete = DeleteMode.Soft)] public class NoteModel { public int Id { get; set; } }
            """));

        // The flag as a form field, a non-bool flag, a read entity without the flag.
        Assert.Equal(["CRUD013"], await Ids("""
            public class Note : ISoftDelete { public int Id { get; set; } public bool IsDeleted { get; set; } }
            [CrudPage("notes", Entity = typeof(Note))] public class NoteModel { public int Id { get; set; } [Field] public bool IsDeleted { get; set; } }
            """));
        Assert.Equal(["CRUD013"], await Ids("""
            public class Note { public int Id { get; set; } public int IsDeleted { get; set; } }
            [CrudPage("notes", Entity = typeof(Note))] public class NoteModel { public int Id { get; set; } }
            """));
        Assert.Equal(["CRUD013"], await Ids("""
            public class Note { public int Id { get; set; } public bool isdeleted { get; set; } }
            public class NoteView { public int Id { get; set; } }
            [CrudPage("notes", Entity = typeof(Note), ReadEntity = typeof(NoteView))] public class NoteModel { public int Id { get; set; } }
            """));

        // Fine: Contracts interface, any-case name, or Hard.
        Assert.Empty(await Ids("""
            public class A : IFullAudited { public int Id { get; set; } public bool IsDeleted { get; set; } public DateTime CreatedAt { get; set; } public string? CreatedBy { get; set; }
                public DateTime? ModifiedAt { get; set; } public string? ModifiedBy { get; set; } public DateTime? DeletedAt { get; set; } public string? DeletedBy { get; set; } }
            public class B { public int Id { get; set; } public bool ISDELETED { get; set; } }
            public class C { public int Id { get; set; } public bool IsDelete { get; set; } }
            [CrudPage("a", Entity = typeof(A))] public class AModel { public int Id { get; set; } }
            [CrudPage("b", Entity = typeof(B), Delete = DeleteMode.Soft)] public class BModel { public int Id { get; set; } }
            [CrudPage("c", Entity = typeof(C), Delete = DeleteMode.Hard)] public class CModel { public int Id { get; set; } }
            """));
    }

    [Fact]
    public async Task Access_rules()
    {
        Assert.Empty(await Ids("""
            public class Order : ICreationAudited { public int Id { get; set; } public int BranchId { get; set; } public decimal? Total { get; set; }
                public DateTime CreatedAt { get; set; } public string? CreatedBy { get; set; } }
            [CrudPage("orders", Entity = typeof(Order)), OwnRows, ScopeBy("BranchId", "branch_id")]
            public class OrderModel { public int Id { get; set; } [Field, Restricted("total")] public decimal? Total { get; set; } }
            """));

        Assert.Equal(["CRUD014", "CRUD015"], await Ids("""
            public class Order { public int Id { get; set; } }
            [CrudPage("orders", Entity = typeof(Order)), OwnRows, ScopeBy("BranchId", "branch_id")]
            public class OrderModel { public int Id { get; set; } }
            """));

        Assert.Equal(["CRUD016", "CRUD016", "CRUD017"], await Ids("""
            public class Order { public int Id { get; set; } public decimal Total { get; set; } public string? Note { get; set; } }
            [CrudPage("orders", Entity = typeof(Order))]
            public class OrderModel
            {
                [Restricted("id")] public int Id { get; set; }
                [Field, Restricted("total")] public decimal Total { get; set; }
                [Field, Restricted("my note")] public string? Note { get; set; }
            }
            """));

        Assert.Equal(["CRUD003", "CRUD018", "CRUD018", "CRUD018"], await Ids("""
            public class Order { public int Id { get; set; } public string? A { get; set; } public int B { get; set; } }
            [CrudPage("orders", Entity = typeof(Order))]
            public class OrderModel
            {
                [ServerSet] public int Id { get; set; }
                [Field, ServerSet] public string? A { get; set; }
                [Computed, ServerSet] public int B { get; set; }
                [ServerSet] public string? Missing { get; set; }
            }
            """));
    
        Assert.Equal(["CRUD019"], await Ids("""
            public class Deal { public int Id { get; set; } public string? CreatedBy { get; set; } }
            public class Activity { public int Id { get; set; } public int DealId { get; set; } }
            public class Visit { public int Id { get; set; } public int DealId { get; set; } }
            public class Call { public int Id { get; set; } public int DealId { get; set; } public Deal? Deal { get; set; } }
            [CrudPage("deals", Entity = typeof(Deal)), OwnRows]
            public class DealModel { public int Id { get; set; } }
            [CrudPage("activities", Entity = typeof(Activity))]
            public class ActivityModel { public int Id { get; set; } [Parent(typeof(DealModel)), Field] public int DealId { get; set; } }
            [CrudPage("visits", Entity = typeof(Visit))]
            public class VisitModel { public int Id { get; set; } [Parent(typeof(DealModel), InheritRowRules = false), Field] public int DealId { get; set; } }
            [CrudPage("calls", Entity = typeof(Call))]
            public class CallModel { public int Id { get; set; } [Parent(typeof(DealModel)), Field] public int DealId { get; set; } }
            """));
    }

    [Fact]
    public async Task Unique_within_must_name_another_mapped_property()
    {
        var diagnostics = await Analyze("""
            public class Rack { public int Id { get; set; } }
            public class Bin { public int Id { get; set; } public int RackId { get; set; } public Rack? Rack { get; set; } public string A { get; set; } = ""; public string B { get; set; } = ""; public string C { get; set; } = ""; public string D { get; set; } = ""; }
            [CrudPage("bins", Entity = typeof(Bin))]
            public class BinModel
            {
                public int Id { get; set; }
                [Field] public int RackId { get; set; }
                [Field, Unique(Within = nameof(RackId))] public string A { get; set; } = "";
                [Field, Unique(Within = "Shelf")] public string B { get; set; } = "";
                [Field, Unique(Within = nameof(C))] public string C { get; set; } = "";
                [Field, Unique(Within = nameof(RackName))] public string D { get; set; } = "";
                [Grid] public string? RackName { get; set; }
            }
            """);

        Assert.Equal(["B", "C", "D"], diagnostics.Where(d => d.Id == "CRUD003").Select(d => d.GetMessage(CultureInfo.InvariantCulture).Split('\'')[1]).Order().ToArray());
        Assert.All(diagnostics.Where(d => d.Id == "CRUD003"), d => Assert.Contains("must name another page property", d.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_sortable_computed_column_gets_its_own_message()
    {
        var diagnostics = await Analyze("""
            public class Product { public int Id { get; set; } }
            [CrudPage("products", Entity = typeof(Product))]
            public class ProductModel { public int Id { get; set; } [Grid(Sortable = true), Computed] public int OnHand { get; set; } }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("CRUD003", diagnostic.Id);
        Assert.Contains("computed columns can't be sorted; remove Sortable", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
