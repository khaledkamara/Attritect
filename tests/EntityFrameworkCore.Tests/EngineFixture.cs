using Attritect.Core;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>A fresh in-memory SQLite database with seed data, plus the engine wired through DI.</summary>
public sealed class EngineFixture : IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public ServiceProvider Services { get; }

    /// <summary>The signed-in user (change Id between calls).</summary>
    public TestUser User { get; } = new();

    /// <summary>Permissions (everything allowed until a test denies a named right).</summary>
    public TestPermissions Permissions { get; } = new();

    public EngineFixture(Action<CrudEngineOptions>? configure = null, Action<IServiceCollection, CrudEngineBuilder>? extra = null,
        Action<DbContextOptionsBuilder>? dbOptions = null,
        Action<Microsoft.EntityFrameworkCore.Infrastructure.SqliteDbContextOptionsBuilder>? sqlite = null)
    {
        _connection.Open();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEventLog();
        services.AddSingleton<Attritect.Abstractions.ICrudUser>(User);
        services.AddSingleton<Attritect.Abstractions.ICrudPermissionProvider>(Permissions);
        services.AddDbContext<TestDb>(o =>
        {
            o.UseSqlite(_connection, sqlite);
            dbOptions?.Invoke(o);
        });
        services.AddCrudEngine(o =>
                {
                    o.AddPagesFrom(typeof(EngineFixture).Assembly);
                    configure?.Invoke(o);
                })
                .UseEntityFrameworkCore<TestDb>()
                .Pipe(builder => extra?.Invoke(services, builder));
        Services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TestDb>();
        db.Database.EnsureCreated();
        CreateViews(db);

        var tools = new Category { Name = "Tools" };
        var garden = new Category { Name = "Garden" };
        var empty = new Category { Name = "Empty" };
        db.Categories.AddRange(tools, garden, empty);
        db.Products.AddRange(
            new Product { Name = "Hammer", Price = 10, Stock = 5, Status = Status.Active, Released = new(2024, 1, 1), Category = tools },
            new Product { Name = "Saw", Price = 25, Stock = null, Status = Status.Draft, Released = new(2025, 6, 1), Category = tools },
            new Product { Name = "Shovel", Price = 40, Stock = 2, Status = Status.Retired, Released = new(2023, 3, 1), Category = garden },
            new Product { Name = "Rake", Price = 15, Stock = 0, Status = Status.Active, Released = new(2026, 2, 1), Category = garden },
            new Product { Name = "Hidden", Price = 1, Stock = 1, Status = Status.Active, Released = new(2026, 1, 1), Category = garden, Archived = true });
        db.SaveChanges();
    }

    /// <summary>Creates the SQL views (EnsureCreated skips ToView entities).</summary>
    public static void CreateViews(TestDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.Database.ExecuteSqlRaw("""
            CREATE VIEW ProductView AS
            SELECT p.Id, p.Name, p.Price, c.Name AS CategoryName
            FROM Products p JOIN Categories c ON c.Id = p.CategoryId
            WHERE p.Archived = 0
            """);
    }

    public AsyncServiceScope Scope() => Services.CreateAsyncScope();

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await _connection.DisposeAsync();
    }
}

internal static class FixtureExtensions
{
    public static T Pipe<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
