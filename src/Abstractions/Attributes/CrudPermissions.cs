namespace Attritect.Abstractions;

/// <summary>Well-known permission prefixes.</summary>
public static class CrudPermissions
{
    /// <summary>
    /// Managing roles and permissions (the role pages and the permission catalog): <c>crud:permissions:view</c>,
    /// <c>crud:permissions:*</c>. Whoever has it can grant any permission, so give it to administrators only.
    /// </summary>
    public const string Management = "permissions";

    /// <summary>Page id of the Roles page (package Attritect.Permissions).</summary>
    public const string RolesPage = "crud-roles";

    /// <summary>Page id of the Role permissions page (package Attritect.Permissions).</summary>
    public const string RolePermissionsPage = "crud-role-permissions";

    /// <summary>Page id of the User roles page (package Attritect.Permissions).</summary>
    public const string UserRolesPage = "crud-user-roles";
}
