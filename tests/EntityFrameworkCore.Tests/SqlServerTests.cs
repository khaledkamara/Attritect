using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

/// <summary>Runs on SQL Server LocalDB (a throwaway database); skipped where LocalDB isn't installed.</summary>
public sealed class SqlServerTests : IAsyncDisposable
{
    private const string Server = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=10";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string _connection = $"{Server};Database=ae_tests_{Guid.NewGuid():N}";
    private ServiceProvider? _services;

    private async Task<ServiceProvider> Start()
    {
        try
        {
            await using var probe = new SqlConnection(Server);
            await probe.OpenAsync(Ct);
        }
        catch (SqlException)
        {
            Assert.Skip("SQL Server LocalDB isn't available.");
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEventLog();
        services.AddDbContext<TestDb>(o => o.UseSqlServer(_connection));
        services.AddCrudEngine(o => o.AddPagesFrom(typeof(SqlServerTests).Assembly)).UseEntityFrameworkCore<TestDb>();
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TestDb>();
        await db.Database.EnsureCreatedAsync(Ct);
        db.Categories.Add(new Category { Name = "Tools" });
        await db.SaveChangesAsync(Ct);
        return _services;
    }

    [Fact]
    public async Task Create_with_key_works_on_identity_columns()
    {
        var sp = await Start();
        int categoryId;
        await using (var scope = sp.CreateAsyncScope())
            categoryId = await scope.ServiceProvider.GetRequiredService<TestDb>().Categories.Select(c => c.Id).SingleAsync(Ct);

        await using (var scope = sp.CreateAsyncScope())
        {
            var products = scope.ServiceProvider.GetRequiredService<ICrudService<ProductModel>>();
            var restored = await products.CreateWithKeyAsync(new ProductModel { Name = "Old drill", Price = 5, Status = Status.Active, CategoryId = categoryId }, 4242, Ct);
            Assert.Equal(4242, restored.Id);

            // Identity insert is off again: a normal create gets a generated key.
            var fresh = await products.CreateAsync(new ProductModel { Name = "New drill", Price = 6, Status = Status.Active, CategoryId = categoryId }, Ct);
            Assert.NotEqual(4242, fresh.Id);

            // A used key is a conflict, not a crash.
            await Assert.ThrowsAsync<CrudConflictException>(() =>
                products.CreateWithKeyAsync(new ProductModel { Name = "Again", Price = 1, Status = Status.Active, CategoryId = categoryId }, 4242, Ct));
        }

        await using (var scope = sp.CreateAsyncScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<TestDb>().Products.AnyAsync(p => p.Id == 4242 && p.Name == "Old drill", Ct));
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is null) return;
        await using (var scope = _services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<TestDb>().Database.EnsureDeletedAsync();
        await _services.DisposeAsync();
    }
}
