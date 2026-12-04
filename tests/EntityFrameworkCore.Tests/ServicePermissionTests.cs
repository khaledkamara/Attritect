using Attritect.Abstractions;
using Attritect.Core.Query;
using Attritect.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>CrudEngineOptions.EnforcePermissionsInService: the service checks page permissions for code that calls it.</summary>
public sealed class ServicePermissionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<T> Regions<T>(EngineFixture fx, Func<ICrudService<RegionModel>, Task<T>> action)
    {
        await using var scope = fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<RegionModel>>());
    }

    [Fact]
    public async Task With_the_option_the_service_refuses_what_the_caller_may_not_do()
    {
        await using var fx = new EngineFixture(o => o.EnforcePermissionsInService = true);
        fx.Permissions.DeniedActions.Add("regions:create");

        var error = await Assert.ThrowsAsync<CrudForbiddenException>(() => Regions(fx, s => s.CreateAsync(new RegionModel { Code = "EG" }, Ct)));
        Assert.Contains("regions", error.Message, StringComparison.Ordinal);

        fx.Permissions.DeniedActions.Clear();
        var created = await Regions(fx, s => s.CreateAsync(new RegionModel { Code = "EG" }, Ct));

        fx.Permissions.DeniedActions.Add("regions:view");
        await Assert.ThrowsAsync<CrudForbiddenException>(() => Regions(fx, s => s.ListAsync(new PageQuery(), Ct)));
        await Assert.ThrowsAsync<CrudForbiddenException>(() => Regions(fx, s => s.GetAsync(created.Id, Ct)));
        await Assert.ThrowsAsync<CrudForbiddenException>(() => Regions(fx, s => s.LookupAsync(null, null, 10, Ct)));
    }

    [Fact]
    public async Task Without_the_option_code_calls_are_not_checked()
    {
        await using var fx = new EngineFixture();
        fx.Permissions.DeniedActions.Add("regions:create");

        var created = await Regions(fx, s => s.CreateAsync(new RegionModel { Code = "SA" }, Ct));
        Assert.True(created.Id > 0);   // the default: only the HTTP API checks
    }
}
