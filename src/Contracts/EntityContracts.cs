namespace ArchitectureEngine.Contracts;

/// <summary>
/// The entity is soft-deleted: deleting sets <see cref="IsDeleted"/> instead of removing the row, and deleted rows
/// are hidden everywhere (engine pages, and EF queries when the model calls <c>ApplyCrudConventions</c>).
/// </summary>
public interface ISoftDelete
{
    /// <summary>True once the row is deleted. Managed by the engine; not a form field.</summary>
    bool IsDeleted { get; set; }
}

/// <summary>When and by whom the row was created. Filled automatically on insert.</summary>
/// <typeparam name="TUserKey">The user id type: <c>string?</c>, or a nullable key such as <c>Guid?</c> / <c>int?</c> for a foreign key to users.</typeparam>
public interface ICreationAudited<TUserKey>
{
    /// <summary>Creation time (UTC).</summary>
    DateTime CreatedAt { get; set; }

    /// <summary>The user who created the row, or null (no signed-in user).</summary>
    TUserKey CreatedBy { get; set; }
}

/// <summary>When and by whom the row was last changed. Filled automatically on update.</summary>
/// <typeparam name="TUserKey">The user id type (nullable).</typeparam>
public interface IModificationAudited<TUserKey>
{
    /// <summary>Last change time (UTC), or null if never changed.</summary>
    DateTime? ModifiedAt { get; set; }

    /// <summary>The user who last changed the row, or null.</summary>
    TUserKey ModifiedBy { get; set; }
}

/// <summary>A soft-deleted row also records when and by whom it was deleted. Cleared again on restore.</summary>
/// <typeparam name="TUserKey">The user id type (nullable).</typeparam>
public interface IDeletionAudited<TUserKey> : ISoftDelete
{
    /// <summary>Deletion time (UTC), or null while the row is active.</summary>
    DateTime? DeletedAt { get; set; }

    /// <summary>The user who deleted the row, or null.</summary>
    TUserKey DeletedBy { get; set; }
}

/// <summary>Creation, modification and deletion audit, with soft delete.</summary>
/// <typeparam name="TUserKey">The user id type (nullable), e.g. <c>Guid?</c>.</typeparam>
public interface IFullAudited<TUserKey> : ICreationAudited<TUserKey>, IModificationAudited<TUserKey>, IDeletionAudited<TUserKey>;

/// <summary>Creation audit with the user as text (any identity system).</summary>
public interface ICreationAudited : ICreationAudited<string?>;

/// <summary>Modification audit with the user as text.</summary>
public interface IModificationAudited : IModificationAudited<string?>;

/// <summary>Deletion audit (and soft delete) with the user as text.</summary>
public interface IDeletionAudited : IDeletionAudited<string?>;

/// <summary>Full audit (and soft delete) with the user as text.</summary>
public interface IFullAudited : IFullAudited<string?>, ICreationAudited, IModificationAudited, IDeletionAudited;
