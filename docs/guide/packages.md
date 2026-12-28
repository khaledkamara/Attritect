---
title: Packages
nav_order: 5
description: Every Attritect package on NuGet, what it does, whether you need it, and how to install it.
faq:
  - q: "Which Attritect packages do I install?"
    a: "Usually two or three. For a new project use Attritect.Templates and every package is already referenced. For an existing web app add Attritect.EntityFrameworkCore and Attritect.AspNetCore, and the others come along automatically."
  - q: "Are all Attritect packages free?"
    a: "Yes. All packages are free and open source (MIT) on NuGet."
  - q: "Why are there seven packages for four layers?"
    a: "Packages aren't layers. They are split by what each layer may depend on, which is the core rule of Clean Architecture, so the Domain can take only the dependency-free Contracts package."
  - q: "Does Attritect have third-party dependencies?"
    a: "No. It uses only Microsoft's own packages."
---
# Attritect packages

All free and open source (MIT), on NuGet. You usually install two or three; the rest come along automatically.

| Package | What it does | Needed? | NuGet |
|---|---|---|---|
| [**Attritect.Templates**](https://www.nuget.org/packages/Attritect.Templates) | `dotnet new` templates: Clean Architecture, N-tier, DDD, minimal, and a new-page template. See [Start a project](../templates.md). | The easiest start | [![NuGet](https://img.shields.io/nuget/v/Attritect.Templates?label=)](https://www.nuget.org/packages/Attritect.Templates) |
| [**Attritect.Abstractions**](https://www.nuget.org/packages/Attritect.Abstractions) | The attributes you write (`[CrudPage]`, `[Grid]`, `[Field]`, `[Search]`…), page events, compile-time checks | Required | [![NuGet](https://img.shields.io/nuget/v/Attritect.Abstractions?label=)](https://www.nuget.org/packages/Attritect.Abstractions) |
| [**Attritect.Core**](https://www.nuget.org/packages/Attritect.Core) | The engine: queries, mapping, validation, the save pipeline, tenant isolation | Comes automatically | [![NuGet](https://img.shields.io/nuget/v/Attritect.Core?label=)](https://www.nuget.org/packages/Attritect.Core) |
| [**Attritect.EntityFrameworkCore**](https://www.nuget.org/packages/Attritect.EntityFrameworkCore) | Saves to your database through EF Core: transactions, soft delete, audit fields | Required | [![NuGet](https://img.shields.io/nuget/v/Attritect.EntityFrameworkCore?label=)](https://www.nuget.org/packages/Attritect.EntityFrameworkCore) |
| [**Attritect.AspNetCore**](https://www.nuget.org/packages/Attritect.AspNetCore) | The HTTP API at `/api/crud/{page}`, permissions from claims, tenant from the request | For web apps and APIs | [![NuGet](https://img.shields.io/nuget/v/Attritect.AspNetCore?label=)](https://www.nuget.org/packages/Attritect.AspNetCore) |
| [**Attritect.Contracts**](https://www.nuget.org/packages/Attritect.Contracts) | Two interfaces (`ISoftDelete`, `IFullAudited`) for your Domain entities, no dependencies | Optional | [![NuGet](https://img.shields.io/nuget/v/Attritect.Contracts?label=)](https://www.nuget.org/packages/Attritect.Contracts) |
| [**Attritect.Permissions**](https://www.nuget.org/packages/Attritect.Permissions) | Roles and permissions stored in your database, with their admin pages | Optional | [![NuGet](https://img.shields.io/nuget/v/Attritect.Permissions?label=)](https://www.nuget.org/packages/Attritect.Permissions) |
| [**Attritect.SignIn**](https://www.nuget.org/packages/Attritect.SignIn) | Phones and other apps sign in once and stay signed in: JWT access tokens and refresh tokens | Optional | [![NuGet](https://img.shields.io/nuget/v/Attritect.SignIn?label=)](https://www.nuget.org/packages/Attritect.SignIn) |

## Install

**New project:** use a template, and every package is already referenced.

```powershell
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp
```

**Existing web app or API** (one project):

```powershell
dotnet add package Attritect.EntityFrameworkCore
dotnet add package Attritect.AspNetCore
```

**Existing Clean Architecture solution:**

```powershell
dotnet add src/MyApp.Domain package Attritect.Contracts                 # optional
dotnet add src/MyApp.Application package Attritect.Abstractions
dotnet add src/MyApp.Infrastructure package Attritect.EntityFrameworkCore
dotnet add src/MyApp.Web package Attritect.AspNetCore
```

Add `Attritect.Permissions` to Infrastructure if you want roles in the database. Then follow
[Getting started](getting-started.md).

The rest of this page explains how the packages fit together, which layer each goes in, and why there are six.

## How they fit together

```
Attritect.Contracts        Attritect.Abstractions
 (interfaces only)          (attributes, schema)
            \                  /
             Attritect.Core  (the engine)
              /                   \
Attritect.EntityFrameworkCore   Attritect.AspNetCore
 (saves to the database)         (HTTP API)
          |
Attritect.Permissions
 (roles in the database)

Attritect.SignIn  (stands alone: tokens for phones)
```

When you install a package, NuGet brings the ones above it automatically.

## Why seven packages for four layers?

Packages aren't layers. They are split by **what each layer may depend on**, which is the core rule of Clean
Architecture. Four of them match the four layers; the other three have different jobs.

| Layer | Package | Why it's separate |
|---|---|---|
| Domain | `Attritect.Contracts` | The Domain must depend on almost nothing: two interfaces, no logic, no dependencies |
| Application | `Attritect.Abstractions` | Pages are described here with attributes, without depending on EF Core or ASP.NET Core |
| Infrastructure | `Attritect.EntityFrameworkCore` | All database code stays in this layer |
| Web/API | `Attritect.AspNetCore` | All HTTP code stays at the outer edge |

The other three:

- **`Attritect.Core` is the engine**, not a layer: queries, mapping, validation and the save pipeline. It comes in
  automatically with EntityFrameworkCore or AspNetCore. It isn't merged into Abstractions so that the inner layers stay
  light; reference it directly only to override an engine step.
- **`Attritect.Permissions` is an optional feature**, not a layer: roles stored in the database, with their admin
  pages. Apps that take permissions from their sign-in system's claims don't need it, its tables or its pages.
- **`Attritect.SignIn` is an optional feature** too: tokens for apps that can't use cookies. Web apps with cookie
  sign-in don't need it.

One big package would make the Domain and Application layers reference EF Core and ASP.NET Core, breaking Clean
Architecture from the start. The CleanArchitecture example has architecture tests that fail the build when a layer
references the wrong package. See also [Clean Architecture](clean-architecture.md).

## Each free package in detail

| Package | What it does | Needed? | Goes in |
|---|---|---|---|
| **Attritect.Abstractions** | The attributes you write (`[CrudPage]`, `[Grid]`, `[Field]`, `[Search]`, `[Lookup]`…), page events, the page schema, plus the compile-time checks (CRUD001–017) and the generator for `CrudPages.*` names. | **Required.** You can't describe a page without it. | Application (page models) |
| **Attritect.Core** | The engine: reads the attributes, builds queries (search, sort, paging, translated to SQL), maps entity ↔ model, validates, runs the create/update/delete pipeline, isolates tenants. | **Required**, but it comes with EntityFrameworkCore or AspNetCore. Reference it directly only to override engine classes. | Pulled in automatically |
| **Attritect.EntityFrameworkCore** | The database store: runs the queries through your EF Core `DbContext`, saves rows, handles transactions, soft-delete filters and audit fields. `.UseEntityFrameworkCore<AppDbContext>()` | **Required in practice**: the engine needs somewhere to store data. | Infrastructure |
| **Attritect.AspNetCore** | The HTTP API at `/api/crud/{page}`: list, get, create, update, delete, schema, lookups, unique-checks. Permissions come from the user's claims, the tenant from the request. `.AddHttpApi()` + `app.MapCrudEngine()` | **Required for a web app or API.** Not needed if you only call `ICrudService` from code (e.g. a background job). | Web / API |
| **Attritect.Contracts** | Interfaces only (`ISoftDelete`, `IFullAudited`), no logic, no dependencies, so Domain entities can be soft-deletable and audited without depending on the engine. | **Optional.** For automatic soft delete and created/modified/deleted fields. | Domain |
| **Attritect.Permissions** | Roles and permissions in your database, with admin pages: Roles, Role permissions, User roles. `.UseDatabasePermissions<AppDbContext>()` + `.AddPermissionPages()` | **Optional.** Without it, permissions come only from claims (`crud:{page}:view`…). | Infrastructure |
| **Attritect.SignIn** | Sign-in, refresh and sign-out endpoints over ASP.NET Core Identity or your own users. `.AddCrudSignIn<AppDbContext, ...>()` + `app.MapCrudSignIn()`. See [Phones](security-and-tenancy.md#phones-sign-in-once-attritectsignin). | **Optional.** For phones and other apps that can't use cookies. | Web / API |

## The Pro packages (coming soon: paid, all optional)

Not on NuGet yet. They add to the free engine; nothing above depends on them.
**[Join the waiting list](https://docs.google.com/forms/d/e/1FAIpQLSfG42vIhy9VB4-VJ2x0jYTvnEWc3HOlzaHBxz_H273cz0teIg/viewform)** for early access and a launch discount.

| Package | What it does |
|---|---|
| **Attritect.Pro.Ui.Blazor** | Admin screens: every page at `/admin/{page}` (grid, search, add/edit forms, lookups, master-detail, right to left, Hijri dates) with no markup to write. |
| **Attritect.Pro.Audit** + **.Audit.AspNetCore** | History: who changed what and when, in the same transaction; per-row history, deleted items, restore any version. |
| **Attritect.Pro.ImportExport** + **.ImportExport.AspNetCore** | Excel and CSV: export any page, import with a check-first report. |
| **Attritect.Pro.TenantDatabases** | Tools for giving tenants their own databases. |
| **Attritect.Pro.Licensing** | Checks the license key. Comes with the others; never installed alone. |
| **Attritect.Pro.All** | All of the above in one reference. |

## What to install

**Smallest web API** (the Minimal example): `Attritect.EntityFrameworkCore` + `Attritect.AspNetCore`. Core, Abstractions
and Contracts come with them.

**Clean Architecture app** (like the CleanArchitecture example):

| Project | Packages |
|---|---|
| Domain | `Attritect.Contracts` (optional) |
| Application | `Attritect.Abstractions` (+ `Attritect.Core` only to override engine classes) |
| Infrastructure | `Attritect.EntityFrameworkCore` (+ `Attritect.Permissions`, optional) |
| Web | `Attritect.AspNetCore` (+ `Attritect.Pro.All` for the admin UI, history and Excel) |

**Rule of thumb**

- Required: Abstractions + EntityFrameworkCore, plus AspNetCore for a web app (Core comes along).
- Optional: Contracts (soft delete and audit fields), Permissions (roles in the database), SignIn (tokens for phones), Pro (admin screens, history, Excel).

{% include faq.html %}
