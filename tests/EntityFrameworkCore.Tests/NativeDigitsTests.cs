using Attritect.Abstractions;
using Attritect.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>Filters typed with Arabic-Indic digits and the Arabic comma, as an Arabic keyboard sends them.</summary>
public sealed class NativeDigitsTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<string[]> Names(Dictionary<string, string> filters)
    {
        await using var scope = _fx.Scope();
        var result = await scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>().ListAsync(new PageQuery { Filters = filters }, Ct);
        return [.. result.Items.Select(p => p.Name).Order()];
    }

    [Fact]
    public async Task Filters_accept_arabic_digits_and_the_arabic_comma()
    {
        var latin = await Names(new() { ["price.from"] = "10", ["price.to"] = "25" });
        var arabic = await Names(new() { ["price.from"] = "١٠", ["price.to"] = "٢٥" });     // ١٠ – ٢٥
        Assert.NotEmpty(latin);
        Assert.Equal(latin, arabic);

        var inLatin = await Names(new() { ["status"] = "1,2" });
        var inArabic = await Names(new() { ["status"] = "١،٢" });                                 // ١،٢
        Assert.NotEmpty(inLatin);
        Assert.Equal(inLatin, inArabic);
    }
}
