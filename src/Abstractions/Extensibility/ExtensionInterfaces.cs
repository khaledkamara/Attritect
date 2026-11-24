namespace ArchitectureEngine.Abstractions;

/// <summary>
/// Add-on business rules for a page, run by the default service pipeline. Register any number in DI.
/// Use hooks to add behavior; subclass the service to change how a step works.
/// </summary>
/// <typeparam name="TModel">The page model.</typeparam>
public interface ICrudHooks<in TModel> where TModel : class
{
    /// <summary>Before a create or update is persisted. Throw <see cref="CrudValidationException"/> to reject.</summary>
    Task BeforeSaveAsync(TModel model, bool isNew, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After a create or update is persisted.</summary>
    Task AfterSaveAsync(TModel model, bool isNew, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Before a delete. Throw <see cref="CrudConflictException"/> to veto.</summary>
    Task BeforeDeleteAsync(object id, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>After a delete.</summary>
    Task AfterDeleteAsync(object id, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>The current caller's tenant. Resolved per request by the host integration.</summary>
public interface ITenantContext
{
    /// <summary>The active tenant id (typed as configured in <c>UseMultiTenancy&lt;TKey&gt;</c>), or null if none.</summary>
    object? TenantId { get; }

    /// <summary>True for the host (super-admin) role, which may work without a tenant and see across tenants.</summary>
    bool IsHost { get; }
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
