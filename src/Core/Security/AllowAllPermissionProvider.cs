using ArchitectureEngine.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArchitectureEngine.Core.Security;

/// <summary>
/// Development default: allows every action and logs a warning once. Register your own
/// <see cref="ICrudPermissionProvider"/> before production. Phase 2 adds a policy-based default.
/// </summary>
public class AllowAllPermissionProvider(ILogger<AllowAllPermissionProvider> logger) : ICrudPermissionProvider
{
    private int _warned;

    /// <inheritdoc />
    public virtual ValueTask<bool> IsAllowedAsync(string permission, string right, CancellationToken cancellationToken) =>
        IsAllowedAsync(permission, CrudAction.View, cancellationToken);

    /// <inheritdoc />
    public virtual ValueTask<bool> IsAllowedAsync(string permission, CrudAction action, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0)
            WarnOnce();
        return ValueTask.FromResult(true);
    }

    /// <summary>Logs the "no permission provider configured" warning.</summary>
    protected virtual void WarnOnce() =>
        logger.LogWarning("No ICrudPermissionProvider is registered: all CRUD actions are allowed. Register one before production.");
}
