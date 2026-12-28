using Attritect.SignIn;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace Attritect.SignIn
{
    /// <summary>What the sign-in endpoint reads.</summary>
    /// <param name="UserName">The user name, or the email.</param>
    /// <param name="Password">The password.</param>
    /// <param name="Code">The second factor's code, after an answer with <c>"code": "codeRequired"</c>.</param>
    public record SignInRequest(string? UserName, string? Password, string? Code = null);

    /// <summary>What the refresh and sign-out endpoints read.</summary>
    /// <param name="RefreshToken">The device's refresh token.</param>
    public record RefreshRequest(string? RefreshToken);
}

// Model-building, registration and endpoint extensions live in the usual namespaces (standard .NET convention).
namespace Microsoft.EntityFrameworkCore
{
    /// <summary>Maps the sessions table into an app's DbContext.</summary>
    public static class CrudSignInModelBuilderExtensions
    {
        /// <summary>Maps the <c>CrudSignIns</c> table. Call in <c>OnModelCreating</c>, then add a migration.</summary>
        public static ModelBuilder AddCrudSignIn(this ModelBuilder modelBuilder, string? schema = null)
        {
            ArgumentNullException.ThrowIfNull(modelBuilder);
            return modelBuilder.Entity<CrudSignInSession>(e =>
            {
                e.ToTable("CrudSignIns", schema);
                e.Property(x => x.Id).ValueGeneratedNever();
                e.Property(x => x.UserId).HasMaxLength(200).IsRequired();
                e.Property(x => x.Stamp).HasMaxLength(200);
                e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
                e.Property(x => x.PreviousHash).HasMaxLength(64);
                e.HasIndex(x => x.UserId);
                e.HasIndex(x => x.ExpiresAt);
            });
        }
    }
}

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>Registration of token sign-in.</summary>
    public static class CrudSignInServiceCollectionExtensions
    {
        /// <summary>
        /// Lets devices sign in once and stay signed in. <typeparamref name="TUsers"/> is
        /// <see cref="IdentitySignInUsers{TUser}"/> or your own <see cref="ISignInUsers"/>. Also:
        /// <c>modelBuilder.AddCrudSignIn()</c> in the DbContext and <c>app.MapCrudSignIn()</c>.
        /// Cookie sign-in keeps working next to it: only requests with a bearer token use the token.
        /// </summary>
        public static IServiceCollection AddCrudSignIn<TContext, TUsers>(this IServiceCollection services, Action<SignInOptions> configure)
            where TContext : DbContext
            where TUsers : class, ISignInUsers
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configure);
            var options = new SignInOptions();
            configure(options);
            services.AddSingleton(options);
            services.TryAddSingleton(TimeProvider.System);
            services.TryAddScoped<ISignInUsers, TUsers>();
            services.TryAddScoped<ISignInService, SignInService<TContext>>();
            services.AddAuthorization();
            services.AddAuthentication().AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    IssuerSigningKey = options.SecurityKey(), ValidIssuer = options.Issuer, ValidAudience = options.Audience,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256], ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = System.Security.Claims.ClaimTypes.Name, RoleClaimType = System.Security.Claims.ClaimTypes.Role,
                };
            });
            services.PostConfigureAll<CookieAuthenticationOptions>(o => o.ForwardDefaultSelector ??= context =>
                context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                    ? JwtBearerDefaults.AuthenticationScheme
                    : null);
            return services;
        }
    }
}

namespace Microsoft.AspNetCore.Builder
{
    /// <summary>The sign-in endpoints.</summary>
    public static class CrudSignInEndpointExtensions
    {
        /// <summary>
        /// Maps <c>POST {prefix}/sign-in</c>, <c>/refresh</c> and <c>/sign-out</c>. Add <c>.RequireRateLimiting("...")</c> to slow
        /// down password guessing across many users.
        /// </summary>
        public static RouteGroupBuilder MapCrudSignIn(this IEndpointRouteBuilder endpoints, string prefix = "api/auth")
        {
            ArgumentNullException.ThrowIfNull(endpoints);
            endpoints.ServiceProvider.GetRequiredService<SignInOptions>().SecurityKey(); // a missing key stops the app now, not at the first sign-in
            var group = endpoints.MapGroup(prefix).AllowAnonymous();
            group.MapPost("sign-in", SignInAsync);
            group.MapPost("refresh", async (RefreshRequest request, ISignInService service, HttpContext http, CancellationToken ct) =>
                Answer(http, await service.RefreshAsync(request.RefreshToken ?? "", ct)));
            group.MapPost("sign-out", async (RefreshRequest request, ISignInService service, CancellationToken ct) =>
            {
                await service.EndAsync(request.RefreshToken ?? "", ct);
                return Results.NoContent();
            });
            return group;
        }

        private static async Task<IResult> SignInAsync(SignInRequest request, ISignInUsers users, ISignInService service, HttpContext http, CancellationToken ct)
        {
            // Hashing a huge password would keep the server busy.
            if (request is not { UserName.Length: > 0 and <= 256, Password.Length: > 0 and <= 1024 }) return Answer(http, null);
            var check = await users.CheckAsync(request.UserName, request.Password, request.Code, ct);
            return Answer(http, check.User is null ? null : await service.StartAsync(check.User, ct), check.NeedsCode);
        }

        private static IResult Answer(HttpContext http, SignInTokens? tokens, bool needsCode = false)
        {
            http.Response.Headers.CacheControl = "no-store";
            return tokens is not null
                ? Results.Ok(tokens)
                : Results.Problem(statusCode: StatusCodes.Status401Unauthorized,
                    extensions: needsCode ? new Dictionary<string, object?> { ["code"] = "codeRequired" } : null);
        }
    }
}
