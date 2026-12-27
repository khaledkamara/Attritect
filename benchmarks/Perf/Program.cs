using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Net.Http.Json;
using Attritect.Abstractions;
using Attritect.Core;
using Attritect.Core.Query;
using Attritect.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Attritect.Perf;

public class Item
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public bool Active { get; set; }
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
}

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

[CrudPage("categories", Entity = typeof(Category))]
public class CategoryModel
{
    public int Id { get; set; }

    [Grid, Search(Op.Contains), Field, Required]
    public string Name { get; set; } = "";
}

[CrudPage("items", Entity = typeof(Item))]
public class ItemModel
{
    [Key, Grid(Sortable = true)]
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, MaxLength(60)]
    public string Name { get; set; } = "";

    [Grid(Sortable = true), Search(Op.Gte), Field]
    public decimal Price { get; set; }

    [Grid, Field]
    public bool Active { get; set; }

    [Lookup(typeof(CategoryModel)), Field]
    public int? CategoryId { get; set; }

    [Grid]
    public string? CategoryName { get; set; }
}

/// <summary>The same table, saved without the read-back SELECT (no flattened column).</summary>
[CrudPage("items-quick", Entity = typeof(Item), ReadBackAfterSave = false)]
public class QuickItemModel
{
    [Key, Grid(Sortable = true)]
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, MaxLength(60)]
    public string Name { get; set; } = "";

    [Grid(Sortable = true), Field]
    public decimal Price { get; set; }

    [Grid, Field]
    public bool Active { get; set; }

    [Field]
    public int? CategoryId { get; set; }
}

public class PerfDb(DbContextOptions<PerfDb> options) : DbContext(options)
{
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Category> Categories => Set<Category>();
}

