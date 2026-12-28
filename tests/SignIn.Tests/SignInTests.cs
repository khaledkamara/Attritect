using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Attritect.Abstractions;
using Attritect.SignIn;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.SignIn.Tests;

public class Note
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string? CreatedBy { get; set; }
}

[CrudPage("notes", Entity = typeof(Note))]
public class NoteModel
{
    public int Id { get; set; }
    [Grid, Field] public string Title { get; set; } = "";
}

public class AppDb(DbContextOptions<AppDb> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Note> Notes => Set<Note>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.AddCrudSignIn();
    }
}

public sealed class FakeTime : TimeProvider
{
    public TimeSpan Ahead { get; set; }
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Ahead;
}

public sealed class App : IAsyncDisposable
{
    public const string Password = "Test-pass-1!";
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private WebApplication _app = null!;
    public HttpClient Client { get; private set; } = null!;
    public FakeTime Time { get; } = new();

    public static async Task<App> StartAsync(string? key = null)
    {
        var test = new App();
        test._connection.Open();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<AppDb>(o => o.UseSqlite(test._connection));
        builder.Services.AddSingleton<TimeProvider>(test.Time);
        // The cookies of a web app, next to the tokens.
        builder.Services.AddIdentity<IdentityUser, IdentityRole>(o => o.Lockout.MaxFailedAccessAttempts = 3)
            .AddEntityFrameworkStores<AppDb>().AddDefaultTokenProviders();
        builder.Services.AddCrudSignIn<AppDb, IdentitySignInUsers<IdentityUser>>(o => o.Key = key ?? new string('k', 32));
        builder.Services.AddCrudEngine(o => o.AddPagesFrom(typeof(App).Assembly)).UseEntityFrameworkCore<AppDb>().AddHttpApi();
        test._app = builder.Build();
        test._app.MapCrudEngine();
        test._app.MapCrudSignIn();
        test._app.MapGet("me", (ClaimsPrincipal me) => new { name = me.Identity!.Name, id = me.FindFirstValue(ClaimTypes.NameIdentifier), manager = me.IsInRole("manager"), claims = me.Claims.Select(c => c.Type) }).RequireAuthorization();
        await test._app.StartAsync();
        test.Client = test._app.GetTestClient();
        await test.RunAsync(async s =>
        {
            await s.GetRequiredService<AppDb>().Database.EnsureCreatedAsync();
            await s.GetRequiredService<RoleManager<IdentityRole>>().CreateAsync(new IdentityRole("manager"));
            var users = s.GetRequiredService<UserManager<IdentityUser>>();
            foreach (var name in new[] { "sara", "omar" })
            {
                var user = new IdentityUser(name);
                Assert.True((await users.CreateAsync(user, Password)).Succeeded);
                await users.AddClaimAsync(user, new Claim("permission", "crud:notes:*"));
            }
        });
        return test;
    }

    public async Task RunAsync(Func<IServiceProvider, Task> work)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await work(scope.ServiceProvider);
    }

    public Task ChangeUserAsync(string name, Func<UserManager<IdentityUser>, IdentityUser, Task> change) => RunAsync(async s =>
    {
        var users = s.GetRequiredService<UserManager<IdentityUser>>();
        await change(users, (await users.FindByNameAsync(name))!);
    });

    public Task<HttpResponseMessage> SignInAsync(string name = "sara", string password = Password, string? code = null) =>
        Client.PostAsJsonAsync("api/auth/sign-in", new { userName = name, password, code });

    public Task<HttpResponseMessage> RefreshAsync(string token) => Client.PostAsJsonAsync("api/auth/refresh", new { refreshToken = token }, TestContext.Current.CancellationToken);

    public static async Task<(string Access, string Refresh)> TokensAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return (json.GetProperty("accessToken").GetString()!, json.GetProperty("refreshToken").GetString()!);
    }

    public async Task<(string Access, string Refresh)> SignedInAsync(string name = "sara") => await TokensAsync(await SignInAsync(name));

    public Task<HttpResponseMessage> GetAsync(string path, string access)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return Client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _connection.DisposeAsync();
    }
}

public sealed class SignInTests
{
    private static async Task RefusedAsync(Task<HttpResponseMessage> call) => Assert.Equal(HttpStatusCode.Unauthorized, (await call).StatusCode);

