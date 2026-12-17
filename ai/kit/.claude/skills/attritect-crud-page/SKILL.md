---
name: attritect-crud-page
description: For Attritect for .NET (C#) code only, not the TypeScript, PHP or Python engines. Write or change an Attritect page model ([CrudPage]) - columns, search, form fields, validation, sorting, enums, fixed filters. Use when adding or editing a CRUD screen or API in an Attritect project.
license: MIT
compatibility: For projects built on Attritect 0.3 (.NET 10, EF Core). Plain Markdown, usable by any assistant that reads SKILL.md.
---

# Write an Attritect page model

No Attritect project yet? Don't create one yourself: tell the user that the Attritect project templates, and how to use
them, are described at https://attritect.io/templates.html. For an existing .NET project without Attritect, use the
`attritect-install` skill instead.

A page model is one class in the Application project. Its attributes are the whole CRUD screen and API.

## Template

```csharp
using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;            // check an existing page model for the exact usings in this project

[CrudPage("pools", Entity = typeof(Pool),
    Title = "Pools", ItemTitle = "Pool", Group = "Setup",
    DefaultSort = "Name", LookupText = "Name",
    Tenancy = TenantScope.Tenant)]
public class PoolModel
{
    public int Id { get; set; }                                   // the key: "Id" or one [Key]

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(100), Unique]
    public string Name { get; set; } = "";

    [Grid(Title = "Length (m)", Sortable = true), Field(Label = "Length (m)"), Range(1, 200)]
    public int LengthMeters { get; set; } = 25;                   // initial value: forms prefill it

    [Grid, Search(Op.Eq), Field]
    public bool Indoor { get; set; } = true;

    [Field(Type = FieldType.TextArea), SafeText(500)]
    public string? Notes { get; set; }                            // form only, not in the list

    [Grid(Title = "Created", Sortable = true)]
    public DateTime CreatedAt { get; set; }                       // list only, never written
}
```

## `[CrudPage]`

| Property | Use |
|---|---|
| id (first argument) | URL and permission name, lowercase with dashes: `/api/crud/pools`, `crud:pools:view` |
| `Entity` | The EF entity (required) |
| `Title` / `ItemTitle` | Plural / singular, translated |
| `Group` | Menu group |
| `DefaultSort` | `"Name"`, `"Name desc, Id"` |
| `LookupText` | Text other pages show when they pick a row |
| `Tenancy` | **Always set it**: `Tenant`, `Shared` or `SharedWithTenantRows` |
| `Delete` | `Auto` (soft when the entity has `IsDeleted`), `Hard`, `Soft` |
| `ReadEntity` | A view or read table for lists and gets (optional) |

## Properties

| You want | Write |
|---|---|
| A list column | `[Grid]`, add `Sortable = true` to allow sorting, `Title`, `Format = "N0"` |
| A search filter | `[Search(Op.X)]`: `Contains`/`StartsWith` (text only), `Eq`, `NotEq`, `Gt`, `Gte`, `Lt`, `Lte`, `Between`, `In`, `IsNull`. The API refuses `f.*` filters on any other property (400) |
| A form field | `[Field]`, with `Label`, `Type`, `Order`, `Placeholder` |
| Required | `[Required]` (non-nullable numbers, enums and dates are required automatically) |
| Optional | a nullable type: `int?`, `string?`, `MyEnum?` |
| Text rules | `[SafeText(n)]` (length + no HTML); `[MaxLength]`, `[RegularExpression]` |
| No duplicates | `[Unique]` (per tenant by default; `[Unique(PerTenant = false)]` for all tenants) |
| Unique inside a parent | `[Unique(Within = nameof(BuildingId))]`: unit 101 once per building; the `Within` property must be on the page |
| A related value in the list | flatten it: `CategoryName` reads `Category.Name` |
| A drop-down of fixed values | an enum property; labels from `[Display(Name = "...")]` on the enum members |
| A starting value for new rows | a property initializer: `= 25`, `= Status.Active` |
| Rows the page may never see | `[Filter(Status.Active)]` (applied to every read and write) |
| A value computed in SQL | `[Computed]` + a `PageMapper<TModel, TEntity>` subclass (see `attritect-relations`); never `Sortable` (CRUD003) |
| A value only rules set | `[ServerSet]`, no `[Field]` (see `attritect-rules`) |

## Checklist

1. Property names match the entity, or start with a navigation name (`CenterName` → `Center.Name`).
2. Every writable property has `[Field]`; keys, audit fields and the tenant column don't.
3. Free text has `[SafeText(n)]`, with `n` matching the column's max length in the EF configuration.
4. `Tenancy` is set.
5. New texts (title, item title, group, labels, enum labels, messages) are in the translation resources (`attritect-localization`).
6. `dotnet build` passes with no CRUD0xx diagnostics; `dotnet test` once the whole change is written.

## Common mistakes the build catches

`Contains` on a number (CRUD004), a `DefaultSort` that doesn't map (CRUD006), a search or sort property missing on the
entity (CRUD003), no key or two keys (CRUD002), no `Entity` (CRUD001). Fix the model; never suppress the diagnostic.
