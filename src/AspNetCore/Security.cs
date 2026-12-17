using System.Security.Claims;
using Attritect.Abstractions;
using Attritect.Core;
using Attritect.Core.Query;
using Microsoft.AspNetCore.Http;

namespace Attritect.AspNetCore;

/// <summary>
/// Default permission check: the user's claims (<see cref="CrudHttpOptions.PermissionClaimType"/>) must grant
/// <c>crud:{page}:{action}</c>, <c>crud:{page}:*</c> or <c>crud:*</c>. The host role is allowed everything.
/// <b>Purge</b> (permanent delete) is never granted by a wildcard: it needs <c>crud:{page}:purge</c> exactly,
/// or the host role (see <see cref="CrudHttpOptions.PurgeNeedsExplicitPermission"/>).
/// Anonymous users are denied. Override any step, or register your own <see cref="ICrudPermissionProvider"/>
/// (e.g. permissions stored in the database).
/// </summary>
public class ClaimsPermissionProvider(IHttpContextAccessor accessor, CrudHttpOptions options) : ICrudPermissionProvider
{
    /// <inheritdoc />
    public virtual ValueTask<bool> IsAllowedAsync(string permission, CrudAction action, CancellationToken cancellationToken)
    {
        if (CrudActing.Current is { } acting) return ValueTask.FromResult(IsAllowed(acting, permission, action));
        var user = accessor.HttpContext?.User;
        return ValueTask.FromResult(user is not null && IsAllowed(user, permission, action));
    }

    /// <summary>
    /// Named rights (restricted fields <c>{name}:view</c>/<c>:edit</c>, all rows <c>all</c>): only the exact claim
    /// <c>crud:{page}:{right}</c> or the host role; wildcards never grant them.
    /// </summary>
    public virtual ValueTask<bool> IsAllowedAsync(string permission, string right, CancellationToken cancellationToken)
    {
        if (CrudActing.Current is { } acting)
            return ValueTask.FromResult(acting.IsHost || Granted(acting).Contains($"crud:{permission}:{right}"));
        var user = accessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return ValueTask.FromResult(false);
        if (options.HostRole is { } hostRole && user.IsInRole(hostRole)) return ValueTask.FromResult(true);
        var claim = $"crud:{permission}:{right}";
        return ValueTask.FromResult(user.FindAll(options.PermissionClaimType).Any(c => string.Equals(c.Value, claim, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Checks the ambient acting identity (a job or a circuit event) against one permission, with the same rules.</summary>
    protected virtual bool IsAllowed(ActingIdentity acting, string permission, CrudAction action)
    {
        ArgumentNullException.ThrowIfNull(acting);
        if (acting.IsHost) return true;
        var granted = Granted(acting);
        return CandidateValues(permission, action).Any(granted.Contains);
    }

    private HashSet<string> Granted(ActingIdentity acting) =>
        acting.Claims.TryGetValue(options.PermissionClaimType, out var values)
            ? new HashSet<string>(values, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Checks one user against one permission.</summary>
    protected virtual bool IsAllowed(ClaimsPrincipal user, string permission, CrudAction action)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Identity?.IsAuthenticated != true)
            return false;
        if (options.HostRole is { } hostRole && user.IsInRole(hostRole))
            return true;

        var granted = user.FindAll(options.PermissionClaimType).Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return CandidateValues(permission, action).Any(granted.Contains);
    }

    /// <summary>The claim values that grant the action, most specific first.</summary>
    protected virtual IEnumerable<string> CandidateValues(string permission, CrudAction action)
    {
        yield return $"crud:{permission}:{action.ToString().ToLowerInvariant()}";
        if (action == CrudAction.Purge && options.PurgeNeedsExplicitPermission)
            yield break;
        yield return $"crud:{permission}:*";
        yield return "crud:*";
    }
}

/// <summary>
/// Resolves the caller's tenant from the request: the user belongs to the tenants in their
/// <see cref="CrudHttpOptions.TenantClaimType"/> claims; the active one is chosen by the
/// <see cref="CrudHttpOptions.TenantHeader"/> header, or is the only membership. A requested tenant the
/// user doesn't belong to is refused (403). Resolved once per request.
/// </summary>
public class HttpTenantContext(IHttpContextAccessor accessor, CrudHttpOptions httpOptions, CrudEngineOptions engineOptions, ValueParser parser)
    : ITenantContext
{
    private (object? TenantId, bool IsHost)? _resolved;

    /// <inheritdoc />
    public virtual object? TenantId => CrudActing.Current is { } acting ? Typed(acting.TenantId) : (_resolved ??= Resolve()).TenantId;

    /// <inheritdoc />
    public virtual bool IsHost => CrudActing.Current is { } acting ? acting.IsHost : (_resolved ??= Resolve()).IsHost;

    /// <summary>The ambient identity's tenant in the configured key type (a number or text that parses to it is accepted).</summary>
    protected virtual object? Typed(object? tenantId)
    {
        if (tenantId is null || engineOptions.TenantKeyType is not { } keyType || tenantId.GetType() == keyType) return tenantId;
        return parser.Parse(Convert.ToString(tenantId, System.Globalization.CultureInfo.InvariantCulture)!, keyType, "tenant");
    }

    /// <summary>Resolves tenant and host status from the current request.</summary>
    protected virtual (object? TenantId, bool IsHost) Resolve()
    {
        var context = accessor.HttpContext;
        var user = context?.User;
        if (user?.Identity?.IsAuthenticated != true || engineOptions.TenantKeyType is not { } keyType)
            return (null, false);

        var isHost = httpOptions.HostRole is { } role && user.IsInRole(role);
        var memberships = GetMemberships(user);
        var requested = context!.Request.Headers[httpOptions.TenantHeader].ToString();

        string? active;
        if (!string.IsNullOrWhiteSpace(requested))
        {
            if (!isHost && !memberships.Contains(requested, StringComparer.OrdinalIgnoreCase))
                throw new CrudForbiddenException($"You don't belong to tenant '{requested}'.");
            active = requested;
        }
        else
        {
            active = memberships.Count == 1 ? memberships[0] : null; // several memberships: must choose with the header
        }

        return (active is null ? null : parser.Parse(active, keyType, "tenant"), isHost);
    }

    /// <summary>The tenant ids the user belongs to.</summary>
    protected virtual IReadOnlyList<string> GetMemberships(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.FindAll(httpOptions.TenantClaimType).Select(c => c.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}

/// <summary>
/// The signed-in user for audit fields: id from <c>NameIdentifier</c>, else <c>sub</c>, else the identity name.
/// Singleton (reads the request through <see cref="IHttpContextAccessor"/>). Every member is virtual.
/// </summary>
public class HttpCrudUser(IHttpContextAccessor accessor) : ICrudUser
{
    /// <inheritdoc />
    public virtual string? Id => CrudActing.Current is { } acting ? acting.UserId : accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user
        ? user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value ?? user.Identity?.Name
        : null;

    /// <inheritdoc />
    public virtual IReadOnlyList<string> ClaimValues(string claimType) =>
        CrudActing.Current is { } acting
            ? (acting.Claims.TryGetValue(claimType, out var acted) ? acted : [])
            : accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user
            ? user.FindAll(claimType).SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList()
            : [];
}

