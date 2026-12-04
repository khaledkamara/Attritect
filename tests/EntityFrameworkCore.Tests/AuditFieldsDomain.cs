using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;
using Attritect.Contracts;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>The signed-in user for tests (singleton, changeable).</summary>
public sealed class TestUser : ICrudUser
{
    public string? Id { get; set; } = "u1";

    public Dictionary<string, List<string>> Claims { get; } = new(StringComparer.Ordinal);

    public IReadOnlyList<string> ClaimValues(string claimType) => Claims.TryGetValue(claimType, out var values) ? values : [];
}

/// <summary>Allows every page action and named right except the ones a test denies.</summary>
public sealed class TestPermissions : ICrudPermissionProvider
{
    public HashSet<string> DeniedRights { get; } = new(StringComparer.Ordinal);

    /// <summary>Denied page actions, e.g. "regions:create".</summary>
    public HashSet<string> DeniedActions { get; } = new(StringComparer.Ordinal);

    public ValueTask<bool> IsAllowedAsync(string permission, CrudAction action, CancellationToken cancellationToken) =>
        ValueTask.FromResult(!DeniedActions.Contains($"{permission}:{action.ToString().ToLowerInvariant()}"));

    public ValueTask<bool> IsAllowedAsync(string permission, string right, CancellationToken cancellationToken) =>
        ValueTask.FromResult(!DeniedRights.Contains($"{permission}:{right}"));
}

/// <summary>Full audit through the Contracts interface (user as text).</summary>
public class Supplier : IFullAudited
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<Shipment> Shipments { get; set; } = [];
    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedAt { get; set; }
    public string? ModifiedBy { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
}

[CrudPage("suppliers", Entity = typeof(Supplier))]
public class SupplierModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Name { get; set; } = "";

    [Grid]
    public string? CreatedBy { get; set; }
}

/// <summary>Soft-deleted children with no page: the interceptor and the EF filter still apply.</summary>
public class Shipment : ISoftDelete
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public string Code { get; set; } = "";
    public bool IsDeleted { get; set; }
}

/// <summary>Creation audit with a numeric user key (a foreign key to users).</summary>
public class Contract : ICreationAudited<int?>
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int? CreatedBy { get; set; }
}
