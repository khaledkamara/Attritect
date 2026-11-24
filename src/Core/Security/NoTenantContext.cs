using ArchitectureEngine.Abstractions;

namespace ArchitectureEngine.Core.Security;

/// <summary>
/// Default tenant context outside a host integration: no tenant, not host. The ASP.NET Core package
/// replaces it with one resolved from the request.
/// </summary>
public class NoTenantContext : ITenantContext
{
    /// <inheritdoc />
    public virtual object? TenantId => null;

    /// <inheritdoc />
    public virtual bool IsHost => false;
}
