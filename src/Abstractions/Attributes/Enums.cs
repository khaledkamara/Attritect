namespace Attritect.Abstractions;

/// <summary>Search operators.</summary>
public enum Op
{
    /// <summary>Equals.</summary>
    Eq,
    /// <summary>Not equal.</summary>
    NotEq,
    /// <summary>String contains (SQL LIKE '%x%').</summary>
    Contains,
    /// <summary>String starts with (SQL LIKE 'x%').</summary>
    StartsWith,
    /// <summary>Greater than.</summary>
    Gt,
    /// <summary>Greater than or equal.</summary>
    Gte,
    /// <summary>Less than.</summary>
    Lt,
    /// <summary>Less than or equal.</summary>
    Lte,
    /// <summary>Inclusive range using <c>.from</c> and/or <c>.to</c>.</summary>
    Between,
    /// <summary>One of several comma-separated values.</summary>
    In,
    /// <summary>Is null (<c>true</c>) or is not null (<c>false</c>).</summary>
    IsNull,
}

/// <summary>How a page relates to tenants (requires <c>UseMultiTenancy</c>).</summary>
public enum TenantScope
{
    /// <summary>Tenant-owned if the entity has the tenant property (default <c>TenantId</c>), otherwise not scoped.</summary>
    Auto,
    /// <summary>Always tenant-owned. Startup fails if the entity has no tenant property.</summary>
    Tenant,
    /// <summary>Global data: everyone reads, only the host role writes.</summary>
    Shared,
    /// <summary>
    /// Shared rows (tenant = null, written by the host) plus each tenant's own rows. Tenants see both and
    /// edit only their own. Needs a nullable tenant property.
    /// </summary>
    SharedWithTenantRows,
}

/// <summary>Case handling for text comparisons.</summary>
public enum TextCase
{
    /// <summary>Use the engine-wide setting (which by default follows the database collation).</summary>
    Default,
    /// <summary>Follow the database collation for this property, even if the engine-wide setting ignores case.</summary>
    Sensitive,
    /// <summary>Ignore case for this property (compares lower-cased values; prevents index use).</summary>
    Insensitive,
}

/// <summary>How text is normalized before it's compared in a search, so different spellings of a word match.</summary>
public enum TextNormalization
{
    /// <summary>Use the engine-wide setting (<c>TextNormalization</c> option; none unless set).</summary>
    Default,
    /// <summary>Compare text as stored.</summary>
    None,
    /// <summary>
    /// Arabic: the alef forms (أ إ آ ٱ) match ا, ة matches ه, ى matches ي, and diacritics (tashkeel) and tatweel are ignored.
    /// Runs in SQL on the column (prevents index use for that comparison).
    /// </summary>
    Arabic,
}

/// <summary>Form input types.</summary>
public enum FieldType
{
    /// <summary>Chosen from the property type.</summary>
    Auto,
    /// <summary>Single-line text.</summary>
    Text,
    /// <summary>Multi-line text.</summary>
    TextArea,
    /// <summary>Number.</summary>
    Number,
    /// <summary>Date.</summary>
    Date,
    /// <summary>Date and time.</summary>
    DateTime,
    /// <summary>Checkbox.</summary>
    Checkbox,
    /// <summary>Select / dropdown.</summary>
    Select,
    /// <summary>Hidden.</summary>
    Hidden,
}

/// <summary>Actions that permissions are checked for.</summary>
public enum CrudAction
{
    /// <summary>List, get, schema.</summary>
    View,
    /// <summary>Create.</summary>
    Create,
    /// <summary>Update.</summary>
    Update,
    /// <summary>Delete.</summary>
    Delete,
    /// <summary>See and restore soft-deleted rows.</summary>
    Restore,
    /// <summary>Permanently delete soft-deleted rows.</summary>
    Purge,
}

/// <summary>What deleting a row does.</summary>
public enum DeleteMode
{
    /// <summary>
    /// Soft when the entity has the soft-delete flag (default <c>bool IsDeleted</c>), hard otherwise. The app-wide
    /// default (<c>CrudEngineOptions.DefaultDeleteMode</c>) decides pages left on Auto.
    /// </summary>
    Auto,
    /// <summary>The row is removed from the database.</summary>
    Hard,
    /// <summary>The row is marked deleted (flag, plus <c>DeletedAt</c> if present), hidden everywhere, and can be restored or purged. Startup fails if the entity has no flag.</summary>
    Soft,
}
