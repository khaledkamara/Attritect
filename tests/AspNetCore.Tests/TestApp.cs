using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Attritect.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Attritect.Core;
using Attritect.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Attritect.AspNetCore.Tests;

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

/// <summary>The same table as widgets, but the HTTP API only reads it (code still writes).</summary>
[CrudPage("widget-archive", Entity = typeof(Widget), ApiReadOnly = true)]
public class WidgetArchiveModel
{
    public int Id { get; set; }

    [Grid, Search, Field, Required, SafeText(40)]
    public string Name { get; set; } = "";
}

[CrudPage("gadgets", Entity = typeof(Gadget))]
public class GadgetModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Code { get; set; } = "";
}

/// <summary>A restricted amount and rows scoped by branch claims.</summary>
public class Payslip
{
    public int Id { get; set; }
    public string Employee { get; set; } = "";
    public decimal? Amount { get; set; }
    public int Branch { get; set; }
}

[CrudPage("payslips", Entity = typeof(Payslip))]
[ScopeBy(nameof(Payslip.Branch), "branch_id")]
public class PayslipModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Employee { get; set; } = "";

    [Grid, Search(Op.Gte), Field, Restricted("amount")]
    public decimal? Amount { get; set; }

    [Grid, Field]
    public int Branch { get; set; }
}

/// <summary>Soft delete (Auto: the entity has IsDeleted), tenant-owned.</summary>
public class Draft
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Title { get; set; } = "";
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

[CrudPage("drafts", Entity = typeof(Draft))]
public class DraftModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Title { get; set; } = "";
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

// ----------------------------------------------------------------- tenancy pages

/// <summary>Tenant-owned (Auto: the entity has TenantId).</summary>
public class Note
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Title { get; set; } = "";
    public int? TagId { get; set; }
    public Tag? Tag { get; set; }
}

/// <summary>Child page of notes (master-detail), tenant-owned.</summary>
public class NoteComment
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int NoteId { get; set; }
    public Note Note { get; set; } = null!;
    public string Text { get; set; } = "";
}

[CrudPage("note-comments", Entity = typeof(NoteComment), Title = "Comments")]
public class NoteCommentModel
{
    public int Id { get; set; }

    [Parent(typeof(NoteModel)), Field]
    public int NoteId { get; set; }

    [Grid]
    public string? NoteTitle { get; set; }

    [Grid, Field, Required]
    public string Text { get; set; } = "";
}

[CrudPage("notes", Entity = typeof(Note))]
public class NoteModel
{
    public int Id { get; set; }

    [Grid, Search(Op.Contains), Field, Required, Unique]
    public string Title { get; set; } = "";

    /// <summary>Marked [Field] on purpose: the engine must still ignore a tenant sent by the client.</summary>
    [Grid, Field]
    public int TenantId { get; set; }

    /// <summary>Lookup into a shared + tenant rows page: only shared tags and the tenant's own are allowed.</summary>
    [Lookup(typeof(TagModel), Preload = true), Field]
    public int? TagId { get; set; }

    [Grid]
    public string? TagName { get; set; }
}

/// <summary>Shared rows (TenantId null) plus each tenant's own rows.</summary>
public class Tag
{
    public int Id { get; set; }
    public int? TenantId { get; set; }
    public string Name { get; set; } = "";
}

[CrudPage("tags", Entity = typeof(Tag), Tenancy = TenantScope.SharedWithTenantRows)]
public class TagModel
{
    public int Id { get; set; }

    [Grid, Field, Required, Unique]
    public string Name { get; set; } = "";

    [Grid]
    public int? TenantId { get; set; }
}

/// <summary>Global data: everyone reads, only the host writes.</summary>
public class Country
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

[CrudPage("countries", Entity = typeof(Country), Tenancy = TenantScope.Shared)]
public class CountryModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Name { get; set; } = "";
}

/// <summary>An app/domain exception the Domain throws without knowing the engine.</summary>
public class DomainRuleException(string message) : Exception(message);

