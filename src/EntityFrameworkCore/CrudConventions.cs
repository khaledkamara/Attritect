using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Attritect.Abstractions;
using Attritect.Core;
using Attritect.Core.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore;

/// <summary>Names used by the EF Core integration.</summary>
public static class CrudConventions
{
    /// <summary>The named query filter that hides soft-deleted rows. Switch it off with <c>IgnoreQueryFilters(["SoftDelete"])</c>.</summary>
    public const string SoftDeleteFilter = "SoftDelete";
}

/// <summary>Marks entities for a real delete, so the interceptor doesn't turn it into a soft delete.</summary>
public static class CrudHardDelete
{
    private static readonly ConditionalWeakTable<object, object> Marked = [];

    /// <summary>Marks <paramref name="entity"/>: its next delete removes the row.</summary>
    public static void Mark(object entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        Marked.AddOrUpdate(entity, entity);
    }

    /// <summary>True (and clears the mark) when <paramref name="entity"/> was marked.</summary>
    public static bool Take(object entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return Marked.Remove(entity);
    }
}

/// <summary>
/// Fills the engine-managed fields on every <c>SaveChanges</c> of the context (engine writes and the app's own):
/// created at/by on insert; modified at/by on update (created values can't change); and on delete of a soft-delete
/// entity, sets the flag and deleted at/by instead of removing the row (unless the row was marked with
/// <c>HardRemove</c>, or its page deletes hard). Restoring (flag back to false) clears deleted at/by.
/// Singleton; every method is virtual.
/// </summary>
public class CrudSaveChangesInterceptor(AuditFieldResolver fields, ICrudUser user, TimeProvider time, CrudEngineOptions options, PageRegistry registry)
    : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context) Stamp(context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is { } context) Stamp(context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>Stamps every added, modified and deleted entity of <paramref name="context"/>.</summary>
    public virtual void Stamp(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var now = time.GetUtcNow();
        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            var f = fields.Resolve(entry.Entity.GetType());
            if (!f.Any) continue;

            switch (entry.State)
            {
                case EntityState.Added:
                    SetIfEmpty(entry, f[AuditField.CreatedAt], now);
                    SetUserIfEmpty(entry, f[AuditField.CreatedBy]);
                    break;

                case EntityState.Modified:
                    KeepOriginal(entry, f[AuditField.CreatedAt]);
                    KeepOriginal(entry, f[AuditField.CreatedBy]);
                    if (f[AuditField.IsDeleted] is { } flag && entry.Property(flag.Name).IsModified)
                        StampDeleted(entry, f, (bool)entry.Property(flag.Name).CurrentValue!, now);
                    else
                    {
                        Set(entry, f[AuditField.ModifiedAt], now);
                        SetUser(entry, f[AuditField.ModifiedBy]);
                    }

                    break;

                case EntityState.Deleted when f[AuditField.IsDeleted] is { } softFlag && !CrudHardDelete.Take(entry.Entity) && IsSoft(entry.Entity.GetType()):
                    entry.State = EntityState.Modified;
                    KeepOriginal(entry, f[AuditField.CreatedAt]);
                    KeepOriginal(entry, f[AuditField.CreatedBy]);
                    entry.Property(softFlag.Name).CurrentValue = true;
                    StampDeleted(entry, f, deleted: true, now);
                    break;
            }
        }
    }

    /// <summary>
    /// True when deletes of this entity type are soft: its pages say so (Auto/Soft with a flag), or, for entities
    /// without a page, the app-wide default isn't Hard.
    /// </summary>
    protected virtual bool IsSoft(Type entityType)
    {
        var pages = registry.Pages.Where(p => p.EntityType == entityType).ToList();
        return pages.Count == 0 ? options.DefaultDeleteMode != DeleteMode.Hard : pages.All(p => p.IsSoftDelete);
    }

    /// <summary>Sets or clears deleted at/by.</summary>
    protected virtual void StampDeleted(EntityEntry entry, EntityAuditFields f, bool deleted, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(f);
        if (f[AuditField.DeletedAt] is { } at) entry.Property(at.Name).CurrentValue = deleted ? TimeValue(at.PropertyType, now) : null;
        if (f[AuditField.DeletedBy] is { } by) entry.Property(by.Name).CurrentValue = deleted ? fields.ConvertUser(user.Id, by.PropertyType) : null;
    }

    private void Set(EntityEntry entry, System.Reflection.PropertyInfo? property, DateTimeOffset now)
    {
        if (property is not null) entry.Property(property.Name).CurrentValue = TimeValue(property.PropertyType, now);
    }

    private void SetIfEmpty(EntityEntry entry, System.Reflection.PropertyInfo? property, DateTimeOffset now)
    {
        if (property is null) return;
        var current = entry.Property(property.Name).CurrentValue;
        if (current is null || current is DateTime { Ticks: 0 } || current is DateTimeOffset { Ticks: 0 })
            entry.Property(property.Name).CurrentValue = TimeValue(property.PropertyType, now);
    }

    private void SetUser(EntityEntry entry, System.Reflection.PropertyInfo? property)
    {
        if (property is not null) entry.Property(property.Name).CurrentValue = fields.ConvertUser(user.Id, property.PropertyType);
    }

    private void SetUserIfEmpty(EntityEntry entry, System.Reflection.PropertyInfo? property)
    {
        if (property is not null && entry.Property(property.Name).CurrentValue is null) SetUser(entry, property);
    }

    private static void KeepOriginal(EntityEntry entry, System.Reflection.PropertyInfo? property)
    {
        if (property is null) return;
        var p = entry.Property(property.Name);
        p.CurrentValue = p.OriginalValue;
        p.IsModified = false;
    }

    private static object TimeValue(Type type, DateTimeOffset now) =>
        (Nullable.GetUnderlyingType(type) ?? type) == typeof(DateTimeOffset) ? (object)now : now.UtcDateTime;
}

