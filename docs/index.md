---
title: Home
nav_order: 1
description: Write 30 lines instead of 650 for every CRUD screen. One C# class gives a secure API with search, validation, permissions, tenant isolation and soft delete. Free and open source (MIT), .NET 10.
faq:
  - q: "What is Attritect?"
    a: "Attritect is a free, open source (MIT) engine for .NET 10. You describe a screen once as a C# class with attributes, and the engine runs the secure CRUD API for it: list, search, sort, paging, create, update, delete, validation, permissions, tenant isolation and soft delete."
  - q: "Why use an engine when templates and AI can generate CRUD in seconds?"
    a: "A template or an AI writes the roughly 650 lines a screen needs, and then you own them: the tenant filter and permission checks repeated on every screen, for you to review and test. With Attritect those parts live once in the engine and are tested once (300+ engine tests, including a cross-tenant leak suite). In our one-run pilot, an AI wrote 385 lines of app code with Attritect against 993 lines in plain .NET for the same app."
  - q: "Is Attritect free?"
    a: "Yes. The engine packages, the templates and the AI kit are free and open source under the MIT license. Attritect Pro (admin screens, change history, Excel and CSV import and export) is a separate commercial add-on that is coming soon."
  - q: "Does Attritect include a user interface?"
    a: "The engine is the API only. It also publishes a page schema (columns, fields, search, permissions) that any UI can use. Ready-made admin screens are part of Attritect Pro, which is coming soon."
  - q: "How do I start a project?"
    a: "You need .NET 10. Run dotnet new install Attritect.Templates, then dotnet new attritect-cleanarch -n MyApp, then dotnet run --project MyApp/src/MyApp.Web. The template gives you a running solution with Attritect wired in."
---

<div class="hero">
  <img class="hero-icon" src="/assets/attritect-icon-512.png" alt="Attritect logo">
  <div>
    <p class="hero-kicker">Attritect · free, MIT · C#, TypeScript, PHP and Python</p>
    <p class="hero-title">30 lines instead of 650</p>
    <p class="hero-tagline">One C# class per screen. The engine does the rest of the CRUD.</p>
    <p class="hero-text">Describe a screen once, with attributes, and the engine runs the secure API: search, sorting,
    paging, validation, permissions, tenant isolation and soft delete. Less code to write and review, fewer tokens for
    an AI to generate, and the security is tested once for every page instead of rewritten on each one.</p>
    <div class="hero-buttons">
      <a class="btn btn-gold" href="/templates.html">Get started</a>
      <a class="btn btn-outline" href="#the-same-screen-two-ways">See the same screen both ways</a>
      <a class="btn btn-outline" href="/languages.html">4 languages</a>
      <a class="btn btn-outline" href="/ai.html">AI kit</a>
    </div>
    <div class="hero-stats">
      <div class="hero-stat"><strong>≈ 20×</strong><span>less code per screen (estimate)</span></div>
      <div class="hero-stat"><strong>2.6×</strong><span>fewer lines when an AI builds the same app (pilot)</span></div>
      <div class="hero-stat"><strong>300+</strong><span>engine tests every page inherits</span></div>
      <div class="hero-stat"><strong>0</strong><span>third-party dependencies</span></div>
    </div>
    <p class="hero-note">650 is our estimate for one screen written by hand; the breakdown is below. The AI comparison is measured.</p>
  </div>
</div>

## The same screen, two ways

A real page from the academy app (courses of an online academy, one academy per tenant): a category drop-down, a
free or paid course, a status, unique titles. Not a two-field example.

<div class="versus">
  <div class="versus-col versus-before">
    <p class="versus-label">By hand: about 650 lines in 6–8 files</p>
    <table>
      <thead><tr><th>You write</th><th>Lines</th></tr></thead>
      <tbody>
        <tr><td>DTOs (list, details, create, update)</td><td>60–100</td></tr>
        <tr><td>Validator</td><td>30–50</td></tr>
        <tr><td>Controller: 5 endpoints, paging, errors</td><td>100–150</td></tr>
        <tr><td>Service with tenant and permission checks</td><td>100–150</td></tr>
        <tr><td>Search, filter and sort queries</td><td>60–100</td></tr>
        <tr><td>List page and edit form</td><td>200–300</td></tr>
        <tr><td>Translations, export, history</td><td>100+</td></tr>
      </tbody>
    </table>
    <p class="versus-foot">Our estimate for a typical layered .NET app, per screen. Then the next screen does the same again.</p>
  </div>
  <div class="versus-col versus-after">
    <p class="versus-label">With Attritect: 30 lines in 1 file</p>
