using Attritect.Abstractions;

namespace Attritect.Core.Security;

/// <summary>
/// Default tenant context outside a host integration: the ambient <see cref="CrudActing"/> identity (a job's tenant), else
/// no tenant and not host. The ASP.NET Core package replaces it with one resolved from the request.
/// </summary>
public class NoTenantContext : ITenantContext
{
    /// <inheritdoc />
    public virtual object? TenantId => CrudActing.Current?.TenantId;

    /// <inheritdoc />
    public virtual bool IsHost => CrudActing.Current?.IsHost ?? false;
}