/// <summary>Throws the domain exception for code "BAD" (mapped to 422 in the host). Found automatically.</summary>
public sealed class GadgetRules : CrudPageEvents<GadgetModel>
{
    protected override Task OnCreatingAsync(Creating<GadgetModel> e, CancellationToken cancellationToken) =>
        e.Model.Code == "BAD" ? throw new DomainRuleException("BAD isn't an allowed code.") : Task.CompletedTask;
}

/// <summary>A page whose rules send messages: translated like every other text, with values filled in.</summary>
public class Reminder
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public bool Archived { get; set; }
}

[CrudPage("reminders", Entity = typeof(Reminder))]
public class ReminderModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Title { get; set; } = "";

    [Grid, Field]
    public bool Archived { get; set; }
}

public sealed class ReminderRules : CrudPageEvents<ReminderModel>
{
    protected override Task OnValidatingAsync(Validating<ReminderModel> e, CancellationToken cancellationToken)
    {
        if (e.Model.Title == "TODO") e.AddError("title", "Write what to remember.");
        if (e.Model.Title.Length > 10) e.AddError("title", "Use at most {0} letters.", 10);
        if (e.Model.Title.Contains('{', StringComparison.Ordinal)) e.AddError("title", "Braces like {these} are kept as written.");
        return Task.CompletedTask;
    }

    protected override Task OnDeletingAsync(Deleting<ReminderModel> e, CancellationToken cancellationToken)
    {
        if (e.Model.Archived) e.Cancel("Reminder {0} is archived.", e.Model.Title);
        else if (e.Model.Title == "Keep") e.Cancel("Keep this reminder.");
        return Task.CompletedTask;
    }
}

/// <summary>Bin codes are unique within a rack.</summary>
public class Bin
{
    public int Id { get; set; }
    public int Rack { get; set; }
    public string Code { get; set; } = "";
    public decimal Weight { get; set; }
}

[CrudPage("bins", Entity = typeof(Bin))]
public class BinModel
{
    public int Id { get; set; }

    [Grid, Field]
    public int Rack { get; set; }

    [Grid, Field, Required, Unique(Within = nameof(Rack))]
    public string Code { get; set; } = "";

    [Field, Range(typeof(decimal), "0.01", "1000.5")]      // limits written in code: parsed the same in every culture
    public decimal Weight { get; set; } = 1m;
}

public class TestDb(DbContextOptions<TestDb> options) : DbContext(options)
{
    public DbSet<Bin> Bins => Set<Bin>();
    public DbSet<Reminder> Reminders => Set<Reminder>();
    public DbSet<Widget> Widgets => Set<Widget>();
    public DbSet<Gadget> Gadgets => Set<Gadget>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<NoteComment> NoteComments => Set<NoteComment>();
    public DbSet<Draft> Drafts => Set<Draft>();
    public DbSet<Payslip> Payslips => Set<Payslip>();
}

// ----------------------------------------------------------------- test sign-in

