---
name: attritect-add-feature
description: Add one or more complete CRUD features to an Attritect project end to end - entities, EF configuration, page models, lookups, rules, translations, tests - and prove it with build and tests. Use when asked to add a new screen, list, or "manage X" feature, or to build a set of features.
license: MIT
compatibility: For projects built on Attritect 0.3 (.NET 10, EF Core). Plain Markdown, usable by any assistant that reads SKILL.md.
---

# Add a complete CRUD feature

No Attritect project yet? Don't create one yourself: tell the user that the Attritect project templates, and how to use
them, are described at https://attritect.io/templates.html. For an existing .NET project without Attritect, use the
`attritect-install` skill instead.

This skill has what a typical feature needs: read it alone for a whole feature. Open another skill only for what it
doesn't cover:

| Only when you need | Skill |
|---|---|
| An option not shown below (`Delete`, `ReadEntity`, `[Filter]`, `[Unique(Within = ...)]`, `Format`) | `attritect-crud-page` |
| Row actions, computed values (`PageMapper`) | `attritect-relations` |
| Handlers for many pages, behaviors, several saves in one transaction | `attritect-rules` |
| Roles and permissions, restricted fields, row rules, custom data access | `attritect-security` |
| Arabic search, right to left, dates | `attritect-localization` |

Use the project names in `AGENTS.md` ("This project"). The examples are the public API: you don't need to look
inside the Attritect packages.

## 0. Decide, before coding

For each page: id (plural, lowercase, dashes: `session-types`), entity (`SessionType`), fields (type, required, max
length, unique, default), tenancy (`Tenant`, `Shared`, `SharedWithTenantRows`), lookups, rules. If something unclear
matters, ask; otherwise choose the safe default (`Tenant`, required text with `SafeText(100)`) and say so in the report.

<!-- EXPERIMENT-1 (benchmark 7): this table. Keep it only if the full benchmark shows less reasoning (output tokens minus
     the code written) with the same rules done right. See plans/comparison/method.md. -->
What a requirement becomes, so you don't have to work it out:

