namespace ArchitectureEngine.Abstractions;

/// <summary>The current caller's tenant. Resolved per request by the host integration.</summary>
public interface ITenantContext
{
    /// <summary>The active tenant id (typed as configured in <c>UseMultiTenancy&lt;TKey&gt;</c>), or null if none.</summary>
    object? TenantId { get; }

    /// <summary>True for the host (super-admin) role, which may work without a tenant and see across tenants.</summary>
    bool IsHost { get; }
}

/// <summary>
/// The signed-in user, for "created by / modified by / deleted by" fields. Must be safe as a singleton (read the
/// ambient user, e.g. from <c>IHttpContextAccessor</c>); the ASP.NET Core package registers one from the user's claims.
/// </summary>
public interface ICrudUser
{
    /// <summary>The user's id, or null when nobody is signed in (background work).</summary>
    string? Id { get; }
}

/// <summary>Decides whether the current caller may perform an action on a page.</summary>
public interface ICrudPermissionProvider
{
    /// <summary>Returns true if the action is allowed.</summary>
    /// <param name="permission">The page's permission prefix.</param>
    /// <param name="action">The action.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    ValueTask<bool> IsAllowedAsync(string permission, CrudAction action, CancellationToken cancellationToken);
}
