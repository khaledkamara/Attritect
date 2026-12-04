using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Attritect.AspNetCore.Tests;

/// <summary>[CrudPage(ApiReadOnly = true)]: the HTTP API only reads the page, for everyone including the host role.</summary>
public sealed class ApiReadOnlyTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _app = await TestApp.StartAsync();

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Writes_are_refused_for_everyone_even_the_host()
    {
        foreach (var client in new[] { _app.CreateClient("tester", "crud:*"), _app.CreateClient("root", "crud:*", roles: "host") })
        {
            using var created = await client.PostAsJsonAsync("/api/crud/widget-archive", new { name = "Nope" }, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);
            using var updated = await client.PutAsJsonAsync("/api/crud/widget-archive/1", new { id = 1, name = "Nope" }, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, updated.StatusCode);
            using var deleted = await client.DeleteAsync("/api/crud/widget-archive/1", Ct);
            Assert.Equal(HttpStatusCode.Forbidden, deleted.StatusCode);
        }
    }

    [Fact]
    public async Task Reads_work_and_the_schema_says_no_writes()
    {
        var host = _app.CreateClient("root", "crud:*", roles: "host");
        using var created = await _app.Client.PostAsJsonAsync("/api/crud/widgets", new { name = "Kept" }, Ct);   // the normal page writes the table
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var list = await host.GetFromJsonAsync<JsonElement>("/api/crud/widget-archive?f.name=Kept", Ct);
        Assert.Contains(list.GetProperty("items").EnumerateArray(), r => r.GetProperty("name").GetString() == "Kept");

        var permissions = (await host.GetFromJsonAsync<JsonElement>("/api/crud/widget-archive/schema", Ct)).GetProperty("permissions");
        Assert.True(permissions.GetProperty("view").GetBoolean());
        Assert.False(permissions.GetProperty("create").GetBoolean());
        Assert.False(permissions.GetProperty("update").GetBoolean());
        Assert.False(permissions.GetProperty("delete").GetBoolean());
    }
}