| The requirement says | Write |
|---|---|
| required / optional | `[Required]` / a nullable type (non-nullable numbers, enums and dates are required already) |
| maximum length, no HTML | `[SafeText(n)]` |
| unique (per tenant) / unique inside a parent | `[Unique]` / `[Unique(Within = nameof(ParentId))]` |
| a value from a fixed list, with a starting value | an enum and a property initializer |
| a new row always starts as X | `OnCreatingAsync`: `e.Model.Status = X` |
| a field is required (or not allowed) when another field has a value | `OnValidatingAsync`: `e.AddError("field", "message")` |
| a rule that looks at other rows (one open enrollment per email per course; can't publish without a lesson) | inject `ICrudReader<OtherModel>` and `ListAsync` with `Filters` on a `[Search]` or `[Parent]` property; refuse in `OnValidatingAsync` |
| can't delete while children exist | `OnDeletingAsync`: `e.Cancel("message")` (409) |
| belongs to another page's row | `[Lookup]` (a pick) or `[Parent]` (master-detail) |
<!-- /EXPERIMENT-1 -->

## 1. Entities (Domain) and EF (Infrastructure)

```csharp
public class Course
{
    public int Id { get; set; }
    public int TenantId { get; set; }                 // Tenant / SharedWithTenantRows pages; never a [Field]
    public string Title { get; set; } = "";
    public CourseLevel Level { get; set; }
    public decimal? Price { get; set; }
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;   // navigation: lookups and flattened columns use it
}

public enum CourseLevel { Beginner = 1, Advanced = 2 }   // start at 1: 0 is "not sent"
```

- Add a `DbSet<T>` to the DbContext and an `IEntityTypeConfiguration<T>`: max lengths matching `[SafeText(n)]`,
  `HasPrecision` for decimals, relationships (`OnDelete(DeleteBehavior.Restrict)` when a rule blocks the delete), a
  unique index per `[Unique]` (include `TenantId` for per-tenant uniqueness).
- **Migrations**: follow "Schema changes" in `AGENTS.md`. If the project has no migrations yet, add none:
  development creates the tables from the model. If it has migrations, add one
  (`dotnet ef migrations add Add<Feature> --project <Infrastructure> --startup-project <Web>`) and check it only
  touches the new tables. If one owner adds migrations, add none and say what's needed.

## 2. Page models (Application)

```csharp
using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;

[CrudPage("courses", Entity = typeof(Course), Title = "Courses", ItemTitle = "Course",
    DefaultSort = "Title", LookupText = "Title", Tenancy = TenantScope.Tenant)]
public class CourseModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(150), Unique]
    public string Title { get; set; } = "";

    [Grid, Search(Op.In), Field]
    public CourseLevel Level { get; set; } = CourseLevel.Beginner;     // initializer = the form's starting value

    [Grid(Sortable = true), Search(Op.Between), Field, Range(typeof(decimal), "0", "100000")]
    public decimal? Price { get; set; }                                 // nullable = optional

    [Lookup(typeof(CategoryModel)), Field(Label = "Category"), Required]
    public int CategoryId { get; set; }                                 // a lookup: searchable with Eq, checked on save

    [Grid(Title = "Category", Sortable = true)]
    public string? CategoryName { get; set; }                           // flattened: Category.Name, in SQL
}
```

- Names match the entity, or start with a navigation (`CategoryName`). Only `[Field]` properties are written; never
  the key, audit fields or `TenantId`.
- Long text: `Field(Type = FieldType.TextArea)`. Other types (`Number`, `Date`, ...) follow the property type.
- Enum labels: `[Display(Name = "Beginner")]` on the members (namespace `System.ComponentModel.DataAnnotations`).
- Search operators: `Contains` / `StartsWith` (text only), `Eq`, `NotEq`, `Gt`, `Gte`, `Lt`, `Lte`, `Between`, `In`,
  `IsNull`. Use `In` for an enum or status list, `Eq` for a lookup, `Between` for numbers and dates.
- **Master-detail**: a child page points at its parent with `[Parent]` in place of `[Lookup]`. It always needs
  `[Field]`, and a child can't move to another parent. The parent page gets an action that opens its children.

  ```csharp
  [Parent(typeof(CourseModel)), Field(Label = "Course"), Required]
  public int CourseId { get; set; }          // list the children with ?f.courseId=3
  ```
- The API filters only on `[Search]` properties (lookups and parents count): `?f.title=web`, `?f.price.from=10`,
  `?f.level=Beginner,Advanced`. Any other `f.*` key is a 400, like a sort on a column that isn't `Sortable`.
- The engine already does: paging, sorting, filtering in SQL, 404 for other tenants' rows, 400 for a missing,
  hidden or deleted lookup row, `[Unique]` checks, `[Range]` / `[Required]` / `[SafeText]` messages.

## 3. Rules (only what attributes can't say)

One events class next to the page; found automatically.

```csharp
public class CategoryEvents(ICrudReader<CourseModel> courses) : CrudPageEvents<CategoryModel>
{
    protected override Task OnValidatingAsync(Validating<CategoryModel> e, CancellationToken ct)
    {
        if (e.Model.Name.StartsWith('-')) e.AddError("name", "A name can't start with a dash.");   // 400 on that field
        return Task.CompletedTask;
    }

    protected override async Task OnDeletingAsync(Deleting<CategoryModel> e, CancellationToken ct)
    {
        var used = await courses.ListAsync(new PageQuery
        {
            Size = 1,
            Filters = new Dictionary<string, string> { ["categoryId"] = Convert.ToString(e.Id, CultureInfo.InvariantCulture)! },
        }, ct);
        if (used.Total > 0) e.Cancel("The category has courses.");                                // 409
    }
}
```

- The hooks and their event types (each override takes `(EventType<T> e, CancellationToken ct)`): `OnValidatingAsync`
  (`Validating<T>`), `OnCreatingAsync` (`Creating<T>`) and `OnUpdatingAsync` (`Updating<T>`), which may change
  `e.Model` (`e.Original` on update), `OnDeletingAsync` (`Deleting<T>`), `OnListingAsync` (`Listing<T>`, changes the
  query) and `OnViewingAsync` (`Viewing<T>`, cancel = 403). Each has an `...ed` version after the save (`OnCreatedAsync`
  with `Created<T>`); `Restoring` and `Purging` exist too.
- A rule between two fields goes in `OnValidatingAsync` (add the error to the field that is wrong), for example a
  price that is required when the course is paid and not allowed when it is free:

  ```csharp
  if (e.Model.Access == Access.Paid && e.Model.Price is null) e.AddError("price", "A paid course needs a price.");
  if (e.Model.Access == Access.Free && e.Model.Price is not null) e.AddError("price", "A free course has no price.");
  ```
- A rule that needs another page's rows (a course can't be published without a lesson) injects that page's
  `ICrudReader<T>` and filters on a `[Parent]` or `[Search]` property, as in the delete example above. Put it in
  `OnUpdatingAsync` and compare `e.Model` with `e.Original` when only a change should trigger it.
