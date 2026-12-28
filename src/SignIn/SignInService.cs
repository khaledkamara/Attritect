using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Attritect.SignIn;

/// <summary>Settings, set in <c>AddCrudSignIn&lt;TContext, TUsers&gt;(o =&gt; ...)</c>.</summary>
public class SignInOptions
{
    /// <summary>
    /// The secret that signs access tokens, at least 32 characters. Keep it out of source control. Changing it signs nobody
    /// out: devices get a new access token with their refresh token.
    /// </summary>
    public virtual string Key { get; set; } = "";

    /// <summary>Who issues the tokens. Other servers that accept them check it.</summary>
    public virtual string Issuer { get; set; } = "attritect";

    /// <summary>Who the tokens are for.</summary>
    public virtual string Audience { get; set; } = "attritect";

    /// <summary>
    /// How long an access token works. Default 15 minutes. It can't be taken back, so this is also the longest a signed-out
    /// device or a changed role stays in effect.
    /// </summary>
    public virtual TimeSpan AccessLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How long a device stays signed in without being used. Default 60 days.</summary>
    public virtual TimeSpan RefreshLifetime { get; set; } = TimeSpan.FromDays(60);

    /// <summary>The key as bytes. Refuses a missing or short one.</summary>
    public virtual SymmetricSecurityKey SecurityKey()
    {
        var bytes = Encoding.UTF8.GetBytes(Key ?? "");
        return bytes.Length >= 32
            ? new SymmetricSecurityKey(bytes)
            : throw new InvalidOperationException("SignInOptions.Key needs at least 32 characters. Create one with: dotnet user-secrets set SignIn:Key <random text>");
    }
}

/// <summary>One signed-in device: a row of the <c>CrudSignIns</c> table. Delete it to sign the device out.</summary>
public class CrudSignInSession
{
    /// <summary>The first part of the refresh token.</summary>
    public Guid Id { get; set; }

    /// <summary>The user's id.</summary>
    public string UserId { get; set; } = "";

    /// <summary>The user's stamp at sign-in: another one now ends the session.</summary>
    public string? Stamp { get; set; }

    /// <summary>SHA-256 of the refresh token that works now. The token itself is never stored.</summary>
    public string TokenHash { get; set; } = "";

    /// <summary>SHA-256 of the token before it, for a device that never received the new one.</summary>
    public string? PreviousHash { get; set; }

    /// <summary>When the device signed in (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>When the device last got an access token (UTC).</summary>
    public DateTime LastUsedAt { get; set; }

    /// <summary>When the session ends if it isn't used (UTC).</summary>
    public DateTime ExpiresAt { get; set; }
}

/// <summary>What a device receives. The same names as ASP.NET Core Identity's own endpoints.</summary>
/// <param name="AccessToken">A JWT for the <c>Authorization: Bearer</c> header.</param>
/// <param name="ExpiresIn">Seconds until the access token ends.</param>
/// <param name="RefreshToken">Gets the next pair, once. Keep it in the device's secure storage.</param>
public record SignInTokens(string AccessToken, long ExpiresIn, string RefreshToken)
{
    /// <summary>Always <c>Bearer</c>.</summary>
    public string TokenType { get; } = "Bearer";
}

/// <summary>Signs devices in and out, for the endpoints and for your own code.</summary>
public interface ISignInService
{
    /// <summary>Starts a session for a user you have already checked (a password, a code by SMS, another provider).</summary>
    Task<SignInTokens> StartAsync(SignInUser user, CancellationToken cancellationToken = default);

