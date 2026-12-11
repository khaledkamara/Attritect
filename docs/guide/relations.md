---
title: Lookups, parents and row actions
parent: Guide
nav_order: 3
faq:
  - q: "How do I turn a foreign key into a drop-down?"
    a: "Put [Lookup(typeof(CategoryModel))] on the key property. The schema then tells UIs the field is a choice from that page, and GET /api/crud/categories/lookup returns the options the caller may see."
  - q: "Can a request link to a row the caller can't see?"
    a: "No. Saving checks the value, and a key that doesn't exist, belongs to another tenant or is deleted is a 400."
  - q: "How do master-detail pages work in Attritect?"
    a: "Put [Parent(typeof(ParentModel)), Field] on the child's key. The parent page gets a row action that opens its children, a child can't move to another parent, and children follow the parent's row rules."
---
# Lookups, parents and row actions

## Lookups: foreign keys as choices

```csharp
[Lookup(typeof(CategoryModel)), Field(Label = "Category"), Required]
public int CategoryId { get; set; }

[Grid(Title = "Category")]
public string? CategoryName { get; set; }      // flattened for the list
```

- The schema tells UIs the field is a choice from the `categories` page.
- `GET /api/crud/categories/lookup?q=too&take=20` returns `[{ "value": 3, "text": "Tools" }]`: only rows the
  caller may see (their tenant, the page's fixed filters, not soft-deleted). `ids=3,4` labels existing values.
- **Saving checks the value**: a key that doesn't exist, belongs to another tenant or is deleted is a 400, so a
  request can't link to rows its caller can't see.
- `[Lookup(typeof(X), Preload = true)]` puts all options in the schema (small lists).

The text is the target page's `LookupText`. In server-side code, `ICrudLookups` gives the same options, with the
same visibility rules, e.g. for an MVC dropdown:

```csharp
var items = await lookups.GetAsync<CategoryModel>(ct);      // ICrudLookups
ViewBag.Categories = items.ToSelectList(selected: model.CategoryId, placeholder: "Choose…");
```

## Parents: master-detail pages

```csharp
[CrudPage("package-courses", Entity = typeof(PackageCourse))]
public class PackageCourseModel
{
    public int Id { get; set; }

    [Parent(typeof(PackageModel)), Field]
    public int PackageId { get; set; }
    ...
}
```

- The parent page gets a row action that opens the children: `/package-courses?f.packageId=3`.
- Listing children needs the parent filter (`RequiredForList = false` to allow listing all).
- A row can't move to another parent: changing the parent key on update is a 400.
- **Children follow the parent's row rules.** If the parent page has `[OwnRows]`, `[ScopeBy]` or a row rule class,
  a caller sees and changes only children of parents they can see (`?f.packageId=` of a hidden package lists
  nothing). This needs a navigation from the child entity to the parent entity (`PackageCourse.Package`); startup
  and the build (CRUD019) say so when it's missing. `crud:{parent}:all` or `crud:{child}:all` lifts it. Set
  `[Parent(typeof(PackageModel), InheritRowRules = false)]` for children meant to be visible on their own.
- The schema lists `parent` and `children`, so UIs link them without configuration.

## Row actions

```csharp
[RowAction("invoice", Label = "Invoice", Icon = "receipt", Navigate = "/invoices/{id}", EnabledBy = "canInvoice")]
public class OrderModel
{
    [Computed] public bool CanInvoice { get; set; }
}
```

`Navigate` fills `{field}` from the row; `EnabledBy` names a boolean field that enables the action per row.
Edit and delete are built-in actions; `EnabledBy = "canDelete"` style flags come from computed values.

{% include faq.html %}
