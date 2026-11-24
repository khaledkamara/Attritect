using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

public sealed class ServicePipelineTests : IAsyncLifetime
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> WithService<TModel, T>(Func<ICrudService<TModel>, Task<T>> action) where TModel : class
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<TModel>>());
    }

    private Task<int> CategoryId(string name) => WithServiceDb(db => db.Categories.Where(c => c.Name == name).Select(c => c.Id).SingleAsync(Ct));

    private async Task<T> WithServiceDb<T>(Func<TestDb, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<TestDb>());
    }

    [Fact]
    public async Task List_sorts_pages_and_counts()
    {
        var result = await WithService<ProductModel, PagedResult<ProductModel>>(s =>
            s.ListAsync(new PageQuery { Page = 2, Size = 2, Sort = [new SortSpec("price", Descending: true)] }, Ct));

        // price desc: Shovel 40, Saw 25, Rake 15, Hammer 10 → page 2 of size 2
        Assert.Equal(4, result.Total);
        Assert.Equal(["Rake", "Hammer"], result.Items.Select(p => p.Name));
    }

    [Fact]
    public async Task Default_sort_is_used_when_none_requested()
    {
        var result = await WithService<ProductModel, PagedResult<ProductModel>>(s => s.ListAsync(new PageQuery(), Ct));
        Assert.Equal(["Hammer", "Rake", "Saw", "Shovel"], result.Items.Select(p => p.Name));
    }

    [Fact]
    public async Task Sorting_by_a_non_sortable_column_is_rejected()
    {
        await Assert.ThrowsAsync<CrudValidationException>(() =>
            WithService<ProductModel, PagedResult<ProductModel>>(s => s.ListAsync(new PageQuery { Sort = [new SortSpec("stock")] }, Ct)));
    }

    [Fact]
    public async Task Key_and_default_sort_fields_can_always_be_requested()
    {
        // CategoryModel's key isn't a [Grid(Sortable)] column, but it's the default sort that renderers echo back.
        var result = await WithService<CategoryModel, PagedResult<CategoryModel>>(s =>
            s.ListAsync(new PageQuery { Sort = [new SortSpec("id", Descending: true)] }, Ct));

        Assert.Equal(3, result.Total);
        Assert.True(result.Items[0].Id > result.Items[^1].Id);
    }

    [Fact]
    public async Task Projection_flattens_navigations_in_SQL()
    {
        var result = await WithService<ProductModel, PagedResult<ProductModel>>(s =>
            s.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["name"] = "Shovel" } }, Ct));
        Assert.Equal("Garden", result.Items.Single().CategoryName);
    }

    [Fact]
    public async Task Computed_fields_come_from_the_mapper_subclass()
    {
        var result = await WithService<CategoryModel, PagedResult<CategoryModel>>(s => s.ListAsync(new PageQuery(), Ct));

        var tools = result.Items.Single(c => c.Name == "Tools");
        var empty = result.Items.Single(c => c.Name == "Empty");
        Assert.Equal(2, tools.ProductCount);
        Assert.False(tools.CanDelete);
        Assert.True(empty.CanDelete);
    }

    [Fact]
    public async Task Create_get_update_delete_round_trip()
    {
        var toolsId = await CategoryId("Tools");
        var created = await WithService<ProductModel, ProductModel>(s => s.CreateAsync(new ProductModel
        {
            Name = "Drill", Price = 99, Status = Status.Active, Released = new(2026, 11, 1), CategoryId = toolsId,
        }, Ct));

        Assert.True(created.Id > 0);
        Assert.Equal("Tools", created.CategoryName); // returned through the projection

        var updated = await WithService<ProductModel, ProductModel>(s =>
            s.UpdateAsync(created.Id, new ProductModel { Name = "Drill Pro", Price = 120, CategoryId = toolsId }, Ct));
        Assert.Equal("Drill Pro", updated.Name);
        Assert.Equal(120, updated.Price);

        await WithService<ProductModel, bool>(async s => { await s.DeleteAsync(created.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), Ct); return true; });
        await Assert.ThrowsAsync<CrudNotFoundException>(() => WithService<ProductModel, ProductModel>(s => s.GetAsync(created.Id, Ct)));
    }

    [Fact]
    public async Task Only_Field_properties_are_written()
    {
        var toolsId = await CategoryId("Tools");
        var created = await WithService<ProductModel, ProductModel>(s => s.CreateAsync(new ProductModel
        {
            Name = "Level", Price = 5, CategoryId = toolsId,
            Archived = true, // not a [Field]: must be ignored (over-posting)
        }, Ct));

        var archived = await WithServiceDb(db => db.Products.Where(p => p.Id == created.Id).Select(p => p.Archived).SingleAsync(Ct));
        Assert.False(archived);
    }

    [Fact]
    public async Task Validation_collects_all_errors()
    {
        var ex = await Assert.ThrowsAsync<CrudValidationException>(() =>
            WithService<ProductModel, ProductModel>(s => s.CreateAsync(new ProductModel { Name = "<script>" }, Ct)));

        Assert.True(ex.Errors.ContainsKey("name"));
    }

    [Fact]
    public async Task Unique_is_enforced_on_create_but_not_against_itself_on_update()
    {
        var garden = await CategoryId("Garden");
        var ex = await Assert.ThrowsAsync<CrudValidationException>(() =>
            WithService<ProductModel, ProductModel>(s => s.CreateAsync(new ProductModel { Name = "Rake", CategoryId = garden }, Ct)));
        Assert.Contains("already used", ex.Errors["name"][0], StringComparison.Ordinal);

        var rakeId = await WithServiceDb(db => db.Products.Where(p => p.Name == "Rake").Select(p => p.Id).SingleAsync(Ct));
        var updated = await WithService<ProductModel, ProductModel>(s =>
            s.UpdateAsync(rakeId, new ProductModel { Name = "Rake", Price = 16, CategoryId = garden }, Ct));
        Assert.Equal(16, updated.Price);
    }

    [Fact]
    public async Task ValidateAsync_checks_everything_without_saving()
    {
        var garden = await CategoryId("Garden");
        var ex = await Assert.ThrowsAsync<CrudValidationException>(() =>
            WithService<ProductModel, bool>(async s => { await s.ValidateAsync(new ProductModel { Name = "Rake", CategoryId = garden }, null, Ct); return true; }));
        Assert.True(ex.Errors.ContainsKey("name"));   // unique, against the database

        var rakeId = await WithServiceDb(db => db.Products.Where(p => p.Name == "Rake").Select(p => p.Id).SingleAsync(Ct));
        await WithService<ProductModel, bool>(async s => { await s.ValidateAsync(new ProductModel { Name = "Rake", CategoryId = garden }, rakeId.ToString(System.Globalization.CultureInfo.InvariantCulture), Ct); return true; });
        await WithService<ProductModel, bool>(async s => { await s.ValidateAsync(new ProductModel { Name = "Brand new", CategoryId = garden }, null, Ct); return true; });
        Assert.Equal(0, await WithServiceDb(db => db.Products.CountAsync(p => p.Name == "Brand new", Ct)));   // nothing saved
    }

    [Fact]
    public async Task CreateWithKey_uses_the_given_key_and_refuses_a_taken_one()
    {
        var created = await WithService<CategoryModel, CategoryModel>(s => s.CreateWithKeyAsync(new CategoryModel { Name = "Revived" }, "900", Ct));
        Assert.Equal(900, created.Id);
        Assert.Equal("REVIVED", (await WithService<CategoryModel, CategoryModel>(s => s.GetAsync(900, Ct))).Name);   // the page's own rules still apply

        await Assert.ThrowsAsync<CrudConflictException>(() =>
            WithService<CategoryModel, CategoryModel>(s => s.CreateWithKeyAsync(new CategoryModel { Name = "Other" }, 900, Ct)));
    }

    [Fact]
    public async Task IsUnique_checks_for_forms()
    {
        var rakeId = await WithServiceDb(db => db.Products.Where(p => p.Name == "Rake").Select(p => p.Id).SingleAsync(Ct));

        Assert.False(await WithService<ProductModel, bool>(s => s.IsUniqueAsync("name", "Rake", null, Ct)));
        Assert.True(await WithService<ProductModel, bool>(s => s.IsUniqueAsync("name", "Rake", rakeId, Ct)));
        Assert.True(await WithService<ProductModel, bool>(s => s.IsUniqueAsync("name", "Brand new", null, Ct)));
        await Assert.ThrowsAsync<CrudValidationException>(() => WithService<ProductModel, bool>(s => s.IsUniqueAsync("price", "1", null, Ct)));
    }

    [Fact]
    public async Task Deleting_a_referenced_row_is_a_conflict()
    {
        var toolsId = await CategoryId("Tools");
        await Assert.ThrowsAsync<CrudConflictException>(() =>
            WithService<CategoryModel, bool>(async s => { await s.DeleteAsync(toolsId, Ct); return true; }));
    }

    [Fact]
    public async Task Service_subclass_overrides_one_step_and_keeps_the_rest()
    {
        var created = await WithService<CategoryModel, CategoryModel>(s => s.CreateAsync(new CategoryModel { Name = "  kitchen " }, Ct));
        Assert.Equal("KITCHEN", created.Name);                              // overridden step
        Assert.True(created.CanDelete);                                      // default projection still runs

        await WithService<CategoryModel, bool>(async s => { await s.DeleteAsync(created.Id, Ct); return true; }); // default delete
        await Assert.ThrowsAsync<CrudNotFoundException>(() => WithService<CategoryModel, CategoryModel>(s => s.GetAsync(created.Id, Ct)));
    }

    [Fact]
    public async Task Bad_id_text_is_a_validation_error()
    {
        await Assert.ThrowsAsync<CrudValidationException>(() => WithService<ProductModel, ProductModel>(s => s.GetAsync("abc", Ct)));
    }
}
