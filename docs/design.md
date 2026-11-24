# ArchitectureEngine: Design

Status: **Draft v0.2**, 2026-11-24
Scope: a .NET 10 rewrite of the author's earlier attribute-driven CRUD engine (ASP.NET MVC 5 / EF 5 / AngularJS)

---

## 1. Goal

Keep the idea that made the earlier engine work:

> **Describe a model with attributes, and you get a complete CRUD page**: list, search, add/edit,
> validation, permissions and persistence, **with no controller code and no view per page.**

Fix what held it back: in-memory querying, security gaps, a dead stack, hard-coded language and
calendar, and the fact that it was never separated from the app it lived in.

Two audiences, in this order:
1. **The author's own projects.** It must be fast to adopt and easy to override.
2. **Other developers, as an open-core library with paid pro packages** (§14). So no commercial
   dependencies, a clean package split, docs, and stable public APIs.

### Non-goals (v1)
- A visual designer or low-code UI. Pages stay defined in C#.
- Generating database schema. The engine works on top of an existing EF Core model (code-first or database-first, §6.4).
- Replacing hand-written screens. Complex workflows keep custom pages and use the engine for the simple 80%.
- **A UI in v1.** v1 ships the API and the JSON page schema. Renderers come after (§11).

---

## 2. At a glance

**Earlier engine (one page took 3 things: model, empty controller, mapper registration):**

```csharp
public class NationalityModel : GenericModel
{
    public NationalityModel() { SetPublicSettings("Nationality", "Nationalities", links, ...); }

    [GridViewShown(true, "Code")] public int ID { get; set; }

    [GridViewShown(true)] [Required] [String100] [Contains] [DisplayField("Name")]
    [Remote("CheckDuplicate", "Nationality", AdditionalFields = "ID")]
    public string Name { get; set; }
}
public class NationalityController : ViewGridBaseController<NationalityModel> { }
// + mapper registration in both directions
```

**ArchitectureEngine (one page is one class, nothing else):**

```csharp
[CrudPage("nationalities", Entity = typeof(Nationality), Title = "Nationalities")]
public class NationalityModel
{
    [Key, Grid(Title = "Code", Sortable = true)]
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field]
    [Required, SafeText(100), Unique]
    public string Name { get; set; } = "";
}
```

```csharp
// Program.cs: once per app
builder.Services.AddCrudEngine(o =>
{
    o.AddPagesFrom(typeof(NationalityModel).Assembly);
    o.UseMultiTenancy<int>();            // optional (§9)
})
.UseEntityFrameworkCore<AppDbContext>();

app.MapCrudEngine();                     // HTTP API + page schema under /api/crud
```

You don't write a controller, a view or a mapping. To override anything, you opt in (§7, §8).

---

## 3. Naming and packages

### 3.1 The product name is changeable

"ArchitectureEngine" is the working name. It appears **only** in:
- package IDs and assembly names, derived from one MSBuild property in `Directory.Build.props`:
  ```xml
  <EngineName>ArchitectureEngine</EngineName>
  <AssemblyName>$(EngineName).$(MSBuildProjectName)</AssemblyName>
  <RootNamespace>$(AssemblyName)</RootNamespace>
  <PackageId>$(AssemblyName)</PackageId>
  ```
- C# namespaces (`namespace ArchitectureEngine.Core;`)

Everything a user touches is **name-neutral**: attributes (`CrudPage`, `Grid`, `Field`, …), DI and
endpoint methods (`AddCrudEngine`, `MapCrudEngine`), interfaces (`ICrudService<T>`, `ICrudStore`),
routes (`/api/crud`) and policy names (`crud:{permission}:{action}`).

Project folders are named by role (`src/Core/Core.csproj`), not by product. A `scripts/rename.ps1`
changes `EngineName` and rewrites namespaces in one step. A rename costs users only their `using` lines.

### 3.2 Packages

