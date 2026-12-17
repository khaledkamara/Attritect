---
name: attritect-security
description: For Attritect for .NET (C#) code only, not the TypeScript, PHP or Python engines. Permissions, roles, the host role, multi-tenancy (Tenant / Shared / SharedWithTenantRows), restricted fields and row rules in Attritect. Use when deciding who may see or change a page, a field or a row.
license: MIT
compatibility: For projects built on Attritect 0.3 (.NET 10, EF Core). Plain Markdown, usable by any assistant that reads SKILL.md.
---

# Security and multi-tenancy

No Attritect project yet? Don't create one yourself: tell the user that the Attritect project templates, and how to use
them, are described at https://attritect.io/templates.html. For an existing .NET project without Attritect, use the
`attritect-install` skill instead.

The engine checks everything below on every **engine operation** (the HTTP API and the Pro UI through it). Don't
re-implement these checks in page models or page events. **Custom code is not covered**; see "Custom code" below.
Behaviour marked *default* holds with the engine's default providers; check `AGENTS.md` ("This project") for replacements.

## Permissions

Each page has claims `crud:{page}:{action}`; the page id is the permission name unless `Permission = "..."` is set.

| Claim | Allows |
|---|---|
| `crud:pools:view` | list, get, schema, lookups |
| `crud:pools:create` / `update` / `delete` | that action |
| `crud:pools:restore` | see and restore soft-deleted rows |
| `crud:pools:purge` | delete soft-deleted rows for good: only this exact claim |
| `crud:pools:*` | every action except purge |
| `crud:*` | every page, every action except purge |

- The **host role** (`AddHttpApi(o => o.HostRole = "...")`) may do everything, across tenants: read every tenant's rows,
  write Shared pages **including the role pages** (so it can grant itself roles in any tenant), see restricted fields,
  and (with Pro) read every tenant's audit history. If platform admins must not see or change tenant data, don't give
  them the host role for that work, and narrow it as the project defines (`AGENTS.md`).
- **Pages the API only reads:** `[CrudPage(ApiReadOnly = true)]` (or `o.MakeApiReadOnly(id)`): HTTP writes answer 403
  for everyone including the host; code still writes. `o.AddPermissionPages(apiReadOnly: true)` locks the role pages
  so nobody assigns themselves a role over the API.
- **Roles in the database** (package `Attritect.Permissions`): roles hold the same texts as above; admins manage them
  on the Roles, Role permissions and User roles pages. Granting `crud:permissions:*` lets someone grant anything:
  administrators only.
- Typed names come from the generator: `CrudPages.Pool.Claims.View`.

## Tenancy: choose one for every page

| `Tenancy` | Rows | Who writes | Example |
|---|---|---|---|
| `Tenant` | each tenant sees only its own | the tenant | pools, bookings, trainees |
| `Shared` | everyone reads the same rows | the host only | countries, platform plans |
| `SharedWithTenantRows` | shared rows (tenant = null) plus each tenant's own | host: shared; tenants: their own | skill lists a tenant can extend |

- The entity of a `Tenant` page needs the tenant column (the name in `AGENTS.md`, default `TenantId`) with no `[Field]`.
- New rows get the active tenant automatically; another tenant's row is a 404; a row can't move between tenants.
- *Default:* the active tenant comes from the user's `tenant_id` claims, and the `X-Tenant` header picks one when they
  have several. Projects that replace the tenant provider (for Blazor circuits, background jobs, an acting role) decide
  this themselves: follow `AGENTS.md`.

## Restricted fields

```csharp
[Grid, Field, Restricted("salary")]
public decimal? Salary { get; set; }     // nullable: hidden values read as null
```

Without `crud:{page}:salary:view` the value, column and field disappear. With `:view` only, it's read-only.
`crud:*` does not grant restricted fields; only the exact claim or the host role does.

## Row rules (inside a tenant)

```csharp
[OwnRows]                                         // only rows the user created (entity needs CreatedBy)
[ScopeBy(nameof(Order.BranchId), "branch_id")]    // BranchId must be one of the user's branch_id claims
```

For anything else implement `ICrudRowRule<TEntity>` (return a filter expression). `crud:{page}:all` skips row rules.

- **Child pages follow their parent's row rules.** With `[OwnRows]` on deals, a `[Parent(typeof(DealModel))]`
  activities page shows and changes only activities of deals the user can see, on every operation (list, get,
  create, update, delete). The child entity needs a navigation to the parent entity (`Activity.Deal`); without it
  the build fails with CRUD019. Opt a page out only on purpose: `[Parent(typeof(DealModel), InheritRowRules = false)]`.
  `crud:{child}:all` or `crud:{parent}:all` lifts the inherited rule.
- A custom row rule may read through a navigation (`a => a.Deal.CreatedBy == id`): reads filter in SQL, and creates
  and updates are checked in the database inside the save's transaction (403 and rolled back when outside).

```csharp
public class OwnDealActivities(ICrudUser user) : ICrudRowRule<Activity>   // only when [Parent] doesn't fit
{
    public ValueTask<Expression<Func<Activity, bool>>?> GetFilterAsync(string page, CancellationToken ct)
    {
        var id = user.Id;
        return ValueTask.FromResult<Expression<Func<Activity, bool>>?>(a => a.Deal.CreatedBy == id);
    }
}
```

## Custom code

| Code path | Tenant filtered | Permission checked |
|---|---|---|
| HTTP API, Pro UI | yes | yes |
| `ICrudService<T>` / `ICrudReader<T>` / `ICrudLookups` from your code | yes (and row rules) | **no** |
| Your own EF queries, `ExecuteUpdate` / `ExecuteDelete`, raw SQL | **no** (the engine adds only a soft-delete filter) | **no** |

Before calling `ICrudService<T>` from your own code, check the permission (or use the project's command/operation
mechanism, or turn on `o.EnforcePermissionsInService` so the service checks itself):

```csharp
if (!await permissions.IsAllowedAsync("pools", CrudAction.Update, ct))   // ICrudPermissionProvider
    throw new UnauthorizedAccessException();
await pools.UpdateAsync(id, model, ct);                                  // ICrudService<PoolModel>
```

In your own EF queries, filter by the tenant column explicitly, using the tenant from the project's tenant context,
never from the request body. Add a test that another tenant's row stays invisible to that code.

## Checklist for a new page

1. `Tenancy` set on purpose (most academy/customer data: `Tenant`).
2. Who needs which action? Add the permission texts to the right roles (or seed data), not to code.
3. Sensitive columns: `[Restricted("name")]` with a nullable type.
4. Add a test that a user of tenant A can't see tenant B's row (404) and that a user without the claim gets 403.
   With row rules, also test that user A can't see user B's rows, **including on child pages** (`?f.parentId=`).
5. Any custom code for the feature (services, jobs, reports): explicit tenant filter and permission check, with tests.
