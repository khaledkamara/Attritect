using System.Security.Claims;
using Attritect.Abstractions;
using Attritect.Core;
using Attritect.Core.Query;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Attritect.AspNetCore;

/// <summary>
/// For Blazor Server: a circuit has no <c>HttpContext</c> for its events, so the engine would see nobody. This handler
/// wraps every event of the circuit (clicks, renders, lifetime) in <see cref="CrudActing"/> with the signed-in user from
/// the circuit's authentication state and the tenant the user chose, so engine calls from your components act as them.
/// Register it with <c>AddCircuitActing()</c>. One instance per circuit; every member is virtual.
/// </summary>
/// <remarks>
/// The tenant is the user's only membership, or <see cref="ChosenTenant"/> (set it from your tenant switcher; a user
/// who is not the host and doesn't belong to it is refused). The user's permissions come from their claims, exactly
/// as for a request. Nothing here reads input from the browser.
/// </remarks>
public class CircuitActingHandler(AuthenticationStateProvider authentication, CrudHttpOptions httpOptions, CrudEngineOptions engineOptions)
    : CircuitHandler
{
    /// <summary>The tenant the user chose in this circuit (null: their only membership, or none).</summary>
    public virtual string? ChosenTenant { get; set; }

    /// <inheritdoc />
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            var identity = await ResolveAsync().ConfigureAwait(false);
            if (identity is null)
            {
                await next(context).ConfigureAwait(false);
                return;
            }
            using (CrudActing.Begin(identity)) await next(context).ConfigureAwait(false);
        };

    /// <summary>The identity for the circuit's signed-in user, or null when nobody is signed in.</summary>
    public virtual async Task<ActingIdentity?> ResolveAsync()
    {
        var state = await authentication.GetAuthenticationStateAsync().ConfigureAwait(false);
        var user = state.User;
        if (user.Identity?.IsAuthenticated != true) return null;

        var isHost = httpOptions.HostRole is { } role && user.IsInRole(role);
        return new ActingIdentity
        {
            UserId = UserId(user),
            UserName = user.Identity?.Name ?? user.FindFirst("name")?.Value,
            IsHost = isHost,
            TenantId = ActiveTenant(user, isHost),
            Claims = user.Claims.GroupBy(c => c.Type).ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<string>)g.SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList()),
        };
    }

    /// <summary>The user's id: <c>NameIdentifier</c>, else <c>sub</c>, else the identity name (as for a request).</summary>
    protected virtual string? UserId(ClaimsPrincipal user) =>
        user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value ?? user.Identity?.Name;

    /// <summary>The active tenant: the chosen one (checked against the user's memberships), else the only membership.</summary>
    protected virtual string? ActiveTenant(ClaimsPrincipal user, bool isHost)
    {
        if (engineOptions.TenantKeyType is null) return null;
        var memberships = user.FindAll(httpOptions.TenantClaimType).Select(c => c.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!string.IsNullOrWhiteSpace(ChosenTenant))
        {
            if (!isHost && !memberships.Contains(ChosenTenant, StringComparer.OrdinalIgnoreCase))
                throw new CrudForbiddenException($"You don't belong to tenant '{ChosenTenant}'.");
            return ChosenTenant;
        }
        return memberships.Count == 1 ? memberships[0] : null;
    }
}
