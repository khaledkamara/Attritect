---
title: Guide
nav_order: 7
has_children: true
has_toc: false
permalink: /guide/
faq:
  - q: "Where should I start in the Attritect guide?"
    a: "Read Why Attritect (how much code and time it saves) and the Packages page (which packages you need), then follow Getting started to build a first page."
  - q: "What do I get from one Attritect page model?"
    a: "A full CRUD API, a page schema for UIs, validation, search, paging, multi-tenancy, permissions and soft delete, with no controller and no per-page view."
  - q: "Where do I find business rules, security and Arabic support?"
    a: "Business logic is in Rules (events, behaviors and overrides), permissions and tenants are in Security and multi-tenancy, and Arabic, right-to-left and Hijri dates are in Localization."
---
# Attritect documentation

Describe a model with attributes; get a full CRUD API, a page schema for UIs, validation, search, paging,
multi-tenancy, permissions and soft delete, with no controller and no per-page view.

**Start here:** [Why Attritect](why-attritect.md) (how much code and time it saves) and
[Which packages do I need?](guide/packages.md) (what each package does, required vs optional, per layer).
Also: [Security by design](security-by-design.md) (what the engine enforces, with its tests) and the [roadmap](roadmap.md).

## Guide

| | Page | What it covers |
|---|---|---|
| 1 | [Getting started](guide/getting-started.md) | Packages, a first page, running it |
| 2 | [Pages and attributes](guide/pages.md) | `[CrudPage]`, columns, fields, search, filters, unique, computed values, read models |
| 3 | [Lookups, parents and row actions](guide/relations.md) | Foreign keys as dropdowns, master-detail pages, custom actions |
| 4 | [HTTP API](guide/http-api.md) | Every endpoint, the query syntax, errors |
| 5 | [Rules: events, behaviors, overrides](guide/rules.md) | Page events, cross-page handlers, behaviors, overriding one method |
| 6 | [Security and multi-tenancy](guide/security-and-tenancy.md) | Permissions, the host role, tenants, tenant databases, read replicas |
| 7 | [Delete, restore and audit fields](guide/delete-and-audit.md) | Hard/soft delete, restore, purge, `IFullAudited`, the EF filter |
| 8 | [Localization](guide/localization.md) | Arabic/English, right-to-left, Hijri dates |
| 9 | [Compile-time checks and generated names](guide/compile-time.md) | Analyzers CRUD001–CRUD017 with quick fixes, the page catalog, `CrudPages.*` |
| 10 | [Clean Architecture](guide/clean-architecture.md) | Which package goes in which layer |
| 11 | [Packages](guide/packages.md) | What each package does, required vs optional, what to install per layer |

## More

- [Design](design.md): the full design, decisions and roadmap.
- [Releasing](https://github.com/khaledkamara/Attritect/blob/main/docs/releasing.md): versions, package checks and publishing.
- Examples: the separate `Attritect.Examples` repository (Clean Architecture, database-first).
- Pro packages (Blazor admin UI, audit history, import/export, licensing): documented in the
  `Attritect.Pro` repository.

{% include faq.html %}
