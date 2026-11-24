using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Metadata;

namespace ArchitectureEngine.Core.Tests;

public class MetadataTests
{
    private static readonly PageMetadata Page = new PageMetadataProvider().Build(typeof(ProductModel));

    [Fact]
    public void Reads_page_settings()
    {
        Assert.Equal("products", Page.Id);
        Assert.Equal(typeof(Product), Page.EntityType);
        Assert.Equal("Products", Page.Title);
        Assert.Equal("Product", Page.ItemTitle);
        Assert.Equal("products", Page.Permission);
        Assert.Equal([new SortSpec("Name", Descending: true)], Page.DefaultSort);
    }

    [Fact]
    public void Finds_the_key()
    {
        Assert.Equal("Id", Page.Key.Name);
        Assert.True(Page.Key.IsKey);
    }

    [Fact]
    public void Flattens_navigation_properties()
    {
        var categoryName = Page.Find("CategoryName")!;

        Assert.Equal(["Category", "Name"], categoryName.EntityPath!.Select(p => p.Name));
        Assert.Equal(typeof(string), categoryName.EntityType);
    }

    [Fact]
    public void Reads_attributes_and_validation_rules()
    {
        var name = Page.Find("name")!;

        Assert.Equal("Product name", name.Label);
        Assert.Equal("name", name.JsonName);
        Assert.True(name.IsRequired);
        Assert.True(name.IsUnique);
        Assert.Equal(50, name.MaxLength);
        Assert.Equal(SafeTextAttribute.Pattern, name.Pattern);
        Assert.Equal(Op.Contains, name.Search!.Op);
        Assert.True(name.Grid!.Sortable);
    }

    [Fact]
    public void Missing_entity_is_a_clear_startup_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new PageMetadataProvider().Build(typeof(NoEntityModel)));
        Assert.Contains("must set Entity", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Search_on_an_unmapped_property_is_a_clear_startup_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new PageMetadataProvider().Build(typeof(UnmappedSearchModel)));
        Assert.Contains("[Search] needs a matching entity property", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Contains_on_a_number_is_a_clear_startup_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new PageMetadataProvider().Build(typeof(ContainsOnNumberModel)));
        Assert.Contains("works on text properties only", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Registry_rejects_duplicate_and_reserved_ids()
    {
        var provider = new PageMetadataProvider();
        var products = provider.Build(typeof(ProductModel));

        Assert.Throws<InvalidOperationException>(() => new PageRegistry([products, provider.Build(typeof(DuplicateIdModel))]));
        Assert.Throws<InvalidOperationException>(() => new PageRegistry([provider.Build(typeof(ReservedIdModel))]));
    }

    [CrudPage("no-entity")]
    private sealed class NoEntityModel { public int Id { get; set; } }

    [CrudPage("unmapped", Entity = typeof(Product))]
    private sealed class UnmappedSearchModel
    {
        public int Id { get; set; }
        [Search] public string? Nothing { get; set; }
    }

    [CrudPage("contains-number", Entity = typeof(Product))]
    private sealed class ContainsOnNumberModel
    {
        public int Id { get; set; }
        [Search(Op.Contains)] public double Price { get; set; }
    }

    [CrudPage("PRODUCTS", Entity = typeof(Product))]
    private sealed class DuplicateIdModel { public int Id { get; set; } }

    [CrudPage("pages", Entity = typeof(Product))]
    private sealed class ReservedIdModel { public int Id { get; set; } }
}
