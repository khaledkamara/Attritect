---
title: Home
nav_order: 1
description: One C# class gives a secure CRUD API with search, validation, permissions and multi-tenancy. Free and open source (MIT).
---

![Attritect](assets/attritect-logo.svg)

**The architecture engine for attribute-driven .NET apps.** Describe a model with attributes; Attritect gives you the
full CRUD API with search, sorting, paging, validation, permissions, multi-tenancy, soft delete and audit fields, plus
a page schema any UI can render. Free and open source (MIT), .NET 10, no third-party dependencies.

```powershell
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp      # or attritect-minimal, attritect-ntier, attritect-ddd
dotnet run --project MyApp/src/MyApp.Web
```

```csharp
[CrudPage("products", Entity = typeof(Product), Title = "Products")]
public class ProductModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(100), Unique]
    public string Name { get; set; } = "";
}
```

## Start here

- [Our story](story.md): why we built it, twice
- [Why Attritect](why-attritect.md): how much code and time it saves
- [Start a project](templates.md): your architecture, a running app in minutes
- [AI and vibe coding](ai.md): fewer tokens, fewer mistakes, and the free AI kit to download
- [Getting started](guide/getting-started.md) and [which packages you need](guide/packages.md)
- [The full guide](README.md): pages, relations, the HTTP API, rules, security, localization, compile-time checks
- [Security by design](security-by-design.md): what the engine enforces, with the tests that check it
- [Roadmap](roadmap.md)

## Built in

- **Security in the engine:** deny by default, tenant isolation, forged-tenant protection, restricted fields, row rules.
- **Multi-language:** every text translatable, one API for all languages, right to left. Built-in Arabic.
- **Hijri calendar (Umm al-Qura)** and **Arabic-aware search**.
- **AI-ready:** [rules and skills](ai.md) for Claude Code, Cursor, GitHub Copilot and Windsurf; compile-time checks catch
  mistakes at build time.
- **[Templates](templates.md)** for Clean Architecture, N-tier and DDD.

[GitHub](https://github.com/khaledkamara/Attritect) ·
[NuGet](https://www.nuget.org/packages/Attritect.Core) ·
[Examples](https://github.com/khaledkamara/Attritect.Examples) ·
[Changelog](https://github.com/khaledkamara/Attritect/blob/main/CHANGELOG.md)
