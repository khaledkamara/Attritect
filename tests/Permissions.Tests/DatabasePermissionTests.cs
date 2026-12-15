using Attritect.Abstractions;
using Attritect.Core;
using Attritect.Core.Metadata;
using Attritect.Core.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.Permissions.Tests;

public class City
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public bool IsDeleted { get; set; }
}

[CrudPage("cities", Entity = typeof(City))]
public class CityModel
{
    public int Id { get; set; }

    [Grid, Field]
    public string Name { get; set; } = "";
}

public class TestDb(DbContextOptions<TestDb> options) : DbContext(options)
{
    public DbSet<City> Cities => Set<City>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddCrudPermissions();
        modelBuilder.ApplyCrudConventions(this);
    }
}

public sealed class TestUser : ICrudUser
{
    public string? Id { get; set; } = "u1";
    public List<string> Claims { get; } = [];
    public IReadOnlyList<string> ClaimValues(string claimType) => claimType == "permission" ? Claims : [];
}

public sealed class TestTenant : ITenantContext
{
    public object? TenantId { get; set; } = 1;
    public bool IsHost { get; set; }
}

public sealed class ActingRole
{
    public int RoleId { get; set; }
}

/// <summary>An app's provider that counts only the role the person is acting in.</summary>
public sealed class ActingRoleProvider(TestDb db, ICrudUser user, ITenantContext tenant, DatabasePermissionOptions options, ActingRole acting)
    : DatabasePermissionProvider<TestDb>(db, user, tenant, options)
{
    protected override IQueryable<CrudUserRole> NarrowRoles(IQueryable<CrudUserRole> assignments)
    {
        var role = acting.RoleId;
        return assignments.Where(a => a.RoleId == role);
    }
}

