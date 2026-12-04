using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;
using Attritect.Contracts;
using Attritect.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>A row hidden by the app's own query filter ("AppScope"), and soft deletable.</summary>
public class Region : ISoftDelete
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public bool Hidden { get; set; }
    public bool IsDeleted { get; set; }
}

[CrudPage("regions", Entity = typeof(Region))]
public class RegionModel
{
    public int Id { get; set; }

    [Grid, Field, Required, MaxLength(10), Unique(PerTenant = false)]
    public string Code { get; set; } = "";
}

public sealed class UniqueAcrossFiltersTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task Seed(params Region[] regions)
    {
        await using var scope = _fx.Scope();
        var db = scope.ServiceProvider.GetRequiredService<TestDb>();
        db.Regions.AddRange(regions);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<RegionModel> Create(string code)
    {
        await using var scope = _fx.Scope();
        return await scope.ServiceProvider.GetRequiredService<ICrudService<RegionModel>>().CreateAsync(new RegionModel { Code = code }, Ct);
    }

    [Fact]
    public async Task A_global_unique_check_sees_rows_the_apps_own_filters_hide()
    {
        await Seed(new Region { Code = "EG", Hidden = true });

        var error = await Assert.ThrowsAsync<CrudValidationException>(() => Create("EG"));
        Assert.Contains("code", error.Errors.Keys, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Soft_deleted_rows_still_free_the_value()
    {
        await Seed(new Region { Code = "SA", IsDeleted = true });

        var created = await Create("SA");
        Assert.True(created.Id > 0);
    }
}