<pre><code>[CrudPage("courses", Entity = typeof(Course), Title = "Courses", ItemTitle = "Course", Group = "Academy",
    DefaultSort = "Title", LookupText = "Title", Tenancy = TenantScope.Tenant)]
public class CourseModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(200), Unique]
    public string Title { get; set; } = "";

    [Field(Type = FieldType.TextArea), SafeText(500)]
    public string? Summary { get; set; }

    [Lookup(typeof(CategoryModel)), Search(Op.Eq), Field(Label = "Category"), Required]
    public int CategoryId { get; set; }

    [Grid(Title = "Category", Sortable = true)]
    public string? CategoryName { get; set; }

    [Grid, Search(Op.Eq), Field]
    public CourseAccess Access { get; set; } = CourseAccess.Free;

    [Grid(Format = "N2"), Field, Range(typeof(decimal), "0.01", "1000000")]
    public decimal? Price { get; set; }

    [Grid, Field, SafeText(3)]
    public string? Currency { get; set; }

    [Grid, Search(Op.In), Field]
    public CourseStatus Status { get; set; } = CourseStatus.Draft;
}</code></pre>
    <p class="versus-foot">Both sides also need the entity and its EF mapping. Those are the same, so they aren't counted.</p>
  </div>
</div>

### What those 30 lines give you

<div class="checks">
  <div class="check"><strong>The API</strong><span>List, get, create, update and delete at <code>/api/crud/courses</code>, with search, sorting and paging done in the database.</span></div>
  <div class="check"><strong>Validation</strong><span>Required fields, lengths, ranges, no HTML, and unique titles per academy. Bad input is a 400 on the right field.</span></div>
  <div class="check"><strong>Tenant isolation</strong><span><code>Tenancy = TenantScope.Tenant</code>: each academy sees only its own courses. Another academy's course is a 404, and a forged request is refused.</span></div>
  <div class="check"><strong>Permissions</strong><span>View, create, update and delete are separate claims (<code>crud:courses:view</code> and so on). Deny by default.</span></div>
  <div class="check"><strong>Soft delete</strong><span>Deleted rows are kept, not erased, when the entity has an <code>IsDeleted</code> column. Restore and purge have their own claims.</span></div>
  <div class="check"><strong>Lookups and languages</strong><span>The Category drop-down, every text translatable, right to left, Arabic search and the Hijri calendar.</span></div>
</div>

## One pattern, four languages

The same pattern, one annotated class per screen and one engine for the rest, in four languages. Each has its own
repository, tests and sample app, and one [AI kit](ai.md) covers all four.

<div class="cards">
  <a class="card navy" href="https://github.com/khaledkamara/Attritect" target="_blank" rel="noopener">
    <span class="card-icon">C#</span>
    <span class="card-title">Attritect for .NET</span>
    <span class="card-text">C# attributes, .NET 10. In an AI benchmark: 2.6× less code, 2× faster.</span>
  </a>
  <a class="card" href="https://github.com/khaledkamara/Attritect.TypeScript" target="_blank" rel="noopener">
    <span class="card-icon">TS</span>
    <span class="card-title">Attritect.TypeScript</span>
    <span class="card-text">Decorators, Node.js. In an AI benchmark: 2.0× less code, 1.4× faster.</span>
  </a>
  <a class="card gold" href="https://github.com/khaledkamara/Attritect.PHP" target="_blank" rel="noopener">
    <span class="card-icon">PHP</span>
    <span class="card-title">Attritect.PHP</span>
    <span class="card-text">PHP 8.2+ attributes. In an AI benchmark: 5.4× less code, 2.3× faster.</span>
  </a>
  <a class="card navy" href="https://github.com/khaledkamara/Attritect.Python" target="_blank" rel="noopener">
    <span class="card-icon">Py</span>
    <span class="card-title">Attritect.Python</span>
    <span class="card-text">Python 3.11+, Annotated markers. In an AI benchmark: 4.8× less code, 3.1× faster.</span>
  </a>
</div>

The same screen in each language, and how each benchmark was run: [one pattern, four languages](languages.md).

## Why not a template, or an AI?

Fair question: a template or an AI can write that CRUD in seconds. What it hands you is the 650 lines. Then you own
them: the tenant filter and the permission check written again on every screen, slightly differently, for you to review,
test and fix twenty times. With Attritect those parts exist once, in the engine, and every page inherits them.

## AI support and vibe coding

