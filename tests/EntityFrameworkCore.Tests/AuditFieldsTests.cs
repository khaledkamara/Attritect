using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

public sealed class AuditFieldsTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> Db<T>(Func<TestDb, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<TestDb>());
    }

    private async Task<T> Suppliers<T>(Func<ICrudService<SupplierModel>, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<SupplierModel>>());
    }

    private Task<Supplier> Load(int id) => Db(db => db.Suppliers.IgnoreQueryFilters().SingleAsync(s => s.Id == id, Ct));

    [Fact]
    public async Task Engine_writes_fill_created_modified_and_deleted_at_and_by()
    {
        var created = await Suppliers(s => s.CreateAsync(new SupplierModel { Name = "Acme" }, Ct));
        Assert.Equal("u1", created.CreatedBy);   // shown in the grid through the page model
        var row = await Load(created.Id);
        Assert.True(row.CreatedAt > DateTime.UtcNow.AddMinutes(-1));
        Assert.Equal(DateTimeKind.Utc, row.CreatedAt.Kind);   // read back as UTC, so JSON carries "Z"
        Assert.Null(row.ModifiedAt);

        _fx.User.Id = "u2";
        await Suppliers(s => s.UpdateAsync(created.Id, new SupplierModel { Name = "Acme Ltd" }, Ct));
        row = await Load(created.Id);
        Assert.Equal(("u1", "u2"), (row.CreatedBy, row.ModifiedBy));
        Assert.Equal(DateTimeKind.Utc, row.ModifiedAt!.Value.Kind);

        _fx.User.Id = "u3";
        await Suppliers(async s => { await s.DeleteAsync(created.Id, Ct); return true; });
        row = await Load(created.Id);
        Assert.True(row.IsDeleted);
        Assert.Equal("u3", row.DeletedBy);
        Assert.NotNull(row.DeletedAt);

        await Suppliers(s => s.RestoreAsync(created.Id, Ct));
        row = await Load(created.Id);
        Assert.False(row.IsDeleted);
        Assert.Null(row.DeletedBy);
        Assert.Null(row.DeletedAt);
    }

    [Fact]
    public async Task The_apps_own_saves_are_stamped_and_its_deletes_become_soft()
    {
        var id = await Db(async db =>
        {
            var supplier = new Supplier { Name = "Own" };
            db.Suppliers.Add(supplier);
            await db.SaveChangesAsync(Ct);
            return supplier.Id;
        });
        Assert.Equal("u1", (await Load(id)).CreatedBy);

        await Db(async db =>
        {
            var supplier = await db.Suppliers.SingleAsync(s => s.Id == id, Ct);
            supplier.CreatedBy = "forged";   // creation fields can't be changed later
            db.Suppliers.Remove(supplier);
            return await db.SaveChangesAsync(Ct);
        });

        var row = await Load(id);
        Assert.True(row.IsDeleted);              // still there: deleted softly
        Assert.Equal("u1", row.CreatedBy);

        await Db(async db =>
        {
            db.HardRemove(await db.Suppliers.IgnoreQueryFilters().SingleAsync(s => s.Id == id, Ct));
            return await db.SaveChangesAsync(Ct);
        });
        Assert.False(await Db(db => db.Suppliers.IgnoreQueryFilters().AnyAsync(s => s.Id == id, Ct)));
    }

    [Fact]
    public async Task The_named_filter_hides_deleted_rows_in_plain_queries_and_counts_until_switched_off()
    {
        var id = await Db(async db =>
        {
            var supplier = new Supplier { Name = "Counted", Shipments = [new() { Code = "A" }, new() { Code = "B" }] };
            db.Suppliers.Add(supplier);
            await db.SaveChangesAsync(Ct);
            db.Remove(supplier.Shipments[0]);     // soft (no page; the default isn't Hard)
            await db.SaveChangesAsync(Ct);
            return supplier.Id;
        });

        Assert.Equal(1, await Db(db => db.Suppliers.Where(s => s.Id == id).Select(s => s.Shipments.Count).SingleAsync(Ct)));
        Assert.Equal(1, await Db(db => db.Shipments.CountAsync(Ct)));
        Assert.Equal(2, await Db(db => db.Shipments.IgnoreQueryFilters([CrudConventions.SoftDeleteFilter]).CountAsync(Ct)));

        await Suppliers(async s => { await s.DeleteAsync(id, Ct); return true; });
        Assert.False(await Db(db => db.Suppliers.AnyAsync(s => s.Id == id, Ct)));
        Assert.Single((await Suppliers(s => s.ListDeletedAsync(new PageQuery(), Ct))).Items);   // the engine still sees deleted rows
    }

    [Fact]
    public async Task Unique_indexes_ignore_deleted_rows()
    {
        var filter = await Db(db => Task.FromResult(db.Model.FindEntityType(typeof(Supplier))!.GetIndexes().Single(i => i.IsUnique).GetFilter()));
        Assert.Contains("IsDeleted", filter, StringComparison.Ordinal);

        var old = await Suppliers(s => s.CreateAsync(new SupplierModel { Name = "Reused" }, Ct));
        await Suppliers(async s => { await s.DeleteAsync(old.Id, Ct); return true; });
        var again = await Suppliers(s => s.CreateAsync(new SupplierModel { Name = "Reused" }, Ct));   // the database index allows it too
        Assert.NotEqual(old.Id, again.Id);
    }

    [Fact]
    public async Task A_numeric_user_key_is_stored_when_the_user_id_fits()
    {
        _fx.User.Id = "42";
        var withId = await Db(async db => { var c = new Contract { Title = "A" }; db.Add(c); await db.SaveChangesAsync(Ct); return c; });
        _fx.User.Id = "alice";
        var withoutId = await Db(async db => { var c = new Contract { Title = "B" }; db.Add(c); await db.SaveChangesAsync(Ct); return c; });

        Assert.Equal(42, withId.CreatedBy);
        Assert.Null(withoutId.CreatedBy);
        Assert.True(withId.CreatedAt > DateTime.UtcNow.AddMinutes(-1));
    }
}
