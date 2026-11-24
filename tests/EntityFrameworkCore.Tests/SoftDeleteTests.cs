using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

public sealed class SoftDeleteTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> Brands<T>(Func<ICrudService<BrandModel>, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<BrandModel>>());
    }

    private async Task<T> Db<T>(Func<TestDb, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<TestDb>());
    }

    private Task<BrandModel> Create(string name) => Brands(s => s.CreateAsync(new BrandModel { Name = name }, Ct));

    private Task Delete(int id) => Brands(async s => { await s.DeleteAsync(id, Ct); return true; });

    [Fact]
    public async Task Delete_marks_the_row_and_hides_it_everywhere()
    {
        var acme = await Create("Acme");
        await Create("Bolt");
        await Delete(acme.Id);

        var stored = await Db(db => db.Set<Brand>().IgnoreQueryFilters().SingleAsync(b => b.Id == acme.Id, Ct));
        Assert.True(stored.IsDeleted);                                                     // still in the table
        Assert.True(stored.DeletedAt > DateTime.UtcNow.AddMinutes(-1));

        var list = await Brands(s => s.ListAsync(new PageQuery(), Ct));
        Assert.Equal(["Bolt"], list.Items.Select(b => b.Name));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Brands(s => s.GetAsync(acme.Id, Ct)));
        Assert.False(await Brands(s => s.IsVisibleAsync(acme.Id, Ct)));                   // lookups/references can't pick it
        Assert.DoesNotContain(await Brands(s => s.LookupAsync(null, null, 10, Ct)), o => o.Text == "Acme");
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Brands(s => s.UpdateAsync(acme.Id, new BrandModel { Name = "X" }, Ct)));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Delete(acme.Id));            // can't delete twice
    }

    [Fact]
    public async Task Deleted_rows_are_listed_and_restored_with_the_same_key_and_events()
    {
        var acme = await Create("Acme");
        await Delete(acme.Id);

        var deleted = await Brands(s => s.ListDeletedAsync(new PageQuery(), Ct));
        Assert.Equal(["Acme"], deleted.Items.Select(b => b.Name));

        var restored = await Brands(s => s.RestoreAsync(acme.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), Ct));
        Assert.Equal(acme.Id, restored.Id);
        Assert.Equal("Acme", (await Brands(s => s.GetAsync(acme.Id, Ct))).Name);
        Assert.Null((await Db(db => db.Set<Brand>().SingleAsync(b => b.Id == acme.Id, Ct))).DeletedAt);
        Assert.Empty((await Brands(s => s.ListDeletedAsync(new PageQuery(), Ct))).Items);
        Assert.Equal(["deleted Acme", "restoring Acme", "restored Acme"], _fx.Services.GetRequiredService<EventLog>().Snapshot().Where(e => e.EndsWith(" Acme", StringComparison.Ordinal) && !e.StartsWith("behavior", StringComparison.Ordinal)));

        await Assert.ThrowsAsync<CrudNotFoundException>(() => Brands(s => s.RestoreAsync(acme.Id, Ct)));   // active rows can't be restored
    }

    [Fact]
    public async Task Restoring_handlers_can_veto()
    {
        var locked = await Create("Locked");
        await Delete(locked.Id);
        await Assert.ThrowsAsync<CrudConflictException>(() => Brands(s => s.RestoreAsync(locked.Id, Ct)));
        Assert.Single((await Brands(s => s.ListDeletedAsync(new PageQuery(), Ct))).Items);
    }

    [Fact]
    public async Task Purge_removes_only_deleted_rows_for_good()
    {
        var acme = await Create("Acme");
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Brands(async s => { await s.PurgeAsync(acme.Id, Ct); return true; }));   // active: no

        await Delete(acme.Id);
        await Brands(async s => { await s.PurgeAsync(acme.Id, Ct); return true; });

        Assert.False(await Db(db => db.Set<Brand>().IgnoreQueryFilters().AnyAsync(b => b.Id == acme.Id, Ct)));
        Assert.Contains("purged Acme", _fx.Services.GetRequiredService<EventLog>().Snapshot());
    }

    [Fact]
    public async Task Deleted_rows_free_their_unique_values_and_restore_refuses_a_duplicate()
    {
        var old = await Create("Acme");
        await Delete(old.Id);

        Assert.True(await Brands(s => s.IsUniqueAsync("name", "Acme", null, Ct)));
        var replacement = await Create("Acme");                                            // allowed: the old one is deleted

        var ex = await Assert.ThrowsAsync<CrudConflictException>(() => Brands(s => s.RestoreAsync(old.Id, Ct)));
        Assert.Contains("Acme", ex.Message, StringComparison.Ordinal);
        Assert.Single((await Brands(s => s.ListDeletedAsync(new PageQuery(), Ct))).Items);  // still deleted

        await Delete(replacement.Id);
        Assert.Equal(old.Id, (await Brands(s => s.RestoreAsync(old.Id, Ct))).Id);          // free again: restored
    }

    [Fact]
    public async Task A_row_still_used_by_another_page_can_not_be_soft_deleted()
    {
        var acme = await Create("Acme");
        await using (var scope = _fx.Scope())
        {
            var gadgets = scope.ServiceProvider.GetRequiredService<ICrudService<GadgetModel>>();
            var gadget = await gadgets.CreateAsync(new GadgetModel { Name = "Drill", BrandId = acme.Id }, Ct);

            var ex = await Assert.ThrowsAsync<CrudConflictException>(() => Delete(acme.Id));
            Assert.Contains("gadgets", ex.Message, StringComparison.Ordinal);

            await gadgets.DeleteAsync(gadget.Id, Ct);
        }

        await Delete(acme.Id);   // nothing points at it any more
        Assert.Empty((await Brands(s => s.ListAsync(new PageQuery(), Ct))).Items);
    }

    [Fact]
    public async Task Hard_pages_remove_rows_and_have_no_deleted_rows()
    {
        await using var scope = _fx.Scope();
        var memos = scope.ServiceProvider.GetRequiredService<ICrudService<MemoModel>>();
        var memo = await memos.CreateAsync(new MemoModel { Text = "Gone" }, Ct);
        await memos.DeleteAsync(memo.Id, Ct);

        Assert.False(await scope.ServiceProvider.GetRequiredService<TestDb>().Set<Memo>().AnyAsync(Ct));   // Delete = Hard wins over IsDeleted
        await Assert.ThrowsAsync<CrudValidationException>(() => memos.ListDeletedAsync(new PageQuery(), Ct));
        await Assert.ThrowsAsync<CrudValidationException>(() => memos.RestoreAsync(memo.Id, Ct));
    }

    [Fact]
    public async Task Behaviors_wrap_the_deleted_list_restore_purge_and_create_with_key()
    {
        var acme = await Create("Acme");
        var keep = await Create("Keep");
        await Delete(acme.Id);
        await Delete(keep.Id);
        var log = _fx.Services.GetRequiredService<EventLog>();

        await Brands(s => s.ListDeletedAsync(new PageQuery(), Ct));
        await Brands(s => s.RestoreAsync(acme.Id, Ct));
        BrandLifecycleBehavior.KeepId = keep.Id;
        try
        {
            await Assert.ThrowsAsync<CrudConflictException>(() => Brands(async s => { await s.PurgeAsync(keep.Id, Ct); return true; }));
        }
        finally
        {
            BrandLifecycleBehavior.KeepId = null;
        }

        await Brands(s => s.CreateWithKeyAsync(new BrandModel { Name = "Revived" }, 777, Ct));

        var entries = log.Snapshot().Where(e => e.StartsWith("behavior", StringComparison.Ordinal)).ToList();
        Assert.Equal(["behavior listed 2 deleted", "behavior before restore", "behavior after restore Acme", "behavior purge", "behavior create with key 777"], entries);
        Assert.Single((await Brands(s => s.ListDeletedAsync(new PageQuery(), Ct))).Items);   // the purge was stopped
    }
}
