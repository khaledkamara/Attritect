using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>An ASP.NET Identity context that applies the engine's conventions (schema version 3: passkeys mapped).</summary>
public class IdentityAppDb(DbContextOptions<IdentityAppDb> options) : IdentityDbContext<IdentityUser>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyCrudConventions(this);
    }
}

/// <summary>Schema version 2: the passkey table isn't mapped, but EF still discovers its data type by convention.</summary>
public class IdentityV2AppDb(DbContextOptions<IdentityV2AppDb> options) : IdentityDbContext<IdentityUser>(options)
{
    protected override Version SchemaVersion => IdentitySchemaVersions.Version2;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyCrudConventions(this);
    }
}

public sealed class IdentityConventionsTests
{
    [Fact]
    public async Task Identity_schema_version_2_builds()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var options = new DbContextOptionsBuilder<IdentityV2AppDb>().UseSqlite(connection).Options;
        await using var db = new IdentityV2AppDb(options);

        // Used to fail: "The entity type 'IdentityPasskeyData' requires a primary key".
        Assert.True(await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken));
        Assert.Null(db.Model.FindEntityType(typeof(IdentityPasskeyData)));
    }

    [Fact]
    public async Task Identity_schema_version_3_builds()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<IdentityAppDb>(o => o.UseSqlite(connection));
        services.AddIdentityCore<IdentityUser>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddEntityFrameworkStores<IdentityAppDb>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityAppDb>();

        // Building the model used to fail: "The entity type 'IdentityPasskeyData' requires a primary key".
        Assert.NotNull(db.Model.FindEntityType(typeof(IdentityUserPasskey<string>)));
        Assert.True(await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken));
    }
}
