---
title: Security and multi-tenancy
parent: Guide
nav_order: 6
faq:
  - q: "How do permissions work in Attritect?"
    a: "Deny by default. A permission is a claim such as crud:cities:view, create, update or delete, and wildcards like crud:cities:* or crud:* grant every action except purge. Anonymous callers get 401 and callers without the claim get 403."
  - q: "What are the tenancy modes?"
    a: "Auto, Tenant, Shared and SharedWithTenantRows, set per page with the Tenancy property of [CrudPage]. With a tenant page, each caller sees only their own tenant's rows."
  - q: "What is the host role?"
    a: "A role set with AddHttpApi(o => o.HostRole = \"admin\") that is allowed everything, including purge, across tenants. Give it to platform administrators only."
  - q: "Can I keep roles and permissions in my own database?"
    a: "Yes. The optional Attritect.Permissions package stores roles and permissions in your database and adds pages to manage them. Permission claims still count."
  - q: "Can a page be read-only over the API?"
    a: "Yes. Set ApiReadOnly = true and create, update, delete, restore and purge over HTTP answer 403 for everyone, the host role included. Your own code can still write the page."
---
# Security and multi-tenancy

Isolation and permissions are enforced **by the engine** on every read and write, not left to each page.

## Permissions

With `AddHttpApi()`, permissions come from the signed-in user's claims (type `permission`, configurable with
`PermissionClaimType`). **Deny by default**: anonymous callers get 401, callers without the claim 403.

| Claim | Grants |
|---|---|
| `crud:cities:view` | List, get, schema, lookups of `cities` |
| `crud:cities:create` / `update` / `delete` | That action |
| `crud:cities:restore` | See and restore soft-deleted rows |
| `crud:cities:purge` | Delete soft-deleted rows for good: **only this exact claim**, never a wildcard |
| `crud:cities:*` | Every action of `cities` except purge |
| `crud:*` | Every action of every page except purge |
| `crud:cities:{name}:view` / `:edit` | A `[Restricted]` field: **only this exact claim** (below) |
| `crud:cities:all` | Skip the page's row rules: **only this exact claim** (below) |

`CrudPages.City.Claims.View` etc. hold these strings. The schema's `permissions` tells UIs which buttons to show.

**The host role** (`AddHttpApi(o => o.HostRole = "admin")`) may do everything, including purge, across tenants.

**One menu for the host, another for the tenants.** `GET /api/crud/pages` (the menu behind `CrudNav` in Attritect Pro)
lists every page the caller may view, and each entry has a `tenancy` (`None`, `Tenant`, `Shared` or
`SharedWithTenantRows`). The host may open tenant pages without a tenant (it reads across tenants), so by default its
menu lists them. If your platform staff must not work with tenant data, set `AddHttpApi(o => o.SplitMenuByTenant = true)`:
a caller with no active tenant (the host) then gets only the pages that don't belong to tenants (`Shared` and
untenanted), while a caller inside a tenant, including the host after choosing one, gets every page their permissions
allow. For another rule, override `CrudPagesController.IsInMenu`. The option changes the menu only; it doesn't change
what the host may call.

### Phones: sign in once (`Attritect.SignIn`)

A phone app can't use the cookies of a web app. This package gives it a short access token (a JWT, 15 minutes) and a
refresh token that gets the next one, so a person signs in once and stays signed in while they use the app.

```csharp
// DbContext.OnModelCreating
modelBuilder.AddCrudSignIn();                  // CrudSignIns: one row per signed-in device (add a migration)

// Program.cs, after AddIdentity or AddIdentityCore<AppUser>()....AddSignInManager()
builder.Services.AddCrudSignIn<AppDbContext, IdentitySignInUsers<AppUser>>(o => o.Key = builder.Configuration["SignIn:Key"]!);
app.MapCrudSignIn();                           // POST api/auth/sign-in, /refresh, /sign-out
```

Keep the key (32 characters or more) in user secrets or the server's settings, never in the repository.

