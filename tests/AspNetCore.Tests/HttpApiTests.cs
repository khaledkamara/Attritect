using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Attritect.Abstractions;

namespace Attritect.AspNetCore.Tests;

public sealed class HttpApiTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private HttpClient Client => _app.Client;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _app = await TestApp.StartAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task<JsonElement> CreateWidget(string name, bool locked = false)
    {
        using var response = await Client.PostAsJsonAsync("/api/crud/widgets", new { name, locked }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Full_crud_round_trip_over_HTTP()
    {
        var created = await CreateWidget("Alpha");
        var id = created.GetProperty("id").GetInt32();

        var get = await Client.GetFromJsonAsync<JsonElement>($"/api/crud/widgets/{id}", Ct);
        Assert.Equal("Alpha", get.GetProperty("name").GetString());

        using var put = await Client.PutAsJsonAsync($"/api/crud/widgets/{id}", new { name = "Alpha 2" }, Ct);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        using var delete = await Client.DeleteAsync(new Uri($"/api/crud/widgets/{id}", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using var gone = await Client.GetAsync(new Uri($"/api/crud/widgets/{id}", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal("application/problem+json", gone.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Create_returns_a_Location_header()
    {
        using var response = await Client.PostAsJsonAsync("/api/crud/widgets", new { name = "Located" }, Ct);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32();

        Assert.Equal($"/api/crud/widgets/{id}", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task List_supports_search_sort_and_paging()
    {
        foreach (var n in new[] { "Bolt", "Nut", "Big bolt", "Screw" }) await CreateWidget(n);

        // "olt" matches "Bolt" and "Big bolt" under any collation.
        var page = await Client.GetFromJsonAsync<JsonElement>("/api/crud/widgets?f.name=olt&sort=name:desc&page=1&size=1", Ct);

        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal("Bolt", page.GetProperty("items")[0].GetProperty("name").GetString());
        Assert.Equal(1, page.GetProperty("size").GetInt32());
    }

    [Fact]
    public async Task Invalid_input_returns_400_with_field_errors()
    {
        using var response = await Client.PostAsJsonAsync("/api/crud/widgets", new { name = "" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("name", out _));
    }

    [Fact]
    public async Task Duplicate_unique_value_returns_400()
    {
        await CreateWidget("Same");
        using var response = await Client.PostAsJsonAsync("/api/crud/widgets", new { name = "Same" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Bad_query_values_return_400()
    {
        using var badSort = await Client.GetAsync(new Uri("/api/crud/widgets?sort=locked", UriKind.Relative), Ct);
        using var badPage = await Client.GetAsync(new Uri("/api/crud/widgets?page=x", UriKind.Relative), Ct);
        using var badId = await Client.GetAsync(new Uri("/api/crud/widgets/abc", UriKind.Relative), Ct);
        using var badFilter = await Client.GetAsync(new Uri("/api/crud/widgets?f.nope=1", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, badSort.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badFilter.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badPage.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badId.StatusCode);
    }

    [Fact]
    public async Task Unique_endpoint_for_forms()
    {
        var created = await CreateWidget("Taken");
        var id = created.GetProperty("id").GetInt32();

        Assert.False(await Client.GetFromJsonAsync<bool>("/api/crud/widgets/unique/name?value=Taken", Ct));
        Assert.True(await Client.GetFromJsonAsync<bool>($"/api/crud/widgets/unique/name?value=Taken&id={id}", Ct));
        Assert.True(await Client.GetFromJsonAsync<bool>("/api/crud/widgets/unique/name?value=Free", Ct));
    }

    [Fact]
    public async Task Schema_describes_the_page()
    {
        var schema = await Client.GetFromJsonAsync<JsonElement>("/api/crud/widgets/schema", Ct);

        Assert.Equal("widgets", schema.GetProperty("page").GetString());
        Assert.Equal("Widget", schema.GetProperty("itemTitle").GetString());
        Assert.Equal("id", schema.GetProperty("key").GetString());
        var name = schema.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("name").GetString() == "name");
        Assert.True(name.GetProperty("required").GetBoolean());
        Assert.Equal(40, name.GetProperty("maxLength").GetInt32());
        Assert.True(name.GetProperty("unique").GetBoolean());
        Assert.Contains(schema.GetProperty("search").EnumerateArray(), s => s.GetProperty("op").GetString() == "contains");
    }

    [Fact]
    public async Task Pages_endpoint_lists_every_page()
    {
        var pages = await Client.GetFromJsonAsync<JsonElement>("/api/crud/pages", Ct);
        var ids = pages.EnumerateArray().Select(p => p.GetProperty("id").GetString()).ToList();

        Assert.Contains("widgets", ids);
        Assert.Contains("gadgets", ids);
    }

    // --------------------------------------------------------- overrides (§7.1)

    [Fact]
    public async Task Controller_subclass_overrides_one_action()
    {
        var locked = await CreateWidget("Locked one", locked: true);
        using var response = await Client.DeleteAsync(new Uri($"/api/crud/widgets/{locked.GetProperty("id").GetInt32()}", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Controller_subclass_keeps_default_behavior_elsewhere()
    {
        var free = await CreateWidget("Free one");
        var id = free.GetProperty("id").GetInt32();

        using var delete = await Client.DeleteAsync(new Uri($"/api/crud/widgets/{id}", UriKind.Relative), Ct); // base.Delete
        using var list = await Client.GetAsync(new Uri("/api/crud/widgets", UriKind.Relative), Ct);            // untouched action

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    }

    [Fact]
    public async Task Generated_controller_uses_the_service_subclass()
    {
        using var response = await Client.PostAsJsonAsync("/api/crud/gadgets", new { code = "ab-1" }, Ct);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("AB-1", created.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_body_that_does_not_fit_is_a_400_naming_the_field()
    {
        using var wrongType = await Client.PostAsync(new Uri("/api/crud/widgets", UriKind.Relative),
            new StringContent("""{"name":"Typed","locked":"maybe"}""", System.Text.Encoding.UTF8, "application/json"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
        var problem = await wrongType.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("locked", out _));

        using var noBody = await Client.PostAsync(new Uri("/api/crud/widgets", UriKind.Relative),
            new StringContent("null", System.Text.Encoding.UTF8, "application/json"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noBody.StatusCode);
    }
}

public sealed class PermissionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Denied_actions_return_403_and_show_in_the_schema()
    {
        await using var app = await TestApp.StartAsync(s => s.AddSingleton<ICrudPermissionProvider, NoGadgetDeletes>());

        using var created = await app.Client.PostAsJsonAsync("/api/crud/gadgets", new { code = "x" }, Ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32();

        using var delete = await app.Client.DeleteAsync(new Uri($"/api/crud/gadgets/{id}", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);

        var schema = await app.Client.GetFromJsonAsync<JsonElement>("/api/crud/gadgets/schema", Ct);
        Assert.False(schema.GetProperty("permissions").GetProperty("delete").GetBoolean());
        Assert.True(schema.GetProperty("permissions").GetProperty("create").GetBoolean());
    }

    [Fact]
    public async Task The_unique_check_takes_the_scope_from_the_query()
    {
        await using var app = await TestApp.StartAsync();
        using (var created = await app.Client.PostAsJsonAsync("/api/crud/bins", new { rack = 1, code = "X1" }, Ct))
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        Assert.False(await app.Client.GetFromJsonAsync<bool>("/api/crud/bins/unique/code?value=X1&rack=1", Ct));
        Assert.True(await app.Client.GetFromJsonAsync<bool>("/api/crud/bins/unique/code?value=X1&rack=2", Ct));
    }
}
