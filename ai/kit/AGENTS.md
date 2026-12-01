# AGENTS.md: working on an Attritect project

This project is built on **Attritect**, an attribute-driven CRUD engine for .NET 10. Read this file before changing
code. Cursor, GitHub Copilot, Windsurf, Codex, Gemini and Claude Code all load it.

## This project

<!-- Fill in once per project. The AI relies on these names. -->

| | |
|---|---|
| Domain project (entities) | `src/<App>.Domain` |
| Application project (page models, events, resources) | `src/<App>.Application` |
| Infrastructure project (DbContext, configurations, migrations) | `src/<App>.Infrastructure` |
| Web/API project (composition root) | `src/<App>.Web` |
| Tests | `tests/<App>.Tests` |
| Tenant key | `TenantId` (`UseMultiTenancy<int>()`); write the real column name here if different |
| Translations | `src/<App>.Application/Localization/SharedResource.<culture>.resx` |
| Build and test | `dotnet build` then `dotnet test` |

## How Attritect works (30 seconds)

A **page** is one class with `[CrudPage]`. Its attributes describe the list (`[Grid]`), the search (`[Search]`), the
form (`[Field]`) and the validation (DataAnnotations, `[SafeText]`, `[Unique]`). From that class the engine serves
the full API at `/api/crud/{page}`: list, get, create, update, delete, schema, lookups. With Attritect Pro it also
serves an admin screen at `/admin/{page}`. Tenant isolation and permissions are enforced by the engine on every
operation.

The entity stays a plain class. The page model maps to it **by property name**; `CategoryName` reads
`Category.Name` (flattened, done in SQL).

## Rules

**Do**

- Add CRUD screens as **page models** in the Application project. One `[CrudPage]` class per screen.
- Set `Tenancy` explicitly on every page: `Tenant` (each tenant's own rows), `Shared` (host-maintained list),
  `SharedWithTenantRows` (shared rows plus each tenant's own). Never rely on `Auto` for new pages.
- Mark every writable property with `[Field]`. Only `[Field]` properties are ever written.
- Use `[SafeText(n)]` on free text (max length and no HTML) and `[Required]` / `[Range]` / `[Unique]` as needed.
- Put business rules in a `CrudPageEvents<TModel>` subclass next to the page (validation, cancel a delete, set values).
- Add every new title, label and message to the translation resources, in every culture the project supports.
- For a new entity: entity (Domain) → EF configuration and `DbSet` (Infrastructure) → migration → page model.
- After any change: `dotnet build` (the compile-time checks CRUD001–CRUD017 run here) and `dotnet test`.

**Don't**

- Don't write controllers, DTOs, repositories or services for CRUD; the engine provides them.
- Don't write admin list/edit pages by hand when Attritect Pro is installed; it renders them from the page model.
- Don't filter by tenant by hand, and don't set the tenant column from the request: the engine stamps and checks it.
- Don't check permissions by hand in CRUD code; they are claims `crud:{page}:{action}` checked by the engine.
- Don't put `[Field]` on keys, audit fields or the tenant column.
- Don't suppress a CRUD0xx diagnostic. Fix the page model instead: each one is a real mistake.
- Don't reference EF Core or ASP.NET Core from the Application project, or anything from Domain except
  `Attritect.Contracts`.

## Skills

Step-by-step recipes live in `.claude/skills/`. Every AI tool can read them as plain Markdown:

| Task | Skill |
|---|---|
| Add a complete CRUD feature (entity → migration → page → translations → tests) | `.claude/skills/attritect-add-feature/SKILL.md` |
| Write or change a page model (columns, search, fields, validation) | `.claude/skills/attritect-crud-page/SKILL.md` |
| Lookups (foreign keys), master-detail pages, row actions, computed values | `.claude/skills/attritect-relations/SKILL.md` |
| Business rules: page events, handlers, behaviors, overriding one engine step | `.claude/skills/attritect-rules/SKILL.md` |
| Permissions, roles, multi-tenancy, restricted fields, row rules | `.claude/skills/attritect-security/SKILL.md` |
| Translations, Arabic/English, right to left | `.claude/skills/attritect-localization/SKILL.md` |

## When the build reports CRUDxxx

| Code | Usual fix |
|---|---|
| CRUD001 | Add `Entity = typeof(...)` to `[CrudPage]` |
| CRUD002 | Give the model one key: a property named `Id`, or one `[Key]` |
| CRUD003 | The property doesn't exist on the entity: fix the name, or flatten it (`CategoryName`) |
| CRUD004 | `Contains` / `StartsWith` only work on text: use `Eq`, `Between` or `In` |
| CRUD006 | `DefaultSort` names a property that doesn't map |

The full list is in the Attritect guide, "Compile-time checks and generated names".
