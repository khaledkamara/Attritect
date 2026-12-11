---
title: Compared with others
parent: Why Attritect
nav_order: 1
description: Attritect compared with ABP Framework, ASP.NET Zero and code scaffolders. What each one gives you, what it costs, and when to pick which.
faq:
  - q: "Is Attritect a replacement for ABP Framework or ASP.NET Zero?"
    a: "No, they solve different problems. ABP is a full application framework and ASP.NET Zero is a paid starter solution with sign-in, tenants and an admin UI. Attritect is an engine for CRUD pages only: an API, with no UI, users or sign-in, running inside your own architecture."
  - q: "How is Attritect different from a scaffolder?"
    a: "A scaffolder writes a controller, endpoints or pages for an entity once, and after that the code is yours to keep up. With Attritect the page is a class with attributes that the engine runs, so when the model changes you change the attribute."
  - q: "How much do ABP and ASP.NET Zero cost?"
    a: "According to their own websites, checked on 6 December 2026: ABP has a free Community edition and paid editions at $2,999 (Team), $5,999 (Business) and $9,999 (Enterprise). ASP.NET Zero costs $2,999 (Regular), $4,999 (Enterprise) and $9,999 (Ultimate). Prices change, so check their sites before you decide. Attritect is free (MIT)."
---

# Attritect compared with ABP, ASP.NET Zero and scaffolders

These are good tools that solve different problems, and they don't all compete with each other. This page says what
each one gives you, what it costs, and when we would pick it ourselves. Facts about other products come from their
own websites, checked on 6 December 2026. Prices and editions change, so check the links before you decide. If
something here is wrong or out of date, [open an issue](https://github.com/khaledkamara/Attritect/issues) and we'll
fix it.

## In one line each

- **Attritect**: an engine that runs your CRUD pages from attributes on one C# class, inside your own architecture.
  API only, no UI, no users or sign-in. MIT, free.
- **[ABP Framework](https://abp.io)**: a full application framework (modules, identity, tenants, UI themes, tooling)
  with its own architecture. Open source core (LGPL-3.0); paid editions add the code generator, pro modules and
  templates.
- **[ASP.NET Zero](https://aspnetzero.com)**: a complete, paid starter solution with source code: sign-in, tenants,
  subscriptions, admin UI. You start from it and own the code.
- **Scaffolders** ([`dotnet aspnet-codegenerator`](https://learn.microsoft.com/aspnet/core/fundamentals/tools/dotnet-aspnet-codegenerator),
  `dotnet scaffold`, Visual Studio): Microsoft's free tools that write a controller, endpoints or pages for an EF
  Core entity once. After that it's your code to keep up.

## Side by side

| | Attritect | ABP Framework | ASP.NET Zero | Scaffolders |
|---|---|---|---|---|
| What you get | An engine for CRUD pages | A framework, modules and tooling | A starter solution (source code) | Generated code, once |
| License | MIT | LGPL-3.0 core; commercial editions | Commercial, perpetual | Free (Microsoft) |
| Price | Free. Pro add-ons [coming](roadmap.md#attritect-pro) | Free Community edition; Team $2,999, Business $5,999, Enterprise $9,999 (perpetual, 1 year of pro updates, 3 developer seats) | Regular $2,999, Enterprise $4,999, Ultimate $9,999 (perpetual, 1 year of updates; renewal 50%) | Free |
| A CRUD page is | One class with attributes; the engine runs it | Generated code (ABP Suite, paid editions) or hand-written | Generated code (Power Tools) or hand-written | Generated code |
| When the model changes | Change the attribute | Regenerate or edit the code | Regenerate or edit the code | Edit the code by hand |
| Architecture | Yours: templates for Clean Architecture, N-tier, DDD and minimal, or your existing project | ABP's (layered DDD, modular monolith; microservice template in Business and up) | ASP.NET Zero's | Yours |
| UI | None (API and a schema for any client). Blazor admin UI planned in Pro | MVC, Angular, Blazor (React also listed on the pricing page) | Angular, React, MVC | MVC, Razor Pages, Blazor |
| Users, sign-in, roles screens | No: bring ASP.NET Core Identity or OpenID Connect | Yes (Identity and Account modules) | Yes, with two-factor, social and LDAP sign-in | No |
| Multi-tenancy | Yes: tenant filter and stamping in the engine, tested on every page | Yes (SaaS module: tenants and editions) | Yes, with editions and subscriptions | No |
| Permissions | Per page and per field, deny by default, row rules | Yes | Yes | No |
| Third-party dependencies | None | Several (it's a full framework) | Several | Only what you add |
| Arabic | Built-in translations, Arabic-aware search, Hijri calendar, right to left | Localization system | Localization system | No |
| Maturity | New (0.x, 2026) | Mature, large community | Mature, maintained since 2013 (their site) | Part of .NET |

## When to pick which

**Pick ABP** when you want one framework to decide most things for you: modules you can install (identity, CMS,
payments), a theme and UI, microservice templates, and a large community. You take on its architecture and its
dependencies. The paid editions are worth it if you'll use the code generator and pro modules.

**Pick ASP.NET Zero** when you're building a SaaS product and want sign-in, tenants, subscriptions and an admin
screen working on day one, and you're happy to start from someone else's solution and own all its code from there.

**Pick a scaffolder** for a handful of simple pages you'll shape by hand, or to learn how a CRUD controller looks.
It's free and adds nothing to your project at run time.

**Pick Attritect** when:
- you already have an architecture (or want Clean Architecture, N-tier or DDD as you know them) and only want the
  CRUD pages out of the way;
- you'd rather keep **one class per page** than maintain generated controllers, DTOs and queries. Changing a field
  is one line, and there's no generated code to drift from your model;
- you want security that's **in the engine, not in each page**: tenant isolation, field and row permissions,
  tested once for every page ([security by design](security-by-design.md));
- you build with an AI assistant: less code to write means fewer tokens and fewer places to make mistakes
  ([AI and vibe coding](ai.md));
- you need Arabic done properly;
- you want no third-party dependencies and an MIT license.

**Don't pick Attritect (yet)** if you need ready-made screens, sign-in pages and user management today: the free
engine has none, and the Pro admin UI isn't out yet. ABP or ASP.NET Zero give you those now.

## Using them together

Attritect is a set of NuGet packages, not a framework that takes over, so it fits next to other tools:
- **With ASP.NET Core Identity or OpenID Connect** for sign-in. Attritect reads the `permission` and `tenant_id`
  claims your sign-in issues ([security and tenancy](guide/security-and-tenancy.md)).
- **With hand-written or scaffolded code** for pages that aren't CRUD. Those pages can still use the engine for
  search, lookups, unique checks and permissions ([why Attritect](why-attritect.md)).
- **In an existing project**: the [`attritect-install` skill](ai.md) or the [packages page](guide/packages.md)
  shows what to add.

The pattern Attritect builds on, and how close it is to other patterns, is on [The pattern behind Attritect](pattern.md).

## Sources

Checked on 6 December 2026: [ABP pricing](https://abp.io/pricing), [ABP home](https://abp.io),
[ABP on GitHub](https://github.com/abpframework/abp) (license), [ASP.NET Zero pricing](https://aspnetzero.com/pricing),
[ASP.NET Zero home](https://aspnetzero.com),
[`dotnet aspnet-codegenerator`](https://learn.microsoft.com/aspnet/core/fundamentals/tools/dotnet-aspnet-codegenerator),
[`dotnet scaffold`](https://devblogs.microsoft.com/dotnet/introducing-dotnet-scaffold/).

{% include faq.html %}
