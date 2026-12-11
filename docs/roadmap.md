---
title: Roadmap
nav_order: 9
faq:
  - q: "Is Attritect before version 1.0?"
    a: "Yes. Attritect is on 0.x versions, so APIs may still change. 1.0 promises a stable API, with breaking changes only in 2.0."
  - q: "When will 1.0 be released?"
    a: "No dates are promised. 1.0 comes when the launch feedback is handled, a few apps built by others are running, the API-shaping items are done, PostgreSQL is in the test runs, the breaking-change check stays clean for a release or two, and the docs and support policy are complete."
  - q: "What is Attritect Pro?"
    a: "Commercial add-ons on the free engine: a Blazor admin UI for every page, audit history with restore, and Excel and CSV import and export. It is coming after the free launch, and there is a waiting list for early access and a launch discount."
  - q: "What changed in the latest release?"
    a: "Version 0.3.2 (December 2026): a filter on a field that isn't searchable now answers 400, like an unknown sort, instead of being ignored, so a typo no longer returns every row."
---
# Roadmap

Attritect is before 1.0 (0.x versions: APIs may still change). This is the direction, not a promise of dates; feedback changes the order. Ideas and
requests: open an issue or a discussion on GitHub.

## Shipped

**0.3.2** (December 2026): a filter on a field that isn't searchable answers 400, like an unknown sort, instead of
being ignored (a typo no longer returns every row).

**0.3.1** (December 2026): decimal `[Range]` limits work in Arabic, German, French and every other language
(before, saving such a page failed with a 500).

**0.3.0** (December 2026): fixes from building five apps with an AI assistant ([prompt cookbook](cookbook.md))
- Child pages follow their parent's row rules: a rep can't reach the activities of another rep's deal.
- Row rules through a navigation (`n => n.Folder.CreatedBy == me`) work on create and update.
- Rule messages translated, with values: `e.AddError(field, "Only {0} on hand.", onHand)`.
- `[ServerSet]`: values only rules set (a closing date), never sent by callers.
- `[Unique(Within = ...)]`: unit numbers unique per building.
- `ICrudReader<T>`: rules in strict layers (DDD) read other pages.
- Clearer compile-time check for sortable computed columns, with a quick fix.

**Templates 0.3.1 and AI kit 0.2.1** (December 2026): architecture tests that survive replacing the sample pages,
and kit rules for reading other pages and child-page security.

**Templates 0.3.0** (December 2026)
- `dotnet new attritect-cleanarch --tenancy`: a multi-tenant SaaS app with a Tenants page, tenant-owned pages, a
  development sign-in per tenant and a tenant-isolation test.

**0.2.0** (December 2026), the first normal release
- Pages the API only reads (`ApiReadOnly`), lockable role pages, optional permission checks inside the service.
- After-commit handlers that wait for your own transaction; EF Core retry strategies (`EnableRetryOnFailure`).
- Multi-language: translatable validation messages, and the engine's own messages shipped in Arabic.
- Arabic-aware search (أحمد / احمد, ة / ه, diacritics) and Arabic-Indic and Persian digits in filters.
- Fixes for global unique checks and ASP.NET Identity.
- Templates: minimal, Clean Architecture, N-tier, DDD and a page item template (`Attritect.Templates`).

**0.1.0-preview.1** (December 2026): the first public packages.

## Toward 1.0

1.0 promises a stable API (breaking changes only in 2.0). It comes when the launch feedback is handled and a few apps
built by others are running, the API-shaping items below are done, PostgreSQL is in the test runs, the breaking-change
check stays clean for a release or two, and the docs and support policy are complete.

## Next

- **The acting user and tenant outside HTTP requests**: Blazor circuits and background jobs.
- **A complete unit of work**: retries for multi-save operations, after-commit hooks.
- **Bilingual display fields**: lookups and grids show `NameAr` or `NameEn` by the user's language.
- **PostgreSQL** in the engine's test runs, and restoring rows under their old key there.
- Smaller items: composite unique checks, cascade delete for owned child rows, display text for link pages, behaviors
  around every service call, a correlation id on audit entries.

## Later

- Built-in translations in more languages (contributions welcome: one JSON file per language).
- More calendars: Persian (Solar Hijri), Hebrew, Thai Buddhist, Japanese.
- A SaaS template: tenants, sign-in, roles and Arabic/English, ready to run.
- .NET 11 as a second target; .NET Standard 2.0 for the contract and attribute packages; an upgrade guide from .NET 8/9.
- An AI docs endpoint so coding assistants read the current API.

## Attritect Pro

Commercial add-ons on the free engine: a Blazor admin UI for every page, audit history with restore, and Excel/CSV
import and export. Coming after the free launch.

**[Join the waiting list](https://docs.google.com/forms/d/e/1FAIpQLSfG42vIhy9VB4-VJ2x0jYTvnEWc3HOlzaHBxz_H273cz0teIg/viewform)** for early access and a launch discount.

{% include faq.html %}
