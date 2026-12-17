---
title: One pattern, four languages
nav_order: 5
description: Attritect in C#, TypeScript, PHP and Python. The same pattern in each language, one AI kit for all four, and the benchmark numbers for each library.
---

# One pattern, four languages

Attritect is a pattern before it is a library: **each screen is one annotated class, and one engine runs the secure
CRUD API for it**. List, search, sorting, paging, validation, permissions (deny by default), tenant isolation and
lookups live once in the engine, and every page inherits them. The same pattern now comes in four languages, each in
its own repository, with its own tests and a sample app.

<div class="cards">
  <a class="card navy" href="https://github.com/khaledkamara/Attritect" target="_blank" rel="noopener">
    <span class="card-icon">C#</span>
    <span class="card-title">Attritect for .NET</span>
    <span class="card-text">C# attributes, .NET 10, EF Core. The original: NuGet packages, templates, 300+ engine tests. github.com/khaledkamara/Attritect</span>
  </a>
  <a class="card" href="https://github.com/khaledkamara/Attritect.TypeScript" target="_blank" rel="noopener">
    <span class="card-icon">TS</span>
    <span class="card-title">Attritect.TypeScript</span>
    <span class="card-text">Decorators, Node.js, no runtime dependencies. 25 tests and a sample app. github.com/khaledkamara/Attritect.TypeScript</span>
  </a>
  <a class="card gold" href="https://github.com/khaledkamara/Attritect.PHP" target="_blank" rel="noopener">
    <span class="card-icon">PHP</span>
    <span class="card-title">Attritect.PHP</span>
    <span class="card-text">PHP 8.2+ attributes, PDO and SQLite. 94 tests and a sample app. github.com/khaledkamara/Attritect.PHP</span>
  </a>
  <a class="card navy" href="https://github.com/khaledkamara/Attritect.Python" target="_blank" rel="noopener">
    <span class="card-icon">Py</span>
    <span class="card-title">Attritect.Python</span>
    <span class="card-text">Python 3.11+, typing.Annotated markers, standard library only. 105 tests and a sample app. github.com/khaledkamara/Attritect.Python</span>
  </a>
</div>

## The same screen in each language

The Courses page of an online academy (one academy per tenant): a unique title, a category drop-down, free or paid,
a price, and a status. The C# version is the one on the [home page](index.md); the other three come from the
benchmark runs below, where an AI wrote them and they passed all 32 API checks. All four are shortened to the same
fields.

**C#**

```csharp
[CrudPage("courses", Entity = typeof(Course), Title = "Courses", ItemTitle = "Course", Group = "Academy",
    DefaultSort = "Title", LookupText = "Title", Tenancy = TenantScope.Tenant)]
public class CourseModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(200), Unique]
    public string Title { get; set; } = "";

    [Lookup(typeof(CategoryModel)), Search(Op.Eq), Field(Label = "Category"), Required]
    public int CategoryId { get; set; }

    [Grid, Search(Op.Eq), Field]
    public CourseAccess Access { get; set; } = CourseAccess.Free;

    [Grid(Format = "N2"), Field, Range(typeof(decimal), "0.01", "1000000")]
    public decimal? Price { get; set; }

    [Grid, Search(Op.In), Field]
    public CourseStatus Status { get; set; } = CourseStatus.Draft;
}
```

**TypeScript**

```typescript
@CrudPage("courses", { entity: Course, title: "Courses", defaultSort: "title" })
export class CourseModel {
  id = 0;
  @ValueType("number") tenantId: number | null = null;

  @Grid({ sortable: true }) @Search("contains") @Field() @Required() @SafeText(200) @Unique()
  title = "";

  @Grid() @Search("eq") @Field({ label: "Category" }) @Required() @Lookup(() => CategoryModel) @ValueType("number")
  categoryId: number | null = null;

  @Grid() @Search("eq") @Field() @Required() @Pattern(/^(Free|Paid)$/, "Access must be Free or Paid.")
  access = "Free";

  @Grid({ sortable: true }) @Field() @ValueType("number")
  price: number | null = null;

  @Grid() @Search("eq") @Field() @Required()
  @Pattern(/^(Draft|Published|Archived)$/, "Status must be Draft, Published or Archived.")
  status = "Draft";
}
```

**PHP**

