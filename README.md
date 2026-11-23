# ArchitectureEngine

An attribute-driven CRUD engine for .NET 10. Describe a model with attributes, and you get a full
API for listing, searching, sorting, paging, creating, updating and deleting it, plus a JSON page
schema that any UI can render. You write no controller and no per-page view.

```csharp
[CrudPage("nationalities", Entity = typeof(Nationality))]
public class NationalityModel
{
    [Key, Grid(Title = "Code", Sortable = true)]
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field]
    [Required, SafeText(100), Unique]
    public string Name { get; set; } = "";
}
```

## Status

Design phase. See [docs/design.md](docs/design.md).

## Repository layout (planned)

| Path | What it is |
|---|---|
| `docs/` | Design and architecture documents |
| `src/` | Engine packages (`ArchitectureEngine.*`) |
| `samples/` | Sample app exercising the engine |
| `tests/` | Unit and integration tests |

## Naming

"ArchitectureEngine" is the working product name. It is set in one place (`EngineName` in
`Directory.Build.props`) and used only for package IDs and namespaces. Public types, attributes,
routes and DI methods are name-neutral (`CrudPage`, `AddCrudEngine()`, `/api/crud`), so a rename
doesn't touch user code beyond `using` lines.
