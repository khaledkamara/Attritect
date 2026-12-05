using Attritect.Abstractions;
using Attritect.Core.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>Runs on SQL Server LocalDB (a throwaway database); skipped where LocalDB isn't installed.</summary>
public sealed class SqlServerTests : IAsyncDisposable
{
    private const string Server = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=10";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string _connection = $"{Server};Database=ae_tests_{Guid.NewGuid():N}";
    private ServiceProvider? _services;

    private async Task<ServiceProvider> Start(TestUser? user = null, TestPermissions? permissions = null)
    {
        try
        {
            await using var probe = new SqlConnection(Server);
            await probe.OpenAsync(Ct);
        }
        catch (Exception ex) when (ex is SqlException or PlatformNotSupportedException)
        {
            // PlatformNotSupportedException: LocalDB exists on Windows only (e.g. the Linux CI runner).
            Assert.Skip("SQL Server LocalDB isn't available.");
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEventLog();
        if (user is not null) services.AddSingleton<ICrudUser>(user);
        if (permissions is not null) services.AddSingleton<ICrudPermissionProvider>(permissions);
        services.AddDbContext<TestDb>(o => o.UseSqlServer(_connection));
        services.AddCrudEngine(o => o.AddPagesFrom(typeof(SqlServerTests).Assembly)).UseEntityFrameworkCore<TestDb>();
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TestDb>();
        await db.Database.EnsureCreatedAsync(Ct);
        db.Categories.Add(new Category { Name = "Tools" });
        await db.SaveChangesAsync(Ct);
        return _services;
    }

    [Fact]
    public async Task Create_with_key_works_on_identity_columns()
    {
        var sp = await Start();
        int categoryId;
        await using (var scope = sp.CreateAsyncScope())
            categoryId = await scope.ServiceProvider.GetRequiredService<TestDb>().Categories.Select(c => c.Id).SingleAsync(Ct);

        await using (var scope = sp.CreateAsyncScope())
        {
            var products = scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>();
            var restored = await products.CreateWithKeyAsync(new ProductModel { Name = "Old drill", Price = 5, Status = Status.Active, CategoryId = categoryId }, 4242, Ct);
            Assert.Equal(4242, restored.Id);

            // Identity insert is off again: a normal create gets a generated key.
            var fresh = await products.CreateAsync(new ProductModel { Name = "New drill", Price = 6, Status = Status.Active, CategoryId = categoryId }, Ct);
            Assert.NotEqual(4242, fresh.Id);

            // A used key is a conflict, not a crash.
            await Assert.ThrowsAsync<CrudConflictException>(() =>
                products.CreateWithKeyAsync(new ProductModel { Name = "Again", Price = 1, Status = Status.Active, CategoryId = categoryId }, 4242, Ct));
        }

        await using (var scope = sp.CreateAsyncScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<TestDb>().Products.AnyAsync(p => p.Id == 4242 && p.Name == "Old drill", Ct));
    }

    [Fact]
    public async Task A_row_rule_through_a_navigation_is_checked_in_the_database()
    {
        var user = new TestUser();
        var permissions = new TestPermissions();
        permissions.DeniedRights.Add("notes:all");
        var sp = await Start(user, permissions);

        async Task<T> Run<TModel, T>(Func<ICrudService<TModel>, Task<T>> action) where TModel : class
        {
            await using var scope = sp.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<ICrudService<TModel>>());
        }

        user.Id = "u2";
        var theirs = await Run<FolderModel, FolderModel>(s => s.CreateAsync(new FolderModel { Name = "Theirs" }, Ct));
        user.Id = "u1";
        var mine = await Run<FolderModel, FolderModel>(s => s.CreateAsync(new FolderModel { Name = "Mine" }, Ct));

        var note = await Run<NoteModel, NoteModel>(s => s.CreateAsync(new NoteModel { FolderId = mine.Id, Text = "Mine" }, Ct));
        await Run<NoteModel, NoteModel>(s => s.CreateWithKeyAsync(new NoteModel { FolderId = mine.Id, Text = "Restored" }, 900, Ct));
        await Assert.ThrowsAsync<CrudForbiddenException>(() =>
            Run<NoteModel, NoteModel>(s => s.CreateAsync(new NoteModel { FolderId = theirs.Id, Text = "No" }, Ct)));
        await Assert.ThrowsAsync<CrudForbiddenException>(() =>
            Run<NoteModel, NoteModel>(s => s.CreateWithKeyAsync(new NoteModel { FolderId = theirs.Id, Text = "No" }, 901, Ct)));
        await Assert.ThrowsAsync<CrudForbiddenException>(() =>
            Run<NoteModel, NoteModel>(s => s.UpdateAsync(note.Id, new NoteModel { Id = note.Id, FolderId = theirs.Id, Text = "Moved" }, Ct)));

        await using var check = sp.CreateAsyncScope();
        var notes = await check.ServiceProvider.GetRequiredService<TestDb>().Notes.OrderBy(n => n.Id).Select(n => new { n.Id, n.FolderId }).ToListAsync(Ct);
        Assert.Equal(2, notes.Count);
        Assert.All(notes, n => Assert.Equal(mine.Id, n.FolderId));
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is null) return;
        await using (var scope = _services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<TestDb>().Database.EnsureDeletedAsync();
        await _services.DisposeAsync();
    }

    [Fact]
    public async Task Arabic_search_normalizes_on_SQL_Server()
    {
        var sp = await Start();
        await using (var scope = sp.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TestDb>();
            foreach (var name in new[] { "أحمد", "مدرسة النور", "مُحَمَّد", "مصطفى", "إسلام", "الـقاهرة", "سعيد" })
                db.Regions.Add(new Region { Code = name });
            await db.SaveChangesAsync(Ct);
        }

        async Task<string[]> Find(string text)
        {
            await using var scope = sp.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<ICrudService<RegionNameModel>>()
                .ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["code"] = text } }, Ct);
            return [.. result.Items.Select(i => i.Code)];
        }

        Assert.Equal(["أحمد"], await Find("احمد"));
        Assert.Equal(["مدرسة النور"], await Find("مدرسه"));
        Assert.Equal(["مُحَمَّد"], await Find("محمد"));      // diacritics removed, nothing else matched by accident
        Assert.Equal(["مصطفى"], await Find("مصطفي"));
        Assert.Equal(["إسلام"], await Find("اسلام"));
        Assert.Equal(["الـقاهرة"], await Find("القاهرة"));
        Assert.Equal(["سعيد"], await Find("سعيد"));
    }
}
