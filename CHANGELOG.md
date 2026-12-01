# Changelog

All notable changes to the free engine packages. Versions follow [Semantic Versioning](https://semver.org);
`0.x` versions may still change public APIs.

## 0.1.0-preview.1 (2026-12-01)

First preview.

### Pages and queries
- `[CrudPage]` models with `[Grid]`, `[Field]`, `[Search]` (11 operators), `[Filter]`, `[Unique]`, `[Computed]`,
  `[SafeText]`, flattened navigation properties, read models (`ReadEntity`).
- Every query is translated to SQL with parameters; nothing is evaluated in memory.
- Text case follows the database, or per field / app-wide.

### Relations
- `[Lookup]` foreign keys with a lookup endpoint and tenant-safe validation; `ICrudLookups` for server-side lists.
- `[Parent]` master-detail pages; `[RowAction]` custom actions.
- Enum properties list their choices (value + label from `[Display(Name)]` or the member name, translated) on
  form fields, search filters and grid columns of the schema.
- Non-nullable numbers, enums and dates are `required` in the schema; a page model's initial values are the
  fields' `default`.

### Rules
- `CrudUnitOfWork`: several saves in one transaction, after-commit handlers held until the commit, nothing kept
  without it. `ICrudService.FindKeyAsync(field, value)` finds a row by a unique value. A failed save no longer
  leaves its changes pending in EF.
- `CrudPageEvents<TModel>`, `ICrudEventHandler<T>` (page, cross-page, custom and domain events), after-commit or
  in-transaction; `ICrudBehavior<TModel>` around every operation.
- Every engine class non-sealed and every member virtual: override one step.

### HTTP API
- A create or update body with a value of the wrong type (or no body) is a 400 naming the field, not a 500.

### Security and tenancy
- Claims permissions (`crud:{page}:{action}`), deny by default, host role; purge needs its exact claim.
- New package `Permissions`: roles, role permissions and user roles (per tenant or everywhere) in the app's database,
  with pages to manage them (host-only changes under multi-tenancy) and a check that combines them with claims;
  `GET pages/permissions` lists everything there is to grant.
- Multi-tenancy with tenant, shared and shared-plus-tenant-rows pages, tenant switching, engine-enforced isolation.
- Tenant databases (dedicated and shared together), read replicas.

### Delete and audit fields
- `DeleteMode` Auto/Hard/Soft; soft delete hides rows everywhere, blocks deleting referenced rows, frees unique
  values; restore (same key) and purge; `CreateWithKeyAsync` (also on SQL Server identity columns: the EF store
  switches `IDENTITY_INSERT` on for that save).
- New package `Contracts`: `ISoftDelete`, `ICreationAudited`, `IModificationAudited`, `IDeletionAudited`,
  `IFullAudited`; your own interfaces via `MapAuditFields`; EF interceptor fills created/modified/deleted at and by;
  `ApplyCrudConventions` adds the `"SoftDelete"` named filter and filtered unique indexes.

### Field and row access
- `[Restricted("name")]` fields: hidden, read-only or editable by claims `crud:{page}:{name}:view/edit`.
- Row rules: `[OwnRows]`, `[ScopeBy(property, claim)]`, `ICrudRowRule<TEntity>`; skipped by `crud:{page}:all`.
- Named rights (restricted fields, all rows, purge) are never granted by wildcards.

### Localization
- Translated titles, labels and messages through `IStringLocalizer`; schema culture, direction and calendar
  (Hijri Umm al-Qura); UTC audit times.

### Domain and performance
- `ICrudDomainAdapter<TModel, TEntity>`: rich entities write themselves (factory on create, behavior methods on update,
  a hook before delete); works in Strict mode; domain events dispatched, also on delete.
- Generated field writers: saving uses direct assignments instead of reflection where the generator could write one.

### Tooling
- Analyzers CRUD001–CRUD017 (pages, soft delete, field and row access) with quick fixes for eight of them, and a source generator (page catalog, `CrudPages.*` names), inside `Abstractions`.
