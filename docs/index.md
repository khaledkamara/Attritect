---
title: Home
nav_order: 1
description: One C# class gives a secure CRUD API with search, validation, permissions and multi-tenancy. Free and open source (MIT).
---

<div class="hero">
  <img class="hero-icon" src="/assets/attritect-icon-512.png" alt="Attritect logo">
  <div>
    <p class="hero-title">Attritect</p>
    <p class="hero-tagline">The architecture engine for attribute-driven .NET apps</p>
    <p class="hero-text">Describe a model with attributes. Get the full CRUD API with search, validation, permissions and
    multi-tenancy, and remove the repeated code from every other page. Free and open source, .NET 10.</p>
    <div class="hero-buttons">
      <a class="btn btn-gold" href="/templates.html">Get started</a>
      <a class="btn btn-outline" href="/why-attritect.html">Why Attritect</a>
      <a class="btn btn-outline" href="/ai.html">AI kit</a>
    </div>
    <div class="hero-stats">
      <div class="hero-stat"><strong>≈ 20×</strong><span>less code per screen</span></div>
      <div class="hero-stat"><strong>300+</strong><span>engine tests</span></div>
      <div class="hero-stat"><strong>0</strong><span>third-party dependencies</span></div>
      <div class="hero-stat"><strong>MIT</strong><span>free and open source</span></div>
    </div>
  </div>
</div>

## Three commands to a running app

```powershell
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp      # or attritect-minimal, attritect-ntier, attritect-ddd
dotnet run --project MyApp/src/MyApp.Web
```

## One class, a full API

```csharp
[CrudPage("products", Entity = typeof(Product), Title = "Products")]
public class ProductModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(100), Unique]
    public string Name { get; set; } = "";
}
```

That class is a complete, secure API at `/api/crud/products`: list, search, sort, page, create, update and delete,
with validation, unique checks and permissions.

## Built in

<div class="cards">
  <a class="card" href="/guide/pages.html">
    <span class="card-icon">⚡</span>
    <span class="card-title">CRUD pages from one class</span>
    <span class="card-text">Columns, search, forms and validation from attributes. No controller, no DTOs, no query code.</span>
  </a>
  <a class="card navy" href="/why-attritect.html">
    <span class="card-icon">♻️</span>
    <span class="card-title">Less code on every page</span>
    <span class="card-text">Other pages reuse the engine for search, lookups, unique checks, delete and permissions.</span>
  </a>
  <a class="card gold" href="/security-by-design.html">
    <span class="card-icon">🛡️</span>
    <span class="card-title">Security in the engine</span>
    <span class="card-text">Deny by default, tenant isolation, restricted fields and row rules, tested once for every page.</span>
  </a>
  <a class="card" href="/guide/localization.html">
    <span class="card-icon">🌍</span>
    <span class="card-title">Multi-language and Arabic</span>
    <span class="card-text">Any language, one API: every text translatable, right to left. Full Arabic support: translated messages, Arabic-aware search, Hijri calendar.</span>
  </a>
  <a class="card navy" href="/templates.html">
    <span class="card-icon">🏗️</span>
    <span class="card-title">Your architecture</span>
    <span class="card-text">Templates for Clean Architecture, N-tier and DDD, with tests that keep the layers clean.</span>
  </a>
  <a class="card gold" href="/ai.html">
    <span class="card-icon">🤖</span>
    <span class="card-title">AI-ready</span>
    <span class="card-text">Rules and skills for Claude Code, Cursor, Copilot and Windsurf. Less code to generate, fewer mistakes.</span>
  </a>
</div>

<div class="pro-strip">
  <div>
    <span class="pro-badge">COMING SOON</span>
    <span class="pro-strip-title">Attritect <span class="pro-gold">Pro</span></span>
    <span class="pro-strip-text">Admin screens for every page, change history with restore, Excel/CSV import and export.</span>
  </div>
  <a class="btn btn-gold" href="https://docs.google.com/forms/d/e/1FAIpQLSfG42vIhy9VB4-VJ2x0jYTvnEWc3HOlzaHBxz_H273cz0teIg/viewform" target="_blank" rel="noopener">Join the waiting list</a>
</div>

## Start here

- [Our story](story.md): why we built it, twice
- [Why Attritect](why-attritect.md): how much code and time it saves, and [how it compares](compare.md) with ABP, ASP.NET Zero and scaffolders
- [Start a project](templates.md): your architecture, a running app in minutes
- [Packages](guide/packages.md): what to install
- [AI and vibe coding](ai.md): fewer tokens, fewer mistakes, and the free AI kit to download
- [The full guide](README.md): pages, relations, the HTTP API, rules, security, localization, compile-time checks
- [Security by design](security-by-design.md) and the [roadmap](roadmap.md)

[GitHub](https://github.com/khaledkamara/Attritect) ·
[NuGet](https://www.nuget.org/packages/Attritect.Core) ·
[Examples](https://github.com/khaledkamara/Attritect.Examples) ·
[Changelog](https://github.com/khaledkamara/Attritect/blob/main/CHANGELOG.md)
