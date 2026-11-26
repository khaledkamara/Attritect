using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArchitectureEngine.AspNetCore.Tests;

/// <summary><c>GET pages/permissions</c>: everything there is to grant, for role editors.</summary>
public sealed class PermissionCatalogTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _app = await TestApp.StartAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Lists_actions_and_named_rights_per_permission_for_permission_managers_only()
    {
        var catalog = await _app.CreateClient(permissions: "crud:permissions:view").GetFromJsonAsync<JsonElement>("/api/crud/pages/permissions", Ct);
        var entries = catalog.EnumerateArray().ToDictionary(e => e.GetProperty("permission").GetString()!);

        var payslips = entries["payslips"];
        var rights = payslips.GetProperty("rights").EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("all", rights);                // row rules
        Assert.Contains("amount:view", rights);        // a restricted field
        Assert.Contains("amount:edit", rights);
        Assert.Equal(["view", "create", "update", "delete"], payslips.GetProperty("actions").EnumerateArray().Select(a => a.GetString()));
        Assert.Contains("widgets", entries.Keys);

        using var anonymous = await _app.CreateClient(user: null).GetAsync(new Uri("/api/crud/pages/permissions", UriKind.Relative), Ct);
        using var other = await _app.CreateClient(permissions: "crud:widgets:*").GetAsync(new Uri("/api/crud/pages/permissions", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
    }
}
