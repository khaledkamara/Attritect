using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.AspNetCore.Tests;

/// <summary>
/// Tenant databases (design §9.5): tenants 1 and 2 share a database, tenant 42 has its own, global pages live
/// in the host database. Each test checks where rows physically land, not just what the API returns.
/// </summary>
public sealed class TenantDatabaseTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"tenantdbs-{Guid.NewGuid():N}");
    private TestApp _app = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Db(string name) => $"Data Source={Path.Combine(_dir, name + ".db")};Pooling=False";

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_dir);
        foreach (var name in new[] { "host", "shared", "tenant42" })
        {
            await using var db = Open(name);
            await db.Database.EnsureCreatedAsync(Ct);
        }

        _app = await TestApp.StartAsync(engine: e => e.UseTenantDatabases<TestDb>(
            (o, cs) => o.UseSqlite(cs),
            t =>
            {
                t.Host = Db("host");
                t.Shared = Db("shared");
                t.Dedicated(42, Db("tenant42"));
            }));
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best effort */ }
    }

    private TestDb Open(string name) => new(new DbContextOptionsBuilder<TestDb>().UseSqlite(Db(name)).Options);

    private async Task<int> Rows<T>(string database) where T : class
    {
        await using var db = Open(database);
        return await db.Set<T>().CountAsync(Ct);
    }

    private static async Task Create(HttpClient client, string page, object body)
    {
        using var response = await client.PostAsJsonAsync($"/api/crud/{page}", body, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<int> Total(HttpClient client, string page) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/crud/{page}", Ct)).GetProperty("total").GetInt32();

    [Fact]
    public async Task Dedicated_tenant_writes_to_its_own_database_and_others_share_one()
    {
        await Create(_app.CreateClient("t1", tenants: "1"), "notes", new { title = "one" });
        await Create(_app.CreateClient("t2", tenants: "2"), "notes", new { title = "two" });
        await Create(_app.CreateClient("t42", tenants: "42"), "notes", new { title = "forty-two" });

        Assert.Equal(2, await Rows<Note>("shared"));
        Assert.Equal(1, await Rows<Note>("tenant42"));
        Assert.Equal(0, await Rows<Note>("host"));
    }

    [Fact]
    public async Task Tenants_only_see_their_own_rows_in_both_setups()
    {
        await Create(_app.CreateClient("t1", tenants: "1"), "notes", new { title = "a" });
        await Create(_app.CreateClient("t42", tenants: "42"), "notes", new { title = "b" });

        Assert.Equal(1, await Total(_app.CreateClient("t1", tenants: "1"), "notes"));
        Assert.Equal(0, await Total(_app.CreateClient("t2", tenants: "2"), "notes")); // same database as tenant 1, filtered
        Assert.Equal(1, await Total(_app.CreateClient("t42", tenants: "42"), "notes"));
    }

    [Fact]
    public async Task Global_pages_use_the_host_database()
    {
        await Create(_app.CreateClient("root", permissions: "", roles: "host"), "countries", new { name = "Oman" });

        Assert.Equal(1, await Rows<Country>("host"));
        Assert.Equal(0, await Rows<Country>("shared"));
        Assert.Equal(1, await Total(_app.CreateClient("t42", tenants: "42"), "countries")); // dedicated tenants read it too
    }

    [Fact]
    public async Task Shared_plus_tenant_rows_live_in_the_shared_database()
    {
        await Create(_app.CreateClient("root", permissions: "", roles: "host"), "tags", new { name = "Everyone" });
        await Create(_app.CreateClient("t42", tenants: "42"), "tags", new { name = "Mine" });

        Assert.Equal(2, await Rows<Tag>("shared"));
        Assert.Equal(0, await Rows<Tag>("tenant42"));
        Assert.Equal(2, await Total(_app.CreateClient("t42", tenants: "42"), "tags"));  // shared + own
        Assert.Equal(1, await Total(_app.CreateClient("t1", tenants: "1"), "tags"));    // shared only
    }
}

/// <summary>A tenant without a configured database is refused, never sent to another tenant's database.</summary>
public sealed class TenantWithoutDatabaseTests : IAsyncLifetime
{
    private static readonly string Path42 = Path.Combine(Path.GetTempPath(), $"t42-{Guid.NewGuid():N}.db");
    private static string Cs => $"Data Source={Path42};Pooling=False";
    private TestApp _app = null!;

    /// <summary>A custom tenant directory: only tenant 42 has a database.</summary>
    public sealed class OnlyTenant42 : ArchitectureEngine.Core.Store.ITenantConnectionResolver
    {
        public string? HostConnection() => Cs;
        public string? SharedConnection() => Cs;
        public string? TenantConnection(object tenantId) => Equals(tenantId, 42) ? Cs : null;
    }

    public async ValueTask InitializeAsync()
    {
        await using (var db = new TestDb(new DbContextOptionsBuilder<TestDb>().UseSqlite(Cs).Options))
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);

        _app = await TestApp.StartAsync(engine: e =>
        {
            e.UseTenantDatabases<TestDb>((o, c) => o.UseSqlite(c), t => t.UseResolver<OnlyTenant42>());
        });
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { File.Delete(Path42); }
        catch (IOException) { /* best effort */ }
    }

    [Fact]
    public async Task Unknown_tenant_gets_403_and_known_tenant_works()
    {
        var ct = TestContext.Current.CancellationToken;
        using var unknown = await _app.CreateClient("t1", tenants: "1").GetAsync(new Uri("/api/crud/notes", UriKind.Relative), ct);
        using var known = await _app.CreateClient("t42", tenants: "42").GetAsync(new Uri("/api/crud/notes", UriKind.Relative), ct);

        Assert.Equal(HttpStatusCode.Forbidden, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.OK, known.StatusCode);
    }

    [Fact]
    public async Task Shared_plus_tenant_rows_pages_need_a_shared_database()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => TestApp.StartAsync(engine: e =>
        {
            e.UseTenantDatabases<TestDb>((o, c) => o.UseSqlite(c), t => t.Dedicated(42, Cs));
        }));
        Assert.Contains("set Shared", ex.Message, StringComparison.Ordinal);
    }
}
