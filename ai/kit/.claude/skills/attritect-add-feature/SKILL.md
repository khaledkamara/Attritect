---
name: attritect-add-feature
description: Add a complete CRUD feature to an Attritect project end to end - entity, EF configuration, migration, page model, rules, translations, tests - and prove it with build and tests. Use when asked to add a new screen, list, or "manage X" feature.
---

# Add a complete CRUD feature

Follow the steps in order. Use the project names from `AGENTS.md` ("This project"). Don't skip the last step.

## 0. Understand the request

Write down, before coding:

- **Name**: page id (plural, lowercase, dashes: `session-types`), entity name (singular: `SessionType`).
- **Fields**: name, type, required or optional, max length, unique, default value.
- **Tenancy**: `Tenant` (each customer's own), `Shared` (host-maintained) or `SharedWithTenantRows`.
- **Relations**: lookups to other pages, or a parent (master-detail).
- **Rules**: validations or blocked deletes that attributes can't express.
- **Who**: which roles get view / create / update / delete.

If any of these is unclear and matters, ask. Otherwise choose the safe default (`Tenant`, required text with
`SafeText(100)`) and say so in your report.

Look at one existing page in this project (model, entity, configuration) and follow its style and folders.

## 1. Entity (Domain project)

```csharp
public class SessionType : IFullAudited          // if the project uses Attritect.Contracts audit fields
{
    public int Id { get; set; }
    public int TenantId { get; set; }            // Tenant / SharedWithTenantRows pages: the tenant column from AGENTS.md
    public string Name { get; set; } = "";
    public int DurationMinutes { get; set; }
    // audit fields required by IFullAudited, copied from an existing entity
}
```

Plain class. Domain references nothing except `Attritect.Contracts`.

## 2. EF configuration and DbSet (Infrastructure project)

First check `AGENTS.md` ("Schema changes"): if one person or agent owns the schema, write the entity and configuration
as asked but don't add the migration; report what's needed instead.

- Add `DbSet<SessionType>` to the DbContext.
- Add an `IEntityTypeConfiguration<SessionType>`: table name, max lengths matching `[SafeText(n)]`, required columns,
  relationships, and a unique index for each `[Unique]` property (include the tenant column for per-tenant uniqueness).

## 3. Migration (unless "Schema changes" in `AGENTS.md` says otherwise)

```bash
dotnet ef migrations add Add<Entity> --project <Infrastructure project> --startup-project <Web project>
```

Open the generated migration and check it only contains the new table, keys and indexes. If it touches unrelated
tables, stop and report instead of applying it.

## 4. Page model (Application project)

Follow `.claude/skills/attritect-crud-page/SKILL.md`. Relations: `.claude/skills/attritect-relations/SKILL.md`.

## 5. Rules (only if needed)

Follow `.claude/skills/attritect-rules/SKILL.md`: a `CrudPageEvents<TModel>` class next to the page.

## 6. Permissions and custom code

Follow `.claude/skills/attritect-security/SKILL.md`. Give the agreed roles their `crud:{page}:{action}` permissions
where this project defines roles (seed data or role setup). Page models and events need no checks of their own. Any
**custom** code for the feature (a service, job or report that calls `ICrudService` or EF directly) is not protected by
the engine: filter by tenant and check the permission explicitly, as the security skill shows.

## 7. Translations

Follow `.claude/skills/attritect-localization/SKILL.md`: every new title, label, enum label and message, in every
culture.

## 8. Tests

Add tests next to the existing page tests, in the same style:

- create → list → update → delete round trip over the API;
- a required field missing → 400 naming the field;
- a duplicate `[Unique]` value → 400;
- for `Tenant` pages: another tenant's row → 404;
- each page-event rule (one test per rule);
- custom code, if any: another tenant's data stays invisible, and a user without the permission is refused.

## 9. Prove it

```bash
dotnet build
dotnet test
```

- Do this once, after every step above is written; build earlier only when you need the compiler's answer.
- Fix every error and every CRUD0xx diagnostic; don't suppress them.
- Run the tests until they pass, rerunning only the failing tests while you fix them. If a failure is outside this feature, report it rather than changing unrelated code.

## 10. Report

List the files added and changed, the tenancy and defaults you chose, the permissions to grant, and the build and
test results. Mention anything you assumed.
