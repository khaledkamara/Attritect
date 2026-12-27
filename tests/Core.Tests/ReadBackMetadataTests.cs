using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;
using Attritect.Core.Metadata;

namespace Attritect.Core.Tests;

/// <summary><c>ReadBackAfterSave = false</c> is only allowed where the model can be built from the entity in memory.</summary>
public class ReadBackMetadataTests
{
    private static PageMetadata Build(Type model) => new PageMetadataProvider().Build(model, new CrudEngineOptions());

    private sealed class Shelf
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public Rack? Rack { get; set; }
        public int? RackId { get; set; }
    }

    private sealed class Rack
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }

    [CrudPage("plain-shelves", Entity = typeof(Shelf), ReadBackAfterSave = false)]
    private sealed class PlainShelfModel
    {
        [Key] public int Id { get; set; }
        [Grid, Field, Required] public string Name { get; set; } = "";
        [Field] public int? RackId { get; set; }
    }

    [CrudPage("flat-shelves", Entity = typeof(Shelf), ReadBackAfterSave = false)]
    private sealed class FlatShelfModel
    {
        [Key] public int Id { get; set; }
        [Grid, Field, Required] public string Name { get; set; } = "";
        [Grid] public string? RackName { get; set; }
    }

    [CrudPage("default-shelves", Entity = typeof(Shelf))]
    private sealed class DefaultShelfModel
    {
        [Key] public int Id { get; set; }
        [Grid, Field, Required] public string Name { get; set; } = "";
        [Grid] public string? RackName { get; set; }
    }

    [CrudPage("read-shelves", Entity = typeof(Shelf), ReadEntity = typeof(Shelf), ReadBackAfterSave = false)]
    private sealed class ReadEntityShelfModel
    {
        [Key] public int Id { get; set; }
        [Grid, Field, Required] public string Name { get; set; } = "";
    }

    [Fact]
    public void The_read_back_is_on_unless_a_page_turns_it_off()
    {
        Assert.True(Build(typeof(DefaultShelfModel)).ReadBackAfterSave);
        Assert.False(Build(typeof(PlainShelfModel)).ReadBackAfterSave);
    }

    [Fact]
    public void A_flattened_column_needs_the_read_back_and_fails_at_startup()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(typeof(FlatShelfModel)));
        Assert.Contains("RackName", ex.Message, StringComparison.Ordinal);
        Assert.Contains("ReadBackAfterSave", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_entity_needs_the_read_back_and_fails_at_startup()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(typeof(ReadEntityShelfModel)));
        Assert.Contains("ReadEntity", ex.Message, StringComparison.Ordinal);
    }
}
