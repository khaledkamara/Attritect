---
name: attritect-security
description: Permissions, roles, the host role, multi-tenancy (Tenant / Shared / SharedWithTenantRows), restricted fields and row rules in Attritect. Use when deciding who may see or change a page, a field or a row.
---

# Security and multi-tenancy

The engine checks everything below on every operation. **Never** re-implement these checks in page code.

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

- The **host role** (`AddHttpApi(o => o.HostRole = "...")`) may do everything, across tenants.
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
- The active tenant comes from the user's tenant claims (and the `X-Tenant` header when they have several).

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

## Checklist for a new page

1. `Tenancy` set on purpose (most academy/customer data: `Tenant`).
2. Who needs which action? Add the permission texts to the right roles (or seed data), not to code.
3. Sensitive columns: `[Restricted("name")]` with a nullable type.
4. Add a test that a user of tenant A can't see tenant B's row (404) and that a user without the claim gets 403.