```php
#[CrudPage('courses', title: 'Courses', defaultSort: 'title')]
class CourseModel
{
    public int $id = 0;
    public ?int $tenantId = null;

    #[Grid(sortable: true), Search('contains'), Field, Required, SafeText(200), Unique]
    public string $title = '';

    #[Grid, Search, Field(label: 'Category'), Required, Lookup(CategoryModel::class)]
    public int $categoryId = 0;

    #[Grid, Search, Field]
    public Access $access = Access::Free;

    #[Grid, Field, Range(0.01, 1000000), RequiredWhen('access', Access::Paid), EmptyWhen('access', Access::Free)]
    public ?float $price = null;

    #[Grid, Search, Field, SetOnCreate(CourseStatus::Draft)]
    public CourseStatus $status = CourseStatus::Draft;
}
```

**Python**

```python
@crud_page("courses", title="Courses", default_sort="title")
class CourseModel:
    id: int = 0
    tenant_id: int | None = None
    title: Annotated[str, Grid(sortable=True), Search("contains"), Field(), Required(), SafeText(200), Unique()] = ""
    category_id: Annotated[int, Grid(), Search(), Field(label="Category"), Required(), Lookup(CategoryModel)] = 0
    access: Annotated[Access, Grid(), Search(), Field()] = Access.FREE
    price: Annotated[float | None, Grid(), Field(), Range(0.01, 1_000_000),
                     RequiredWhen("access", "Paid"), EmptyWhen("access", "Free")] = None
    status: Annotated[CourseStatus, Grid(), Search(), Field(), SetOnCreate(CourseStatus.DRAFT)] = CourseStatus.DRAFT
```

The names follow each language's style (`CategoryId` in C#, `categoryId` in TypeScript and PHP, `category_id` in
Python), and the API is the same in all four: `/api/crud/courses`, the same filters, errors and status codes.

## Benchmark: an AI builds the same app in each language

The same prompt (an online academy: 5 pages, business rules, one academy per tenant) and the same AI assistant, once on
the plain language and once on Attritect with its [AI kit](ai.md). For TypeScript, PHP and Python, both sides were
checked by the same 32 black-box HTTP checks, including tenant isolation.

| | C# (.NET) | TypeScript | PHP | Python |
|---|---|---|---|---|
| App code the AI wrote, plain → Attritect | 993 → 385 lines (**2.6× less**) | 434 → 218 lines (**2.0× less**) | 1,151 → 215 lines (**5.4× less**) | 583 → 121 lines (**4.8× less**) |
| Time | 8.0 → 4.0 min (**2.0× faster**) | 4.2 → 3.0 min (**1.4× faster**) | 5.6 → 2.4 min (**2.3× faster**) | 4.3 → 1.4 min (**3.1× faster**) |
| Tokens | Output only: 67,135 → 33,966 (**2.0× fewer**) | Total: 178,578 → 178,506 (same) | Total: 189,907 → 174,328 (8% fewer) | Total: 177,871 → 162,792 (8% fewer) |
| Passed every API check | Builds, tests and list API checked on both | Plain 2 of 3 runs, Attritect 3 of 3 | Plain 1 of 3 runs, Attritect 5 of 5 | Plain 0 of 3 runs, Attritect 5 of 5 |
| Runs (plain + Attritect) | 1 + 1 (pilot) | 3 + 3 | 3 + 5 | 3 + 5 |

How to read it:

- **Code and time** are where Attritect saves the most. The saving is largest where the plain language needs the most
  hand-written plumbing (routing, request parsing, SQL, validation, tenancy): PHP and Python.
- **Tokens** were measured two ways. The C# pilot counted output tokens (what the AI writes). The TypeScript, PHP and
  Python runs could only count the total, input and output together. Most of that total is the assistant re-reading
  its context at every step, which is about the same on both sides, so the total moves little even when the code the
  AI writes halves.
- **The plain runs that failed** all made one choice: they refused a course created with status Published instead of
  saving it as Draft, and the checks that build on that course then failed. With that one request changed, every plain
  run passed. The Attritect runs passed as written.
- The C# pilot used another model and one run each side. The PHP and Python Attritect figures are the latest library
  versions (5 runs each); their plain figures are the 3 runs from the first round, with the same prompt and checks.

## One AI kit for all four

The [AI kit](ai.md) holds one guide per language. Its `AGENTS.md` looks at the project file nearest the code
(`.csproj`, `package.json`, `composer.json`, `pyproject.toml` or `requirements.txt`) and sends the assistant to that
language's guide only. A repository with more than one language, say a .NET API and a Python service, is decided per
folder.
