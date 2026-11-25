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

`CrudPages.City.Claims.View` etc. hold these strings. The schema's `permissions` tells UIs which buttons to show.

**The host role** (`AddHttpApi(o => o.HostRole = "admin")`) may do everything, including purge, across tenants.

Your own rules: implement `ICrudPermissionProvider` (e.g. permissions stored in a database) and register it; the
engine never replaces your registration. `AllowAllPermissions = true` switches checks off (development only).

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
