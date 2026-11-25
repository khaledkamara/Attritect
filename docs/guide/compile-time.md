# Compile-time checks and generated names

Both ship inside the `Abstractions` package: any project that uses the attributes gets them, with no setup.

## Checks (analyzers)

The startup rules, reported in the editor and failing the build:

| Id | Severity | Rule |
|---|---|---|
| CRUD001 | Error | `[CrudPage]` without `Entity` |
| CRUD002 | Error | no key (no `[Key]`, no `Id`) or more than one `[Key]` |
| CRUD003 | Error | a key, `[Search]`, sortable column, `[Filter]` or `[Unique]` that doesn't map to the (read) entity |
| CRUD004 | Error | `Contains` / `StartsWith` on a non-text property |
| CRUD005 | Error | `[Parent]` without `[Field]` |
| CRUD006 | Error | a `DefaultSort` field that doesn't map |
| CRUD007 | Error | `LookupText` that isn't a mapped text property |
| CRUD008 | Error | `[Lookup]` / `[Parent]` target that isn't a `[CrudPage]` model |
| CRUD009 | Error | page model without a public parameterless constructor |
| CRUD010 | Error | two pages with the same id |
| CRUD011 | Warning | `Delete = Soft` without a visible flag (ignore it if you map your own interface) |
| CRUD012 | Warning | a bool that looks like a misspelled soft-delete flag (`IsDelete`) |
| CRUD013 | Error | soft-delete flag of the wrong type, used as a `[Field]`, or missing on the `ReadEntity` |
| CRUD014 | Warning | `[OwnRows]` on an entity without a visible creator field (ignore it if you map your own interface) |
| CRUD015 | Error | `[ScopeBy]` property that isn't on the entity, or an empty claim type |
| CRUD016 | Error | `[Restricted]` on the key, or a name that isn't letters, digits, `-` or `_` |
| CRUD017 | Warning | `[Restricted]` on a non-nullable value type (hidden values come back as the default, e.g. `0`) |

Silence one the usual way (`#pragma warning disable CRUD012` or `.editorconfig`:
`dotnet_diagnostic.CRUD012.severity = none`).

## Generated names

For every page, in the page model's namespace:

```csharp
CrudPages.Course.Id                       // "courses"
CrudPages.Course.Permission               // "courses"
CrudPages.Course.Fields.DurationWeeks     // "durationWeeks": the JSON / filter / sort name
CrudPages.Course.Claims.View              // "crud:courses:view"
CrudPages.Course.Claims.All               // "crud:courses:*"
```

`CourseModel` becomes `Course`. Use them for links (`$"/admin/{CrudPages.Course.Id}"`), filters
(`$"f.{CrudPages.Course.Fields.Name}=..."`), claims in tests and seed data; a renamed property updates them.

## The page catalog

The generator also writes `[assembly: CrudPageCatalog(typeof(...), ...)]`: the types `AddPagesFrom` registers.
Startup reads it instead of scanning every type, and trimming keeps those types. `o.UseGeneratedCatalog = false`
goes back to scanning. The engine's tests require both ways to register exactly the same services.

The page metadata and the mapping are still built at startup (reflection and expression trees).
