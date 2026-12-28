using System.Net.Http.Json;
using System.Text.Json;

namespace Attritect.AspNetCore.Tests;

/// <summary>Totals and rows at the edges of paging.</summary>
public sealed class ListPagingTests
{
    [Theory]
    [InlineData("page=1&size=20", 3)]           // not full: the total comes from the page itself
    [InlineData("page=1&size=3", 3)]            // exactly full: counted
    [InlineData("page=2&size=2", 1)]            // last page, not full
    [InlineData("page=9&size=2", 0)]            // past the end: counted
    [InlineData("page=2147483647&size=20", 0)]  // must not wrap around to the first rows
    public async Task Every_page_reports_the_right_rows_and_total(string paging, int rows)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = await TestApp.StartAsync();
        for (var i = 0; i < 3; i++)
            (await app.Client.PostAsJsonAsync("api/crud/reminders", new { title = $"r{i}" }, ct)).EnsureSuccessStatusCode();

        var list = await app.Client.GetFromJsonAsync<JsonElement>($"api/crud/reminders?{paging}", ct);

        Assert.Equal(rows, list.GetProperty("items").GetArrayLength());
        Assert.Equal(3, list.GetProperty("total").GetInt32());
    }
}