    [Fact]
    public async Task The_access_token_opens_the_pages_with_the_users_claims()
    {
        await using var app = await App.StartAsync();
        await app.ChangeUserAsync("sara", (users, sara) => users.AddToRoleAsync(sara, "manager"));
        var response = await app.SignInAsync();
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var (access, _) = await App.TokensAsync(response);

        Assert.Equal(HttpStatusCode.OK, (await app.GetAsync("api/crud/notes", access)).StatusCode);
        var me = await (await app.GetAsync("me", access)).Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("sara", me.GetProperty("name").GetString());
        Assert.True(me.GetProperty("manager").GetBoolean());
        Assert.NotEqual("", me.GetProperty("id").GetString());
        Assert.DoesNotContain("AspNet.Identity.SecurityStamp", me.GetProperty("claims").EnumerateArray().Select(c => c.GetString()));

        await RefusedAsync(app.GetAsync("api/crud/notes", access + "x"));
        await RefusedAsync(app.Client.GetAsync("api/crud/notes", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_device_stays_signed_in_while_it_is_used()
    {
        await using var app = await App.StartAsync();
        var (_, refresh) = await app.SignedInAsync();
        for (var i = 0; i < 4; i++)
        {
            app.Time.Ahead += TimeSpan.FromDays(50); // 200 days in all, never 60 without use
            (_, refresh) = await App.TokensAsync(await app.RefreshAsync(refresh));
        }
        app.Time.Ahead += TimeSpan.FromDays(61);
        await RefusedAsync(app.RefreshAsync(refresh));
    }

    [Fact]
    public async Task A_lost_answer_does_not_sign_the_device_out()
    {
        await using var app = await App.StartAsync();
        var (_, first) = await app.SignedInAsync();
        await App.TokensAsync(await app.RefreshAsync(first)); // the phone never got this answer
        var (_, third) = await App.TokensAsync(await app.RefreshAsync(first));
        await App.TokensAsync(await app.RefreshAsync(third));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stolen_token_ends_the_session_for_both(bool thiefFirst)
    {
        await using var app = await App.StartAsync();
        var other = await app.SignedInAsync();
        var (_, stolen) = await app.SignedInAsync();
        // Whoever uses it second holds a token the other one's use has made invalid by the time it is used.
        var (_, a) = await App.TokensAsync(await app.RefreshAsync(stolen));
        if (thiefFirst)
        {
            await App.TokensAsync(await app.RefreshAsync(stolen));
            await RefusedAsync(app.RefreshAsync(a));
        }
        else
        {
            (_, a) = await App.TokensAsync(await app.RefreshAsync(a));
            await RefusedAsync(app.RefreshAsync(stolen));
        }
        await RefusedAsync(app.RefreshAsync(a));
        await RefusedAsync(app.RefreshAsync(stolen));
        await App.TokensAsync(await app.RefreshAsync(other.Refresh)); // the user's other device isn't touched
    }

    [Fact]
    public async Task Signing_out_ends_one_device_or_all_of_one_user()
    {
        await using var app = await App.StartAsync();
        var (phone, tablet, laptop, omar) = (await app.SignedInAsync(), await app.SignedInAsync(), await app.SignedInAsync(), await app.SignedInAsync("omar"));

        Assert.Equal(HttpStatusCode.NoContent, (await app.Client.PostAsJsonAsync("api/auth/sign-out", new { refreshToken = phone.Refresh }, TestContext.Current.CancellationToken)).StatusCode);
        await RefusedAsync(app.RefreshAsync(phone.Refresh));
        var (_, next) = await App.TokensAsync(await app.RefreshAsync(tablet.Refresh));

        await app.ChangeUserAsync("sara", (_, sara) => app.RunAsync(s => s.GetRequiredService<ISignInService>().EndAllAsync(sara.Id, TestContext.Current.CancellationToken)));
        await RefusedAsync(app.RefreshAsync(next));
        await RefusedAsync(app.RefreshAsync(laptop.Refresh));
        await App.TokensAsync(await app.RefreshAsync(omar.Refresh));
    }

    [Fact]
    public async Task Changed_users_take_effect_at_the_next_refresh()
    {
        await using var app = await App.StartAsync();
        var (_, refresh) = await app.SignedInAsync();
        await app.ChangeUserAsync("sara", (users, sara) => users.RemoveClaimAsync(sara, new Claim("permission", "crud:notes:*")));
        // Identity gives a new stamp for a password, not for a claim: she stays signed in, without the permission.
        var next = await App.TokensAsync(await app.RefreshAsync(refresh));
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync("api/crud/notes", next.Access)).StatusCode);

        await app.ChangeUserAsync("sara", (users, sara) => users.ChangePasswordAsync(sara, App.Password, "Another-1!"));
        await RefusedAsync(app.RefreshAsync(next.Refresh));

        var (_, omar) = await app.SignedInAsync("omar");
        await app.ChangeUserAsync("omar", (users, u) => users.SetLockoutEndDateAsync(u, DateTimeOffset.MaxValue));
        await RefusedAsync(app.RefreshAsync(omar));
    }

    [Fact]
    public async Task Wrong_passwords_lock_the_user_but_not_their_signed_in_phone()
    {
        await using var app = await App.StartAsync();
        var (_, refresh) = await app.SignedInAsync();
        for (var i = 0; i < 3; i++) await RefusedAsync(app.SignInAsync(password: "wrong"));
        await RefusedAsync(app.SignInAsync()); // locked, though the password is right
        await App.TokensAsync(await app.RefreshAsync(refresh));
        await RefusedAsync(app.SignInAsync("nobody"));
        await RefusedAsync(app.SignInAsync(password: new string('x', 5000)));
        await RefusedAsync(app.SignInAsync(password: ""));
    }

    [Fact]
    public async Task A_second_factor_is_asked_for_and_checked()
    {
        await using var app = await App.StartAsync();
        await app.ChangeUserAsync("sara", async (users, sara) =>
        {
            await users.ResetAuthenticatorKeyAsync(sara);
            await users.SetTwoFactorEnabledAsync(sara, true);
        });
        foreach (var code in new[] { null, "000000x" })
        {
            var asked = await app.SignInAsync(code: code);
            Assert.Equal(HttpStatusCode.Unauthorized, asked.StatusCode);
            Assert.Equal("codeRequired", (await asked.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString());
        }
        Assert.False((await (await app.SignInAsync(password: "wrong")).Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).TryGetProperty("code", out _));

        await app.RunAsync(async s =>
        {
            var users = s.GetRequiredService<UserManager<IdentityUser>>();
            var key = (await users.GetAuthenticatorKeyAsync((await users.FindByNameAsync("sara"))!))!;
            await App.TokensAsync(await app.SignInAsync(code: Totp(key)));
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("a.b")]
    [InlineData("0198f0000000700080000000000000aa.secret")]
    public async Task Made_up_tokens_are_refused(string token)
    {
        await using var app = await App.StartAsync();
        await RefusedAsync(app.RefreshAsync(token));
        Assert.Equal(HttpStatusCode.NoContent, (await app.Client.PostAsJsonAsync("api/auth/sign-out", new { refreshToken = token }, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task A_short_key_stops_the_app_at_start() =>
        Assert.Contains("32", (await Assert.ThrowsAsync<InvalidOperationException>(() => App.StartAsync(key: "short"))).Message, StringComparison.Ordinal);

    [Fact]
    public async Task The_database_never_holds_a_usable_token()
    {
        await using var app = await App.StartAsync();
        var (_, refresh) = await app.SignedInAsync();
        await app.RunAsync(async s =>
        {
            var row = await s.GetRequiredService<AppDb>().Set<CrudSignInSession>().SingleAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain(refresh.Split('.')[1], JsonSerializer.Serialize(row), StringComparison.Ordinal);
        });
    }

    /// <summary>An authenticator app's code for now (RFC 6238).</summary>
    private static string Totp(string base32)
    {
        var bits = string.Concat(base32.Select(c => Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c, StringComparison.Ordinal), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var step = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30).Reverse().ToArray();
        var hash = System.Security.Cryptography.HMACSHA1.HashData(key, step);
        var at = hash[^1] & 15;
        var number = ((hash[at] & 127) << 24 | hash[at + 1] << 16 | hash[at + 2] << 8 | hash[at + 3]) % 1_000_000;
        return number.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
}
