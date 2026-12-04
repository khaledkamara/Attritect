using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;

namespace Attritect.Permissions;

/// <summary>A role: a named set of permissions.</summary>
public class CrudRole
{
    /// <summary>Key.</summary>
    public int Id { get; set; }

    /// <summary>Unique name, e.g. <c>Accountant</c>.</summary>
    public string Name { get; set; } = "";

    /// <summary>What the role is for.</summary>
    public string? Description { get; set; }

    /// <summary>The role's permissions.</summary>
    public List<CrudRolePermission> Permissions { get; set; } = [];
}

/// <summary>One permission of a role, written like a permission claim: <c>crud:cities:view</c>, <c>crud:cities:*</c>, <c>crud:*</c>.</summary>
public class CrudRolePermission
{
    /// <summary>Key.</summary>
    public int Id { get; set; }

    /// <summary>The role.</summary>
    public int RoleId { get; set; }

    /// <summary>The role (navigation).</summary>
    public CrudRole? Role { get; set; }

    /// <summary>The permission text.</summary>
    public string Permission { get; set; } = "";
}

/// <summary>A user's role, in one tenant or (when <see cref="Tenant"/> is null) everywhere.</summary>
public class CrudUserRole
{
    /// <summary>Key.</summary>
    public int Id { get; set; }

    /// <summary>The user's id, as the app's sign-in gives it (<c>ICrudUser.Id</c>).</summary>
    public string UserId { get; set; } = "";

    /// <summary>The role.</summary>
    public int RoleId { get; set; }

    /// <summary>The role (navigation).</summary>
    public CrudRole? Role { get; set; }

    /// <summary>The tenant (its id as text) the role applies in; null means every tenant.</summary>
    public string? Tenant { get; set; }
}

// ------------------------------------------------------------------------------------------------ pages

/// <summary>
/// Roles. Read with <c>crud:permissions:view</c>; with multi-tenancy only the host changes them (roles apply across
/// tenants), otherwise whoever has <c>crud:permissions:*</c>.
/// </summary>
[CrudPage(CrudPermissions.RolesPage, Entity = typeof(CrudRole), Title = "Roles", ItemTitle = "Role", Group = "Security", DefaultSort = "Name",
    LookupText = "Name", Permission = CrudPermissions.Management, Tenancy = TenantScope.Shared)]
[RowAction("permissions", Label = "Permissions", Navigate = "/admin/permissions/{id}")]
public class CrudRoleModel
{
    /// <summary>Key.</summary>
    public int Id { get; set; }

    /// <summary>Unique name.</summary>
    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(100), Unique]
    public string Name { get; set; } = "";

    /// <summary>What the role is for.</summary>
    [Grid, Field(Type = FieldType.TextArea), SafeText(500)]
    public string? Description { get; set; }
}

/// <summary>A role's permissions (child page of roles).</summary>
[CrudPage(CrudPermissions.RolePermissionsPage, Entity = typeof(CrudRolePermission), Title = "Role permissions", ItemTitle = "Permission",
    DefaultSort = "Permission", Permission = CrudPermissions.Management, Tenancy = TenantScope.Shared)]
public class CrudRolePermissionModel
{
    /// <summary>Key.</summary>
    public int Id { get; set; }

    /// <summary>The role.</summary>
    [Parent(typeof(CrudRoleModel)), Field]
    public int RoleId { get; set; }

    /// <summary><c>crud:{page}:{action}</c>, <c>crud:{page}:*</c>, <c>crud:*</c> or a named right such as <c>crud:cities:population:view</c>.</summary>
    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(200)]
    [RegularExpression(@"^crud:[A-Za-z0-9_\-]+(:[A-Za-z0-9_\-]+)*(:\*)?$|^crud:\*$", ErrorMessage = "Write it like crud:cities:view, crud:cities:* or crud:*.")]
    public string Permission { get; set; } = "";
}

/// <summary>Who has which role (in which tenant).</summary>
[CrudPage(CrudPermissions.UserRolesPage, Entity = typeof(CrudUserRole), Title = "User roles", ItemTitle = "User role", Group = "Security",
    DefaultSort = "UserId", Permission = CrudPermissions.Management, Tenancy = TenantScope.Shared)]
public class CrudUserRoleModel
{
    /// <summary>Key.</summary>
    public int Id { get; set; }

    /// <summary>The user's id.</summary>
    [Grid(Sortable = true), Search(Op.Contains), Field(Label = "User"), Required, SafeText(200)]
    public string UserId { get; set; } = "";

    /// <summary>The role.</summary>
    [Lookup(typeof(CrudRoleModel)), Search(Op.Eq), Field(Label = "Role"), Required]
    public int RoleId { get; set; }

    /// <summary>The role's name (Role.Name).</summary>
    [Grid(Title = "Role", Sortable = true)]
    public string? RoleName { get; set; }

    /// <summary>The tenant it applies in; empty for every tenant.</summary>
    [Grid, Search(Op.Eq), Field(Label = "Tenant"), SafeText(100)]
    public string? Tenant { get; set; }
}
