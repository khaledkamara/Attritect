# Attritect

**The architecture engine for attribute-driven .NET apps.**

An attribute-driven CRUD engine for .NET 10. Describe a model with attributes; get a full API (list, search,
sort, paging, create, update, delete), a JSON page schema for any UI, validation, lookups, master-detail,
multi-tenancy, permissions, soft delete and audit fields, with no controller and no per-page view.

```csharp
[CrudPage("nationalities", Entity = typeof(Nationality))]
public class NationalityModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(100), Unique]
    public string Name { get; set; } = "";
}

builder.Services
    .AddCrudEngine(o => o.AddPagesFrom(typeof(NationalityModel).Assembly))
    .UseEntityFrameworkCore<AppDbContext>()
    .AddHttpApi();

app.MapCrudEngine();   // GET/POST /api/crud/nationalities, GET/PUT/DELETE /api/crud/nationalities/{id}, .../schema
```

## Packages

| Package | Layer | Contains |
|---|---|---|
| `Attritect.Contracts` | Domain | `ISoftDelete`, `IFullAudited`, ... (interfaces only) |
| `Attritect.Abstractions` | Application | Attributes, events, behaviors, page schema; compile-time checks and generator |
| `Attritect.Core` | Application (optional) | The engine, for overriding any step |
| `Attritect.EntityFrameworkCore` | Infrastructure | EF Core store, audit-field interceptor, soft-delete filter |
| `Attritect.AspNetCore` | Api | HTTP API, claims permissions, tenant from the request |
| `Attritect.Permissions` | Infrastructure (optional) | Roles and permissions in your database, with pages to manage them |
| `Attritect.SignIn` | Web/API (optional) | Phones and other apps sign in once: JWT access tokens and refresh tokens |

Also built in: Arabic and multi-language support (translations, right to left, Hijri dates, Arabic-aware search),
compile-time checks, and an AI kit so coding assistants follow Attritect's rules.

## Get started

```powershell
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp      # or attritect-minimal, attritect-ntier, attritect-ddd
```

- [Documentation](https://attritect.io): getting started, pages, security, localization
- [Which packages do I need?](https://github.com/khaledkamara/Attritect/blob/main/docs/guide/packages.md)
- [Examples](https://github.com/khaledkamara/Attritect.Examples) and [changelog](https://github.com/khaledkamara/Attritect/blob/main/CHANGELOG.md)

No third-party dependencies. MIT licensed. Attritect Pro (Blazor admin UI, audit history, Excel import/export) is
coming as separate commercial packages: [join the waiting list](https://docs.google.com/forms/d/e/1FAIpQLSfG42vIhy9VB4-VJ2x0jYTvnEWc3HOlzaHBxz_H273cz0teIg/viewform).
