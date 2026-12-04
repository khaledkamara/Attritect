using Attritect.Abstractions;
using Attritect.Core.Localization;
using Attritect.Core.Query;
using Attritect.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>The regions table searched by name, with Arabic normalization.</summary>
[CrudPage("region-names", Entity = typeof(Region), LookupText = nameof(Code))]
public class RegionNameModel
{
    public int Id { get; set; }

    [Grid, Search(Op.Contains, Normalization = TextNormalization.Arabic)]
    public string Code { get; set; } = "";
}

/// <summary>The same table without normalization: text compared as stored.</summary>
[CrudPage("region-names-exact", Entity = typeof(Region))]
public class RegionExactModel
{
    public int Id { get; set; }

    [Grid, Search(Op.Contains)]
    public string Code { get; set; } = "";
}

public sealed class ArabicSearchTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task Seed()
    {
        await using var scope = _fx.Scope();
        var db = scope.ServiceProvider.GetRequiredService<TestDb>();
        foreach (var name in new[] { "أحمد", "مدرسة النور", "مُحَمَّد", "مصطفى", "إسلام", "الـقاهرة" })
            db.Regions.Add(new Region { Code = name });
        await db.SaveChangesAsync(Ct);
    }

    private async Task<string[]> Find<TModel>(string text) where TModel : class
    {
        await using var scope = _fx.Scope();
        var result = await scope.ServiceProvider.GetRequiredService<ICrudService<TModel>>()
            .ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["code"] = text } }, Ct);
        return [.. result.Items.Select(i => (string)typeof(TModel).GetProperty("Code")!.GetValue(i)!)];
    }

    [Theory]
    [InlineData("احمد", "أحمد")]            // hamza on alef
    [InlineData("مدرسه", "مدرسة النور")]     // taa marbuta
    [InlineData("محمد", "مُحَمَّد")]          // diacritics
    [InlineData("مصطفي", "مصطفى")]          // alef maqsura
    [InlineData("اسلام", "إسلام")]          // hamza below
    [InlineData("القاهرة", "الـقاهرة")]      // tatweel
    [InlineData("مُحمّد", "مُحَمَّد")]          // diacritics in the search text too
    public async Task Different_spellings_of_a_word_match(string typed, string stored)
    {
        await Seed();
        Assert.Equal([stored], await Find<RegionNameModel>(typed));
    }

    [Fact]
    public async Task Without_normalization_text_is_compared_as_stored()
    {
        await Seed();
        Assert.Empty(await Find<RegionExactModel>("احمد"));
        Assert.Equal(["أحمد"], await Find<RegionExactModel>("أحمد"));
    }

    [Fact]
    public async Task Lookups_follow_the_property_setting()
    {
        await Seed();
        await using var scope = _fx.Scope();
        var items = await scope.ServiceProvider.GetRequiredService<ICrudService<RegionNameModel>>().LookupAsync("محمد", null, 10, Ct);
        Assert.Equal("مُحَمَّد", Assert.Single(items).Text);
    }

    [Fact]
    public void The_CSharp_and_SQL_rules_are_the_same()
    {
        Assert.Equal("احمد", ArabicText.Normalize("أَحْمَد"));
        Assert.Equal("مدرسه", ArabicText.Normalize("مدرسة"));
        Assert.Null(ArabicText.Normalize(null));
    }
}
