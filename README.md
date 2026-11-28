# Attritect

**The architecture engine for attribute-driven .NET apps.**

An attribute-driven CRUD engine for .NET 10. Describe a model with attributes, and you get a full
API for listing, searching, sorting, paging, creating, updating and deleting it, plus a JSON page
schema that any UI can render. You write no controller and no per-page view.

```csharp
[CrudPage("nationalities", Entity = typeof(Nationality))]
public class NationalityModel
{
    [Key, Grid(Title = "Code", Sortable = true)]
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field]
    [Required, SafeText(100), Unique]
    public string Name { get; set; } = "";
}
```

## Status

**Phase 1 done**: attributes, metadata, SQL-translated query engine (search, sort, paging),
projection and computed fields, the CRUD service pipeline, EF Core store, generic HTTP API with
schema and unique-check endpoints, ProblemDetails errors, and "override any single method" for
controllers, services, mappers and query builders.

**Phase 2 done**: claims-based permissions (deny by default, 401/403, host role) and multi-tenancy
(tenant pages, shared pages, shared + tenant rows, tenant switching, forged-tenant protection) with a
cross-tenant leak suite.

**Phase 2b done**: events and behaviors. Page rules go in `CrudPageEvents<TModel>` (override only what
you need). Cross-page, custom and domain events use `ICrudEventHandler<T>`, after commit or inside the
transaction. Behaviors wrap whole operations.

**Phase 3 done**: `[Lookup]` foreign keys with a lookup endpoint (tenant-safe options and validation),
`[Parent]` master-detail pages, `[RowAction]` and automatic child actions, all in the page schema.
Both examples (code-first and database-first) show Packages → Courses.

**Phase 3b done**:
- **CQRS:** separate read/write stores (`UseReadStore<T>()` for a replica), with built-in consistency (own-write
  reloads, unique and foreign-key checks use the write side), and `ReadEntity` so a page can read from a view or
  read table.
- **Tenant databases:** dedicated and shared databases at the same time, with a host database for global pages
  (`UseTenantDatabases`).

**Phase 4 done**:
- **Localization:** `UseLocalization<TResource>()` translates every title, label and engine message through
  `IStringLocalizer` (attribute texts are resource keys with literal fallback). The schema carries the
  culture, text direction (RTL) and display calendar (Hijri Umm al-Qura).
- **First renderer (pro):** a Blazor admin UI that serves every page at `/admin/{page}` with no per-page markup.
  It lives in the private `Attritect.Pro` repo.

**Phase 5a done (pro repo)**: license keys for the pro packages: offline-signed and never blocking.

**Phase 5b done (pro repo)**: audit and history: who changed what and when, in the same transaction and
database as the change, per-row history, deleted items, and restore of any version.

**Phase 5c done (pro repo)**: Excel and CSV export of any page, and import with a check-first report.
The free engine gained `ICrudService.ValidateAsync` (validate without saving).

**Soft delete**: `[CrudPage(Delete = DeleteMode.Auto | Hard | Soft)]`, Auto by default (soft when the entity
has `IsDeleted`). Deleted rows are hidden everywhere, free their unique values (restore refuses a duplicate), can't be
deleted while other rows use them, and can be listed and restored (same id); purge needs the host role or
an explicit `crud:{page}:purge`.

Hard-deleted rows restored from the audit come back under their old id when the database allows it
(`ICrudService.CreateWithKeyAsync`).

**Audit fields**: entities implement `IFullAudited` (or your own mapped interface) from the dependency-free
`Attritect.Contracts` package; created/modified/deleted at and by are filled on every save, and an EF Core
named filter hides soft-deleted rows in your own queries too.

**Phase 5d done**: the startup rules are also compile-time checks (CRUD001–CRUD013) that ship inside the
Abstractions package: mistakes like a text search on a number or a misspelled sort field fail the build.

**Phase 5e done (first part)**: a source generator writes a page catalog (startup reads it instead of scanning
types) and typed names such as `CrudPages.Course.Fields.DurationWeeks` and `CrudPages.Course.Claims.View`.

**Phase 5f done**: user guide in [docs/](docs/README.md), package READMEs and validation, changelog, package
checks on every build, and a release workflow that publishes only after approval ([releasing](docs/releasing.md)).
Nothing is published yet: the product name comes first.

**Field and row access**: `[Restricted]` fields need their own claims; `[OwnRows]`, `[ScopeBy]` and custom
`ICrudRowRule<T>` limit rows; enforced on every read and write, and in the pro export, import and history.

261 engine tests. Next in phase 5: source generator and analyzers, docs, NuGet packaging. The design and roadmap are in [docs/design.md](docs/design.md).

```csharp
public class CityEvents : CrudPageEvents<CityModel>
{
    protected override Task OnDeletingAsync(Deleting<CityModel> e, CancellationToken ct)
    {
        if (e.Model.IsCapital) e.Cancel("Capital cities can't be deleted.");   // → 409
        return Task.CompletedTask;
    }
}
```

```csharp
builder.Services
    .AddCrudEngine(o => o.AddPagesFrom(typeof(NationalityModel).Assembly))
    .UseEntityFrameworkCore<AppDbContext>()
    .AddHttpApi();

app.MapCrudEngine();   // GET/POST /api/crud/nationalities, GET/PUT/DELETE /api/crud/nationalities/{id}, .../schema, .../unique/{field}
```

## Documentation

Start with the [guide](docs/README.md): getting started, pages and attributes, the HTTP API, rules,
security and tenancy, delete and audit fields, localization, compile-time checks and Clean Architecture.

## Building

Requires the .NET 10 SDK (pinned in `global.json`).

```powershell
./build.ps1                                  # restore, build, test, pack → artifacts/packages
./build.ps1 -Version 0.1.0-preview.1         # pack a specific version
./scripts/rename.ps1 -NewName X -WhatIf      # preview a product rename
```

## Repository layout

| Path | What it is |
|---|---|
| `docs/` | Design and architecture documents |
| `src/` | Engine packages (`Attritect.*`): Contracts, Abstractions (with the analyzers from `src/Analyzers`), Core, EntityFrameworkCore, AspNetCore |
| `tests/` | Engine unit and integration tests |
| `build.ps1` | Build, test, and pack to `artifacts/packages` (the local NuGet feed) |

This repo contains **only the engine**. Example apps live in the separate
**`Attritect.Examples`** repo. They consume the engine as NuGet packages, and the main
example uses Clean Architecture.

## Naming

"Attritect" is the working product name. It is set in one place (`EngineName` in
`Directory.Build.props`) and used only for package IDs and namespaces. Public types, attributes,
routes and DI methods are name-neutral (`CrudPage`, `AddCrudEngine()`, `/api/crud`), so a rename
doesn't touch user code beyond `using` lines.
