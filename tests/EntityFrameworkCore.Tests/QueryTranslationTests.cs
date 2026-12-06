using Attritect.Abstractions;
using Attritect.Core.Query;
using Attritect.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>
/// Every search operator runs in SQL (EF Core throws on client evaluation in Where/OrderBy),
/// returns the right rows, and sends values as parameters.
/// </summary>
public sealed class QueryTranslationTests : IAsyncLifetime
{
    private readonly EngineFixture _fx = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<string[]> SearchAsync(params (string Key, string Value)[] filters)
    {
        await using var scope = _fx.Scope();
        var service = scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>();
        var result = await service.ListAsync(new PageQuery
        {
            Filters = filters.ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase),
            Size = 100,
        }, TestContext.Current.CancellationToken);
        return result.Items.Select(p => p.Name).ToArray();
    }

    [Fact]
    public async Task Contains() => Assert.Equal(["Hammer"], await SearchAsync(("name", "amm")));

    [Fact]
    public async Task StartsWith_on_a_flattened_navigation() =>
        Assert.Equal(["Rake", "Shovel"], await SearchAsync(("categoryName", "Gar")));

    [Fact]
    public async Task Between_with_both_bounds() =>
        Assert.Equal(["Hammer", "Rake", "Saw"], await SearchAsync(("price.from", "10"), ("price.to", "25")));

    [Fact]
    public async Task Between_with_one_bound() =>
        Assert.Equal(["Saw", "Shovel"], await SearchAsync(("price.from", "20")));

    [Fact]
    public async Task IsNull_true_and_false()
    {
        Assert.Equal(["Saw"], await SearchAsync(("stock", "true")));
        Assert.Equal(["Hammer", "Rake", "Shovel"], await SearchAsync(("stock", "false")));
    }

    [Fact]
    public async Task In_on_an_enum() =>
        Assert.Equal(["Saw", "Shovel"], await SearchAsync(("status", "Draft,Retired")));

    [Fact]
    public async Task Gte_on_a_date() =>
        Assert.Equal(["Rake", "Saw"], await SearchAsync(("released", "2025-01-01")));

    [Fact]
    public async Task Eq_on_a_foreign_key()
    {
        await using var scope = _fx.Scope();
        var toolsId = await scope.ServiceProvider.GetRequiredService<TestDb>().Categories
            .Where(c => c.Name == "Tools").Select(c => c.Id).SingleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Hammer", "Saw"], await SearchAsync(("categoryId", toolsId.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    [Fact]
    public async Task Filters_combine_with_AND() =>
        Assert.Equal(["Hammer"], await SearchAsync(("categoryName", "Tools"), ("stock", "false")));

    [Fact]
    public async Task Fixed_filter_hides_archived_rows_everywhere()
    {
        var all = await SearchAsync();
        Assert.DoesNotContain("Hidden", all);

        await using var scope = _fx.Scope();
        var db = scope.ServiceProvider.GetRequiredService<TestDb>();
        var hiddenId = await db.Products.Where(p => p.Name == "Hidden").Select(p => p.Id).SingleAsync(TestContext.Current.CancellationToken);
        var service = scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>();

        await Assert.ThrowsAsync<CrudNotFoundException>(() => service.GetAsync(hiddenId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Text_search_follows_the_database_collation_by_default() =>
        Assert.Empty(await SearchAsync(("name", "AMM"))); // SQLite compares case-sensitively

    [Fact]
    public async Task CaseInsensitiveText_option_ignores_case()
    {
        await using var fx = new EngineFixture(o => o.CaseInsensitiveText = true);
        await using var scope = fx.Scope();
        var service = scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>();

        var result = await service.ListAsync(new PageQuery
        {
            Filters = new Dictionary<string, string> { ["name"] = "AMM", ["categoryName"] = "gar" },
        }, TestContext.Current.CancellationToken);

        Assert.Empty(result.Items); // Hammer is in Tools, not Garden: both filters applied, case-insensitively
        var hammer = await service.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["name"] = "AMM" } },
            TestContext.Current.CancellationToken);
        Assert.Equal(["Hammer"], hammer.Items.Select(p => p.Name));
    }

    [Fact]
    public async Task Search_attribute_Insensitive_overrides_the_database_collation() =>
        Assert.Equal(["Rake", "Shovel"], await SearchAsync(("categoryName", "gar"))); // global option is off here

    [Fact]
    public async Task Search_attribute_Sensitive_overrides_the_global_option()
    {
        await using var fx = new EngineFixture(o => o.CaseInsensitiveText = true);
        await using var scope = fx.Scope();
        var service = scope.ServiceProvider.GetRequiredService<ICrudService<CategoryModel>>();
        var ct = TestContext.Current.CancellationToken;

        var lower = await service.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["name"] = "tools" } }, ct);
        var exact = await service.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["name"] = "Tools" } }, ct);

        Assert.Empty(lower.Items);
        Assert.Single(exact.Items);
    }

    [Fact]
    public async Task Empty_filter_values_are_ignored() =>
        Assert.Equal(4, (await SearchAsync(("name", ""))).Length);

    [Theory]
    [InlineData("nope")]
    [InlineData("price")]       // a range: only price.from / price.to
    [InlineData("name.from")]   // not a range
    [InlineData("id")]          // a column, but not searchable
    public async Task Unknown_filter_key_is_a_validation_error(string key)
    {
        var ex = await Assert.ThrowsAsync<CrudValidationException>(() => SearchAsync((key, "1")));
        Assert.True(ex.Errors.ContainsKey(key));
    }

    [Fact]
    public async Task Filter_keys_ignore_case() =>
        Assert.Equal(["Hammer"], await SearchAsync(("NAME", "amm")));

    [Fact]
    public async Task Unknown_filter_keys_are_ignored_when_rejection_is_off()
    {
        await using var fx = new EngineFixture(o => o.RejectUnknownFilters = false);
        await using var scope = fx.Scope();
        var service = scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>();
        var result = await service.ListAsync(new PageQuery
        {
            Filters = new Dictionary<string, string> { ["nope"] = "x" },
            Size = 100,
        }, TestContext.Current.CancellationToken);
        Assert.Equal(4, result.Items.Count);
    }

    [Fact]
    public async Task Invalid_filter_value_is_a_validation_error()
    {
        var ex = await Assert.ThrowsAsync<CrudValidationException>(() => SearchAsync(("price.from", "cheap")));
        Assert.True(ex.Errors.ContainsKey("price"));
    }

    [Fact]
    public async Task Values_are_sent_as_SQL_parameters_not_literals()
    {
        await using var scope = _fx.Scope();
        var builder = scope.ServiceProvider.GetRequiredService<CrudQueryBuilder<ProductModel, Product>>();
        var db = scope.ServiceProvider.GetRequiredService<TestDb>();

        var query = builder.Apply(db.Products.AsNoTracking(), new PageQuery
        {
            Filters = new Dictionary<string, string> { ["name"] = "amm", ["price.from"] = "12.5" },
        });
        var sql = query.ToQueryString();
        TestContext.Current.SendDiagnosticMessage(sql);

        // ToQueryString prints parameter declarations first, then the SELECT.
        var body = sql[sql.IndexOf("SELECT", StringComparison.Ordinal)..];
        Assert.Contains("WHERE", body, StringComparison.Ordinal);
        Assert.Contains("@", body, StringComparison.Ordinal);                 // values referenced as parameters
        Assert.DoesNotContain("12.5", body, StringComparison.Ordinal);        // not inlined as literals
        Assert.DoesNotContain("'amm'", body, StringComparison.Ordinal);
    }
}
