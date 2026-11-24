using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Metadata;

namespace ArchitectureEngine.Core.Tests;

public class RelationsMetadataTests
{
    private static PageMetadata Build(Type t) => new PageMetadataProvider().Build(t);

    [Fact]
    public void Lookup_and_parent_keys_are_filterable_and_children_are_known()
    {
        var registry = new PageRegistry([Build(typeof(ShelfModel)), Build(typeof(BookModel))]);
        var books = registry.GetByModel(typeof(BookModel));
        var shelves = registry.GetByModel(typeof(ShelfModel));

        Assert.Equal(Op.Eq, books.Find("ShelfId")!.Search!.Op);
        Assert.Same(books.Find("ShelfId"), books.ParentProperty);
        Assert.Equal("books", Assert.Single(registry.ChildrenOf(shelves)).Page.Id);
        Assert.Equal("Label", shelves.LookupText!.Name);
    }

    [Fact]
    public void Reference_to_an_unregistered_page_is_a_startup_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new PageRegistry([Build(typeof(BookModel))]));
        Assert.Contains("isn't a registered page model", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Key_type_mismatch_is_a_startup_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new PageRegistry([Build(typeof(ShelfModel)), Build(typeof(WrongTypeModel))]));
        Assert.Contains("keys are Int32", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Lookup_target_without_text_is_a_startup_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new PageRegistry([Build(typeof(NoTextModel)), Build(typeof(PointsAtNoTextModel))]));
        Assert.Contains("LookupText", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parent_key_must_be_a_field()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(typeof(ParentNotFieldModel)));
        Assert.Contains("must also be a [Field]", ex.Message, StringComparison.Ordinal);
    }

    public class Shelf { public int Id { get; set; } public string Label { get; set; } = ""; }
    public class Book { public int Id { get; set; } public int ShelfId { get; set; } public string Title { get; set; } = ""; public string Code { get; set; } = ""; }
    public class Counter { public int Id { get; set; } public int Value { get; set; } }

    [CrudPage("shelves", Entity = typeof(Shelf), LookupText = "Label")]
    private sealed class ShelfModel { public int Id { get; set; } [Grid] public string Label { get; set; } = ""; }

    [CrudPage("books", Entity = typeof(Book))]
    private sealed class BookModel
    {
        public int Id { get; set; }
        [Parent(typeof(ShelfModel)), Field] public int ShelfId { get; set; }
    }

    [CrudPage("wrong", Entity = typeof(Book))]
    private sealed class WrongTypeModel
    {
        public int Id { get; set; }
        [Lookup(typeof(ShelfModel)), Field] public string Code { get; set; } = "";
    }

    [CrudPage("counters", Entity = typeof(Counter))]
    private sealed class NoTextModel { public int Id { get; set; } [Grid] public int Value { get; set; } }

    [CrudPage("points", Entity = typeof(Book))]
    private sealed class PointsAtNoTextModel
    {
        public int Id { get; set; }
        [Lookup(typeof(NoTextModel)), Field] public int ShelfId { get; set; }
    }

    [CrudPage("parent-not-field", Entity = typeof(Book))]
    private sealed class ParentNotFieldModel
    {
        public int Id { get; set; }
        [Parent(typeof(ShelfModel))] public int ShelfId { get; set; }
    }
}
