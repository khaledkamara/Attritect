using System.Globalization;
using Attritect.Abstractions;
using Attritect.Core;
using Attritect.Permissions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Attritect.Permissions
{
    /// <summary>Settings, set in <c>UseDatabasePermissions&lt;TContext&gt;(o =&gt; ...)</c>.</summary>
    public class DatabasePermissionOptions
    {
        /// <summary>Also honor permission claims (as without this package), on top of the database roles. Default true.</summary>
        public virtual bool IncludeClaims { get; set; } = true;

        /// <summary>The claim type of permission claims. Default <c>permission</c> (like the HTTP API).</summary>
        public virtual string PermissionClaimType { get; set; } = "permission";

        /// <summary>Purge (permanent delete) needs <c>crud:{page}:purge</c> exactly, never a wildcard. Default true.</summary>
        public virtual bool PurgeNeedsExplicitPermission { get; set; } = true;
    }

    /// <summary>
    /// The permission check from the database: the caller's roles (<see cref="CrudUserRole"/> for their user id, in the
    /// active tenant or every tenant) give permission texts, plus the caller's permission claims. The same rules as
    /// claims: <c>crud:{page}:{action}</c>, <c>crud:{page}:*</c>, <c>crud:*</c>; purge and named rights (restricted
    /// fields, all rows) only by their exact text; the host is allowed everything; nobody signed in, nothing.
    /// Loaded once per request (scope), so changes apply to the next request. Every method is virtual.
    /// </summary>
    /// <typeparam name="TContext">The DbContext holding the role tables.</typeparam>
    public class DatabasePermissionProvider<TContext>(TContext db, ICrudUser user, ITenantContext tenant, DatabasePermissionOptions options)
        : ICrudPermissionProvider where TContext : DbContext
    {
        private HashSet<string>? _granted;

        /// <inheritdoc />
        public virtual async ValueTask<bool> IsAllowedAsync(string permission, CrudAction action, CancellationToken cancellationToken)
        {
            if (user.Id is null) return false;
            if (tenant.IsHost) return true;
            var granted = await GrantedAsync(cancellationToken).ConfigureAwait(false);
            return CandidateValues(permission, action).Any(granted.Contains);
        }

        /// <inheritdoc />
        public virtual async ValueTask<bool> IsAllowedAsync(string permission, string right, CancellationToken cancellationToken)
        {
            if (user.Id is null) return false;
            if (tenant.IsHost) return true;
            return (await GrantedAsync(cancellationToken).ConfigureAwait(false)).Contains($"crud:{permission}:{right}");
        }

        /// <summary>The texts that grant an action, most specific first.</summary>
        protected virtual IEnumerable<string> CandidateValues(string permission, CrudAction action)
        {
            yield return $"crud:{permission}:{action.ToString().ToLowerInvariant()}";
            if (action == CrudAction.Purge && options.PurgeNeedsExplicitPermission)
                yield break;
            yield return $"crud:{permission}:*";
            yield return "crud:*";
        }

        /// <summary>Everything the caller holds: database roles and (optionally) claims. Once per request.</summary>
        protected virtual async Task<HashSet<string>> GrantedAsync(CancellationToken cancellationToken)
        {
            if (_granted is not null) return _granted;
            var granted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (options.IncludeClaims) granted.UnionWith(user.ClaimValues(options.PermissionClaimType));
            granted.UnionWith(await LoadAsync(cancellationToken).ConfigureAwait(false));
            return _granted = granted;
        }

        /// <summary>The permission texts of the caller's roles that apply in the active tenant.</summary>
        protected virtual async Task<IReadOnlyList<string>> LoadAsync(CancellationToken cancellationToken)
        {
            var userId = user.Id!;
            var tenantText = tenant.TenantId is { } id ? Convert.ToString(id, CultureInfo.InvariantCulture) : null;
            return await db.Set<CrudUserRole>().AsNoTracking()
                .Where(r => r.UserId == userId && (r.Tenant == null || r.Tenant == "" || r.Tenant == tenantText))
                .Join(db.Set<CrudRolePermission>(), r => r.RoleId, p => p.RoleId, (r, p) => p.Permission)
                .Distinct()
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Registration helpers.</summary>
    public static class CrudPermissionsExtensions
    {
        /// <summary>Adds the role pages (Roles, Role permissions, User roles) to the engine. Call inside <c>AddCrudEngine(o =&gt; ...)</c>.</summary>
        public static CrudEngineOptions AddPermissionPages(this CrudEngineOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            return options.AddPagesFrom(typeof(CrudRole).Assembly);
        }

        /// <summary>
        /// Adds the role pages. With <paramref name="apiReadOnly"/> the HTTP API only reads them, for everyone including
        /// the host role: roles are then assigned by your own code (seed data, an invitation flow), and nobody can grant
        /// themselves a role through the API. Recommended when the host must not reach tenant data.
        /// </summary>
        public static CrudEngineOptions AddPermissionPages(this CrudEngineOptions options, bool apiReadOnly)
        {
            AddPermissionPages(options);
            return apiReadOnly ? options.MakeApiReadOnly(CrudPermissions.RolesPage, CrudPermissions.RolePermissionsPage, CrudPermissions.UserRolesPage) : options;
        }
    }
}

// Model-building extensions live in the EF Core namespace (standard convention).
namespace Microsoft.EntityFrameworkCore
{
    /// <summary>Maps the role tables into an app's DbContext.</summary>
    public static class CrudPermissionsModelBuilderExtensions
    {
        /// <summary>Maps the role tables. Call in <c>OnModelCreating</c> of the DbContext that holds them, then add a migration.</summary>
        public static ModelBuilder AddCrudPermissions(this ModelBuilder modelBuilder, string? schema = null)
        {
            ArgumentNullException.ThrowIfNull(modelBuilder);
            modelBuilder.Entity<CrudRole>(e =>
            {
                e.ToTable("CrudRoles", schema);
                e.Property(x => x.Name).HasMaxLength(100).IsRequired();
                e.Property(x => x.Description).HasMaxLength(500);
                e.HasIndex(x => x.Name).IsUnique();
            });
            modelBuilder.Entity<CrudRolePermission>(e =>
            {
                e.ToTable("CrudRolePermissions", schema);
                e.Property(x => x.Permission).HasMaxLength(200).IsRequired();
                e.HasOne(x => x.Role).WithMany(r => r.Permissions).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(x => new { x.RoleId, x.Permission }).IsUnique();
            });
            modelBuilder.Entity<CrudUserRole>(e =>
            {
                e.ToTable("CrudUserRoles", schema);
                e.Property(x => x.UserId).HasMaxLength(200).IsRequired();
                e.Property(x => x.Tenant).HasMaxLength(100);
                e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(x => new { x.UserId, x.RoleId, x.Tenant }).IsUnique();
            });
            return modelBuilder;
        }
    }
}

// Registration extensions live in the DI namespace (standard .NET convention).
namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>Registration of database permissions.</summary>
    public static class DatabasePermissionsServiceCollectionExtensions
    {
        /// <summary>
        /// Checks permissions with the role tables of <typeparamref name="TContext"/> (plus permission claims, unless
        /// turned off). Replaces any other permission check, whatever the order of calls. Also: <c>o.AddPermissionPages()</c>
        /// in <c>AddCrudEngine</c> and <c>modelBuilder.AddCrudPermissions()</c> in the DbContext.
        /// </summary>
        public static CrudEngineBuilder UseDatabasePermissions<TContext>(this CrudEngineBuilder builder, Action<DatabasePermissionOptions>? configure = null)
            where TContext : DbContext
        {
            ArgumentNullException.ThrowIfNull(builder);
            var options = new DatabasePermissionOptions();
            configure?.Invoke(options);
            builder.Services.AddSingleton(options);
            builder.Services.RemoveAll<ICrudPermissionProvider>();
            builder.Services.AddScoped<ICrudPermissionProvider, DatabasePermissionProvider<TContext>>();
            return builder;
        }
    }
}
