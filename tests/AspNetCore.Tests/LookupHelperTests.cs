using System.Net.Http.Json;
using System.Text.Json;
using ArchitectureEngine.Abstractions;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ArchitectureEngine.AspNetCore.Tests;

public sealed class LookupHelperTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        var host = _app.CreateClient("root", permissions: "", roles: "host");
        await host.PostAsJsonAsync("/api/crud/tags", new { name = "Shared" }, Ct);
        await _app.CreateClient("alice", tenants: "1").PostAsJsonAsync("/api/crud/tags", new { name = "Alice" }, Ct);
        await _app.CreateClient("bob", tenants: "2").PostAsJsonAsync("/api/crud/tags", new { name = "Bob" }, Ct);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task FromEntity_is_tenant_filtered_by_convention()
    {
        var options = await _app.CreateClient("alice", tenants: "1").GetFromJsonAsync<JsonElement>("/test/tag-options", Ct);

        Assert.Equal(["Alice", "Shared"], options.EnumerateArray().Select(o => o.GetProperty("text").GetString()));
    }

    [Fact]
    public async Task Preloaded_options_are_embedded_in_the_schema_for_the_caller()
    {
        var schema = await _app.CreateClient("alice", tenants: "1").GetFromJsonAsync<JsonElement>("/api/crud/notes/schema", Ct);
        var tagField = schema.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("name").GetString() == "tagId");

        var texts = tagField.GetProperty("lookup").GetProperty("options").EnumerateArray().Select(o => o.GetProperty("text").GetString());
        Assert.Equal(["Alice", "Shared"], texts); // Bob's tag never leaks
    }

    [Fact]
    public async Task Preloaded_options_need_view_permission_on_the_lookup_page()
    {
        var notesOnly = _app.CreateClient("carol", permissions: "crud:notes:*", tenants: "1");
        var schema = await notesOnly.GetFromJsonAsync<JsonElement>("/api/crud/notes/schema", Ct);
        var tagField = schema.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("name").GetString() == "tagId");

        Assert.Equal(JsonValueKind.Null, tagField.GetProperty("lookup").GetProperty("options").ValueKind);
    }

    [Fact]
    public void ToSelectList_marks_the_selected_value_and_adds_a_placeholder()
    {
        LookupItem[] items = [new(1, "One"), new(2, "Two")];

        var list = items.ToSelectList(selected: 2, placeholder: "Choose...");

        Assert.Equal(["", "1", "2"], list.Select(i => i.Value));
        Assert.Equal("Choose...", list[0].Text);
        Assert.True(list[2].Selected);
        Assert.False(list[0].Selected);
    }
}
