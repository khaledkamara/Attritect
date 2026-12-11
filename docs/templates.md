---
title: Start a project
nav_order: 4
description: Start your SaaS or business app in minutes, on the architecture you choose (Clean Architecture, N-tier, DDD), with the full power of Attritect.
faq:
  - q: "Which Attritect template should I choose?"
    a: "Pick the architecture you already use: Clean Architecture (attritect-cleanarch) for most business apps and SaaS, N-tier (attritect-ntier) for classic layered apps, DDD (attritect-ddd) for rich domains, or Minimal (attritect-minimal) to try Attritect in two minutes."
  - q: "How do I create a project from a template?"
    a: "Run dotnet new install Attritect.Templates, then dotnet new attritect-cleanarch -n MyApp, then dotnet run --project MyApp/src/MyApp.Web."
  - q: "What does a template give me?"
    a: "Working Categories and Products pages with search, sorting, paging, a lookup, validation and unique checks, architecture tests that fail the build when a layer breaks its rules, integration tests, Arabic and English resources, an OpenAPI document, and the AI kit for your coding assistant."
  - q: "Which database do the templates use?"
    a: "SQLite by default. Add --db sqlserver to use SQL Server instead. The Clean Architecture template also takes --tenancy for a multi-tenant app."
---

# Start your project in minutes, on your own architecture

Pick the architecture you already work with: Clean Architecture, N-tier, DDD or a single project. One command gives you
a running solution with Attritect fully wired in: CRUD pages from attributes, validation, permissions, Arabic and
English, an OpenAPI document, tests, and the AI kit for your coding assistant.

```powershell
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp
dotnet run --project MyApp/src/MyApp.Web
```

![Creating an app with the Attritect template, running it, and calling its API](assets/templates/first-run.svg)

That's real output from a freshly created app: search, sorting, paging and validation, with no controller, no DTOs and
no query code.

## Choose your architecture

| Template | Command | Projects | Best for |
|---|---|---|---|
| **Clean Architecture** | `dotnet new attritect-cleanarch -n MyApp` | Domain · Application · Infrastructure · Web | Most business apps and SaaS products |
| **N-tier** | `dotnet new attritect-ntier -n MyApp` | Presentation · Business · Data | Teams used to classic layered .NET apps |
| **DDD** | `dotnet new attritect-ddd -n MyApp` | A pure domain model (factories, behavior methods, domain events) driven by the engine through domain adapters | Rich domains with real business rules |
| **Minimal** | `dotnet new attritect-minimal -n MyApp` | One project, one page | Trying Attritect in two minutes |

Every solution template has the same sample (Categories and Products), so you can compare the architectures side by
side. Add `--db sqlserver` to use SQL Server instead of SQLite.

## What you get

![The solution created by the Clean Architecture template](assets/templates/cleanarch-solution.svg)

- **Working pages:** Categories and Products, with search, sorting, paging, a category lookup, validation and unique
  checks, at `/api/crud/{page}`.
- **Your architecture, enforced:** the architecture (or tier) tests fail the build when a layer uses something it
  mustn't, for example the Domain referencing EF Core.
- **Integration tests** that run the real API on a throwaway database.
- **Arabic and English** from day one: titles, labels and messages from `.resx` files, right to left in Arabic.
- **Ready to run:** the database is created on first run, and an OpenAPI document is served at `/openapi/v1.json`.
- **The AI kit:** `AGENTS.md` and the skills, so Claude Code, Cursor, Copilot or Windsurf follow Attritect's rules
  from the first prompt. See [AI and vibe coding](ai.md).

## Add your next page

One command creates the page model and its business-rules class:

```powershell
dotnet new attritect-page -n Supplier -o src/MyApp.Application/Catalog --entity-namespace MyApp.Domain.Catalog
```

Or ask your AI assistant, in business words:

> Add a Suppliers page: name (required, unique), phone, email, country as a lookup. Searchable by name and country.

The kit's `attritect-add-feature` skill writes the entity, the EF configuration, the page, the translations and the
tests, then builds and runs them.

## Starting without the sample

The sample pages (Categories and Products) show how a page looks. To start your own app without them, add `--empty`
(Clean Architecture template):

```powershell
dotnet new attritect-cleanarch -n MyApp --empty
dotnet new attritect-cleanarch -n MyApp --empty --tenancy
```

Everything else stays: the engine, the layers and their architecture tests, the translations, the AI kit, and with
`--tenancy` the Tenants page and a one-line leak test for each page you add (`AssertIsolatedAsync` in
`TenancyTests.cs`). It saves your AI assistant removing the sample before it starts.

## Building a SaaS

Add `--tenancy` and the Clean Architecture template creates a multi-tenant app:

```powershell
dotnet new attritect-cleanarch -n MyApp --tenancy
dotnet run --project MyApp/src/MyApp.Web
```

| You get | What it does |
|---|---|
| A **Tenants** page | Only the host (role `admin`) creates and changes tenants; each tenant sees only its own row |
| **Tenant data** | Categories and Products have a `TenantId`: the engine filters, stamps and checks it on every read and write |
| **Per-tenant unique names** | Two tenants can both have a "Tools" category; one tenant can't have it twice |
| A **development sign-in per tenant** | Header `X-Tenant: 1` is a user of tenant 1, no header is the host; two demo tenants are created for you |
| A **tenant-isolation test** | Proves one tenant never sees, changes, deletes or links to another tenant's rows, even when the request sends a `tenantId` |

Try it after `dotnet run`:

```powershell
# A user of tenant 1 adds a category; a user of tenant 2 doesn't see it
Invoke-RestMethod -Method Post http://localhost:5280/api/crud/categories -Headers @{ "X-Tenant" = "1" } -ContentType application/json -Body '{"name":"Tools"}'
Invoke-RestMethod http://localhost:5280/api/crud/categories -Headers @{ "X-Tenant" = "2" }
```

Every new page over an entity with a `TenantId` is tenant data with no extra code. In production, your sign-in issues
a `tenant_id` claim for each tenant the user belongs to. Details:
[Security and multi-tenancy](guide/security-and-tenancy.md).

Adding tenants to an existing app works the same way: `o.UseMultiTenancy<int>()` in `AddCrudEngine`, a `TenantId` on
tenant-owned entities, and `tenant_id` claims from your sign-in.

## Before you go live

- **Replace the development sign-in.** In Development every request is signed in as a developer with every permission
  (`Security/DevelopmentSignIn.cs`). Use ASP.NET Core Identity, OpenID Connect or similar, issuing `permission` claims
  such as `crud:products:view`.
- **Start using migrations** when your model settles; the generated `README.md` shows the two commands.

## Keep the templates current

```powershell
dotnet new update
```

The templates follow the Attritect packages: version 0.2.0 of the templates creates apps on Attritect 0.2.0.

{% include faq.html %}
