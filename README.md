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

Phase 0 (skeleton) done: four packages, package-boundary and naming tests, build/pack script, CI.
The design and roadmap are in [docs/design.md](docs/design.md).

## Building

Requires the .NET 10 SDK (pinned in `global.json`).

```powershell
./build.ps1                                  # restore, build, test, pack → artifacts/packages
./build.ps1 -Version 0.1.0-preview.1         # pack a specific version
./scripts/rename.ps1 -NewName X -WhatIf      # preview a product rename
```

## Repository layout (planned)

| Path | What it is |
|---|---|
| `docs/` | Design and architecture documents |
| `src/` | Engine packages (`ArchitectureEngine.*`) |
| `tests/` | Engine unit and integration tests |
| `build.ps1` | Build, test, and pack to `artifacts/packages` (the local NuGet feed) |

This repo contains **only the engine**. Example apps live in the separate
**`ArchitectureEngine.Examples`** repo. They consume the engine as NuGet packages, and the main
example uses Clean Architecture.

## Naming

"ArchitectureEngine" is the working product name. It is set in one place (`EngineName` in
`Directory.Build.props`) and used only for package IDs and namespaces. Public types, attributes,
routes and DI methods are name-neutral (`CrudPage`, `AddCrudEngine()`, `/api/crud`), so a rename
doesn't touch user code beyond `using` lines.