- `sign-in` reads `{ "userName", "password", "code" }`; it and `refresh` (`{ "refreshToken" }`) answer
  `{ "accessToken", "expiresIn", "refreshToken" }`. Send the access token as `Authorization: Bearer ...`. With an
  authenticator app, an answer 401 with `"code": "codeRequired"` asks for the code.
- **The refresh token changes at every use.** If a copy is used as well, the session ends for both and a warning is logged.
  An answer lost on a bad connection doesn't sign anyone out. The database holds only hashes.
- Roles, permissions and tenants are read again at every refresh. A new password or a user locked for more than a day
  ends their sessions at the next refresh. `ISignInService.EndAllAsync(userId)` ends them yourself, such as for a lost
  phone. An access token already given works until it ends, 15 minutes at most (`AccessLifetime`).
- Users in your own table: implement `ISignInUsers` (two methods). Count wrong passwords there, as Identity does.
- Cookie sign-in keeps working next to it: only requests with a bearer token use the token.
- Add `.RequireRateLimiting("...")` to `MapCrudSignIn()` against password guessing across many users.

### Roles in the database (`Attritect.Permissions`)

Keep roles in your own database and manage them from screens instead of issuing claims:

```csharp
// DbContext.OnModelCreating
modelBuilder.AddCrudPermissions();             // CrudRoles, CrudRolePermissions, CrudUserRoles (add a migration)

// Program.cs
builder.Services.AddCrudEngine(o => o.AddPagesFrom(...).AddPermissionPages())   // Roles, Role permissions, User roles
    .UseEntityFrameworkCore<AppDbContext>()
    .AddHttpApi(o => o.HostRole = "admin")
    .UseDatabasePermissions<AppDbContext>();   // database roles + permission claims
```

- A role holds permission texts written exactly like the claims above (`crud:cities:*`, `crud:cities:population:view`).
  A user role links a user id (`ICrudUser.Id`) to a role, in one tenant (`Tenant`, the id as text) or in every
  tenant (empty).
- The check is the same as for claims: same wildcards, purge and named rights only by their exact text, the host
  allowed everything. Permission claims still count (`o.IncludeClaims = false` to use the database only).
- The caller's permissions are loaded once per request, so a change applies to the next request.
- The three role pages share the permission `crud:permissions:*` (`CrudPermissions.Management`). With
  multi-tenancy they are **shared pages**: tenants may read them, but **only the host changes them**, because roles
  apply across tenants. Whoever can change roles can grant anything, so give this permission to administrators only.
- `GET {prefix}/pages/permissions` lists everything there is to grant (actions per page, restore and purge on
  soft-delete pages, `all` on pages with row rules, `{field}:view` / `:edit` for restricted fields), for role
  editors such as the pro permission matrix.

Your own rules: implement `ICrudPermissionProvider` and register it; the
engine never replaces your registration. Implement its second `IsAllowedAsync(permission, right)` for restricted
fields and "all rows": the default answer is **no** (fail closed). `AllowAllPermissions = true` switches checks off (development only).

### Pages the API only reads

```csharp
[CrudPage("audit-notes", Entity = typeof(AuditNote), ApiReadOnly = true)]   // a page you own
o.MakeApiReadOnly("some-page");                                             // a page you don't
o.AddPermissionPages(apiReadOnly: true);                                    // the three role pages
```

Create, update, delete, restore and purge over HTTP (and the Pro import) answer **403 for everyone, the host role
included**; the schema reports them as not allowed, so UIs hide the buttons. Your own code (services, seed data,
jobs) still writes the page. Lock the role pages when the host must not reach tenant data: otherwise the host, who is
allowed everything, could assign itself a role in any tenant through the API.

### What the host role can do

The host is allowed every permission, across tenants: it reads every tenant's rows, writes shared pages (the role
pages too), sees restricted fields and, with Pro, every tenant's audit history. If your platform admins must not see
or change tenant data, don't give them the host role for that work, lock the role pages, and narrow the rest by
replacing the permission provider.

### Code that calls the service

The HTTP API checks permissions before it calls `ICrudService<T>`; **the service itself doesn't, by default**, so a
job or use case that calls it on behalf of a user must check first:

