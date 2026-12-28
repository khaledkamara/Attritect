---
title: Performance
parent: Guide
nav_order: 10
faq:
  - q: "How much does Attritect add on top of EF Core?"
    a: "Little. In the project's own harness (SQLite in memory, 5,000 rows), a list call allocates about 10% more than the same query written by hand, and a get by id about 3% more. The engine sends the fewest statements the operation needs: 1 for a get, 2 for a list (count and page), 3 for a create and 4 for an update."
  - q: "What is the biggest speed-up I can get?"
    a: "Register your DbContext with AddDbContextPool. In the harness it cut allocations per call by 70 to 80 percent (a get from 85 KB to 15 KB) and roughly halved the time of reads."
  - q: "Can I save the extra SELECT after a create or update?"
    a: "Yes, per page: [CrudPage(ReadBackAfterSave = false)]. The engine maps the entity it already holds to the model instead of reading the row back. Pages with flattened columns, computed values or a ReadEntity are refused at startup."
  - q: "When can't I pool the DbContext?"
    a: "When the context needs per-request state, such as scoped services in its constructor: pooled contexts are reused and only receive the options. With UseTenantDatabases pooling is safe but gives pages no gain, because the engine opens its own context per tenant database."
---

# Performance

Measured with `benchmarks/Perf` in the repository: 5,000 rows, SQLite in memory, .NET 10. Run it on your own machine; the numbers below are the shape, not a promise.

| Operation | SQL statements | Allocated per call | Same query by hand |
|---|---|---|---|
| Get by id | 1 | about 86 KB | about 82 KB |
| List (20 of 5,000) | 2 | about 113 KB | about 103 KB |
| Create | 3 | about 125 KB | |
| Update | 4 | about 130 KB | |

Most of that is EF Core and the database, not the engine.

## Pool the DbContext

```csharp
builder.Services.AddDbContextPool<AppDbContext>(o => o.UseSqlServer(connectionString));
```

| | `AddDbContext` | `AddDbContextPool` |
|---|---|---|
| Get by id | about 85 KB, 140-180 us | about 15 KB, 60-80 us |
| List (20 of 5,000) | about 114 KB | about 33 KB |
| Update | about 127 KB | about 51 KB |

The engine's tests pass with a pooled context. Don't pool when the context takes scoped services in its constructor. With `UseTenantDatabases` pooling is safe, but pages gain nothing from it: the engine opens its own context per tenant database.

A test that swaps the database must also use `AddDbContextPool`: after a pooled registration, `AddDbContext` doesn't replace it.

## Skip the read-back on writes (opt-in)

After a create, update or restore, the engine reads the saved row back with one more SELECT, so the answer holds what the database stored: flattened columns like `CategoryName`, computed values, defaults, triggers, row versions. When a page has none of those, turn it off for that page:

```csharp
[CrudPage("tags", Entity = typeof(Tag), ReadBackAfterSave = false)]
public class TagModel { ... }
```

The engine then maps the entity it already holds to the model: one statement less per write. It only works when every property is a plain property of the entity. A page with a flattened column, `[Computed]`, a `Compute(...)` in its mapper or a `ReadEntity` fails at startup with a message naming the property. It is not for pages where the database sets a value the caller needs back (a default, a trigger, a row version).

## Other costs worth knowing

- **Sorting by a decimal on SQLite** sorts in memory (an EF Core provider limit). The same query written by hand costs the same. SQL Server and PostgreSQL sort in the database.
- **The first call** builds the page metadata and compiles its projections: about 120 ms once per page type, on top of EF's own first query. It happens on the first request, not at startup.
