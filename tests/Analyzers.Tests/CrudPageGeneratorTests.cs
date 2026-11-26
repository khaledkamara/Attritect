using System.Reflection;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Contracts;
using ArchitectureEngine.Core.Services;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ArchitectureEngine.Analyzers.Tests;

public class CrudPageGeneratorTests
{
    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
        .Append(MetadataReference.CreateFromFile(typeof(CrudPageAttribute).Assembly.Location))
        .Append(MetadataReference.CreateFromFile(typeof(ISoftDelete).Assembly.Location))
        .Append(MetadataReference.CreateFromFile(typeof(CrudService<,>).Assembly.Location))
        .ToArray();

    private const string Source = """
        using System.Threading;
        using System.Threading.Tasks;
        using ArchitectureEngine.Abstractions;
        using ArchitectureEngine.Core.Mapping;

        namespace Shop;

        public class Course { public int Id { get; set; } public string Name { get; set; } = ""; public int DurationWeeks { get; set; } }

        [CrudPage("courses", Entity = typeof(Course), Permission = "catalog")]
        public class CourseModel
        {
            public int Id { get; set; }
            [Field] public string Name { get; set; } = "";
            [Field] public int DurationWeeks { get; set; }
            public string? URLSlug { get; set; }
        }

        public class CourseMapper : PageMapper<CourseModel, Course> { }
        public class CourseEvents : CrudPageEvents<CourseModel> { }
        public class AuditBehavior<TModel> : ICrudBehavior<TModel> where TModel : class { }
        public class CreatedHandler : ICrudEventHandler<ICreated> { public Task HandleAsync(ICreated e, CancellationToken ct) => Task.CompletedTask; }

        public abstract class NotRegistered : ICrudEventHandler<ICreated> { public abstract Task HandleAsync(ICreated e, CancellationToken ct); }
        public class PlainClass { }
        public class Outer { private class Hidden : ICrudEventHandler<ICreated> { public Task HandleAsync(ICreated e, CancellationToken ct) => Task.CompletedTask; } }
        """;

    private static (Compilation Output, GeneratorDriverRunResult Run) Generate(string source)
    {
        var input = CSharpCompilation.Create("Shop", [CSharpSyntaxTree.ParseText(source)], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(new CrudPageGenerator()).RunGeneratorsAndUpdateCompilation(input, out var output, out _);
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, "The generated code doesn't compile: " + string.Join("; ", errors));
        return (output, driver.GetRunResult());
    }

    [Fact]
    public void The_catalog_lists_exactly_the_types_the_engine_registers()
    {
        var (_, run) = Generate(Source);
        var catalog = run.GeneratedTrees.Single(t => t.FilePath.EndsWith("CrudPageCatalog.g.cs", StringComparison.Ordinal)).ToString();

        foreach (var expected in new[] { "global::Shop.CourseModel", "global::Shop.CourseMapper", "global::Shop.CourseEvents", "global::Shop.AuditBehavior<>", "global::Shop.CreatedHandler" })
            Assert.Contains($"typeof({expected})", catalog, StringComparison.Ordinal);
        foreach (var excluded in new[] { "NotRegistered", "PlainClass", "Hidden", "Shop.Course)" })
            Assert.DoesNotContain(excluded, catalog, StringComparison.Ordinal);
    }

    [Fact]
    public void Typed_names_match_the_api_names()
    {
        var (output, _) = Generate(Source);
        using var stream = new MemoryStream();
        Assert.True(output.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success);
        var assembly = Assembly.Load(stream.ToArray());

        string Const(string type, string name) => (string)assembly.GetType(type, throwOnError: true)!.GetField(name)!.GetRawConstantValue()!;
        Assert.Equal("courses", Const("Shop.CrudPages+Course", "Id"));
        Assert.Equal("catalog", Const("Shop.CrudPages+Course", "Permission"));
        Assert.Equal("durationWeeks", Const("Shop.CrudPages+Course+Fields", "DurationWeeks"));
        Assert.Equal("urlSlug", Const("Shop.CrudPages+Course+Fields", "URLSlug"));   // same camelCase as System.Text.Json
        Assert.Equal("crud:catalog:view", Const("Shop.CrudPages+Course+Claims", "View"));
        Assert.Equal("crud:catalog:*", Const("Shop.CrudPages+Course+Claims", "All"));

        var catalog = assembly.GetCustomAttribute<CrudPageCatalogAttribute>();
        Assert.NotNull(catalog);
        Assert.Contains(catalog.Types, t => t.Name == "CourseModel");
    }

