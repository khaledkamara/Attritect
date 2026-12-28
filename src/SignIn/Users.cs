using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace Attritect.SignIn;

/// <summary>A person who may sign in.</summary>
/// <param name="Id">The user's id. Becomes the <c>sub</c> and <c>NameIdentifier</c> claims.</param>
/// <param name="Claims">What the access token carries: name, roles, permissions, tenants.</param>
/// <param name="Stamp">
/// Changes when every device must sign in again, such as after a new password (a hash or version of it). Null: never.
/// </param>
public record SignInUser(string Id, IReadOnlyCollection<Claim> Claims, string? Stamp = null);

/// <summary>The answer to a user name and password: a user, a request for the second factor's code, or a refusal.</summary>
/// <param name="User">The user, or null when refused.</param>
/// <param name="NeedsCode">The password is right, and the second factor's code is missing or wrong.</param>
public record SignInCheck(SignInUser? User, bool NeedsCode = false)
{
    /// <summary>Wrong name or password, or a user who may not sign in. Never say which.</summary>
    public static SignInCheck Refused { get; } = new((SignInUser?)null);
}

/// <summary>
/// Your users. Use <see cref="IdentitySignInUsers{TUser}"/> with ASP.NET Core Identity, or implement it over your own table.
/// </summary>
public interface ISignInUsers
{
    /// <summary>Checks a name and password. Count failures and lock the user for a while after several.</summary>
    Task<SignInCheck> CheckAsync(string userName, string password, string? code, CancellationToken cancellationToken);

    /// <summary>
    /// The user as they are now, or null when they may not be signed in anymore. Called at every refresh, so changed roles
    /// and disabled users take effect within one access token's lifetime.
    /// </summary>
    Task<SignInUser?> FindAsync(string userId, CancellationToken cancellationToken);
}

/// <summary>
/// Users of ASP.NET Core Identity, with its lockout, confirmed-account rules and authenticator codes. A new password signs
/// every other device out. Needs <c>AddIdentity</c>, or <c>AddIdentityCore().AddSignInManager()</c>.
/// </summary>
public class IdentitySignInUsers<TUser>(UserManager<TUser> users, SignInManager<TUser> signIn) : ISignInUsers
    where TUser : class, new()
{
    /// <inheritdoc />
    public virtual async Task<SignInCheck> CheckAsync(string userName, string password, string? code, CancellationToken cancellationToken)
    {
        if (await FindByNameAsync(userName) is not { } user)
        {
            users.PasswordHasher.HashPassword(new TUser(), password); // as slow as a real check, so names can't be guessed by timing
            return SignInCheck.Refused;
        }
        if (!(await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)).Succeeded) return SignInCheck.Refused;
        if (users.SupportsUserTwoFactor && await users.GetTwoFactorEnabledAsync(user))
        {
            if (string.IsNullOrWhiteSpace(code)) return new SignInCheck(null, NeedsCode: true);
            if (!await VerifyCodeAsync(user, code))
            {
                await users.AccessFailedAsync(user);
                return new SignInCheck(null, NeedsCode: true);
            }
            await users.ResetAccessFailedCountAsync(user);
        }
        return new SignInCheck(await ToSignInUserAsync(user));
    }

    /// <inheritdoc />
    public virtual async Task<SignInUser?> FindAsync(string userId, CancellationToken cancellationToken) =>
        await users.FindByIdAsync(userId) is { } user && await signIn.CanSignInAsync(user) && !await IsDisabledAsync(user)
            ? await ToSignInUserAsync(user)
            : null;

    /// <summary>Finds the user by what they typed: the user name, else the email.</summary>
    protected virtual async Task<TUser?> FindByNameAsync(string userName) =>
        await users.FindByNameAsync(userName)
        ?? (users.SupportsUserEmail && users.Options.User.RequireUniqueEmail ? await users.FindByEmailAsync(userName) : null);

    /// <summary>
    /// Whether signed-in devices of this user must stop. Default: locked out for more than a day, the usual way to disable a
    /// user. A short lockout after wrong passwords doesn't count, or anyone could sign a user out by typing wrong ones.
    /// </summary>
    protected virtual async Task<bool> IsDisabledAsync(TUser user) =>
        users.SupportsUserLockout && await users.GetLockoutEndDateAsync(user) > DateTimeOffset.UtcNow.AddDays(1);

    /// <summary>Checks an authenticator app's code.</summary>
    protected virtual Task<bool> VerifyCodeAsync(TUser user, string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider,
            code.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal));
    }

    /// <summary>The user with the claims Identity gives them.</summary>
    protected virtual async Task<SignInUser> ToSignInUserAsync(TUser user)
    {
        var stampType = users.Options.ClaimsIdentity.SecurityStampClaimType;
        var claims = (await signIn.CreateUserPrincipalAsync(user)).Claims.Where(c => c.Type != stampType).ToList();
        return new SignInUser(await users.GetUserIdAsync(user), claims, users.SupportsUserSecurityStamp ? await users.GetSecurityStampAsync(user) : null);
    }
}