<div class="ai-band">
  <div class="ai-head">
    <span class="ai-badge">AI SUPPORT · VIBE CODING</span>
    <span class="ai-tagline">Ask for a screen. The AI writes 30 lines, and the engine covers the rest.</span>
  </div>
  <div class="ai-lines">
    <div class="ai-line"><span class="ai-icon">✍️</span><span><strong>Less for the AI to write.</strong> One small class per screen, not 6–8 files.</span></div>
    <div class="ai-line"><span class="ai-icon">🪙</span><span><strong>Fewer tokens, faster.</strong> About half the output tokens and half the time in our pilot (table below).</span></div>
    <div class="ai-line"><span class="ai-icon">🎯</span><span><strong>Fewer mistakes.</strong> Less code means less to get wrong, and many errors stop the build (<a href="/guide/compile-time.html">compile-time checks</a>).</span></div>
    <div class="ai-line"><span class="ai-icon">🔒</span><span><strong>Safe by default.</strong> The tenant filter and permission checks live in the engine, so the AI can't forget them.</span></div>
    <div class="ai-line"><span class="ai-icon">🧪</span><span><strong>Backed by tests that already exist.</strong> 300+ engine tests, including a cross-tenant leak suite, run on every page.</span></div>
    <div class="ai-line"><span class="ai-icon">🧰</span><span><strong>A free AI kit.</strong> Rules and skills for Claude Code, Cursor, Copilot, Windsurf, Codex and Gemini, already inside every template.</span></div>
  </div>
  <div class="ai-buttons">
    <a class="btn btn-gold" href="/ai.html">Get the AI kit</a>
    <a class="btn btn-outline" href="/templates.html">Start a project</a>
  </div>
</div>

The same app, the same prompt and the same assistant, once on plain .NET and once on Attritect:

<div class="measure">
  <table>
    <thead><tr><th>An online academy: 5 pages, rules, two languages</th><th>Plain .NET</th><th>With Attritect</th></tr></thead>
    <tbody>
      <tr><td>App code the AI wrote</td><td>993 lines</td><td><strong>385 lines</strong></td></tr>
      <tr><td>Output tokens</td><td>67,135</td><td><strong>33,966</strong></td></tr>
      <tr><td>Time</td><td>8.0 min</td><td><strong>4.0 min</strong></td></tr>
      <tr><td>Builds, all tests pass, the list API checks pass</td><td>yes</td><td>yes</td></tr>
      <tr><td>One tenant can't reach another's data</td><td>checked</td><td>checked</td></tr>
      <tr><td>Tests the AI wrote</td><td>104</td><td>52 (the engine already tests paging, search and tenants)</td></tr>
    </tbody>
  </table>
  <p class="versus-foot">Claude Sonnet 5.5, one run each: a pilot. The TypeScript, PHP and Python benchmarks are on <a href="/languages.html">one pattern, four languages</a>. Input tokens were about the
  same, because the assistant reads the <a href="/ai.html">AI kit</a>. The saving is in what it has to write.</p>
</div>

## Is it for you?

<div class="fit">
  <div class="fit-col fit-yes">
    <p class="versus-label">A good fit</p>
    <ul>
      <li>.NET 10 apps with many admin or CRUD screens.</li>
      <li>Multi-tenant SaaS, where one forgotten tenant filter leaks a customer's data.</li>
      <li>Teams using an AI assistant who want less code to generate and review.</li>
      <li>Arabic or other right-to-left apps.</li>
    </ul>
  </div>
  <div class="fit-col fit-no">
    <p class="versus-label">Probably not</p>
    <ul>
      <li>Apps that are mostly custom workflows, with only a few CRUD screens.</li>
      <li>A language other than C#, TypeScript, PHP or Python.</li>
      <li>You want a ready-made UI today: the engine is the API only. The admin screens are Attritect Pro, coming soon.</li>
      <li>You want no learning at all: it takes a day or two to learn the attributes.</li>
    </ul>
  </div>
</div>

## Three commands to a running app

```powershell
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp      # or attritect-minimal, attritect-ntier, attritect-ddd
dotnet run --project MyApp/src/MyApp.Web
```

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
- [One pattern, four languages](languages.md): C#, TypeScript, PHP and Python, with the benchmark for each
- [Start a project](templates.md): your architecture, a running app in minutes
- [Packages](guide/packages.md): what to install
- [AI and vibe coding](ai.md): fewer tokens, fewer mistakes, and the free AI kit to download
- [The full guide](README.md): pages, relations, the HTTP API, rules, security, localization, compile-time checks
- [Security by design](security-by-design.md) and the [roadmap](roadmap.md)
- [FAQ](faq.md): answers to the common questions, on every page and all in one place

[GitHub](https://github.com/khaledkamara/Attritect) ·
[NuGet](https://www.nuget.org/packages/Attritect.Core) ·
[Examples](https://github.com/khaledkamara/Attritect.Examples) ·
[Changelog](https://github.com/khaledkamara/Attritect/blob/main/CHANGELOG.md)

{% include faq.html %}
