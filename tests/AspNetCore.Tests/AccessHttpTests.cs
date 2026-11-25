using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArchitectureEngine.AspNetCore.Tests;

/// <summary>Restricted fields and row rules over HTTP, with real claims.</summary>
public sealed class AccessHttpTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string url) => new(url, UriKind.Relative);

    public async ValueTask InitializeAsync() => _app = await TestApp.StartAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private HttpClient User(string permissions, string? branches = null)
    {
        var client = _app.CreateClient("u", permissions: permissions);
        if (branches is not null) client.DefaultRequestHeaders.Add("X-Test-Branches", branches);
        return client;
    }

    private async Task<int> Seed(string employee, decimal amount, int branch)
    {
        var admin = _app.CreateClient("root", permissions: "", roles: "host");
        using var created = await admin.PostAsJsonAsync("/api/crud/payslips", new { employee, amount, branch }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Wildcards_never_grant_restricted_fields_or_all_rows()
    {
        await Seed("Amal", 9000, 1);
        await Seed("Basel", 7000, 2);
        var wildcard = User("crud:*", branches: "1");

        var list = await wildcard.GetFromJsonAsync<JsonElement>("/api/crud/payslips", Ct);
        var row = Assert.Single(list.GetProperty("items").EnumerateArray());          // branch 1 only: crud:* isn't crud:payslips:all
        Assert.Equal(JsonValueKind.Null, row.GetProperty("amount").ValueKind);        // and doesn't grant amount:view

        var schema = await wildcard.GetFromJsonAsync<JsonElement>("/api/crud/payslips/schema", Ct);
        Assert.DoesNotContain(schema.GetProperty("columns").EnumerateArray(), c => c.GetProperty("name").GetString() == "amount");
        Assert.DoesNotContain(schema.GetProperty("fields").EnumerateArray(), f => f.GetProperty("name").GetString() == "amount");

        using var probe = await wildcard.GetAsync(U("/api/crud/payslips?f.amount=8000"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, probe.StatusCode);                     // can't guess values by filtering
    }

    [Fact]
    public async Task Exact_claims_grant_view_edit_and_all_rows()
    {
        await Seed("Amal", 9000, 1);
        await Seed("Basel", 7000, 2);

        var viewer = User("crud:*,crud:payslips:amount:view", branches: "1");
        var row = (await viewer.GetFromJsonAsync<JsonElement>("/api/crud/payslips", Ct)).GetProperty("items")[0];
        Assert.Equal(9000m, row.GetProperty("amount").GetDecimal());
        var field = (await viewer.GetFromJsonAsync<JsonElement>("/api/crud/payslips/schema", Ct)).GetProperty("fields").EnumerateArray()
            .Single(f => f.GetProperty("name").GetString() == "amount");
        Assert.True(field.GetProperty("readOnly").GetBoolean());                       // view without edit

        using var save = await viewer.PutAsJsonAsync($"/api/crud/payslips/{row.GetProperty("id").GetInt32()}", new { employee = "Amal", amount = 1, branch = 1 }, Ct);
        Assert.Equal(9000m, (await save.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("amount").GetDecimal());   // kept

        var manager = User("crud:*,crud:payslips:all");
        Assert.Equal(2, (await manager.GetFromJsonAsync<JsonElement>("/api/crud/payslips", Ct)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Rows_outside_the_scope_are_hidden_and_can_not_be_created()
    {
        var other = await Seed("Basel", 7000, 2);
        var user = User("crud:*", branches: "1");

        using var get = await user.GetAsync(U($"/api/crud/payslips/{other}"), Ct);
        using var create = await user.PostAsJsonAsync("/api/crud/payslips", new { employee = "Outside", branch = 2 }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }
}