/// <summary>
/// Test-only authentication from headers: X-Test-User, X-Test-Permissions, X-Test-Roles, X-Test-Tenants
/// (comma-separated). No X-Test-User = anonymous.
/// </summary>
public sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var user = Request.Headers["X-Test-User"].ToString();
        if (string.IsNullOrEmpty(user))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new(ClaimTypes.Name, user) };
        claims.AddRange(Split("X-Test-Permissions").Select(p => new Claim("permission", p)));
        claims.AddRange(Split("X-Test-Roles").Select(r => new Claim(ClaimTypes.Role, r)));
        claims.AddRange(Split("X-Test-Tenants").Select(t => new Claim("tenant_id", t)));
        claims.AddRange(Split("X-Test-Branches").Select(b => new Claim("branch_id", b)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }

    private string[] Split(string header) =>
        Request.Headers[header].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
    private readonly SqliteConnection? _connection;
    private readonly string? _postgres;
    private readonly WebApplication _app;

    /// <summary>A signed-in client with every permission and no tenant.</summary>
    public HttpClient Client { get; }

    /// <summary>The app's services, for code that runs without a request (jobs).</summary>
    public IServiceProvider Services => _app.Services;

    private TestApp(WebApplication app, SqliteConnection? connection, string? postgres)
    {
        _app = app;
        _connection = connection;
        _postgres = postgres;
        Client = CreateClient();
    }

    /// <summary>A client acting as a given user. <paramref name="user"/> null = anonymous.</summary>
    public HttpClient CreateClient(
        string? user = "tester", string permissions = "crud:*", string? tenants = null, string? roles = null, string? activeTenant = null)
    {
        var client = _app.GetTestClient();
        if (user is not null)
        {
            client.DefaultRequestHeaders.Add("X-Test-User", user);
            client.DefaultRequestHeaders.Add("X-Test-Permissions", permissions);
            if (tenants is not null) client.DefaultRequestHeaders.Add("X-Test-Tenants", tenants);
            if (roles is not null) client.DefaultRequestHeaders.Add("X-Test-Roles", roles);
        }

        if (activeTenant is not null) client.DefaultRequestHeaders.Add("X-Tenant", activeTenant);
        return client;
    }

    public static async Task<TestApp> StartAsync(Action<IServiceCollection>? configure = null, Action<CrudEngineBuilder>? engine = null, Action<CrudHttpOptions>? http = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(TestApp).Assembly.GetName().Name });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();

        // SQLite in memory, or a throwaway PostgreSQL database when ATTRITECT_TEST_POSTGRES holds a connection string.
        SqliteConnection? connection = null;
        string? postgres = null;
        if (Environment.GetEnvironmentVariable("ATTRITECT_TEST_POSTGRES") is { Length: > 0 } server)
        {
            postgres = new Npgsql.NpgsqlConnectionStringBuilder(server) { Database = "ae_http_" + Guid.NewGuid().ToString("N") }.ConnectionString;
            builder.Services.AddDbContext<TestDb>(o => o.UseNpgsql(postgres));
        }
        else
        {
            connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            builder.Services.AddDbContext<TestDb>(o => o.UseSqlite(connection));
        }

        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", null);
        builder.Services.AddLocalization();
        builder.Services.AddSingleton<Microsoft.Extensions.Localization.IStringLocalizerFactory, TestLocalizerFactory>();
        var engineBuilder = builder.Services.AddCrudEngine(o => o.AddPagesFrom(typeof(TestApp).Assembly).UseMultiTenancy<int>().UseLocalization<TestApp>())
            .UseEntityFrameworkCore<TestDb>()
            .AddHttpApi(o =>
            {
                o.HostRole = "host";
                o.MapException<DomainRuleException>(StatusCodes.Status422UnprocessableEntity);
                http?.Invoke(o);
            });
        engine?.Invoke(engineBuilder);
        configure?.Invoke(builder.Services);

        var app = builder.Build();
        app.UseRequestLocalization(new RequestLocalizationOptions()
            .SetDefaultCulture("en")
            .AddSupportedCultures("en", "ar-SA", "de-DE")
            .AddSupportedUICultures("en", "ar-SA", "de-DE"));
        app.UseAuthentication();
        app.MapCrudEngine();
        // App code using the lookup helper on a table directly (tenant-filtered by convention).
        app.MapGet("/test/tag-options", (Attritect.Core.Services.ICrudLookups lookups, CancellationToken ct) =>
            lookups.FromEntityAsync<Tag, int>(t => t.Id, t => t.Name, ct));

        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<TestDb>().Database.EnsureCreatedAsync();

        await app.StartAsync();
        return new TestApp(app, connection, postgres);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
        if (_postgres is not null)
        {
            await using var db = new TestDb(new DbContextOptionsBuilder<TestDb>().UseNpgsql(_postgres).Options);
            await db.Database.EnsureDeletedAsync();
        }
    }
}

/// <summary>The reminders table again, saved without the read-back SELECT.</summary>
[CrudPage("reminders-quick", Entity = typeof(Reminder), ReadBackAfterSave = false)]
public class QuickReminderModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Title { get; set; } = "";

    [Grid, Field]
    public bool Archived { get; set; }
}
