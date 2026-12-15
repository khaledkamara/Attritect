using System.Net.Http.Json;
using System.Text.Json;

namespace Attritect.AspNetCore.Tests;

/// <summary>The page menu (<c>GET /api/crud/pages</c>) can be split between the host and the tenants (issue 10).</summary>
public sealed class MenuTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HashSet<string>> MenuAsync(HttpClient client)
    {
        var pages = await client.GetFromJsonAsync<JsonElement>("/api/crud/pages", Ct);
        return pages.EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToHashSet();
    }

    [Fact]
    public async Task By_default_the_host_menu_lists_every_page()
    {
        await using var app = await TestApp.StartAsync();
        var menu = await MenuAsync(app.CreateClient("root", permissions: "crud:*", roles: "host"));

        Assert.Contains("notes", menu);      // tenant page
        Assert.Contains("countries", menu);  // shared page
        Assert.Contains("widgets", menu);    // page without tenants
    }

    [Fact]
    public async Task A_split_menu_gives_the_host_only_pages_that_do_not_belong_to_tenants()
    {
        await using var app = await TestApp.StartAsync(http: o => o.SplitMenuByTenant = true);
        var menu = await MenuAsync(app.CreateClient("root", permissions: "crud:*", roles: "host"));

        Assert.DoesNotContain("notes", menu);
        Assert.DoesNotContain("tags", menu);
        Assert.Contains("countries", menu);
        Assert.Contains("widgets", menu);
    }

    [Fact]
    public async Task A_split_menu_keeps_every_page_for_a_caller_inside_a_tenant()
    {
        await using var app = await TestApp.StartAsync(http: o => o.SplitMenuByTenant = true);

        var tenant = await MenuAsync(app.CreateClient("alice", permissions: "crud:*", tenants: "1"));
        var host = await MenuAsync(app.CreateClient("root", permissions: "crud:*", roles: "host", activeTenant: "1"));

        foreach (var menu in new[] { tenant, host })
        {
            Assert.Contains("notes", menu);
            Assert.Contains("tags", menu);
            Assert.Contains("countries", menu);
        }
    }

    [Fact]
    public async Task The_menu_says_which_pages_belong_to_tenants()
    {
        await using var app = await TestApp.StartAsync();
        var pages = await app.Client.GetFromJsonAsync<JsonElement>("/api/crud/pages", Ct);
        var tenancy = pages.EnumerateArray().ToDictionary(p => p.GetProperty("id").GetString()!, p => p.GetProperty("tenancy").GetString());

        Assert.Equal("Tenant", tenancy["notes"]);
        Assert.Equal("SharedWithTenantRows", tenancy["tags"]);
        Assert.Equal("Shared", tenancy["countries"]);
    }
}