| Package (`ArchitectureEngine.*`) | Depends on | Contents | License |
|---|---|---|---|
| `Abstractions` | BCL + DataAnnotations only | Attributes, enums, `PageSchema` model, and **every extension point an app implements**: `ICrudHooks<T>`, `IQueryCustomizer<T>`, `PageMap<TModel,TEntity>`, `ICrudPermissionProvider`, `ITenantResolver`. An app's Application layer needs **only this package** (§13). | MIT |
| `Core` | Abstractions | Metadata builder and cache, query engine, projection and mapping, `ICrudService<T>` default, hooks, validation, tenant isolation | MIT |
| `EntityFrameworkCore` | Core, EF Core 10 | `ICrudStore` implementation: entity resolution, queries, save/delete, unique checks, soft delete and tenant query filters | MIT |
| `AspNetCore` | Core | Generic controllers, routing, authorization, schema endpoint, ProblemDetails errors | MIT |
| `Analyzers` *(phase 5)* | — | Roslyn analyzers + source generator: compile-time checks, reflection-free accessors | MIT |
| Pro packages *(§14)* | | UI renderers, audit & history, import/export, database-per-tenant | Commercial |

Target framework: `net10.0` (LTS until Nov 2028). Add the next LTS (.NET 12) when it ships.

**Dependency rule:** no commercial or copyleft dependencies in MIT packages. That rules out
AutoMapper (commercial since 2025) and MediatR. Mapping is built in (§6).

---

## 4. Attributes

### 4.1 Class level

```csharp
[CrudPage(
    "nationalities",                  // route key / page id (required, unique)
    Entity      = typeof(Nationality),// EF entity; explicit, no mapper-list scanning
    Title       = "Nationalities",    // or a resource key (§10)
    ItemTitle   = "Nationality",      // singular, for "Add Nationality"
    Group       = "Settings",         // menu grouping / breadcrumb parent
    Permission  = "lookups",          // policy prefix (default: page id)
    Tenancy     = TenantScope.Auto,   // Auto | Tenant | Shared (§9)
    DefaultSort = "Name")]
```

### 4.2 Property level

| Attribute | Replaces (earlier engine) | Meaning |
|---|---|---|
| `[Key]` (DataAnnotations) | `UniqueColumn = "ID"` | Identity of the row |
| `[Grid(Title, Order, Sortable, Format, Width)]` | `[GridViewShown]` | Column in the list |
| `[Field(Label, Type, Order, Placeholder)]` | `[DisplayField]` | Field on the add/edit form. **Only `[Field]` properties are writable** (stops overposting). |
| `[Search(Op.Contains)]`, `[Search(Op.Between)]`, … | `[Contains]`, `[Equals]`, `[Between]`, `[GreaterThan]`, `[DateEquals]`, `[SearchNameShown]` | Searchable with that operator. It appears in the schema's search section automatically. |
| `[Filter(value)]` | `[Const(value)]` | Fixed filter, always applied. Several on one property are ORed; different properties are ANDed. |
| `[Unique]` | `[Remote("CheckDuplicate", …)]` + controller action | Unique within the table (and tenant), excluding the current id. Remote-check endpoint provided and enforced again on save. |
| `[Computed]` | mapper `ForMember` setups | Read-only, filled from an expression (§6.2) |
| `[Lookup(typeof(CityModel), Text = "Name")]` | reflection-invoked lookup manager | Dropdown/autocomplete fed by another page |
| `[Required]`, `[StringLength]`, `[Range]`, `[EmailAddress]`, `[RegularExpression]` | custom duplicates of each | Standard DataAnnotations work as-is |
| `[SafeText(max)]`, `[Phone(Region.SA)]`, `[NationalId(Region.SA)]` | 50+ classes (`String6`…`String1000`, `SafeString15`…) | A few parameterized presets |
| `[Audit]` on class | `[LogName]` | Include in the audit log (pro, §14) |

`Op` values: `Eq, NotEq, Contains, StartsWith, Gt, Gte, Lt, Lte, Between, In, IsNull`.
Values are converted to the **property's real type** (int, decimal, DateOnly, enum, bool, Guid), not compared as strings.

### 4.3 Row actions

```csharp
[RowAction("programs", Label = "Programs", Icon = "list",
           Navigate = "/package-programs?f.packageId={Id}")]
```
Edit and Delete exist by default and depend on permissions. Per-row enablement comes from a
`[Computed] bool CanDelete` / `CanEdit`, computed in SQL. Actions are data in the schema (§10), not HTML.

---

## 5. Query engine (the biggest fix)

**Earlier problem:** filter lambdas used `d.GetType().GetProperty(..).GetValue(..)`, and the repository
took a compiled `Func<>`. Every list, search and count therefore loaded **the whole table into memory**.

**New rule: everything stays `IQueryable<TEntity>` and becomes SQL.**

