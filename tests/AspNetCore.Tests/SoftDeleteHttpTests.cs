using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArchitectureEngine.AspNetCore.Tests;

/// <summary>Soft delete over HTTP: the deleted list, restore, purge, their permissions and tenant isolation.</summary>
public sealed class SoftDeleteHttpTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private HttpClient _a = null!;   // tenant 1, crud:*
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string url) => new(url, UriKind.Relative);

    public async ValueTask InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        _a = _app.CreateClient("alice", permissions: "crud:*,crud:drafts:purge", tenants: "1");
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task<int> CreateAndDelete(string title)
    {
        using var created = await _a.PostAsJsonAsync("/api/crud/drafts", new { title }, Ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32();
        using var deleted = await _a.DeleteAsync(U($"/api/crud/drafts/{id}"), Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        return id;
    }

    [Fact]
    public async Task Deleted_rows_are_listed_restored_and_purged()
    {
        var id = await CreateAndDelete("Plan");
        Assert.Equal(0, (await _a.GetFromJsonAsync<JsonElement>("/api/crud/drafts", Ct)).GetProperty("total").GetInt32());
        using var gone = await _a.GetAsync(U($"/api/crud/drafts/{id}"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);

        var deleted = await _a.GetFromJsonAsync<JsonElement>("/api/crud/drafts/deleted", Ct);
        Assert.Equal("Plan", deleted.GetProperty("items")[0].GetProperty("title").GetString());

        using var restored = await _a.PostAsync(U($"/api/crud/drafts/deleted/{id}/restore"), null, Ct);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        Assert.Equal(id, (await restored.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32());
        Assert.Equal("Plan", (await _a.GetFromJsonAsync<JsonElement>($"/api/crud/drafts/{id}", Ct)).GetProperty("title").GetString());

        await _a.DeleteAsync(U($"/api/crud/drafts/{id}"), Ct);
        using var purged = await _a.DeleteAsync(U($"/api/crud/drafts/deleted/{id}"), Ct);
        Assert.Equal(HttpStatusCode.NoContent, purged.StatusCode);
        Assert.Equal(0, (await _a.GetFromJsonAsync<JsonElement>("/api/crud/drafts/deleted", Ct)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Restore_and_purge_have_their_own_permissions()
    {
        var id = await CreateAndDelete("Secret");
        var deleter = _app.CreateClient("dan", permissions: "crud:drafts:view,crud:drafts:delete", tenants: "1");
        var restorer = _app.CreateClient("rita", permissions: "crud:drafts:view,crud:drafts:restore", tenants: "1");

        using var list = await deleter.GetAsync(U("/api/crud/drafts/deleted"), Ct);
        using var restoreDenied = await deleter.PostAsync(U($"/api/crud/drafts/deleted/{id}/restore"), null, Ct);
        using var purgeDenied = await restorer.DeleteAsync(U($"/api/crud/drafts/deleted/{id}"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, restoreDenied.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, purgeDenied.StatusCode);

        var schema = await restorer.GetFromJsonAsync<JsonElement>("/api/crud/drafts/schema", Ct);
        Assert.True(schema.GetProperty("softDelete").GetBoolean());
        Assert.True(schema.GetProperty("permissions").GetProperty("restore").GetBoolean());
        Assert.False(schema.GetProperty("permissions").GetProperty("purge").GetBoolean());

        using var restored = await restorer.PostAsync(U($"/api/crud/drafts/deleted/{id}/restore"), null, Ct);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
    }

    [Fact]
    public async Task Wildcards_never_grant_purge_but_the_host_may()
    {
        var id = await CreateAndDelete("Wild");
        var wildcard = _app.CreateClient("walt", permissions: "crud:*", tenants: "1");
        var pageWildcard = _app.CreateClient("pat", permissions: "crud:drafts:*", tenants: "1");

        using var denied = await wildcard.DeleteAsync(U($"/api/crud/drafts/deleted/{id}"), Ct);
        using var deniedToo = await pageWildcard.DeleteAsync(U($"/api/crud/drafts/deleted/{id}"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deniedToo.StatusCode);
        Assert.False((await wildcard.GetFromJsonAsync<JsonElement>("/api/crud/drafts/schema", Ct)).GetProperty("permissions").GetProperty("purge").GetBoolean());

        var host = _app.CreateClient("root", permissions: "", roles: "host", activeTenant: null, tenants: "1");
        using var purged = await host.DeleteAsync(U($"/api/crud/drafts/deleted/{id}"), Ct);
        Assert.Equal(HttpStatusCode.NoContent, purged.StatusCode);
    }

    [Fact]
    public async Task Other_tenants_never_see_or_restore_deleted_rows()
    {
        var id = await CreateAndDelete("Tenant one");
        var b = _app.CreateClient("bob", permissions: "crud:*,crud:drafts:purge", tenants: "2");

        Assert.Equal(0, (await b.GetFromJsonAsync<JsonElement>("/api/crud/drafts/deleted", Ct)).GetProperty("total").GetInt32());
        using var restore = await b.PostAsync(U($"/api/crud/drafts/deleted/{id}/restore"), null, Ct);
        using var purge = await b.DeleteAsync(U($"/api/crud/drafts/deleted/{id}"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, restore.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, purge.StatusCode);
    }

    [Fact]
    public async Task Hard_delete_pages_have_no_deleted_rows()
    {
        using var response = await _a.GetAsync(U("/api/crud/widgets/deleted"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var schema = await _a.GetFromJsonAsync<JsonElement>("/api/crud/widgets/schema", Ct);
        Assert.False(schema.GetProperty("softDelete").GetBoolean());
        Assert.False(schema.GetProperty("permissions").GetProperty("restore").GetBoolean());
    }
}
