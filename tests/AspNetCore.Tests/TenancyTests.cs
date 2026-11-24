using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArchitectureEngine.AspNetCore.Tests;

/// <summary>
/// Cross-tenant leak suite (docs/design.md §9.4): tenant B can never see or change tenant A's rows,
/// a client can't choose its tenant through the payload, and shared data follows its own rules.
/// </summary>
public sealed class TenancyTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private HttpClient _a = null!;     // tenant 1
    private HttpClient _b = null!;     // tenant 2
    private HttpClient _host = null!;  // host role, no tenant
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        _a = _app.CreateClient("alice", tenants: "1");
        _b = _app.CreateClient("bob", tenants: "2");
        _host = _app.CreateClient("root", permissions: "", roles: "host");
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private static async Task<JsonElement> Created(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<int> Total(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<JsonElement>(url, Ct)).GetProperty("total").GetInt32();

    private static Uri U(string url) => new(url, UriKind.Relative);

    // ------------------------------------------------------------ tenant pages

    [Fact]
    public async Task Another_tenants_rows_are_invisible_and_untouchable()
    {
        var note = await Created(await _a.PostAsJsonAsync("/api/crud/notes", new { title = "A secret" }, Ct));
        var id = note.GetProperty("id").GetInt32();

        Assert.Equal(1, await Total(_a, "/api/crud/notes"));
        Assert.Equal(0, await Total(_b, "/api/crud/notes"));

        using var get = await _b.GetAsync(U($"/api/crud/notes/{id}"), Ct);
        using var put = await _b.PutAsJsonAsync($"/api/crud/notes/{id}", new { title = "hijack" }, Ct);
        using var delete = await _b.DeleteAsync(U($"/api/crud/notes/{id}"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);      // 404, not 403: existence isn't revealed
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);

        var still = await _a.GetFromJsonAsync<JsonElement>($"/api/crud/notes/{id}", Ct);
        Assert.Equal("A secret", still.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Tenant_sent_by_the_client_is_ignored()
    {
        var note = await Created(await _a.PostAsJsonAsync("/api/crud/notes", new { title = "Mine", tenantId = 2 }, Ct));
        Assert.Equal(1, note.GetProperty("tenantId").GetInt32());

        var id = note.GetProperty("id").GetInt32();
        using var put = await _a.PutAsJsonAsync($"/api/crud/notes/{id}", new { title = "Mine", tenantId = 2 }, Ct);
        Assert.Equal(1, (await put.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("tenantId").GetInt32());
        Assert.Equal(0, await Total(_b, "/api/crud/notes"));
    }

    [Fact]
    public async Task Unique_values_are_per_tenant()
    {
        await Created(await _a.PostAsJsonAsync("/api/crud/notes", new { title = "Same" }, Ct));
        await Created(await _b.PostAsJsonAsync("/api/crud/notes", new { title = "Same" }, Ct));

        using var duplicate = await _a.PostAsJsonAsync("/api/crud/notes", new { title = "Same" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.True(await _b.GetFromJsonAsync<bool>("/api/crud/notes/unique/title?value=Other", Ct));
    }

    [Fact]
    public async Task User_in_several_tenants_must_choose_one_and_can_switch()
    {
        using var noChoice = await _app.CreateClient("carol", tenants: "1,2").GetAsync(U("/api/crud/notes"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, noChoice.StatusCode);

        using var notMember = await _app.CreateClient("carol", tenants: "1,2", activeTenant: "3").GetAsync(U("/api/crud/notes"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, notMember.StatusCode);

        var inOne = _app.CreateClient("carol", tenants: "1,2", activeTenant: "1");
        var inTwo = _app.CreateClient("carol", tenants: "1,2", activeTenant: "2");
        await Created(await inOne.PostAsJsonAsync("/api/crud/notes", new { title = "Carol in 1" }, Ct));

        Assert.Equal(1, await Total(inOne, "/api/crud/notes"));
        Assert.Equal(0, await Total(inTwo, "/api/crud/notes"));
    }

    [Fact]
    public async Task Host_without_tenant_sees_all_tenants_but_cannot_create_tenant_rows()
    {
        await Created(await _a.PostAsJsonAsync("/api/crud/notes", new { title = "a" }, Ct));
        await Created(await _b.PostAsJsonAsync("/api/crud/notes", new { title = "b" }, Ct));

        Assert.Equal(2, await Total(_host, "/api/crud/notes"));

        using var create = await _host.PostAsJsonAsync("/api/crud/notes", new { title = "whose?" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    // ------------------------------------------------------------ shared + tenant rows

    [Fact]
    public async Task Shared_rows_are_visible_to_all_but_editable_only_by_the_host()
    {
        var shared = await Created(await _host.PostAsJsonAsync("/api/crud/tags", new { name = "Global" }, Ct));
        Assert.Equal(JsonValueKind.Null, shared.GetProperty("tenantId").ValueKind);
        var sharedId = shared.GetProperty("id").GetInt32();

        await Created(await _a.PostAsJsonAsync("/api/crud/tags", new { name = "Alice only" }, Ct));

        Assert.Equal(2, await Total(_a, "/api/crud/tags"));   // shared + own
        Assert.Equal(1, await Total(_b, "/api/crud/tags"));   // shared only

        using var put = await _a.PutAsJsonAsync($"/api/crud/tags/{sharedId}", new { name = "Mine now" }, Ct);
        using var delete = await _a.DeleteAsync(U($"/api/crud/tags/{sharedId}"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);

        using var duplicate = await _b.PostAsJsonAsync("/api/crud/tags", new { name = "Global" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode); // unique against shared rows too
    }

    // ------------------------------------------------------------ shared (global) pages

    [Fact]
    public async Task Shared_page_is_read_by_everyone_and_written_only_by_the_host()
    {
        using var tenantCreate = await _a.PostAsJsonAsync("/api/crud/countries", new { name = "Nowhere" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, tenantCreate.StatusCode);

        var country = await Created(await _host.PostAsJsonAsync("/api/crud/countries", new { name = "Saudi Arabia" }, Ct));

        Assert.Equal(1, await Total(_a, "/api/crud/countries"));
        Assert.Equal(1, await Total(_b, "/api/crud/countries"));
        using var tenantDelete = await _b.DeleteAsync(U($"/api/crud/countries/{country.GetProperty("id").GetInt32()}"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, tenantDelete.StatusCode);
    }
}

/// <summary>Claims-based permissions: 401 for anonymous, 403 without the claim, wildcards, host role.</summary>
public sealed class ClaimsPermissionTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _app = await TestApp.StartAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private static Uri U(string url) => new(url, UriKind.Relative);

    [Fact]
    public async Task Anonymous_gets_401()
    {
        using var response = await _app.CreateClient(user: null).GetAsync(U("/api/crud/widgets"), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Signed_in_without_permission_gets_403()
    {
        using var response = await _app.CreateClient(permissions: "").GetAsync(U("/api/crud/widgets"), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Specific_action_permission_grants_only_that_action()
    {
        var viewer = _app.CreateClient(permissions: "crud:widgets:view");

        using var list = await viewer.GetAsync(U("/api/crud/widgets"), Ct);
        using var create = await viewer.PostAsJsonAsync("/api/crud/widgets", new { name = "x" }, Ct);
        using var otherPage = await viewer.GetAsync(U("/api/crud/gadgets"), Ct);

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherPage.StatusCode);
    }

    [Fact]
    public async Task Page_wildcard_grants_every_action_on_that_page()
    {
        using var create = await _app.CreateClient(permissions: "crud:widgets:*").PostAsJsonAsync("/api/crud/widgets", new { name = "y" }, Ct);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
    }

    [Fact]
    public async Task Host_role_is_allowed_everything()
    {
        using var response = await _app.CreateClient(permissions: "", roles: "host").GetAsync(U("/api/crud/gadgets"), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Pages_list_shows_only_permitted_pages()
    {
        var pages = await _app.CreateClient(permissions: "crud:widgets:view").GetFromJsonAsync<JsonElement>("/api/crud/pages", Ct);
        Assert.Equal(["widgets"], pages.EnumerateArray().Select(p => p.GetProperty("id").GetString()));
    }

    [Fact]
    public async Task Mapped_app_exception_returns_its_status()
    {
        using var response = await _app.Client.PostAsJsonAsync("/api/crud/gadgets", new { code = "BAD" }, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("BAD isn't an allowed code.", problem.GetProperty("detail").GetString());
    }
}
