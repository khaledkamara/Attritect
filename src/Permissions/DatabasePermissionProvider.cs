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

        /// <summary>
        /// Ignore role assignments that have no tenant (they apply in every tenant). Default false. Set it where a
        /// person can hold different roles in different tenants and works in one at a time: only the roles assigned
        /// to the active tenant then count, and a caller with no active tenant gets no database roles. Combine it
        /// with <see cref="IncludeClaims"/> = false when claims carry permissions too.
        /// </summary>
        public virtual bool IgnoreTenantlessRoles { get; set; }

        /// <summary>The claim type of permission claims. Default <c>permission</c> (like the HTTP API).</summary>
        public virtual string PermissionClaimType { get; set; } = "permission";

        /// <summary>
        /// The longest a provider keeps a caller's loaded permissions before reading them again, even without a change
        /// signal: covers roles changed directly in the database or on another server. Default 1 minute.
        /// </summary>
        public virtual TimeSpan MaxCacheAge { get; set; } = TimeSpan.FromMinutes(1);

        /// <summary>Purge (permanent delete) needs <c>crud:{page}:purge</c> exactly, never a wildcard. Default true.</summary>
        public virtual bool PurgeNeedsExplicitPermission { get; set; } = true;
    }

    /// <summary>
    /// Signals that roles or role assignments changed, so every permission provider reads them again on its next
    /// check (a Blazor circuit keeps one provider for hours). Saves through the role pages signal it automatically;
    /// call <see cref="Notify"/> after changing the role tables from your own code. Other servers catch up within
    /// <see cref="DatabasePermissionOptions.MaxCacheAge"/>.
    /// </summary>
    public static class CrudPermissionChanges
    {
        private static long _version;

        /// <summary>Changes so far in this process.</summary>
        public static long Version => Interlocked.Read(ref _version);

        /// <summary>Roles or assignments changed: cached permissions are stale.</summary>
        public static void Notify() => Interlocked.Increment(ref _version);
    }

    /// <summary>Signals <see cref="CrudPermissionChanges"/> after any change on the role pages (found automatically).</summary>
    public class CrudPermissionPagesChangedHandler :
        ICrudEventHandler<ICreated>, ICrudEventHandler<IUpdated>, ICrudEventHandler<IDeleted>, ICrudEventHandler<IRestored>, ICrudEventHandler<IPurged>
    {
        /// <summary>The role pages.</summary>
        protected virtual bool IsRolePage(string page) =>
            page is CrudPermissions.RolesPage or CrudPermissions.RolePermissionsPage or CrudPermissions.UserRolesPage;

        /// <summary>Signals a change when the event is on a role page.</summary>
        protected virtual Task OnChangedAsync(IPageEvent e)
        {
            ArgumentNullException.ThrowIfNull(e);
            if (IsRolePage(e.Page)) CrudPermissionChanges.Notify();
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public virtual Task HandleAsync(ICreated e, CancellationToken cancellationToken) => OnChangedAsync(e);

        /// <inheritdoc />
        public virtual Task HandleAsync(IUpdated e, CancellationToken cancellationToken) => OnChangedAsync(e);

        /// <inheritdoc />
        public virtual Task HandleAsync(IDeleted e, CancellationToken cancellationToken) => OnChangedAsync(e);

        /// <inheritdoc />
        public virtual Task HandleAsync(IRestored e, CancellationToken cancellationToken) => OnChangedAsync(e);

        /// <inheritdoc />
        public virtual Task HandleAsync(IPurged e, CancellationToken cancellationToken) => OnChangedAsync(e);
    }

    /// <summary>
    /// The permission check from the database: the caller's roles (<see cref="CrudUserRole"/> for their user id, in the
    /// active tenant or every tenant) give permission texts, plus the caller's permission claims. The same rules as
    /// claims: <c>crud:{page}:{action}</c>, <c>crud:{page}:*</c>, <c>crud:*</c>; purge and named rights (restricted
    /// fields, all rows) only by their exact text; the host is allowed everything; nobody signed in, nothing.
    /// Loaded once and kept until <see cref="CrudPermissionChanges"/> signals a change or
    /// <see cref="DatabasePermissionOptions.MaxCacheAge"/> passes, so long-lived scopes (Blazor circuits) stay current.
    /// Every method is virtual.
    /// </summary>
    /// <typeparam name="TContext">The DbContext holding the role tables.</typeparam>
    public class DatabasePermissionProvider<TContext>(TContext db, ICrudUser user, ITenantContext tenant, DatabasePermissionOptions options)
        : ICrudPermissionProvider where TContext : DbContext
    {
        private HashSet<string>? _granted;
        private long _grantedVersion;
        private DateTimeOffset _grantedAt;

        /// <summary>The current time (for <see cref="DatabasePermissionOptions.MaxCacheAge"/>).</summary>
        protected virtual DateTimeOffset Now => TimeProvider.System.GetUtcNow();

        /// <summary>True while the loaded permissions can still be used.</summary>
        protected virtual bool IsFresh() =>
            _granted is not null && _grantedVersion == CrudPermissionChanges.Version && Now - _grantedAt < options.MaxCacheAge;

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

        /// <summary>Everything the caller holds: database roles and (optionally) claims. Kept while <see cref="IsFresh"/>.</summary>
        protected virtual async Task<HashSet<string>> GrantedAsync(CancellationToken cancellationToken)
        {
            if (IsFresh()) return _granted!;
            var version = CrudPermissionChanges.Version;   // read first: a change during the load triggers a reload
            var granted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (options.IncludeClaims) granted.UnionWith(user.ClaimValues(options.PermissionClaimType));
            granted.UnionWith(await LoadAsync(cancellationToken).ConfigureAwait(false));
            _grantedVersion = version;
            _grantedAt = Now;
            return _granted = granted;
        }

        /// <summary>
        /// Narrows the caller's role assignments (already limited to the user and the active tenant) before their
        /// permissions are read. Override it to keep only the role the person is acting in, for example the one
        /// they chose at sign-in. The default keeps all of them.
        /// </summary>
        protected virtual IQueryable<CrudUserRole> NarrowRoles(IQueryable<CrudUserRole> assignments) => assignments;

        /// <summary>The permission texts of the caller's roles that apply in the active tenant.</summary>
        protected virtual async Task<IReadOnlyList<string>> LoadAsync(CancellationToken cancellationToken)
        {
            var userId = user.Id!;
            var tenantText = tenant.TenantId is { } id ? Convert.ToString(id, CultureInfo.InvariantCulture) : null;
            var assignments = db.Set<CrudUserRole>().AsNoTracking().Where(r => r.UserId == userId);
            if (options.IgnoreTenantlessRoles)
            {
                if (tenantText is null) return [];
                assignments = assignments.Where(r => r.Tenant == tenantText);
            }
            else
            {
                assignments = assignments.Where(r => r.Tenant == null || r.Tenant == "" || r.Tenant == tenantText);
            }

            return await NarrowRoles(assignments)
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
