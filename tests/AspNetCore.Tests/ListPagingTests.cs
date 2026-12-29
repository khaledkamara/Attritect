using System.Net.Http.Json;
using System.Text.Json;
using Attritect.Abstractions;
using Attritect.Core.Services;
using Microsoft.Extensions.DependencyInjection;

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

    [Fact]
    public async Task A_known_total_is_used_by_code_and_ignored_in_requests()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = await TestApp.StartAsync();
        for (var i = 0; i < 3; i++)
            (await app.Client.PostAsJsonAsync("api/crud/reminders", new { title = $"r{i}" }, ct)).EnsureSuccessStatusCode();

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICrudService<ReminderModel>>();
            Assert.Equal(77, (await service.ListAsync(new PageQuery { Size = 2, KnownTotal = 77 }, ct)).Total);   // not counted
            Assert.Equal(3, (await service.ListAsync(new PageQuery { Size = 2 }, ct)).Total);
        }

        var tried = await app.Client.GetAsync("api/crud/reminders?page=1&size=2&knownTotal=77", ct);
        Assert.DoesNotContain("77,", await tried.Content.ReadAsStringAsync(ct));
    }
}
