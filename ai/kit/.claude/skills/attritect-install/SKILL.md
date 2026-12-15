---
name: attritect-install
description: For Attritect for .NET (C#) code only, not the TypeScript, PHP or Python engines. Add Attritect to an existing .NET 10 project that doesn't use it yet - packages, DbContext conventions, Program.cs wiring, permissions, a first page over an existing entity - without breaking what's there. Use when asked to "add Attritect", "install Attritect" or "use Attritect in this project".
license: MIT
compatibility: For projects built on Attritect 0.3 (.NET 10, EF Core). Plain Markdown, usable by any assistant that reads SKILL.md.
---

# Add Attritect to an existing project

Attritect sits next to what the project already has: existing controllers, endpoints and queries keep working.
Follow the steps in order and finish with a build and a request to the new API.

This skill changes the project's own files: package references, the DbContext, `Program.cs` and one new page model.
After step 0, tell the user which files you'll change and wait for their go-ahead. Change nothing outside the
project, and don't install tools, plugins or other skills.

## 0. Look first

Find out, and write down in your report:

- **Target framework**: every project must be `net10.0` or later. If not, stop and ask: upgrading is a separate task.
- **Shape**: one web project, or layers (Domain / Application / Infrastructure / Web, or Business / Data / Web).
- **The DbContext**: its class, its project, and the database provider. Attritect needs EF Core.
- **Sign-in**: how users are authenticated (Identity, JWT, OpenID Connect, cookies, none) and where claims come from.
- **Central package management**: is there a `Directory.Packages.props`?
- **One simple entity** for the first page: a lookup or settings table with an `Id` and a name is best.

## 1. Packages

| Package | Goes in |
|---|---|
| `Attritect.Abstractions` | The project that will hold the page models (Application; the web project if there's one project) |
| `Attritect.Contracts` | The entities' project, only if you'll use `ISoftDelete` / `IFullAudited` |
| `Attritect.EntityFrameworkCore` | The DbContext's project |
| `Attritect.AspNetCore` | The web project |

```powershell
dotnet add src/MyApp.Application package Attritect.Abstractions
dotnet add src/MyApp.Infrastructure package Attritect.EntityFrameworkCore
dotnet add src/MyApp.Web package Attritect.AspNetCore
```

With central package management, add `<PackageVersion Include="Attritect.*" Version="..." />` entries to
`Directory.Packages.props` (the same version for every Attritect package) and `<PackageReference>` without versions.

Respect the layers: page models never go in the Domain project, and the Domain project never references
anything but `Attritect.Contracts`.

## 2. DbContext

Add one line at the **end** of `OnModelCreating`:

```csharp
modelBuilder.ApplyCrudConventions(this);   // soft-delete filter, unique indexes that ignore deleted rows
```

It changes the database only for entities that implement `ISoftDelete` (filtered unique indexes). If the project
uses migrations, run `dotnet ef migrations add AddAttritect` and look at it: an empty migration is expected; delete
it if so, otherwise keep it and say what it changes.

## 3. Program.cs

```csharp
builder.Services
    .AddCrudEngine(o => o.AddPagesFrom(typeof(SomePageModel).Assembly))   // the assembly with the page models
    .UseEntityFrameworkCore<AppDbContext>()
    .AddHttpApi();

// ... after builder.Build(), after the project's existing UseAuthentication() / UseAuthorization() if it has them:
app.MapCrudEngine();         // /api/crud/{page}
```

Keep the existing `AddDbContext` registration: the engine uses it. If the project is multi-tenant, read the
`attritect-security` skill before turning on `o.UseMultiTenancy<TKey>()`.

## 4. Permissions

The API is **deny by default**: anonymous callers get 401, callers without a permission claim 403. Claims look like
`crud:{page}:view`, `crud:{page}:create`, `crud:{page}:*` or `crud:*`.

- If the sign-in can issue claims (roles mapped to claims, a claims transformation, Identity user claims), give
  administrators `crud:*` there and tell the user which claims each role should get.
- If the project has no sign-in yet, add a development-only middleware that signs requests in with `crud:*`,
  registered inside `if (app.Environment.IsDevelopment())`, and say clearly in the report that it must be replaced
  before going live. Never add `AllowAllPermissions = true` outside development.

## 5. The first page

Pick the simple entity from step 0. Write its page model in the page-model project, following the
`attritect-crud-page` skill:

```csharp
[CrudPage("countries", Entity = typeof(Country), Title = "Countries", ItemTitle = "Country", DefaultSort = "Name", LookupText = "Name")]
public class CountryModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(100), Unique]
    public string Name { get; set; } = "";
}
```

Don't change the entity or the table for this: a page model maps onto what exists. Match `[Required]` and
`SafeText(n)` to the column's nullability and length. If an existing controller already serves this entity, leave
it in place and say the page can replace it later.

## 6. The AI kit (a suggestion, not a step)

Don't download or install anything. If the project has no `AGENTS.md`, end the report by telling the user that the
Attritect AI kit (https://github.com/khaledkamara/attritect-ai-kit) has an `AGENTS.md` and rules for Cursor,
Copilot and Windsurf they can add themselves, and give them what you found in step 0 for its **This project** table.

## 7. Prove it

1. `dotnet build`: fix every `CRUDxxx` diagnostic; never suppress one. No new warnings.
2. Run the app and call `GET /api/crud/pages`, then `GET /api/crud/countries?sort=name:asc` as a user with
   `crud:*`. Both must answer 200 with data.
3. If there's a test project with a `WebApplicationFactory`, add one test that lists the new page.
4. Run the existing tests: they must still pass.

Report: the packages added and where, the lines changed in the DbContext and Program.cs, how permissions are
granted, the first page's URL, and anything left for the user (real sign-in, migrations to review).
