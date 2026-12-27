using System.Net;
using System.Net.Http.Json;

namespace Attritect.AspNetCore.Tests;

/// <summary>A page with <c>ReadBackAfterSave = false</c> answers saves from the entity it holds, with the generated key.</summary>
public sealed class ReadBackTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_and_update_answer_with_the_saved_values_and_the_new_key()
    {
        await using var app = await TestApp.StartAsync();

        var created = await app.Client.PostAsJsonAsync("api/crud/reminders-quick", new { title = "Pay rent", archived = false }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var row = await created.Content.ReadFromJsonAsync<QuickReminderModel>(Ct);
        Assert.NotNull(row);
        Assert.True(row.Id > 0);
        Assert.Equal("Pay rent", row.Title);

        var updated = await app.Client.PutAsJsonAsync($"api/crud/reminders-quick/{row.Id}", new { title = "Pay rent today", archived = true }, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var after = await updated.Content.ReadFromJsonAsync<QuickReminderModel>(Ct);
        Assert.Equal(row.Id, after!.Id);
        Assert.Equal("Pay rent today", after.Title);
        Assert.True(after.Archived);

        // What was answered is what is stored.
        var stored = await app.Client.GetFromJsonAsync<QuickReminderModel>($"api/crud/reminders-quick/{row.Id}", Ct);
        Assert.Equal("Pay rent today", stored!.Title);
        Assert.True(stored.Archived);
    }
}
