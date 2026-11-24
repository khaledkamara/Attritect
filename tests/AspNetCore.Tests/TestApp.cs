using System.ComponentModel.DataAnnotations;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core;
using ArchitectureEngine.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArchitectureEngine.AspNetCore.Tests;

// ----------------------------------------------------------------- domain

public class Widget
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool Locked { get; set; }
}

public class Gadget
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
}

[CrudPage("widgets", Entity = typeof(Widget), Title = "Widgets", ItemTitle = "Widget")]
public class WidgetModel
{
    [Key, Grid(Sortable = true)]
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(40), Unique]
    public string Name { get; set; } = "";

    [Grid, Field]
    public bool Locked { get; set; }
}

[CrudPage("gadgets", Entity = typeof(Gadget))]
public class GadgetModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Code { get; set; } = "";
}

// ----------------------------------------------------------------- overrides (one method each)

/// <summary>Page-specific controller: overrides only Delete.</summary>
public class WidgetController(CrudControllerContext<WidgetModel> context) : CrudController<WidgetModel>(context)
{
    public override async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        var widget = await Context.Service.GetAsync(id, cancellationToken);
        if (widget.Locked)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Locked", detail: "Locked widgets can't be deleted.");

        return await base.Delete(id, cancellationToken);
    }
}

/// <summary>Page-specific service: overrides only MapToEntityAsync.</summary>
public class GadgetService(CrudServiceContext<GadgetModel, Gadget> context) : CrudService<GadgetModel, Gadget>(context)
{
    protected override async Task MapToEntityAsync(GadgetModel model, Gadget entity, bool isNew, CancellationToken cancellationToken)
    {
        await base.MapToEntityAsync(model, entity, isNew, cancellationToken);
        entity.Code = entity.Code.ToUpperInvariant();
    }
}

public class TestDb(DbContextOptions<TestDb> options) : DbContext(options)
{
    public DbSet<Widget> Widgets => Set<Widget>();
    public DbSet<Gadget> Gadgets => Set<Gadget>();
}

/// <summary>Denies deleting gadgets; allows everything else.</summary>
public sealed class NoGadgetDeletes : ICrudPermissionProvider
{
    public ValueTask<bool> IsAllowedAsync(string permission, CrudAction action, CancellationToken cancellationToken) =>
        ValueTask.FromResult(!(permission == "gadgets" && action == CrudAction.Delete));
}

// ----------------------------------------------------------------- host

/// <summary>An in-memory test server running the engine over SQLite.</summary>
public sealed class TestApp : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly WebApplication _app;

    public HttpClient Client { get; }

    private TestApp(WebApplication app, SqliteConnection connection)
    {
        _app = app;
        _connection = connection;
        Client = app.GetTestClient();
    }

    public static async Task<TestApp> StartAsync(Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(TestApp).Assembly.GetName().Name });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();

        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        builder.Services.AddDbContext<TestDb>(o => o.UseSqlite(connection));
        builder.Services.AddCrudEngine(o => o.AddPagesFrom(typeof(TestApp).Assembly))
            .UseEntityFrameworkCore<TestDb>()
            .AddHttpApi();
        configure?.Invoke(builder.Services);

        var app = builder.Build();
        app.MapCrudEngine();

        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<TestDb>().Database.EnsureCreatedAsync();

        await app.StartAsync();
        return new TestApp(app, connection);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