    [Theory]
    [InlineData("Name", "name")]
    [InlineData("DurationWeeks", "durationWeeks")]
    [InlineData("ID", "id")]
    [InlineData("URLSlug", "urlSlug")]
    [InlineData("already", "already")]
    public void Camel_case_matches_System_Text_Json(string name, string expected)
    {
        Assert.Equal(expected, CrudPageGenerator.CamelCase(name));
        Assert.Equal(System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(name), CrudPageGenerator.CamelCase(name));
    }

    [Fact]
    public void Projects_without_pages_get_no_catalog()
    {
        var (_, run) = Generate("namespace Empty; public class Nothing { }");
        Assert.Empty(run.GeneratedTrees);
    }

    [Fact]
    public void Field_writers_assign_directly_and_leave_the_rest_to_the_engine()
    {
        var (output, run) = Generate("""
            using ArchitectureEngine.Abstractions;
            namespace Shop;
            public enum Level { Low, High }
            public class Item
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
                public int? Stock { get; set; }
                public long Weight { get; set; }
                public Level Level { get; set; }
                public decimal Price { get; private set; }     // private setter: the engine reports it
                public int Count { get; set; }
                public string Code { get; init; } = "";        // init-only
            }
            [CrudPage("items", Entity = typeof(Item))]
            public class ItemModel
            {
                public int Id { get; set; }
                [Field] public string Name { get; set; } = "";
                [Field] public int Stock { get; set; }          // int -> int?: implicit
                [Field] public int Weight { get; set; }         // int -> long: implicit numeric
                [Field] public Level Level { get; set; }
                [Field] public decimal Price { get; set; }
                [Field] public int? Count { get; set; }         // int? -> int: narrowing, left to the engine
                [Field] public string Code { get; set; } = "";
                public string? Note { get; set; }               // not a field
            }
            """);
        var writer = run.GeneratedTrees.Single(t => t.FilePath.EndsWith("_FieldWriter.g.cs", StringComparison.Ordinal)).ToString();
        foreach (var name in new[] { "Name", "Stock", "Weight", "Level" })
            Assert.Contains($"entity.@{name} = model.@{name};", writer, StringComparison.Ordinal);
        foreach (var name in new[] { "Price", "Count", "Code", "Note", "Id" })
            Assert.DoesNotContain($"entity.@{name} =", writer, StringComparison.Ordinal);

        // The catalog lists the writer, and the writer does what it says.
        var catalog = run.GeneratedTrees.Single(t => t.FilePath.EndsWith("CrudPageCatalog.g.cs", StringComparison.Ordinal)).ToString();
        Assert.Contains("typeof(global::CrudEngineGenerated.Shop_ItemModel_FieldWriter)", catalog, StringComparison.Ordinal);

        using var stream = new MemoryStream();
        Assert.True(output.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success);
        var assembly = Assembly.Load(stream.ToArray());
        var model = Activator.CreateInstance(assembly.GetType("Shop.ItemModel")!)!;
        var entity = Activator.CreateInstance(assembly.GetType("Shop.Item")!)!;
        model.GetType().GetProperty("Name")!.SetValue(model, "Bolt");
        model.GetType().GetProperty("Stock")!.SetValue(model, 7);
        var instance = Activator.CreateInstance(assembly.GetType("CrudEngineGenerated.Shop_ItemModel_FieldWriter")!, nonPublic: true)!;
        var tryWrite = instance.GetType().GetMethod("TryWrite")!;
        Assert.True((bool)tryWrite.Invoke(instance, ["Name", model, entity])!);
        Assert.True((bool)tryWrite.Invoke(instance, ["Stock", model, entity])!);
        Assert.False((bool)tryWrite.Invoke(instance, ["Price", model, entity])!);
        Assert.Equal("Bolt", entity.GetType().GetProperty("Name")!.GetValue(entity));
        Assert.Equal(7, entity.GetType().GetProperty("Stock")!.GetValue(entity));
    }
}