/// <summary>Model conventions for the engine-managed fields.</summary>
public static class CrudModelConventions
{
    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime> UtcDateTime =
        new(v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime?, DateTime?> UtcNullableDateTime =
        new(v => v.HasValue && v.Value.Kind == DateTimeKind.Local ? v.Value.ToUniversalTime() : v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    /// <summary>
    /// Call at the end of <c>OnModelCreating</c>. For each entity with engine-managed fields (Contracts interfaces,
    /// mapped interfaces or names): adds the named query filter <c>"SoftDelete"</c> on the flag (your own queries,
    /// navigations and counts then hide deleted rows), makes unique indexes ignore deleted rows, and gives the
    /// "by" text columns a length. The engine's own queries switch the filter off and apply the row state themselves.
    /// </summary>
    public static ModelBuilder Apply(ModelBuilder modelBuilder, DbContext context)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentNullException.ThrowIfNull(context);
        var app = context.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()?.ApplicationServiceProvider;
        var resolver = app?.GetService<AuditFieldResolver>() ?? new CrudEngineOptions().AuditFields;
        var registry = app?.GetService<PageRegistry>();
        var sql = context.GetService<ISqlGenerationHelper>();
        var postgres = context.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => t.BaseType is null && !t.IsOwned() && t.GetViewName() is null).ToList())
        {
            var f = resolver.Resolve(entityType.ClrType);
            if (!f.Any) continue;
            // Change only what's needed, through the mutable model: modelBuilder.Entity(type) would promote a type EF
            // found by convention (e.g. ASP.NET Identity's IdentityPasskeyData) to an explicit entity that needs a key.

            // Audit times are written in UTC; most databases hand DateTime back without a kind, so mark them UTC again
            // (the API then sends "...Z" and UIs can show the reader's local time).
            foreach (var at in new[] { f[AuditField.CreatedAt], f[AuditField.ModifiedAt], f[AuditField.DeletedAt] })
            {
                if (at is null || entityType.FindProperty(at.Name) is not { } p || p.GetValueConverter() is not null) continue;
                if (at.PropertyType == typeof(DateTime)) p.SetValueConverter(UtcDateTime);
                else if (at.PropertyType == typeof(DateTime?)) p.SetValueConverter(UtcNullableDateTime);
            }

            foreach (var by in new[] { f[AuditField.CreatedBy], f[AuditField.ModifiedBy], f[AuditField.DeletedBy] })
                if (by?.PropertyType == typeof(string) && entityType.FindProperty(by.Name) is { } p && p.GetMaxLength() is null)
                    p.SetMaxLength(200);

            if (f[AuditField.IsDeleted] is not { } flag) continue;
            var pages = registry?.Pages.Where(pg => pg.EntityType == entityType.ClrType).ToList() ?? [];
            if (pages.Count > 0 && !pages.All(pg => pg.IsSoftDelete)) continue;   // its page deletes hard

            var e = Expression.Parameter(entityType.ClrType, "e");
            entityType.SetQueryFilter(CrudConventions.SoftDeleteFilter, Expression.Lambda(Expression.Not(Expression.Property(e, flag)), e));

            var column = sql.DelimitIdentifier(entityType.FindProperty(flag.Name)?.GetColumnName() ?? flag.Name);
            var active = postgres ? $"{column} = false" : $"{column} = 0";
            foreach (var index in entityType.GetIndexes().Where(i => i.IsUnique && i.Properties.All(p => p.Name != flag.Name)).ToList())
            {
                var existing = index.GetFilter();
                if (existing?.Contains(column, StringComparison.Ordinal) == true) continue;
                ((IMutableIndex)index).SetFilter(existing is null ? active : $"({existing}) AND {active}");
            }
        }

        return modelBuilder;
    }
}