Pipeline for `GET /api/crud/{page}?page=2&size=20&sort=name:asc&f.name=ali&f.cityId=3`:

1. **Resolve page** → cached `PageMetadata` (built once at startup, stored in a `FrozenDictionary`).
2. **Bind filters.** Only keys declared with `[Search]` are accepted. Unknown keys are ignored, and the
   value is parsed to the property type (a bad value returns 400 with a field error).
3. **Build the predicate** from real expression trees:
   `Expression.Property(param, "Name")` + `string.Contains` (EF translates it to `LIKE`), typed
   constants for equality and ranges, combined with **`AndAlso`/`OrElse`**.
   (The earlier engine used bitwise `And`/`Or` + `Expression.Invoke`, which EF can't translate.)
4. **Fixed filters** (`[Filter]`) are added the same way. **Tenant and soft-delete filters** come from
   EF Core named global query filters (§9), so they can't be bypassed by forgetting a line.
5. **Sort.** Only `Sortable` columns are allowed. Multi-column sort works, with a stable tie-break on the key.
6. **Project** to the model in SQL (§6.1), so only the needed columns are selected.
7. **Page.** `CountAsync` and `Skip/Take` + `ToListAsync`, both async. Maximum page size is configurable (default 100).

**Test guarantee:** every operator has a unit test that calls `ToQueryString()` on SQLite and SQL
Server providers to prove it translates to SQL. A query that falls back to client evaluation fails the build.

**Escape hatch:** `IQueryCustomizer<TModel>` adds joins or filters, or replaces the search or sort
entirely. Same three levels as the earlier engine's `IAdaptedSearch` / `IReplacableSearch` /
`IReplacableSort` interfaces: add, replace search, replace sort.

---

## 6. Mapping and database approach

### 6.1 Read (projection)
- **By convention:** a model property `Name` maps to entity `Name`, and `CityName` flattens to `City.Name`.
- The engine builds an `Expression<Func<TEntity, TModel>>` once per page and uses it in `.Select(...)`,
  so the projection runs in SQL.

### 6.2 Computed fields
Declared as expressions, so they stay translatable:

```csharp
public class PackageMap : PageMap<PackageModel, Package>
{
    public PackageMap()
    {
        Compute(m => m.CanDelete,    e => !e.PackagePrograms.Any());
        Compute(m => m.ProgramCount, e => e.PackagePrograms.Count());
    }
}
```
A `PageMap` is discovered automatically when present. Most pages don't need one.

### 6.3 Write
- Load the entity by key (update, through the tenant-filtered query) or create it (insert).
- Copy **only `[Field]` properties** that aren't `[Computed]` or `[Key]`.
- Lookups write the foreign key property.
- Tenant id and audit columns are stamped by the engine, never taken from the request (§9).
- Optimistic concurrency: a rowversion/concurrency token goes round-trip in the model, and a conflict returns 409.

### 6.4 Code-first and database-first, both first-class
The engine only needs a `DbContext` and entity types. It doesn't care how they were produced.

- **Code-first:** entities + migrations in C#. Tenancy and soft delete can be applied with a convention:
  `modelBuilder.ApplyCrudConventions()` adds `TenantId`/`IsDeleted` columns, indexes and query filters.
- **Database-first:** `dotnet ef dbcontext scaffold` from an existing database. Page models sit in a
  separate project from the scaffolded entities, so re-scaffolding never overwrites them. Query filters
  are registered from a partial `OnModelCreatingPartial`, or by the engine at runtime via
  `UseEntityFrameworkCore<TContext>(o => o.ApplyConventions = true)`.
- The examples repo covers **both paths** with the same pages (§13).

---

## 7. Services, hooks and the write pipeline

```
Save:   bind → validate (DataAnnotations + [Unique] + IValidator<T>) → hooks.BeforeSave
        → map to entity → stamp tenant/audit → SaveChangesAsync → hooks.AfterSave
Delete: authorize → load (tenant-filtered) → hooks.BeforeDelete (can veto)
        → soft delete if ISoftDelete, else remove → hooks.AfterDelete
```

- `ICrudService<TModel>` has a default implementation for every page. Register your own in DI to replace it.
- `ICrudHooks<TModel>`: `BeforeSave`, `AfterSave`, `BeforeDelete`, `AfterDelete`, `OnQuery`. Most
  customization lives here, so services rarely need replacing.
- **Errors are never swallowed.** Validation returns 400 with field errors (ProblemDetails), a missing
  row (or another tenant's row) returns 404, a concurrency conflict returns 409, and an FK-blocked
  delete returns 409 with a readable message. Everything else is logged and returns 500.

---

## 8. HTTP API and routing

Routes sit under a configurable prefix (default `/api/crud`):

| Method & route | Action | Permission |
|---|---|---|
| `GET  /api/crud/pages` | Pages the user can see (for menus) | authenticated |
| `GET  /api/crud/{page}/schema` | Page schema JSON (§10) | `view` |
| `GET  /api/crud/{page}?page&size&sort&f.*` | List | `view` |
| `GET  /api/crud/{page}/{id}` | One row | `view` |
| `POST /api/crud/{page}` | Create | `create` |
| `PUT  /api/crud/{page}/{id}` | Update | `update` |
| `DELETE /api/crud/{page}/{id}` | Delete | `delete` |
| `GET  /api/crud/{page}/unique/{field}?value&id` | Remote unique check | `create` or `update` |
| `GET  /api/crud/{page}/lookup?q&take` | Text/value pairs for dropdowns | `view` on the lookup page |

**Generic controllers, with no class to write:** an `IApplicationFeatureProvider<ControllerFeature>`
adds a closed `CrudController<TModel>` for every `[CrudPage]` model. If the app defines its own subclass
for that model, the engine uses it instead. **Override by subclassing:**

```csharp
public class PackageController : CrudController<PackageModel>
{
    public override Task<IActionResult> Delete(int id) { /* custom */ }
}
```

OpenAPI: every page appears in the generated OpenAPI document with typed models, so a client can be
generated for any frontend.

---

## 9. Multi-tenancy (v1)

**Strategy for v1: shared database, tenant column.** Every tenant-owned row carries a `TenantId`. The
design leaves room for database-per-tenant later (pro, §14) through an `ITenantConnectionResolver`.

### 9.1 Resolving the tenant
- `ITenantContext.TenantId` is set once per request by an `ITenantResolver`.
- Built-in resolvers: from a claim (default `tenant_id`), a header, a subdomain or a route value.
  Apps can plug in their own.
- Key type is set once: `o.UseMultiTenancy<int>()` / `<Guid>()` / `<string>()`.
- Requests with no tenant are rejected for tenant pages, unless the caller is in a configured *host* role.

### 9.2 Which pages are tenant-scoped
- `Tenancy = TenantScope.Auto` (default): scoped if the entity implements `ITenantOwned<TKey>` (or has a `TenantId` property, by convention).
- `TenantScope.Tenant`: always scoped. Startup fails if the entity has no tenant column.
- `TenantScope.Shared`: global data (e.g. countries), readable by all tenants, writable only by host roles.

### 9.3 Isolation guarantees (enforced by the engine, not by page authors)
| Operation | Rule |
|---|---|
| List / get / lookup | EF Core **named query filter** `TenantId == current`. It combines with soft delete, and each filter can be disabled independently only by host-level code. |
| Create | `TenantId` stamped from `ITenantContext`. Any client-sent value is ignored. |
| Update / delete | Row loaded through the filtered query, so another tenant's id returns **404**, not 403 (no existence leak). `TenantId` can't be changed. |
| Unique checks | Scoped per tenant (`[Unique(PerTenant = false)]` for global uniqueness) |
| Lookups / FK writes | A foreign key must point to a row visible to the current tenant, validated on save |
| Permissions | Resolved per tenant: a user's roles can differ between tenants |
| Cache | Metadata is global. Anything data-derived is keyed by tenant. |

### 9.4 Tests
A dedicated **cross-tenant leak suite** runs every page operation (list, get, lookup, unique, create,
update, delete, FK assignment) as tenant A against tenant B's data and asserts nothing is visible or
changeable. It runs for every sample page in CI.

---

## 10. Security

- **Every action** requires the policy `crud:{permission}:{view|create|update|delete}`, enforced in the
  controller base, not left to each page. (The earlier engine protected only 3 actions, leaving
  save/delete/list open.)
- Policies resolve through `ICrudPermissionProvider`. The default uses ASP.NET Core authorization
  (roles/claims). Apps plug in role-page-action tables by implementing one interface.
- **Allow-list binding:** only `[Field]` properties are writable, and only `[Search]` properties are filterable or sortable.
- Tenant isolation as in §9.3.
- Antiforgery for cookie-authenticated posts. Bearer tokens for SPA/mobile clients.
- No HTML in the engine. Renderers use components with automatic encoding.

---

## 11. Page schema (renderer contract) and renderers

The engine turns metadata into a **renderer-neutral JSON schema**. In v1 this is the UI contract:
apps can build their own screens on the API + schema right away.

```json
{
  "schemaVersion": 1,
  "page": "nationalities",
  "title": "Nationalities",
  "itemTitle": "Nationality",
  "key": "id",
  "tenancy": "tenant",
  "permissions": { "create": true, "update": true, "delete": false },
  "columns": [
    { "name": "id",   "title": "Code", "sortable": true, "type": "int" },
    { "name": "name", "title": "Name", "sortable": true, "type": "string" }
  ],
  "search": [
    { "name": "name", "label": "Name", "op": "contains", "input": "text" }
  ],
  "fields": [
    { "name": "name", "label": "Name", "input": "text", "required": true,
      "maxLength": 100, "pattern": "^[^<>]*$", "unique": true }
  ],
  "rowActions": [ { "id": "edit" }, { "id": "delete", "enabledBy": "canDelete" } ],
  "defaultSort": [ { "name": "name", "dir": "asc" } ]
}
```

- Titles and labels are resolved through `IStringLocalizer` for the request culture (Arabic/English
  at least). Attribute strings are resource keys, or literal text as a fallback.
- `permissions` reflect the current user and tenant, so a renderer simply shows or hides buttons.
- Validation rules are in the schema, so client-side validation needs no extra code.
- Dates are exchanged in ISO format (Gregorian). Display calendar (Gregorian or Hijri Umm al-Qura via
  .NET's `UmAlQuraCalendar`) and text direction are hints in the schema, applied by renderers.

**Renderers (after v1, pro):** a generic UI that serves any page at `/{page}` with zero per-page markup.
**Built with the engine's own components, with no third-party UI library**, themed with CSS variables
and RTL-aware. First target (Blazor or React) to be decided when phase 4 starts. Overrides work per
field type, per field and per page.

---

## 12. Performance

- Metadata is built once at startup: reflection runs only there, and results are cached in frozen
  collections with compiled getters and setters.
- All queries are SQL-side and async. Projection selects only the needed columns.
- Lookups support `take` + `q` (autocomplete) instead of loading full tables.
- Phase 5: a source generator emits metadata and accessors at compile time, for no startup
  reflection and trimming/AOT friendliness.

---

## 13. Engine repo, examples repo, and Clean Architecture

### 13.1 Two repositories

The engine is a **product**. The examples are **customers of the product**. They live in separate repos,
so the engine can never quietly depend on app code:

| Repo | Contains |
|---|---|
| **`ArchitectureEngine`** (this repo) | Engine packages, engine tests, design docs. **No example or domain code.** Engine tests use their own tiny test models. |
| **`ArchitectureEngine.Examples`** | Every example app. **The main example is Clean Architecture.** More are added as needed. |

- **Examples consume the engine only as NuGet packages**, never project references. During
  development, `build.ps1` in this repo packs the engine into `artifacts/packages`, and the examples
  repo's `nuget.config` points at that folder. Package source mapping routes `ArchitectureEngine.*` to
  that feed only. Later the feed becomes a private or public NuGet server. If something works in an
  example, it works for a real buyer.
- Each example pins an engine version, so the examples also act as compatibility tests across releases.
- Pro packages (§14) can later get their own private repo without touching either of these.

### 13.2 Using the engine in Clean Architecture (the main example)

The engine fits Clean Architecture without bending it. The one design rule that makes this work:
**the Application layer depends only on `ArchitectureEngine.Abstractions`** (attributes and
interfaces, BCL-only), never on EF Core or ASP.NET.

```
            ┌──────────────────────────┐
            │  SampleApp.Api           │  Program.cs, auth, HTTP tenant resolver,
            │  + Engine.AspNetCore     │  AddCrudEngine(), MapCrudEngine() (composition root)
            └───────┬──────────┬───────┘
                    │          │
       ┌────────────▼───┐   ┌──▼──────────────────────┐
       │ SampleApp.     │   │ SampleApp.Infrastructure │  AppDbContext, EF configurations,
       │ Application    │◄──┤ + Engine.EntityFramework │  migrations, external services
       │ + Engine.      │   │   Core                   │
       │   Abstractions │   └──────────┬───────────────┘
       └───────┬────────┘              │
               │                       │
           ┌───▼───────────────────────▼──┐
           │ SampleApp.Domain             │  entities, value objects, domain rules
           │ (no references at all)       │
           └──────────────────────────────┘
```

| Layer | Contains | References |
|---|---|---|
| **Domain** | Entities (`Nationality`, `City`, `Package`, `Program`, `PackageProgram`), domain rules | **Nothing**, not even the engine. Tenancy and soft delete are detected by convention (`TenantId`, `IsDeleted` properties), so entities need no engine interface. |
| **Application** | **Page models** (`[CrudPage]` classes: these are the app's DTOs/read models), `PageMap`s for computed fields, `ICrudHooks<T>` (business rules on save/delete), validators, hand-written use cases for non-CRUD workflows | Domain + `Engine.Abstractions` |
| **Infrastructure** | `AppDbContext`, entity configurations, migrations or scaffolded model, external services | Application + Domain + `Engine.EntityFrameworkCore`. **No ASP.NET Core.** |
| **Api** | Composition root: DI, auth, the HTTP-based `ITenantResolver` (claims/header/subdomain), `AddCrudEngine()`, `MapCrudEngine()`, custom controllers that override `CrudController<T>` | All of the above + `Engine.AspNetCore` |

Why page models live in **Application**, not Domain: they describe *how data is presented and edited*
(columns, search, form fields). That's the job of DTOs/view models in Clean Architecture. Domain
entities stay pure.

Non-CRUD work (approvals, payments, reports) is written as normal Application use cases next to the
engine-driven pages. The engine handles the repetitive 80%, and the architecture holds the other 20%.

**Architecture tests** in the example fail the build if Domain uses anything beyond the .NET base
library, if Application uses EF Core, ASP.NET Core, outer layers or any engine package other than
`Abstractions`, or if Infrastructure uses ASP.NET Core or the Api. They're plain reflection over each
layer's compiled references, with no extra library. The compiler drops unused references, so only
real usage counts. The engine repo applies the same technique to its own package boundaries (§3.2).

**Code-first and database-first** (§6.4) are separate examples with the same four layers. They can't be
merged into one app with swappable infrastructure, because in database-first the entities are
generated *from* the database, so the Domain can't be shared. The examples repo's README lists all
examples and their layouts.

### 13.3 Engine repository layout

```
ArchitectureEngine/
  docs/design.md
  ArchitectureEngine.slnx
  Directory.Build.props              # EngineName, net10.0, nullable, warnings as errors
  Directory.Packages.props           # central package versions
  build.ps1                          # restore → build → test → pack to artifacts/packages
  src/
    Abstractions/  Core/  EntityFrameworkCore/  AspNetCore/
  global.json                        # SDK 10.0.4xx + Microsoft Testing Platform runner
  tests/
    Architecture.Tests/              # package boundaries + naming rules (phase 0)
    Core.Tests/                      # expression builder → ToQueryString() assertions (phase 1)
    AspNetCore.Tests/                # auth, binding, errors, tenant leak suite, own test models (phase 1–2)
  scripts/rename.ps1
  artifacts/                         # git-ignored: packed .nupkg files (local feed)
```

---

## 14. Open core and pro

| Free (MIT) | Pro (commercial), proposed |
|---|---|
| Attributes, metadata, page schema | **UI renderers**: generic admin UI, own component set, RTL, Hijri date picker |
| SQL query engine, mapping, hooks | **Audit & history**: who/when/what diff, restore previous version |
| EF Core store, code-first & database-first | **Import / export**: Excel/CSV import with validation, Excel/PDF export |
| HTTP API, OpenAPI, permissions | **Database-per-tenant** and tenant provisioning |
| **Multi-tenancy (shared DB, full isolation)** | Later: workflows/approvals, dashboards |
| Analyzers + source generator | |

Principle: **security and correctness are never paywalled.** Tenant isolation, permissions and
validation stay free. Pro sells productivity and enterprise features.
Package boundaries follow this table from day one, so the license decision doesn't force a refactor.

---

## 15. Roadmap

| Phase | Deliverable | Proven by |
|---|---|---|
| **0. Skeleton** | Engine solution, `Directory.Build.props` (`EngineName`), central packages, `build.ps1` (build → test → pack to local feed), CI, rename script. In the examples repo: the Clean Architecture example's four layers + architecture tests, referencing the packed packages. | CI green; the main example restores and builds from the local feed |
| **1. Core + EF + API** | Attributes, metadata, SQL query engine, projection, CRUD service, HTTP API, schema endpoint, ProblemDetails, OpenAPI | `Nationality`, `City` pages over HTTP, every query verified as SQL |
| **2. Security + tenancy** | Permission policies, tenant resolution, named query filters, stamping, per-tenant unique, cross-tenant leak suite | Leak suite green for all sample pages |
| **3. Relations & both DB paths** | `[Lookup]`, computed fields, master-detail, row actions, code-first and database-first samples | `Package` → `PackageProgram` in both samples |
| **4. Localization + first renderer (pro)** | ar/en, RTL/Hijri hints, generic UI with own components | Sample pages usable in a browser with no per-page markup |
| **5. Productize** | Source generator + analyzers, audit, import/export, docs site, NuGet packaging, license keys for pro | Used in one new real project |

**Phase 1 definition of done:** the Nationality page works over HTTP with search, sort, paging,
create, update, delete and the unique check, and no query is evaluated in memory.

---

## 16. Decisions

| # | Question | Decision (2026-11-24) |
|---|---|---|
| 1 | Product name | **ArchitectureEngine**, changeable via `EngineName` (§3.1) |
| 2 | First UI | **API + schema only for v1.** Renderer target decided at phase 4. |
| 3 | UI component library | **Own components, no third-party library** |
| 4 | Database approach | **Both code-first and database-first**, first-class |
| 5 | Licensing | **Open core (MIT) + paid pro packages** (§14) |
| 6 | Multi-tenancy | **Yes, in v1**: shared database + tenant column (§9) |
| 7 | Engine vs. examples | **Separate repos**: `ArchitectureEngine` (engine only) and `ArchitectureEngine.Examples`; examples consume NuGet packages only (§13.1) |
| 8 | Main example | **Clean Architecture** (Domain / Application / Infrastructure / Api); Application depends only on `Abstractions` (§13.2). More examples are welcome. |

### Still open
1. **Tenant model details:** can one user belong to several tenants (tenant switcher), or exactly one?
2. **Shared-data overrides:** should tenants be able to add their own rows to shared lookup pages (e.g. an extra city), or are shared pages strictly global?
3. **Pro boundaries:** confirm the table in §14 before phase 4.

---

## Appendix A: Earlier engine → ArchitectureEngine

| Earlier engine | ArchitectureEngine |
|---|---|
| `GenericModel` base class + `SetPublicSettings(...)` | `[CrudPage(...)]` on a plain class (no base class) |
| `ViewGridBaseController<T>` (empty subclass per page) | Automatic `CrudController<T>`; subclass only to override |
| `ManageBaseService<T>` + `facilitator<T>` + reflection-built repository | `ICrudService<T>` default + `ICrudStore` (EF Core) |
| Entity found by scanning the mapper's registered maps | `Entity = typeof(...)` on `[CrudPage]` |
| `BuildExpression` (reflection lambdas, compiled, in-memory) | Typed expression trees, `AndAlso`/`OrElse`, SQL-translated |
| Dynamic `OrderBy` expression builder | Same idea, kept (it was already correct), with a sortable whitelist |
| HTML string helpers for grid and search form | Page schema JSON (+ pro renderers) |
| Shared Razor views + one AngularJS controller | v1: API + schema; later: generic renderer |
| Permission attribute on 3 actions + closed permissions DLL | Policy on every action + `ICrudPermissionProvider` |
| Manual change-logging service | Audit interceptor (pro) |
| `[Remote("CheckDuplicate", …)]` per model | `[Unique]` |
| 50+ fixed-length string attributes | `[SafeText(n)]`, standard `[StringLength]` |
| No tenancy | Shared-DB tenancy with enforced isolation |

## Appendix B: Earlier bugs not to repeat

- `GetById<TOther>()` permanently switched the service to another table.
- `Save` hard-coded `"ID"` even though the key column was configurable.
- The date-equals operator compared against an empty string when given a column name.
- Contains/Equals operators threw on null column values.
- The between operator supported only `int`.
- A static model field was shared across requests.
- The repository swallowed every exception, so failures came back as `null`/`false`.
