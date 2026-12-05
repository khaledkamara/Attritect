# Attritect

**The architecture engine for attribute-driven .NET apps.**

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4) ![License: MIT](https://img.shields.io/badge/license-MIT-green)
![Dependencies: Microsoft only](https://img.shields.io/badge/dependencies-Microsoft%20only-blue)

Describe a model with attributes. Attritect gives you the full API to list, search, sort, page, create, update
and delete it, with validation, permissions, multi-tenancy and soft delete, plus a JSON page schema that any UI
can render. You write no controller and no per-page view.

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
builder.Services
    .AddCrudEngine(o => o.AddPagesFrom(typeof(NationalityModel).Assembly))
    .UseEntityFrameworkCore<AppDbContext>()
    .AddHttpApi();

app.MapCrudEngine();
```

That is the whole page:

```
GET    /api/crud/nationalities?f.name=egy&sort=name:asc&page=1&size=20
GET    /api/crud/nationalities/5
POST   /api/crud/nationalities          {"name":"Egypt"}
PUT    /api/crud/nationalities/5
DELETE /api/crud/nationalities/5
GET    /api/crud/nationalities/schema   columns, fields, search, choices, permissions: for any UI
```

## Features

- **Queries in SQL.** Search with 11 operators, filters, sorting and paging, all translated to parameterized SQL.
  Nothing is filtered in memory.
- **Validation.** DataAnnotations plus `[SafeText]` and `[Unique]`. All errors come back as one 400 with
  messages per field.
- **Relations.** `[Lookup]` foreign keys become drop-downs with tenant-safe validation. `[Parent]` gives
  master-detail pages, and `[RowAction]` adds custom actions.
- **Security.** Claims-based permissions, deny by default, per page and action. `[Restricted]` fields and
  row rules (`[OwnRows]`, `[ScopeBy]`) apply on every read and write.
- **Multi-tenancy.** Tenant pages, shared pages and shared-plus-tenant rows, with tenant switching and
  protection against forged tenants. Tenants can share a database or each have their own.
- **Delete and audit fields.** Soft or hard delete, restore and purge. `IFullAudited` fills created, modified
  and deleted at/by, and an EF Core filter hides deleted rows in your own queries too.
- **Your rules.** Page events (`CrudPageEvents<T>`), cross-page and domain event handlers, behaviors around
  every operation, and one transaction across several saves (`CrudUnitOfWork`).
- **Override anything.** Every engine class is unsealed and every member is virtual: replace one step, keep the rest.
- **Localization.** Every title, label and message goes through `IStringLocalizer`. The schema carries the
  text direction (right to left) and the display calendar (Hijri Umm al-Qura).
- **Compile-time checks.** Analyzers CRUD001–CRUD017 with quick fixes catch mistakes in the editor. A source
  generator writes typed names (`CrudPages.Course.Fields.Name`) and a page catalog, so startup doesn't scan types.
- **Read replicas and read models.** Separate read and write stores, and pages that read from a view.
- **No third-party dependencies.** Only .NET and Microsoft packages.

## Packages

| Package | Layer | Contains |
|---|---|---|
| `Attritect.Contracts` | Domain (optional) | `ISoftDelete`, `IFullAudited`: interfaces only, no dependencies |
| `Attritect.Abstractions` | Application | Attributes, events, behaviors, the page schema, compile-time checks |
| `Attritect.Core` | Application (to override engine classes) | Metadata, queries, mapping, the service pipeline |
| `Attritect.EntityFrameworkCore` | Infrastructure | The EF Core store |
| `Attritect.AspNetCore` | API | The HTTP API, permissions from claims, tenant from the request |
| `Attritect.Permissions` | Infrastructure (optional) | Roles and permissions in your database, with pages to manage them |

Install from NuGet, for example `dotnet add package Attritect.AspNetCore` and `dotnet add package Attritect.EntityFrameworkCore`,
or start from a template: `dotnet new install Attritect.Templates`.

## Documentation

Website: **[attritect.io](https://attritect.io)**. The [guide](docs/README.md), in reading order:

1. [Getting started](docs/guide/getting-started.md)
2. [Pages and attributes](docs/guide/pages.md)
3. [Lookups, parents and row actions](docs/guide/relations.md)
4. [HTTP API](docs/guide/http-api.md)
5. [Rules: events, behaviors, overrides](docs/guide/rules.md)
6. [Security and multi-tenancy](docs/guide/security-and-tenancy.md)
7. [Delete, restore and audit fields](docs/guide/delete-and-audit.md)
8. [Localization](docs/guide/localization.md)
9. [Compile-time checks and generated names](docs/guide/compile-time.md)
10. [Clean Architecture](docs/guide/clean-architecture.md)

New here? [Why Attritect](docs/why-attritect.md) and [which packages you need](docs/guide/packages.md).
Security: [what the engine enforces](docs/security-by-design.md) and [how to report a problem](SECURITY.md).
Where it's going: the [roadmap](docs/roadmap.md).
The full design and roadmap are in [docs/design.md](docs/design.md); changes are in the [changelog](CHANGELOG.md).
Example apps (Clean Architecture, database-first, minimal) are in the **Attritect.Examples** repository.

## AI-ready

[`ai/`](ai/README.md) holds rules, skills and an "add a CRUD feature" workflow for Claude Code, Cursor, GitHub Copilot,
Windsurf, Codex and Gemini. Copy `ai/kit/` into your project and your AI assistant writes Attritect pages the right
way. Mistakes it does make are caught by the compile-time checks at build time.

## Attritect Pro

Commercial packages built on the free engine's public extension points:

- **Blazor admin UI:** every page as a working admin screen at `/admin/{page}`, with no per-page markup.
  Grid, search, forms, lookups, master-detail, right to left and Hijri dates.
- **Audit and history:** who changed what and when, in the same transaction, with restore of any version.
- **Import and export:** Excel and CSV, with a check-first import report.
- **Tenant database tools.**

Coming soon. **[Join the waiting list](https://docs.google.com/forms/d/e/1FAIpQLSfG42vIhy9VB4-VJ2x0jYTvnEWc3HOlzaHBxz_H273cz0teIg/viewform)** for early access and a launch discount.

## Building from source

Requires the .NET 10 SDK (pinned in `global.json`).

```powershell
./build.ps1                            # restore, build, test, pack → artifacts/packages
./build.ps1 -Version 0.2.0             # pack a specific version
```

Point a `nuget.config` in your app at `artifacts/packages` to use the local build.

| Path | What it is |
|---|---|
| `src/` | The packages, plus the analyzers and code fixes |
| `tests/` | Unit and integration tests |
| `docs/` | The guide and the design |

## License

[MIT](LICENSE). The Attritect Pro packages are licensed separately.