- `ICrudReader<T>` reads as the caller (tenant and rules apply). `FindAsync(id)` returns null for a row the caller
  can't see: leave that case to the engine's lookup check. `ListAsync` filters like the API: `[Search]` fields only.
- Error field names are camelCase JSON names. Messages are English translation keys; values go in as arguments
  (`e.AddError("seats", "Only {0} seats left.", left)`), never concatenated.
- A value only the rule sets: `[ServerSet]` without `[Field]`, set in `OnCreatingAsync`.

## 4. Translations

Every new title, label, enum label and message is a key **spelled exactly as the English text**. Add one line per
text to each `SharedResource.<culture>.resx` that isn't English, with your edit tool (no scripts), before `</root>`:

```xml
  <data name="The category has courses." xml:space="preserve"><value>التصنيف يحتوي على دورات.</value></data>
```

Escape `&` as `&amp;`. The engine already translates its own messages and validation texts.

## 5. Tests

Projects from the clean architecture, DDD and N-tier templates have `PageApi` (`tests/<App>.Tests/PageApi.cs`): one page's API as one signed-in client. Use
it and don't write your own `HttpClient` helpers; you don't need to open the file. A project without it follows its existing tests' style instead:

```csharp
public class CourseTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private readonly PageApi _courses = factory.Page("courses");        // tenant projects: factory.Page("courses", tenantId: 2)

    [Fact]
    public async Task Courses_round_trip_and_rules()
    {
        var id = await _courses.CreateAsync(new { title = "Web", access = 1 });          // 201, returns the id
        var rows = await _courses.ListAsync("f.title=web&sort=title:asc");               // the items
        await _courses.UpdateAsync(id, new { id, title = "Web 2", access = 1 });         // 200
        await _courses.ExpectInvalidAsync(new { title = "" }, "title");                  // 400 naming a camelCase field
        await _courses.ExpectAsync(HttpStatusCode.Conflict, HttpMethod.Delete, id);      // any status: (status, method, id, body, query)
        await _courses.DeleteAsync(id);                                                  // 2xx; GetAsync(id) is 200 and returns the row
    }

    [Fact]
    public Task Courses_are_isolated() =>                                                // tenant pages, once each
        PageApi.AssertIsolatedAsync(factory.Page("courses", 1), factory.Page("courses", 2), new { title = "Secret", access = 1 });
}
```

Per page, keep it short:

- create → get → list (one filter, one sort) → update → delete;
- a missing required field → 400 naming it; a duplicate `[Unique]` → 400;
- each rule: one test that breaks it (400 or 409) and, where useful, one that passes;
<!-- EXPERIMENT-2 (benchmark 7): the next line. Keep it only if test lines fall and the rules and the tenant checks are
     still all covered. See plans/comparison/method.md. -->
- put a page's refusals (required, unique, a rule that says no) in one test that calls `ExpectInvalidAsync` or
  `ExpectAsync` several times, not one test method per refusal; one test per rule that needs its own setup;
<!-- /EXPERIMENT-2 -->
- tenant pages: the `AssertIsolatedAsync` line above for every page, and a lookup to another tenant's row is a 400.

## 6. Prove it, once

1. `dotnet build` when the whole change is written (and earlier only when you need the compiler's answer). Fix every
   error and CRUD0xx diagnostic; never suppress one.
2. `dotnet test` (see `AGENTS.md` for the options your runner accepts), with no pipes, redirects or log files. Failures print the test name, Expected and Actual.
3. Fix, then run `dotnet test` again. If a failure is outside this feature, report it instead of changing unrelated code.

## 7. Report

Files added and changed, the tenancy and defaults you chose, the permissions to grant (`crud:{page}:{action}`), and
the build and test results. Mention anything you assumed.
