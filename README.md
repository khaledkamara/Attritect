# Attritect

**The architecture engine for attribute-driven .NET apps.**

[![NuGet](https://img.shields.io/nuget/v/Attritect.Core?label=NuGet)](https://www.nuget.org/packages/Attritect.Core)
[![NuGet downloads](https://img.shields.io/nuget/dt/Attritect.Core?label=downloads)](https://www.nuget.org/packages/Attritect.Core)
[![CI](https://github.com/khaledkamara/Attritect/actions/workflows/ci.yml/badge.svg)](https://github.com/khaledkamara/Attritect/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4) ![License: MIT](https://img.shields.io/badge/license-MIT-green)
![Dependencies: Microsoft only](https://img.shields.io/badge/dependencies-Microsoft%20only-blue)

Describe a model with attributes. Attritect gives you the full API to list, search, sort, page, create, update
and delete it, with validation, permissions, multi-tenancy and soft delete, plus a JSON page schema that any UI
can render. You write no controller and no per-page view.

**One screen is about 30 lines of attributes instead of an estimated 650 lines across 6 to 8 hand-written files.**
See [how we counted](docs/why-attritect.md).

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

## Try it in two minutes

Needs the .NET 10 SDK.

```bash
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp
dotnet run --project MyApp/src/MyApp.Web
```

Templates for N-tier (`attritect-ntier`), DDD (`attritect-ddd`) and a one-project start (`attritect-minimal`) are
listed in [Templates](docs/templates.md).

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

## How it compares

| | Attritect | ABP Framework | ASP.NET Zero | Scaffolders |
|---|---|---|---|---|
| A CRUD page is | One class with attributes; the engine runs it | Generated or hand-written code | Generated or hand-written code | Generated code, once |
| When the model changes | Change the attribute | Regenerate or edit the code | Regenerate or edit the code | Edit the code by hand |
| Architecture | Yours | ABP's | ASP.NET Zero's | Yours |
| UI, users, sign-in | None: bring your own | Included | Included | None |
| Price | Free (MIT) | Free Community edition; paid editions | Paid | Free |

They solve different problems. The [full comparison](docs/compare.md) says when we would pick each one, with
sources and the date they were checked.

## Packages

| Package | Layer | Contains |
|---|---|---|
| `Attritect.Contracts` | Domain (optional) | `ISoftDelete`, `IFullAudited`: interfaces only, no dependencies |
| `Attritect.Abstractions` | Application | Attributes, events, behaviors, the page schema, compile-time checks |
| `Attritect.Core` | Application (to override engine classes) | Metadata, queries, mapping, the service pipeline |
| `Attritect.EntityFrameworkCore` | Infrastructure | The EF Core store |
| `Attritect.AspNetCore` | API | The HTTP API, permissions from claims, tenant from the request |
| `Attritect.Permissions` | Infrastructure (optional) | Roles and permissions in your database, with pages to manage them |
| `Attritect.SignIn` | Web/API (optional) | Phones and other apps sign in once: JWT access tokens and refresh tokens |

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
The same pattern in TypeScript, PHP and Python, each with tests and a sample app, is in the **[Attritect.TypeScript](https://github.com/khaledkamara/Attritect.TypeScript)**, **[Attritect.PHP](https://github.com/khaledkamara/Attritect.PHP)** and **[Attritect.Python](https://github.com/khaledkamara/Attritect.Python)** repositories ([one pattern, four languages](https://attritect.io/languages.html)).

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

## Contributing

Bug reports, ideas and pull requests are welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md), and look for issues
labelled **good first issue**. Please report security problems privately, as [SECURITY.md](SECURITY.md) explains.
Everyone taking part follows the [code of conduct](CODE_OF_CONDUCT.md).

If Attritect saves you time, a star on GitHub helps other .NET developers find it.

## License

[MIT](LICENSE). The Attritect Pro packages are licensed separately.
