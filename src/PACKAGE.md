# ArchitectureEngine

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
| `ArchitectureEngine.Contracts` | Domain | `ISoftDelete`, `IFullAudited`, ... (interfaces only) |
| `ArchitectureEngine.Abstractions` | Application | Attributes, events, behaviors, page schema; compile-time checks and generator |
| `ArchitectureEngine.Core` | Application (optional) | The engine, for overriding any step |
| `ArchitectureEngine.EntityFrameworkCore` | Infrastructure | EF Core store, audit-field interceptor, soft-delete filter |
| `ArchitectureEngine.AspNetCore` | Api | HTTP API, claims permissions, tenant from the request |
| `ArchitectureEngine.Permissions` | Infrastructure (optional) | Roles and permissions in your database, with pages to manage them |

No third-party dependencies. MIT licensed. Pro add-ons (Blazor admin UI, audit history, import/export) are
separate commercial packages.

Documentation: the guide in the repository's `docs/` folder.
