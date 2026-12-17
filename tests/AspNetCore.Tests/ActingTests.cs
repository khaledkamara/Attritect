using System.Security.Claims;
using Attritect.Abstractions;
using Attritect.Core.Query;
using Attritect.Core.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.AspNetCore.Tests;

/// <summary>Background jobs and Blazor circuits act as a user and tenant through <see cref="CrudActing"/> (issue 3).</summary>
public sealed class ActingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<T> InScopeAsync<T>(TestApp app, ActingIdentity? identity, Func<ICrudService<NoteModel>, Task<T>> work)
    {
        // Like a hosted service: a new scope, no HttpContext.
        await using var scope = app.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ICrudService<NoteModel>>();
        if (identity is null) return await work(service);
        return await CrudActing.RunAsync(identity, () => work(service));
    }

    [Fact]
    public void Blocks_nest_and_restore_what_was_acting_before()
    {
        Assert.Null(CrudActing.Current);
        using (CrudActing.Begin(new ActingIdentity { UserId = "a" }))
        {
            using (CrudActing.Begin(new ActingIdentity { UserId = "b" }))
                Assert.Equal("b", CrudActing.Current!.UserId);
            Assert.Equal("a", CrudActing.Current!.UserId);
        }
        Assert.Null(CrudActing.Current);
    }

    [Fact]
    public async Task The_identity_flows_through_awaits_and_is_gone_afterwards()
    {
        await CrudActing.RunAsync(new ActingIdentity { UserId = "job" }, async () =>
        {
            await Task.Delay(5, Ct);
            await Task.Yield();
            Assert.Equal("job", CrudActing.Current!.UserId);
        });
        Assert.Null(CrudActing.Current);
    }

    [Fact]
    public async Task A_job_without_an_identity_has_no_tenant_and_is_refused()
    {
        await using var app = await TestApp.StartAsync();
        await Assert.ThrowsAnyAsync<CrudException>(() =>
            InScopeAsync(app, null, s => s.CreateAsync(new NoteModel { Title = "x" }, Ct)));
    }

    [Fact]
    public async Task A_job_acts_as_its_user_in_its_tenant_and_the_tenant_is_enforced()
    {
        await using var app = await TestApp.StartAsync();

        var created = await InScopeAsync(app, ActingIdentity.ForUser("job:nightly", 1, "crud:*"),
            s => s.CreateAsync(new NoteModel { Title = "from a job" }, Ct));
        Assert.Equal(1, created.TenantId);

        var sameTenant = await InScopeAsync(app, ActingIdentity.ForUser("job:nightly", 1, "crud:*"),
            s => s.ListAsync(new PageQuery(), Ct));
        var otherTenant = await InScopeAsync(app, ActingIdentity.ForUser("job:nightly", 2, "crud:*"),
            s => s.ListAsync(new PageQuery(), Ct));
        Assert.Single(sameTenant.Items);
        Assert.Empty(otherTenant.Items);
    }

    [Fact]
    public async Task A_numeric_text_tenant_is_accepted_for_an_int_tenant_key()
    {
        await using var app = await TestApp.StartAsync();
        var created = await InScopeAsync(app, ActingIdentity.ForUser("job", "3", "crud:*"),
            s => s.CreateAsync(new NoteModel { Title = "text tenant" }, Ct));
        Assert.Equal(3, created.TenantId);
    }

    [Fact]
    public async Task Permissions_are_checked_by_the_acting_identity()
    {
        // The service is code-level; who may do what is the permission provider's answer (the controllers ask it).
        await using var app = await TestApp.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var permissions = scope.ServiceProvider.GetRequiredService<ICrudPermissionProvider>();

        Assert.False(await permissions.IsAllowedAsync("notes", CrudAction.View, Ct));   // nobody acting, no request

        using (CrudActing.Begin(ActingIdentity.ForUser("reader", 1, "crud:notes:view")))
        {
            Assert.True(await permissions.IsAllowedAsync("notes", CrudAction.View, Ct));
            Assert.False(await permissions.IsAllowedAsync("notes", CrudAction.Create, Ct));
            Assert.False(await permissions.IsAllowedAsync("tags", CrudAction.View, Ct));
        }
        using (CrudActing.Begin(ActingIdentity.ForUser("editor", 1, "crud:notes:*")))
            Assert.True(await permissions.IsAllowedAsync("notes", CrudAction.Create, Ct));
        using (CrudActing.Begin(ActingIdentity.ForSystem()))
            Assert.True(await permissions.IsAllowedAsync("tags", CrudAction.Purge, Ct));
    }

    [Fact]
    public async Task The_host_identity_may_work_in_any_tenant()
    {
        await using var app = await TestApp.StartAsync();
        var created = await InScopeAsync(app, ActingIdentity.ForSystem(tenantId: 2),
            s => s.CreateAsync(new NoteModel { Title = "by the system" }, Ct));
        Assert.Equal(2, created.TenantId);
    }

    [Fact]
    public async Task A_request_is_not_affected_when_no_identity_is_set()
    {
        await using var app = await TestApp.StartAsync();
        var response = await app.CreateClient("alice", permissions: "crud:*", tenants: "1").GetAsync("/api/crud/notes", Ct);
        Assert.True(response.IsSuccessStatusCode);
    }

    // ------------------------------------------------------------ Blazor circuits

    private sealed class FakeAuth(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    private static CircuitActingHandler Circuit(string? chosen, params Claim[] claims)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
        var engine = new Attritect.Core.CrudEngineOptions();
        engine.UseMultiTenancy<int>();
        return new CircuitActingHandler(new FakeAuth(principal), new CrudHttpOptions { HostRole = "host" }, engine) { ChosenTenant = chosen };
    }

    [Fact]
    public async Task A_circuit_event_acts_as_the_signed_in_user_in_their_only_tenant()
    {
        var handler = Circuit(null, new Claim(ClaimTypes.Name, "alice"), new Claim("tenant_id", "5"), new Claim("permission", "crud:notes:*"));

        ActingIdentity? seen = null;
        await handler.CreateInboundActivityHandler(_ => { seen = CrudActing.Current; return Task.CompletedTask; })(null!);

        Assert.Equal("alice", seen!.UserId);
        Assert.Equal("5", seen.TenantId);
        Assert.False(seen.IsHost);
        Assert.Equal(["crud:notes:*"], seen.Claims["permission"]);
        Assert.Null(CrudActing.Current);
    }

    [Fact]
    public async Task A_circuit_user_in_several_tenants_acts_in_the_chosen_one_only()
    {
        var claims = new[] { new Claim(ClaimTypes.Name, "bob"), new Claim("tenant_id", "1"), new Claim("tenant_id", "2") };
        Assert.Null((await Circuit(null, claims).ResolveAsync())!.TenantId);
        Assert.Equal("2", (await Circuit("2", claims).ResolveAsync())!.TenantId);
        await Assert.ThrowsAsync<CrudForbiddenException>(() => Circuit("9", claims).ResolveAsync());
    }

    [Fact]
    public async Task A_circuit_host_may_choose_any_tenant_and_nobody_signed_in_acts_as_nobody()
    {
        var host = await Circuit("9", new Claim(ClaimTypes.Name, "root"), new Claim(ClaimTypes.Role, "host")).ResolveAsync();
        Assert.True(host!.IsHost);
        Assert.Equal("9", host.TenantId);

        var anonymous = new CircuitActingHandler(new FakeAuth(new ClaimsPrincipal(new ClaimsIdentity())), new CrudHttpOptions(), new Attritect.Core.CrudEngineOptions());
        Assert.Null(await anonymous.ResolveAsync());
    }
}