public sealed class DatabasePermissionTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly TestUser _user = new();
    private readonly TestTenant _tenant = new();
    private readonly ServiceProvider _services;

    public DatabasePermissionTests() : this(includeClaims: true) { }

    private DatabasePermissionTests(bool includeClaims) : this(o => o.IncludeClaims = includeClaims) { }

    private DatabasePermissionTests(Action<DatabasePermissionOptions> configure, Action<IServiceCollection>? replace = null)
    {
        _connection.Open();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICrudUser>(_user);
        services.AddSingleton<ITenantContext>(_tenant);
        services.AddDbContext<TestDb>(o => o.UseSqlite(_connection));
        services.AddCrudEngine(o => o.AddPagesFrom(typeof(DatabasePermissionTests).Assembly).AddPermissionPages().UseMultiTenancy<int>())
            .UseEntityFrameworkCore<TestDb>()
            .UseDatabasePermissions<TestDb>(configure);
        replace?.Invoke(services);
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TestDb>().Database.EnsureCreated();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task<T> Run<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = _services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private Task<bool> Allowed(string permission, CrudAction action) =>
        Run(sp => sp.GetRequiredService<ICrudPermissionProvider>().IsAllowedAsync(permission, action, Ct).AsTask());

    private Task<bool> Allowed(string permission, string right) =>
        Run(sp => sp.GetRequiredService<ICrudPermissionProvider>().IsAllowedAsync(permission, right, Ct).AsTask());

    /// <summary>Creates a role with permissions and gives it to a user, through the role pages (as the host).</summary>
    private async Task<int> Grant(string user, string? tenant, params string[] permissions)
    {
        var host = _tenant.IsHost;
        _tenant.IsHost = true;
        try
        {
            var role = await Run(sp => sp.GetRequiredService<ICrudService<CrudRoleModel>>().CreateAsync(new CrudRoleModel { Name = $"Role {Guid.NewGuid():N}" }, Ct));
            foreach (var permission in permissions)
                await Run(sp => sp.GetRequiredService<ICrudService<CrudRolePermissionModel>>()
                    .CreateAsync(new CrudRolePermissionModel { RoleId = role.Id, Permission = permission }, Ct));
            await Run(sp => sp.GetRequiredService<ICrudService<CrudUserRoleModel>>()
                .CreateAsync(new CrudUserRoleModel { UserId = user, RoleId = role.Id, Tenant = tenant }, Ct));
            return role.Id;
        }
        finally
        {
            _tenant.IsHost = host;
        }
    }

    [Fact]
    public async Task Roles_grant_with_the_same_rules_as_claims()
    {
        Assert.False(await Allowed("cities", CrudAction.View));

        await Grant("u1", null, "crud:cities:*", "crud:cities:population:view");
        Assert.True(await Allowed("cities", CrudAction.View));
        Assert.True(await Allowed("cities", CrudAction.Delete));
        Assert.False(await Allowed("cities", CrudAction.Purge));            // never by a wildcard
        Assert.False(await Allowed("orders", CrudAction.View));
        Assert.True(await Allowed("cities", "population:view"));            // a named right, exactly
        Assert.False(await Allowed("cities", "population:edit"));
        Assert.False(await Allowed("cities", "all"));

        await Grant("u1", null, "crud:cities:purge");
        Assert.True(await Allowed("cities", CrudAction.Purge));
    }

    [Fact]
    public async Task Tenant_roles_apply_only_in_that_tenant()
    {
        await Grant("u1", "2", "crud:cities:view");
        Assert.False(await Allowed("cities", CrudAction.View));   // active tenant is 1
        _tenant.TenantId = 2;
        Assert.True(await Allowed("cities", CrudAction.View));
    }

    [Fact]
    public async Task Tenantless_roles_count_in_every_tenant_unless_ignored()
    {
        await Grant("u1", null, "crud:cities:view");                      // no tenant: applies everywhere
        Assert.True(await Allowed("cities", CrudAction.View));

        await using var strict = new DatabasePermissionTests(o => { o.IncludeClaims = false; o.IgnoreTenantlessRoles = true; });
        await strict.Grant("u1", null, "crud:cities:view");
        await strict.Grant("u1", "2", "crud:cities:update");
        Assert.False(await strict.Allowed("cities", CrudAction.View));    // tenant 1: the tenant-less role is ignored
        strict._tenant.TenantId = 2;
        Assert.True(await strict.Allowed("cities", CrudAction.Update));   // the role for tenant 2 counts
        Assert.False(await strict.Allowed("cities", CrudAction.View));
        strict._tenant.TenantId = null;
        Assert.False(await strict.Allowed("cities", CrudAction.Update));  // no active tenant: no database roles
    }

    [Fact]
    public async Task The_roles_can_be_narrowed_to_the_one_acted_in()
    {
        await Grant("u1", null, "crud:cities:view");
        await Grant("u1", null, "crud:cities:delete");
        Assert.True(await Allowed("cities", CrudAction.Delete));   // by default every role counts

        var choice = new ActingRole();
        await using var narrowed = new DatabasePermissionTests(o => o.IncludeClaims = false, services =>
        {
            services.AddSingleton(choice);
            services.AddScoped<ICrudPermissionProvider, ActingRoleProvider>();
        });
        var viewer = await narrowed.Grant("u1", null, "crud:cities:view");
        await narrowed.Grant("u1", null, "crud:cities:delete");
        choice.RoleId = viewer;
        Assert.True(await narrowed.Allowed("cities", CrudAction.View));
        Assert.False(await narrowed.Allowed("cities", CrudAction.Delete));
    }

    [Fact]
    public async Task Claims_still_count_the_host_gets_everything_and_nobody_gets_nothing()
    {
        _user.Claims.Add("crud:cities:view");
        Assert.True(await Allowed("cities", CrudAction.View));

        _tenant.IsHost = true;
        Assert.True(await Allowed("anything", CrudAction.Purge));

        _tenant.IsHost = false;
        _user.Id = null;
        Assert.False(await Allowed("cities", CrudAction.View));
    }

    [Fact]
    public async Task Claims_can_be_turned_off()
    {
        await using var only = new DatabasePermissionTests(includeClaims: false);
        only._user.Claims.Add("crud:*");
        Assert.False(await only.Allowed("cities", CrudAction.View));
    }

    [Fact]
    public async Task The_role_pages_need_the_management_permission_and_check_the_text()
    {
        // The three role pages share one permission prefix (the HTTP API enforces it).
        Assert.False(await Allowed(CrudPermissions.Management, CrudAction.Create));
        _user.Claims.Add("crud:permissions:*");
        Assert.True(await Allowed(CrudPermissions.Management, CrudAction.Create));

        // Roles apply across tenants, so a tenant user can't change them even with the permission; the host can.
        await Assert.ThrowsAsync<CrudForbiddenException>(() =>
            Run(sp => sp.GetRequiredService<ICrudService<CrudRoleModel>>().CreateAsync(new CrudRoleModel { Name = "Sneaky" }, Ct)));
        _tenant.IsHost = true;

        var role = await Run(sp => sp.GetRequiredService<ICrudService<CrudRoleModel>>().CreateAsync(new CrudRoleModel { Name = "Clerk" }, Ct));
        var bad = await Assert.ThrowsAsync<CrudValidationException>(() => Run(sp => sp.GetRequiredService<ICrudService<CrudRolePermissionModel>>()
            .CreateAsync(new CrudRolePermissionModel { RoleId = role.Id, Permission = "cities view" }, Ct)));
        Assert.Contains("permission", bad.Errors.Keys);

        await Run(sp => sp.GetRequiredService<ICrudService<CrudUserRoleModel>>().CreateAsync(new CrudUserRoleModel { UserId = "u9", RoleId = role.Id }, Ct));
        var assigned = await Run(sp => sp.GetRequiredService<ICrudService<CrudUserRoleModel>>().ListAsync(new PageQuery(), Ct));
        Assert.Equal("Clerk", Assert.Single(assigned.Items).RoleName);
    }

    [Fact]
    public void Role_pages_can_be_read_only_over_the_API()
    {
        var plain = new CrudEngineOptions().AddPermissionPages();
        Assert.Empty(plain.ApiReadOnlyPages);

        var locked = new CrudEngineOptions().AddPermissionPages(apiReadOnly: true);
        Assert.Equal(
            new[] { CrudPermissions.RolesPage, CrudPermissions.RolePermissionsPage, CrudPermissions.UserRolesPage }.Order(),
            locked.ApiReadOnlyPages.Order());
    }

    [Fact]
    public async Task Read_only_role_pages_still_take_writes_from_code()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(Ct);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICrudUser>(new TestUser { Id = "seed" });
        services.AddSingleton<ITenantContext>(new TestTenant { IsHost = true });
        services.AddDbContext<TestDb>(o => o.UseSqlite(connection));
        services.AddCrudEngine(o => o.AddPagesFrom(typeof(DatabasePermissionTests).Assembly).AddPermissionPages(apiReadOnly: true).UseMultiTenancy<int>())
            .UseEntityFrameworkCore<TestDb>()
            .UseDatabasePermissions<TestDb>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TestDb>().Database.EnsureCreatedAsync(Ct);

        Assert.True(scope.ServiceProvider.GetRequiredService<PageRegistry>().FindById(CrudPermissions.RolesPage)!.ApiReadOnly);
        var role = await scope.ServiceProvider.GetRequiredService<ICrudService<CrudRoleModel>>().CreateAsync(new CrudRoleModel { Name = "Seeded" }, Ct);
        Assert.True(role.Id > 0);   // seed data and services write; only HTTP is read-only
    }

    [Fact]
    public async Task A_long_lived_provider_sees_role_changes()
    {
        // One provider instance, as in a Blazor circuit that stays open: rights granted later must show up.
        await using var circuit = _services.CreateAsyncScope();
        var provider = circuit.ServiceProvider.GetRequiredService<ICrudPermissionProvider>();
        Assert.False(await provider.IsAllowedAsync("cities", CrudAction.Create, Ct));

        await Grant(_user.Id!, tenant: null, "crud:cities:create");

        Assert.True(await provider.IsAllowedAsync("cities", CrudAction.Create, Ct));
    }

    [Fact]
    public async Task Roles_written_by_code_show_up_after_Notify()
    {
        await using var circuit = _services.CreateAsyncScope();
        var provider = circuit.ServiceProvider.GetRequiredService<ICrudPermissionProvider>();
        Assert.False(await provider.IsAllowedAsync("cities", CrudAction.Delete, Ct));

        await Run(async sp =>   // straight into the tables, not through the role pages: no event
        {
            var db = sp.GetRequiredService<TestDb>();
            var role = new CrudRole { Name = "Direct" };
            db.Add(role);
            await db.SaveChangesAsync(Ct);
            db.Add(new CrudRolePermission { RoleId = role.Id, Permission = "crud:cities:delete" });
            db.Add(new CrudUserRole { UserId = _user.Id!, RoleId = role.Id });
            return await db.SaveChangesAsync(Ct);
        });

        CrudPermissionChanges.Notify();
        Assert.True(await provider.IsAllowedAsync("cities", CrudAction.Delete, Ct));
    }
}

