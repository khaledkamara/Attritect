using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ArchitectureEngine.AspNetCore.Tests;

/// <summary>Lookups (tenant-safe foreign keys), master-detail pages, schema relations.</summary>
public sealed class RelationsTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private HttpClient _a = null!;
    private HttpClient _b = null!;
    private HttpClient _host = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        _a = _app.CreateClient("alice", tenants: "1");
        _b = _app.CreateClient("bob", tenants: "2");
        _host = _app.CreateClient("root", permissions: "", roles: "host");
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private static async Task<int> CreateId(HttpClient client, string url, object body)
    {
        using var response = await client.PostAsJsonAsync(url, body, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32();
    }

    private static Uri U(string url) => new(url, UriKind.Relative);

    // ------------------------------------------------------------ lookups

    [Fact]
    public async Task Lookup_endpoint_returns_only_rows_the_caller_can_see()
    {
        await CreateId(_host, "/api/crud/tags", new { name = "Shared tag" });
        await CreateId(_a, "/api/crud/tags", new { name = "Alice tag" });
        await CreateId(_b, "/api/crud/tags", new { name = "Bob tag" });

        var options = await _a.GetFromJsonAsync<JsonElement>("/api/crud/tags/lookup", Ct);
        var texts = options.EnumerateArray().Select(o => o.GetProperty("text").GetString()).ToList();

        Assert.Equal(["Alice tag", "Shared tag"], texts); // ordered by text; Bob's tag invisible
    }

    [Fact]
    public async Task Lookup_supports_search_and_labeling_existing_ids()
    {
        var one = await CreateId(_a, "/api/crud/tags", new { name = "Red" });
        await CreateId(_a, "/api/crud/tags", new { name = "Green" });

        var found = await _a.GetFromJsonAsync<JsonElement>("/api/crud/tags/lookup?q=Gre", Ct);
        var labeled = await _a.GetFromJsonAsync<JsonElement>($"/api/crud/tags/lookup?ids={one}", Ct);

        Assert.Equal("Green", found.EnumerateArray().Single().GetProperty("text").GetString());
        Assert.Equal("Red", labeled.EnumerateArray().Single().GetProperty("text").GetString());
    }

    [Fact]
    public async Task Foreign_key_to_another_tenants_row_is_rejected()
    {
        var bobsTag = await CreateId(_b, "/api/crud/tags", new { name = "Bob private" });
        var sharedTag = await CreateId(_host, "/api/crud/tags", new { name = "Everyone" });
        var ownTag = await CreateId(_a, "/api/crud/tags", new { name = "Alice private" });

        using var stolen = await _a.PostAsJsonAsync("/api/crud/notes", new { title = "n1", tagId = bobsTag }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, stolen.StatusCode);
        Assert.True((await stolen.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty("tagId", out _));

        await CreateId(_a, "/api/crud/notes", new { title = "n2", tagId = sharedTag });   // shared: allowed
        var withOwn = await CreateId(_a, "/api/crud/notes", new { title = "n3", tagId = ownTag });

        var note = await _a.GetFromJsonAsync<JsonElement>($"/api/crud/notes/{withOwn}", Ct);
        Assert.Equal("Alice private", note.GetProperty("tagName").GetString()); // flattened through the FK
    }

    // ------------------------------------------------------------ master-detail

    [Fact]
    public async Task Child_list_needs_the_parent()
    {
        using var response = await _a.GetAsync(U("/api/crud/note-comments"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("noteId", out _));
    }

    [Fact]
    public async Task Children_are_listed_per_parent()
    {
        var n1 = await CreateId(_a, "/api/crud/notes", new { title = "parent one" });
        var n2 = await CreateId(_a, "/api/crud/notes", new { title = "parent two" });
        await CreateId(_a, "/api/crud/note-comments", new { noteId = n1, text = "c1" });
        await CreateId(_a, "/api/crud/note-comments", new { noteId = n1, text = "c2" });
        await CreateId(_a, "/api/crud/note-comments", new { noteId = n2, text = "c3" });

        var list = await _a.GetFromJsonAsync<JsonElement>($"/api/crud/note-comments?f.noteId={n1}", Ct);

        Assert.Equal(2, list.GetProperty("total").GetInt32());
        Assert.All(list.GetProperty("items").EnumerateArray(), c => Assert.Equal("parent one", c.GetProperty("noteTitle").GetString()));
    }

    [Fact]
    public async Task Parent_must_be_visible_and_cannot_change()
    {
        var bobsNote = await CreateId(_b, "/api/crud/notes", new { title = "bob's" });
        using var foreign = await _a.PostAsJsonAsync("/api/crud/note-comments", new { noteId = bobsNote, text = "sneaky" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);

        var mine = await CreateId(_a, "/api/crud/notes", new { title = "mine" });
        var other = await CreateId(_a, "/api/crud/notes", new { title = "other" });
        var comment = await CreateId(_a, "/api/crud/note-comments", new { noteId = mine, text = "hi" });

        using var move = await _a.PutAsJsonAsync($"/api/crud/note-comments/{comment}", new { noteId = other, text = "hi" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, move.StatusCode);

        using var edit = await _a.PutAsJsonAsync($"/api/crud/note-comments/{comment}", new { noteId = mine, text = "edited" }, Ct);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
    }

    // ------------------------------------------------------------ schema

    [Fact]
    public async Task Schema_describes_lookups_parents_children_and_row_actions()
    {
        var notes = await _a.GetFromJsonAsync<JsonElement>("/api/crud/notes/schema", Ct);
        var comments = await _a.GetFromJsonAsync<JsonElement>("/api/crud/note-comments/schema", Ct);

        var tagField = notes.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("name").GetString() == "tagId");
        Assert.Equal("tags", tagField.GetProperty("lookup").GetProperty("page").GetString());

        var child = notes.GetProperty("children").EnumerateArray().Single();
        Assert.Equal("note-comments", child.GetProperty("page").GetString());
        Assert.Equal("noteId", child.GetProperty("field").GetString());
        Assert.Contains(notes.GetProperty("rowActions").EnumerateArray(), a =>
            a.GetProperty("id").GetString() == "child:note-comments"
            && a.GetProperty("navigate").GetString() == "/note-comments?f.noteId={id}");

        Assert.Equal("notes", comments.GetProperty("parent").GetProperty("page").GetString());
        Assert.True(comments.GetProperty("parent").GetProperty("required").GetBoolean());
    }
}