```csharp
if (!await permissions.IsAllowedAsync("orders", CrudAction.Update, ct))   // ICrudPermissionProvider
    throw new CrudForbiddenException("You may not change orders.");
await orders.UpdateAsync(id, model, ct);
```

Or turn on `o.EnforcePermissionsInService = true` in `AddCrudEngine`: the service then checks list, get, create,
update, delete, restore, purge and lookups itself. Code that runs without a user (seeding, background jobs) then needs a
permission provider that allows it. Your own EF queries are never checked or tenant-filtered by the engine: filter
and check them yourself.

### Acting as a user without a request: jobs and Blazor circuits

A background job has no `HttpContext`, and neither does a Blazor Server circuit's click events, so the engine sees nobody:
no tenant, no user in the audit fields, every permission refused. `CrudActing` sets who is acting for a block of work,
and the engine's user, tenant and permission classes use it before they look at the request:

```csharp
await CrudActing.RunAsync(ActingIdentity.ForUser("job:nightly", tenantId: 7, "crud:orders:*"), async () =>
{
    await orders.CreateAsync(model, ct);       // stamped with tenant 7 and the user "job:nightly"
});

using (CrudActing.Begin(ActingIdentity.ForSystem(tenantId: 7))) { ... }   // the host: every permission
```

Blocks nest and restore what was acting before; the identity flows through `await`, and into tasks you start inside the
block, so await your work inside it. Nothing sets it from a request: only your code can, so a caller can't promote
itself. With no identity set, everything behaves as before.

For **Blazor Server**, register the circuit handler and every event of the circuit acts as the signed-in user, with their
claims as permissions, in the tenant they belong to (or the one you choose):

```csharp
builder.Services.AddCrudEngine(...).AddHttpApi().AddCircuitActing();

// a tenant switcher: inject CircuitActingHandler and set it
handler.ChosenTenant = "7";   // a user who isn't the host and doesn't belong to tenant 7 is refused
```

Attritect Pro's audit history records the acting user too once Pro ships against this engine version.

### Permissions stay current

The database permission provider keeps a caller's grants until the role pages change (saves through them signal
it) or `MaxCacheAge` passes (default 1 minute), so a Blazor circuit open for hours sees new and removed roles. When
your own code writes the role tables, call `CrudPermissionChanges.Notify()`.

**One person, different roles in different tenants.** By default a role assignment with no tenant applies in every
tenant, and the person holds the union of all their roles. If someone is, say, an owner at one tenant and a trainer at
another and works in one at a time, set `UseDatabasePermissions<AppDb>(o => { o.IgnoreTenantlessRoles = true; o.IncludeClaims = false; })`:
only roles assigned to the active tenant count, and a caller with no active tenant gets no database roles. To keep only
the role the person is acting in (for example the one chosen at sign-in), subclass `DatabasePermissionProvider<TContext>`
and override `NarrowRoles`, which receives the user's assignments for the active tenant before their permissions are read.

### Options belong to the classes that read them

`AddHttpApi(o => ...)` options are read by the default HTTP classes: `HostRole` and `PermissionClaimType` by
`ClaimsPermissionProvider` and `HttpTenantContext`, `TenantClaimType` and `TenantHeader` by `HttpTenantContext`.
Replace one of those classes and its options no longer apply: your replacement decides (the database permission
provider, for example, takes the host from the tenant context).

## Restricted fields

```csharp
[Grid, Field, Restricted("salary")]
public decimal? Salary { get; set; }
```

| Claim | Effect |
|---|---|
| none | The value is removed (null), the column and field leave the schema, filtering or sorting on it is a 400 |
| `crud:employees:salary:view` | Visible; in forms it's read-only and saving keeps the stored value |
| `...:salary:view` + `...:salary:edit` | Normal field |

Only the exact claims or the host role grant these; `crud:*` doesn't. Use a nullable type so hidden values read as
null. Exports leave hidden columns out, imports can't set read-only fields, and audit history hides their values.
The generator adds `CrudPages.Employee.Claims.Salary.View` / `.Edit`.

## Row rules

Limit which rows a caller sees and changes, inside their tenant:

```csharp
[CrudPage("work-items", Entity = typeof(WorkItem))]
[OwnRows]                                            // only rows they created (the entity's CreatedBy)
public class WorkItemModel { ... }

[CrudPage("orders", Entity = typeof(Order))]
[ScopeBy(nameof(Order.BranchId), "branch_id")]       // BranchId must be one of the user's branch_id claims
public class OrderModel { ... }

public class ConfidentialRule(ICrudUser user) : ICrudRowRule<Document>   // anything else, as a filter
{
    public ValueTask<Expression<Func<Document, bool>>?> GetFilterAsync(string page, CancellationToken ct) =>
        ValueTask.FromResult<Expression<Func<Document, bool>>?>(user.Id == "boss" ? null : d => !d.Confidential);
}
```

- Rules apply together, to every read (list, get, lookups, history) and write (update, delete, restore, purge),
  in SQL. Rows outside them behave like another tenant's: hidden, 404.
- A new or changed row must stay inside the rules (403): e.g. a user of branch 1 can't create a branch-2 order.
  A rule may read through a navigation (`n => n.Folder.CreatedBy == id`): the engine then checks the saved row in the
  database inside the save's transaction, and rolls the save back when it's outside the rule. Rules on the row's own
  columns are checked before the save. Inside your own transaction, roll back when the save throws.
- `crud:{page}:all` (exact claim or the host role) skips the rules: managers, auditors.
- Child pages (`[Parent]`) follow their parent's rules too: with `[OwnRows]` on deals, a rep sees only the activities
  of their own deals ([relations](relations.md#parents-master-detail-pages)).
- Unique values stay unique across all rows, including ones the caller can't see.
- On pages with row rules, audit history shows rows the caller can see, and deleted items only the caller's own.
- Startup fails if `[OwnRows]` has no `CreatedBy` or `[ScopeBy]` names a missing property (no compile-time check yet).

## Multi-tenancy

```csharp
builder.Services.AddCrudEngine(o => o.AddPagesFrom(asm).UseMultiTenancy<int>())   // tenant key type
```

**Who is the tenant:** the user's `tenant_id` claims (`TenantClaimType`) list their tenants; with several, the
`X-Tenant` header (`TenantHeader`) picks the active one. A tenant the user doesn't belong to is a 403. Override
`HttpTenantContext` (or register your own `ITenantContext`) for other schemes.

**Which pages are tenant data** (`[CrudPage(Tenancy = ...)]`):

| Tenancy | Rows | Who writes |
|---|---|---|
| `Auto` (default) | Tenant-owned if the entity has `TenantId`, else global | |
| `Tenant` | Each tenant sees only its rows | the tenant |
| `Shared` | Everyone reads the same rows | the host only |
| `SharedWithTenantRows` | Shared rows (`TenantId = null`) plus each tenant's own | host: shared rows; tenants: their own |

What the engine guarantees: lists, gets, lookups, unique checks and reference checks are filtered; new rows get
the active tenant (never a value from the request); another tenant's row is a 404 (its existence isn't revealed);
updates can't move a row to another tenant.

### Tenant databases

Any tenant can have its own database while the others share one; global pages use a host database:

```csharp
engine.UseTenantDatabases<AppDbContext>((o, cs) => o.UseSqlServer(cs), t =>
{
    t.Host = hostConnection;
    t.Shared = sharedConnection;
    t.Dedicated(42, tenant42Connection);     // tenant 42 alone
});
```

Or `t.UseResolver<MyResolver>()` (an `ITenantConnectionResolver`) to read the mapping from anywhere. The tenant
filter stays on in every database.

## Read replicas

```csharp
engine.UseReadStore<ReplicaDbContext>();     // same model, another connection
```

Lists, gets and lookups read the replica; everything that must be current (reloading a row just saved, unique and
foreign-key checks, loading rows to change) uses the write side.

## Other protections

- Only `[Field]` properties are written (no over-posting); `[SafeText]` blocks HTML in text.
- All values are SQL parameters; nothing is evaluated in memory.
- Soft-deleted rows are hidden everywhere and can't be linked to; see [Delete and audit](delete-and-audit.md).

{% include faq.html %}
