using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Localization;

namespace Attritect.AspNetCore.Tests;

/// <summary>A dictionary-based localizer standing in for .resx files: Arabic texts for a few keys.</summary>
public sealed class TestLocalizerFactory : IStringLocalizerFactory
{
    public IStringLocalizer Create(Type resourceSource) => new ArabicLocalizer();
    public IStringLocalizer Create(string baseName, string location) => new ArabicLocalizer();

    private sealed class ArabicLocalizer : IStringLocalizer
    {
        private static readonly Dictionary<string, string> Arabic = new()
        {
            ["Widgets"] = "العناصر",
            ["Widget"] = "عنصر",
            ["Name"] = "الاسم",
            ["{0} '{1}' is already used."] = "{0} '{1}' مستخدم من قبل.",
            ["Write what to remember."] = "اكتب ما تريد تذكره.",
            ["Use at most {0} letters."] = "استخدم {0} حروف على الأكثر.",
            ["Reminder {0} is archived."] = "التذكير {0} مؤرشف.",
            ["Keep this reminder."] = "احتفظ بهذا التذكير.",
        };

        public LocalizedString this[string name] =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" && Arabic.TryGetValue(name, out var value)
                ? new LocalizedString(name, value)
                : new LocalizedString(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}

public sealed class LocalizationTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _app = await TestApp.StartAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private HttpClient Client(string language)
    {
        var client = _app.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        return client;
    }

    [Fact]
    public async Task Arabic_request_gets_translated_texts_rtl_and_the_hijri_calendar()
    {
        var schema = await Client("ar-SA").GetFromJsonAsync<JsonElement>("/api/crud/widgets/schema", Ct);

        Assert.Equal("ar-SA", schema.GetProperty("culture").GetString());
        Assert.Equal("rtl", schema.GetProperty("direction").GetString());
        Assert.Equal("umAlQura", schema.GetProperty("calendar").GetString());
        Assert.Equal("العناصر", schema.GetProperty("title").GetString());
        Assert.Equal("عنصر", schema.GetProperty("itemTitle").GetString());
        Assert.Equal("الاسم", schema.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("name").GetString() == "name").GetProperty("label").GetString());
    }