    /// <summary>Exchanges a refresh token for a new pair, or returns null when the device must sign in again.</summary>
    Task<SignInTokens?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Ends the session of a refresh token.</summary>
    Task EndAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Ends every session of a user, such as after a new password or a lost phone.</summary>
    Task EndAllAsync(string userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Keeps sessions in <typeparamref name="TContext"/>. A refresh token changes at every use:
/// <list type="bullet">
/// <item>The current one gives a new pair and becomes the previous one.</item>
/// <item>The previous one works too, because the answer with the new one may have been lost on the way. The pair it
/// replaces stops working.</item>
/// <item>Any other means two devices hold the same session, one of them a thief: the session ends for both.</item>
/// </list>
/// </summary>
public partial class SignInService<TContext>(
    TContext db, ISignInUsers users, SignInOptions options, TimeProvider time, ILogger<SignInService<TContext>> logger) : ISignInService
    where TContext : DbContext
{
    /// <summary>All sessions, whatever filters the app adds to its entities.</summary>
    protected virtual IQueryable<CrudSignInSession> Sessions => db.Set<CrudSignInSession>().IgnoreQueryFilters();

    /// <summary>The current time (UTC).</summary>
    protected virtual DateTime Now => time.GetUtcNow().UtcDateTime;

    /// <inheritdoc />
    public virtual async Task<SignInTokens> StartAsync(SignInUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        var now = Now;
        await Sessions.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        var secret = NewSecret();
        var session = new CrudSignInSession
        {
            Id = Guid.CreateVersion7(), UserId = user.Id, Stamp = user.Stamp, TokenHash = Hash(secret),
            CreatedAt = now, LastUsedAt = now, ExpiresAt = now + options.RefreshLifetime,
        };
        db.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        return Tokens(user, session.Id, secret);
    }

    /// <inheritdoc />
    public virtual async Task<SignInTokens?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (!TryRead(refreshToken, out var id, out var hash)) return null;
        // More than one round only when the same session is refreshed at the same moment.
        for (var round = 0; round < 3; round++)
        {
            var now = Now;
            var session = await Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id && s.ExpiresAt > now, cancellationToken);
            if (session is null) return null;
            if (!Same(hash, session.TokenHash) && !Same(hash, session.PreviousHash))
            {
                LogReused(logger, session.UserId, id);
                await EndAsync(id, cancellationToken);
                return null;
            }
            var user = await users.FindAsync(session.UserId, cancellationToken);
            if (user is null || user.Stamp != session.Stamp)
            {
                await EndAsync(id, cancellationToken);
                return null;
            }

            var secret = NewSecret();
            var (tokenHash, expires, read) = (Hash(secret), now + options.RefreshLifetime, session.TokenHash);
            var changed = await Sessions.Where(s => s.Id == id && s.TokenHash == read).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.TokenHash, tokenHash).SetProperty(x => x.PreviousHash, hash)
                .SetProperty(x => x.LastUsedAt, now).SetProperty(x => x.ExpiresAt, expires), cancellationToken);
            if (changed == 1) return Tokens(user, id, secret);
        }
        return null;
    }

    /// <inheritdoc />
    public virtual async Task EndAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (!TryRead(refreshToken, out var id, out var hash)) return;
        await Sessions.Where(s => s.Id == id && (s.TokenHash == hash || s.PreviousHash == hash)).ExecuteDeleteAsync(cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task EndAllAsync(string userId, CancellationToken cancellationToken = default) =>
        Sessions.Where(s => s.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>Ends one session by its id.</summary>
    protected virtual Task EndAsync(Guid id, CancellationToken cancellationToken) =>
        Sessions.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);

    /// <summary>Writes the access token.</summary>
    protected virtual string AccessToken(SignInUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var claims = user.Claims.Where(c => c.Type is not (JwtRegisteredClaimNames.Sub or ClaimTypes.NameIdentifier))
            .Append(new Claim(JwtRegisteredClaimNames.Sub, user.Id)).Append(new Claim(ClaimTypes.NameIdentifier, user.Id));
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims), Issuer = options.Issuer, Audience = options.Audience,
            IssuedAt = Now, NotBefore = Now, Expires = Now + options.AccessLifetime,
            SigningCredentials = new SigningCredentials(options.SecurityKey(), SecurityAlgorithms.HmacSha256),
        });
    }

    private SignInTokens Tokens(SignInUser user, Guid id, string secret) =>
        new(AccessToken(user), (long)options.AccessLifetime.TotalSeconds, $"{id:N}.{secret}");

    private static string NewSecret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static bool Same(string hash, string? stored) =>
        stored is not null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(hash), Encoding.ASCII.GetBytes(stored));

    private static bool TryRead(string? refreshToken, out Guid id, out string hash)
    {
        var parts = refreshToken is { Length: < 200 } ? refreshToken.Split('.') : [];
        hash = parts.Length == 2 ? Hash(parts[1]) : "";
        id = default;
        return parts.Length == 2 && Guid.TryParseExact(parts[0], "N", out id);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An old refresh token of user {UserId} was used again: session {SessionId} ended. The token may have been stolen.")]
    private static partial void LogReused(ILogger logger, string userId, Guid sessionId);
}
