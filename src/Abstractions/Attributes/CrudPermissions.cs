namespace ArchitectureEngine.Abstractions;

/// <summary>Well-known permission prefixes.</summary>
public static class CrudPermissions
{
    /// <summary>
    /// Managing roles and permissions (the role pages and the permission catalog): <c>crud:permissions:view</c>,
    /// <c>crud:permissions:*</c>. Whoever has it can grant any permission, so give it to administrators only.
    /// </summary>
    public const string Management = "permissions";
}