    [Theory]
    [InlineData("ar-SA")]
    [InlineData("de-DE")]
    [InlineData("en")]
    public async Task Decimal_range_limits_work_in_every_culture(string language)
    {
        var client = Client(language);
        var code = $"W{Guid.NewGuid():N}"[..12];

        using var created = await client.PostAsJsonAsync("/api/crud/bins", new { rack = 7, code, weight = 2.5m }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);   // was 500: "0.01" didn't parse in ar-SA or de-DE

        using var tooLight = await client.PostAsJsonAsync("/api/crud/bins", new { rack = 7, code = code + "x", weight = 0m }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooLight.StatusCode);
        Assert.True((await tooLight.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty("weight", out _));

        using var top = await client.PostAsJsonAsync("/api/crud/bins", new { rack = 7, code = code + "y", weight = 1000.5m }, Ct);
        Assert.Equal(HttpStatusCode.Created, top.StatusCode);       // the upper limit itself, with a decimal part
    }

    [Fact]
    public async Task English_request_keeps_the_attribute_texts()
    {
        var schema = await Client("en").GetFromJsonAsync<JsonElement>("/api/crud/widgets/schema", Ct);

        Assert.Equal("ltr", schema.GetProperty("direction").GetString());
        Assert.Equal("gregorian", schema.GetProperty("calendar").GetString());
        Assert.Equal("Widgets", schema.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Engine_messages_are_translated()
    {
        await Client("en").PostAsJsonAsync("/api/crud/widgets", new { name = "Twice" }, Ct);
        using var response = await Client("ar-SA").PostAsJsonAsync("/api/crud/widgets", new { name = "Twice" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("الاسم 'Twice' مستخدم من قبل.", problem.GetProperty("errors").GetProperty("name")[0].GetString());
    }

    [Fact]
    public async Task Pages_list_is_translated()
    {
        var pages = await Client("ar-SA").GetFromJsonAsync<JsonElement>("/api/crud/pages", Ct);
        Assert.Contains(pages.EnumerateArray(), p => p.GetProperty("title").GetString() == "العناصر");
    }

    [Fact]
    public async Task Validation_messages_are_built_in_arabic_with_the_translated_label()
    {
        using var missing = await Client("ar-SA").PostAsJsonAsync("/api/crud/widgets", new { name = "" }, Ct);
        var errors = (await missing.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
        Assert.Equal("الاسم مطلوب.", errors.GetProperty("name")[0].GetString());           // app label + built-in template

        using var tooLong = await Client("ar-SA").PostAsJsonAsync("/api/crud/widgets", new { name = new string('x', 41) }, Ct);
        var length = (await tooLong.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").GetProperty("name")[0].GetString();
        Assert.Equal("يجب ألا يزيد الاسم عن 40 حرفًا وألا يحتوي على الرمزين < و >.", length);
    }

    [Fact]
    public async Task Validation_messages_in_english_name_the_field_by_its_label()
    {
        using var missing = await Client("en").PostAsJsonAsync("/api/crud/widgets", new { name = "" }, Ct);
        var errors = (await missing.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
        Assert.Equal("Name is required.", errors.GetProperty("name")[0].GetString());
    }

    [Fact]
    public async Task Bad_values_in_the_url_are_explained_in_the_request_language()
    {
        using var arabic = await Client("ar-SA").GetAsync("/api/crud/widgets/abc", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, arabic.StatusCode);
        var message = (await arabic.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").GetProperty("id")[0].GetString();
        Assert.Equal("القيمة 'abc' غير صالحة في 'id': المطلوب عدد صحيح.", message);

        using var english = await Client("en").GetAsync("/api/crud/widgets/abc", Ct);
        var englishMessage = (await english.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").GetProperty("id")[0].GetString();
        Assert.Equal("'abc' isn't a valid whole number for 'id'.", englishMessage);
    }

    // ------------------------------------------------------------------ messages from page rules

    private async Task<int> NewReminder(string title, bool archived = false)
    {
        using var response = await _app.Client.PostAsJsonAsync("/api/crud/reminders", new { title, archived }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32();
    }

    private async Task<string[]> TitleErrors(string language, string title)
    {
        using var response = await Client(language).PostAsJsonAsync("/api/crud/reminders", new { title }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return [.. problem.GetProperty("errors").GetProperty("title").EnumerateArray().Select(m => m.GetString()!)];
    }

    private async Task<string> DeleteConflict(string language, int id)
    {
        using var response = await Client(language).DeleteAsync($"/api/crud/reminders/{id}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("detail").GetString()!;
    }

    [Fact]
    public async Task Rule_errors_are_translated_like_every_other_text()
    {
        Assert.Equal(["اكتب ما تريد تذكره."], await TitleErrors("ar-SA", "TODO"));
        Assert.Equal(["Write what to remember."], await TitleErrors("en", "TODO"));
    }

    [Fact]
    public async Task Rule_errors_fill_in_values_after_translating()
    {
        Assert.Equal(["استخدم 10 حروف على الأكثر."], await TitleErrors("ar-SA", "A very long title"));
        Assert.Equal(["Use at most 10 letters."], await TitleErrors("en", "A very long title"));
    }

    [Fact]
    public async Task A_message_without_values_is_never_formatted()
    {
        Assert.Equal(["Braces like {these} are kept as written."], await TitleErrors("ar-SA", "{x}"));
    }

    [Fact]
    public async Task Cancel_reasons_are_translated_with_their_values()
    {
        var archived = await NewReminder("Old", archived: true);
        var kept = await NewReminder("Keep");

        Assert.Equal("التذكير Old مؤرشف.", await DeleteConflict("ar-SA", archived));
        Assert.Equal("Reminder Old is archived.", await DeleteConflict("en", archived));
        Assert.Equal("احتفظ بهذا التذكير.", await DeleteConflict("ar-SA", kept));
    }
}
