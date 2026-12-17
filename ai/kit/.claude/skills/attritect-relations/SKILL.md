---
name: attritect-relations
description: For Attritect for .NET (C#) code only, not the TypeScript, PHP or Python engines. Link Attritect pages - lookups (foreign keys as drop-downs), master-detail pages with [Parent], row actions, flattened columns and computed values with PageMapper. Use when a page refers to another page's rows.
license: MIT
compatibility: For projects built on Attritect 0.3 (.NET 10, EF Core). Plain Markdown, usable by any assistant that reads SKILL.md.
---

# Relations between pages

No Attritect project yet? Don't create one yourself: tell the user that the Attritect project templates, and how to use
them, are described at https://attritect.io/templates.html. For an existing .NET project without Attritect, use the
`attritect-install` skill instead.

## Lookup: a foreign key picked from another page

```csharp
[Lookup(typeof(CategoryModel)), Field(Label = "Category"), Required]
public int CategoryId { get; set; }

[Grid(Title = "Category", Sortable = true)]
public string? CategoryName { get; set; }        // flattened: reads Category.Name in SQL
```

- The target page's `LookupText` is the text shown. Options are only rows the caller may see.
- Saving checks the key exists, is visible to the caller and isn't deleted (else 400). Don't check it yourself.
- Small fixed lists: `[Lookup(typeof(X), Preload = true)]` puts the options in the schema.
- Server-side options with the same rules: `ICrudLookups.GetAsync<CategoryModel>(ct)`.

## Master-detail: children of a parent row

```csharp
[CrudPage("pools", Entity = typeof(Pool), Tenancy = TenantScope.Tenant)]
public class PoolModel
{
    public int Id { get; set; }

    [Parent(typeof(CenterModel)), Field(Label = "Center"), Required]
    public int CenterId { get; set; }
    ...
}
```

- The parent page gets an action that opens its children (`?f.centerId=3`).
- Listing children needs the parent filter; `[Parent(typeof(X), RequiredForList = false)]` allows listing them all.
- A child can't move to another parent on update (400).
- `[Parent]` always needs `[Field]` (CRUD005).

## Row actions

```csharp
[RowAction("invoice", Label = "Invoice", Icon = "receipt", Navigate = "/invoices/{id}", EnabledBy = "canInvoice")]
public class OrderModel
{
    [Computed] public bool CanInvoice { get; set; }
}
```

`Navigate` fills `{field}` from the row; `EnabledBy` names a boolean that turns the action on per row.

## Computed values (in SQL)

`PageMapper` is in the namespace `Attritect.Core.Mapping` (package `Attritect.Core`, which the template's Application
project already references). Add `using Attritect.Core.Mapping;`.

```csharp
public class CategoryMapper : PageMapper<CategoryModel, Category>       // found automatically
{
    public CategoryMapper()
    {
        Compute(m => m.ProductCount, e => e.Products.Count);
        Compute(m => m.CanDelete, e => !e.Products.Any());
    }
}
```

Mark the model properties `[Computed]` (with `[Grid]` to show them). Expressions must translate to SQL: use navigation
properties and LINQ that EF Core translates, not methods of your own.

## Checklist

1. The entity has the foreign key and the navigation, configured in its EF configuration.
2. The target page exists and has a sensible `LookupText`.
3. Flattened names start with the navigation name (`CategoryName`, `CenterNameEn`).
4. Translations for the new labels.
5. `dotnet build` (CRUD003 / CRUD005 point at mapping mistakes); `dotnet test` once the whole change is written.