public sealed class CommandCounter : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
    public static int Count;
    public static readonly List<string> Seen = [];

    public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Count++;
        lock (Seen) Seen.Add(command.CommandText.Replace("\r", " ").Replace("\n", " "));
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var iterations = args.Length > 0 && int.TryParse(args[0], out var n) ? n : 300;
        var rows = 5000;

        using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        if (Environment.GetEnvironmentVariable("PERF_POOL") == "1") builder.Services.AddDbContextPool<PerfDb>(o => o.UseSqlite(connection).EnableThreadSafetyChecks(false));
        else builder.Services.AddDbContext<PerfDb>(o => o.UseSqlite(connection).AddInterceptors(new CommandCounter()));
        builder.Services.AddCrudEngine(o => o.AddPagesFrom(typeof(Program).Assembly))
            .UseEntityFrameworkCore<PerfDb>()
            .AddHttpApi(o => o.HostRole = "host");

        var startup = Stopwatch.StartNew();
        var app = builder.Build();
        app.MapCrudEngine();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PerfDb>();
            await db.Database.EnsureCreatedAsync();
            db.Categories.AddRange(Enumerable.Range(1, 20).Select(i => new Category { Name = "Category " + i }));
            await db.SaveChangesAsync();
            db.Items.AddRange(Enumerable.Range(1, rows).Select(i => new Item
            {
                Name = "Item " + i, Price = i % 500, Active = i % 3 != 0, CategoryId = i % 20 + 1,
            }));
            await db.SaveChangesAsync();
        }

        await app.StartAsync();
        var identity = ActingIdentity.ForSystem();

        // First call = startup cost (metadata, projections, compiled queries).
        if (Environment.GetEnvironmentVariable("PERF_FIRST") == "raw")
        {
            var rawFirst = Stopwatch.StartNew();
            await Raw(app, db => db.Items.OrderBy(i => i.Id).Take(20)
                .Select(i => new ItemModel { Id = i.Id, Name = i.Name, CategoryName = i.Category!.Name }).ToListAsync());
            Console.WriteLine($"first raw EF list (fresh process): {rawFirst.ElapsedMilliseconds} ms");
        }
        var first = Stopwatch.StartNew();
        await InScope(app, identity, s => s.ListAsync(new PageQuery(), default));
        first.Stop();
        Console.WriteLine($"startup to ready: {startup.ElapsedMilliseconds - first.ElapsedMilliseconds} ms, first list call: {first.ElapsedMilliseconds} ms");
        Console.WriteLine($"rows: {rows}, iterations: {iterations}, runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        Console.WriteLine();
        Console.WriteLine($"{"scenario",-34}{"us/op",10}{"KB/op",10}{"gen0/1k",10}");

        foreach (var (label, run) in new (string, Func<Task>)[]
        {
            ("List", () => InScope(app, identity, s => s.ListAsync(new PageQuery { Page = 3, Size = 20 }, default))),
            ("Get", () => InScope(app, identity, s => s.GetAsync(2500, default))),
            ("Create", () => InScope(app, identity, s => s.CreateAsync(new ItemModel { Name = "Cmd " + Guid.NewGuid().ToString("N"), Price = 5, CategoryId = 3 }, default))),
            ("Update", () => InScope(app, identity, s => s.UpdateAsync(101, new ItemModel { Name = "Cmd " + Guid.NewGuid().ToString("N"), Price = 5, CategoryId = 3 }, default))),
        })
        {
            CommandCounter.Count = 0; CommandCounter.Seen.Clear();
            await run();
            Console.WriteLine($"SQL commands in one {label}: {CommandCounter.Count}");
            if (Environment.GetEnvironmentVariable("PERF_SQL") == "1") foreach (var c in CommandCounter.Seen) Console.WriteLine("    " + c);
        }

        CommandCounter.Count = 0; CommandCounter.Seen.Clear();
        await InScope(app, identity, (ICrudService<QuickItemModel> s) => s.CreateAsync(new QuickItemModel { Name = "Q " + Guid.NewGuid().ToString("N"), Price = 5, CategoryId = 3 }, default));
        Console.WriteLine($"SQL commands in one Create (ReadBackAfterSave = false): {CommandCounter.Count}");
        CommandCounter.Count = 0;
        await InScope(app, identity, (ICrudService<QuickItemModel> s) => s.UpdateAsync(102, new QuickItemModel { Name = "Q " + Guid.NewGuid().ToString("N"), Price = 5, CategoryId = 3 }, default));
        Console.WriteLine($"SQL commands in one Update (ReadBackAfterSave = false): {CommandCounter.Count}");

        var query = new PageQuery { Page = 3, Size = 20 };
        var search = new PageQuery { Page = 1, Size = 20, Filters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["name"] = "Item 12" } };
        var sorted = new PageQuery { Page = 2, Size = 20, Sort = [new SortSpec("price", true)] };

        await Measure("scope + resolve service only", iterations, () => InScope(app, identity, s => Task.FromResult(s)));
        await Measure("scope + resolve DbContext only", iterations, () => Raw(app, db => Task.FromResult(db)));
        await Measure("reader.List build only", iterations, async () =>
        {
            await using var scope = app.Services.CreateAsyncScope();
            var reader = scope.ServiceProvider.GetRequiredService<IPageReader<ItemModel>>();
            using (CrudActing.Begin(identity))
            {
                await Prepare(scope);
                return reader.List(query);
            }
        });
        await Measure("reader.List + ToList (no count)", iterations, async () =>
        {
            await using var scope = app.Services.CreateAsyncScope();
            var reader = scope.ServiceProvider.GetRequiredService<IPageReader<ItemModel>>();
            using (CrudActing.Begin(identity))
            {
                await Prepare(scope);
                return await reader.Store.ToListAsync(reader.List(query).Skip(40).Take(20), default);
            }
        });
        await Measure("raw EF ToList only (no count)", iterations, () => Raw(app, db => db.Items.OrderBy(i => i.Id).Skip(40).Take(20)
                .Select(i => new ItemModel { Id = i.Id, Name = i.Name, Price = i.Price, Active = i.Active, CategoryId = i.CategoryId, CategoryName = i.Category!.Name })
                .ToListAsync()));
        await Measure("service.List (20 of 5000)", iterations, () => InScope(app, identity, s => s.ListAsync(query, default)));
        await Measure("service.List + search", iterations, () => InScope(app, identity, s => s.ListAsync(search, default)));
        await Measure("service.List + sort", iterations, () => InScope(app, identity, s => s.ListAsync(sorted, default)));
        await Measure("service.Get (by id)", iterations, () => InScope(app, identity, s => s.GetAsync(2500, default)));
        await Measure("service.Create", iterations, () => InScope(app, identity, s =>
            s.CreateAsync(new ItemModel { Name = "New " + Guid.NewGuid().ToString("N"), Price = 5, Active = true, CategoryId = 3 }, default)));
        await Measure("service.Create (no read-back)", iterations, () => InScope(app, identity, (ICrudService<QuickItemModel> s) =>
            s.CreateAsync(new QuickItemModel { Name = "New " + Guid.NewGuid().ToString("N"), Price = 5, Active = true, CategoryId = 3 }, default)));
        await Measure("service.Update (no read-back)", iterations, () => InScope(app, identity, (ICrudService<QuickItemModel> s) =>
            s.UpdateAsync(100, new QuickItemModel { Name = "Renamed " + Guid.NewGuid().ToString("N"), Price = 9, Active = true, CategoryId = 4 }, default)));
        await Measure("service.Update", iterations, () => InScope(app, identity, s =>
            s.UpdateAsync(100, new ItemModel { Name = "Renamed " + Guid.NewGuid().ToString("N"), Price = 9, Active = true, CategoryId = 4 }, default)));

        await Measure("service.List + sort (name)", iterations, () => InScope(app, identity, s =>
            s.ListAsync(new PageQuery { Page = 2, Size = 20, Sort = [new SortSpec("name", true)] }, default)));

        // The same reads written by hand over EF Core: what the engine adds is the difference.
        await Measure("raw EF list (20 of 5000)", iterations, () => Raw(app, async db =>
        {
            var total = await db.Items.CountAsync();
            return (total, await db.Items.OrderBy(i => i.Id).Skip(40).Take(20)
                .Select(i => new ItemModel { Id = i.Id, Name = i.Name, Price = i.Price, Active = i.Active, CategoryId = i.CategoryId, CategoryName = i.Category!.Name })
                .ToListAsync());
        }));
        await Measure("raw EF list + sort (price)", iterations, () => Raw(app, async db =>
        {
            var total = await db.Items.CountAsync();
            return (total, await db.Items.OrderByDescending(i => i.Price).ThenBy(i => i.Id).Skip(20).Take(20)
                .Select(i => new ItemModel { Id = i.Id, Name = i.Name, Price = i.Price, Active = i.Active, CategoryId = i.CategoryId, CategoryName = i.Category!.Name })
                .ToListAsync());
        }));
        await Measure("raw EF get (by id)", iterations, () => Raw(app, db => db.Items.Where(i => i.Id == 2500)
            .Select(i => new ItemModel { Id = i.Id, Name = i.Name, Price = i.Price, Active = i.Active, CategoryId = i.CategoryId, CategoryName = i.Category!.Name })
            .FirstOrDefaultAsync()));

        // Whole HTTP path (routing, auth, JSON) over the in-memory test server, for the share the HTTP layer adds.
        using var client = app.GetTestClient();
        Console.WriteLine("http status: " + (int)(await client.GetAsync("api/crud/items?page=3&size=20")).StatusCode);
        await Measure("http GET list (20 of 5000)", iterations, async () =>
            await (await client.GetAsync("api/crud/items?page=3&size=20")).Content.ReadAsStringAsync());
        await Measure("http GET schema", iterations, async () =>
            await (await client.GetAsync("api/crud/items/schema")).Content.ReadAsStringAsync());

        await app.DisposeAsync();
        return 0;
    }

    private static Task<T> InScope<T>(WebApplication app, ActingIdentity identity, Func<ICrudService<ItemModel>, Task<T>> work) =>
        InScope<ItemModel, T>(app, identity, work);

    private static Task<T> InScope<TModel, T>(WebApplication app, ActingIdentity identity, Func<ICrudService<TModel>, Task<T>> work) where TModel : class => InScopeCore(app, identity, work);

    private static async Task<T> InScopeCore<TModel, T>(WebApplication app, ActingIdentity identity, Func<ICrudService<TModel>, Task<T>> work) where TModel : class
    {
        await using var scope = app.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ICrudService<TModel>>();
        return await CrudActing.RunAsync(identity, () => work(service));
    }

    private static Task Prepare(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<Attritect.Core.Security.CrudAccess>()
            .PrepareAsync(scope.ServiceProvider.GetRequiredService<Attritect.Core.Metadata.PageRegistry>().GetByModel(typeof(ItemModel)), default);

    private static async Task<T> Raw<T>(WebApplication app, Func<PerfDb, Task<T>> work)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<PerfDb>());
    }

    private static async Task Measure<T>(string name, int iterations, Func<Task<T>> operation)
    {
        for (var i = 0; i < 300; i++) await operation();          // warm-up (tiered JIT, caches)
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();

        var gen0 = GC.CollectionCount(0);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++) await operation();
        watch.Stop();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        var collections = GC.CollectionCount(0) - gen0;

        Console.WriteLine($"{name,-34}{watch.Elapsed.TotalMilliseconds * 1000 / iterations,10:F0}{allocated / 1024.0 / iterations,10:F1}{collections * 1000.0 / iterations,10:F1}");
    }
}
