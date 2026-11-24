using ArchitectureEngine.EntityFrameworkCore;

// Model and DbContext extensions live in the EF Core namespace (standard convention), so no extra using is needed.
namespace Microsoft.EntityFrameworkCore;

/// <summary>EF Core helpers for soft delete and audit fields.</summary>
public static class CrudDbContextExtensions
{
    /// <summary>
    /// Call at the end of <c>OnModelCreating</c>: <c>modelBuilder.ApplyCrudConventions(this)</c>. Adds the named
    /// <c>"SoftDelete"</c> query filter to soft-delete entities, makes their unique indexes ignore deleted rows,
    /// and sizes the "by" columns.
    /// </summary>
    public static ModelBuilder ApplyCrudConventions(this ModelBuilder modelBuilder, DbContext context) =>
        CrudModelConventions.Apply(modelBuilder, context);

    /// <summary>Deletes the row for real, even if it's a soft-delete entity (the save interceptor leaves it alone).</summary>
    public static void HardRemove<TEntity>(this DbContext context, TEntity entity) where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(entity);
        CrudHardDelete.Mark(entity);
        context.Remove(entity);
    }
}
