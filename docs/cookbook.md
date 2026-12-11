---
title: Prompt cookbook
parent: AI and vibe coding
nav_order: 1
description: Five real apps built by an AI assistant from one prompt each, with Attritect and the AI kit. The prompts, the code size, the tests and every fix that was needed.
faq:
  - q: "What is the prompt cookbook?"
    a: "Five apps (an online academy, clinic appointments, inventory, a small CRM and Arabic-first rentals), each built by an AI coding assistant (Claude Code) from one prompt, starting from a fresh template with the AI kit. The page gives the prompts, the code size, the tests and every fix that was needed."
  - q: "How much code did the AI write for each app?"
    a: "The application code (page models and rules) was 114 to 146 lines per app, with 9 to 14 tests. Entities and EF Core configuration add 40 to 70 lines per app. None of the apps has controllers, DTOs or repositories."
  - q: "Did the apps work the first time?"
    a: "Not always, and the page reports it. On the first test run the online academy passed, the clinic needed 1 fix, inventory had 1 build-time catch and then passed, the CRM needed 2 fixes (one was a leak found by a test), and the rentals app needed 1 fix."
  - q: "How do I try one of the prompts?"
    a: "Create a project from a template, for example dotnet new install Attritect.Templates, then dotnet new attritect-cleanarch -n Academy --tenancy, and paste the prompt into your AI assistant."
---

# Prompt cookbook

Five apps, one prompt each. Each one started from a fresh template, with the [AI kit](ai.md#the-ai-kit) already in
the solution, and was built by an AI coding assistant (Claude Code) from the prompt below. Nothing was hand-written.
We report the size of what it wrote, the tests, and **every fix it needed** after the first test run.

```powershell
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n Academy --tenancy      # then paste the prompt into your assistant
```

## Results

| App | Template | Pages | Rules | App code (lines) | Tests | First test run |
|---|---|---|---|---|---|---|
| [Online academy](#online-academy) | `--tenancy` | 5 | 5 | 146 | 14 | all pass |
| [Clinic appointments](#clinic-appointments) | `--tenancy` | 3 | 6 | 124 | 14 | 1 fix |
| [Inventory](#inventory) | single tenant | 4 | 2 + 2 computed columns | 114 | 9 | 1 build-time catch, then all pass |
| [Small CRM](#small-crm) | single tenant | 4 | 4 + 1 row rule | 136 | 9 | 2 fixes, one a leak found by a test |
| [Arabic-first rentals](#arabic-first-rentals) | single tenant, Arabic default | 4 | 5 | 142 | 11 | 1 fix |

"App code" is the Application project: page models and rules, without blank lines. Entities and EF Core
configuration add 40 to 70 lines per app. Every app has no controllers, no DTOs and no repositories: the pages are
the API. The test counts include the template's 3 architecture tests and, for tenant apps, its 4 tenant-isolation
tests.

## The prompts

Paste a prompt as it is. Each one replaces the template's sample pages, so the assistant also updates the
architecture test that points at the sample and the Arabic resource file.

### 1. Online academy

Multi-tenant: each academy is a tenant. The shape is taken from a real e-learning platform.

> Replace the sample Catalog with an online academy. Each tenant is one academy.
> - Categories: name (required, unique).
> - Courses: title (required, unique, max 200), summary (max 500), category (lookup), access (Free or Paid),
>   price and currency (3 capital letters) required when Paid and not allowed when Free, status (Draft, Published,
>   Archived; new courses are Draft).
> - Lessons: belong to a course (master-detail), title (required, max 200), order, free preview (yes/no).
>   A course can't be published until it has at least one lesson.
> - Exams: course (lookup), title (required), pass percent 1-100 (default 60), time limit 1-600 minutes (optional),
>   max attempts 1-100 (optional).
> - Enrollments: course (lookup), student name and email (required, valid email), status (Pending, Active,
>   Rejected). One pending or active enrollment per email per course. A Free course enrollment starts Active,
>   a Paid one Pending.
> Arabic and English. Tests for every rule, and keep the tenant-isolation tests passing.

### 2. Clinic appointments

Multi-tenant: each clinic is a tenant.

> Replace the sample Catalog with clinic appointments. Each tenant is one clinic.
> - Doctors: name (required), specialty (required), phone, active (yes/no, default yes).
> - Patients: name (required), national ID (required, unique, 10 digits), birth date (not in the future), phone.
> - Appointments: doctor (lookup), patient (lookup), starts at (date and time, searchable by range), duration
>   10-120 minutes (default 20), status (Booked, Completed, Cancelled), notes.
>   Rules: no booking in the past; an inactive doctor can't be booked; a doctor can't have two booked appointments
>   that overlap; a new appointment is always Booked; a completed appointment can't be deleted.
> Arabic and English. Tests for every rule, and keep the tenant-isolation tests passing (move them to the new pages).

**The fix:** booking another clinic's doctor returned 404 instead of a 400 "not found" field error, because the
rule loaded the doctor first. The engine had still hidden the other clinic's row, so nothing leaked. The rule now
leaves that case to the engine's lookup check. Since 0.3.0, `ICrudReader<T>.FindAsync` returns null for that case,
and the AI kit teaches it.

### 3. Inventory

> Replace the sample Catalog with stock control for a small shop.
> - Warehouses: name (required, unique), location.
> - Suppliers: name (required, unique), phone, email.
> - Products: SKU (required, unique, capital letters, digits and dashes), name (required), supplier (lookup),
>   reorder level (0 or more). Show "on hand" (sum of stock in minus stock out) and "needs reorder" (on hand at or
>   below the reorder level), computed in the database.
> - Stock movements: product (lookup), warehouse (lookup), direction (In or Out), quantity (1 or more), date, note.
>   Rules: an Out can't take more than is on hand; movements are a ledger: they can't be changed or deleted
>   (record a correcting movement instead).
> Arabic and English. Tests for every rule.

**The catch:** the assistant marked the computed "on hand" column as sortable. The
[compile-time checks](guide/compile-time.md) stopped the build (CRUD003) before anything ran. Since 0.3.0 the message
says exactly that ("computed columns can't be sorted") and the IDE offers the fix.

### 4. Small CRM

Sales reps see only their own deals; managers see all.

> Replace the sample Catalog with a small CRM.
> - Companies: name (required, unique), industry (Retail, Manufacturing, Technology, Healthcare, Education, Other),
>   website.
> - Contacts: company (lookup), name (required), email (required, unique, valid), title, phone.
> - Deals: title (required), company (lookup), contact (lookup, optional, must work at the deal's company), stage
>   (Lead, Qualified, Proposal, Won, Lost), amount, expected close date, closed on (set by the server when the deal is
>   Won or Lost), owner (who created it). Each sales rep sees and changes only their own deals; managers see all.
>   A closed deal (Won or Lost) can't be changed.
> - Activities: belong to a deal (master-detail), type (Call, Email, Meeting), date, notes. A rep must not see or
>   add activities on another rep's deals.
> Development sign-in: an `X-User` header picks the user; `X-Role: manager` makes them a manager.
> Arabic and English. Tests for every rule, including that one rep can't reach another rep's deals or activities.

**The fixes:**
- `[OwnRows]` hides other reps' deals, but it doesn't cover a deal's activities, which are a separate page. The
  test asked for another rep's activities and got them. A [row rule](guide/security-and-tenancy.md) through the deal
  closed it. This is why the prompt asks for a test for every rule.
- The "closed on" date, set only by the rule, wasn't saved until the property was made a (hidden) form field.

**Fixed in 0.3.0:** child pages follow their parent's row rules, so the activities page is protected by the deal's
`[OwnRows]` alone, and `[ServerSet]` saves a value only rules set, without letting callers send it. Rebuilt on 0.3.0,
the CRM drops both workarounds (26 fewer lines) and the same tests pass, including the leak test.

### 5. Arabic-first rentals

Arabic by default (Saudi Arabia, Hijri dates), English second.

> Replace the sample Catalog with a property rentals app. Arabic is the default language (Saudi Arabia, Hijri
> dates); English is the second language. Arabic search must ignore hamza and taa marbuta spelling differences.
> - Buildings: name (required, unique), city (required), district.
> - Units: building (lookup), number (required, unique within its building), type (Apartment, Shop, Office, Villa),
>   rooms (0-20), monthly rent.
> - Renters: full name (required), national ID or iqama (required, unique, 10 digits starting with 1 or 2), phone.
> - Leases: unit (lookup), renter (lookup), start date, end date (after the start date), monthly rent (copied from
>   the unit when left empty), status (Active, Ended, Cancelled). A unit can't have two active leases that overlap.
>   An active lease is ended or cancelled, never deleted.
> Tests for every rule, and tests that error messages come back in Arabic by default.

Arabic search ("احمد" finds "أحمد", "فاطمه" finds "فاطمة"), Arabic-Indic digits in filters, right to left and Hijri
dates took two settings and no code ([localization](guide/localization.md)).

**The fix:** the rules' own error messages came back in English, so the rules translated them explicitly.

**Fixed in 0.3.0:** messages from rules are translated like every other text, with values
(`e.AddError("endDate", "...")`), and "unique within its building" is one attribute,
`[Unique(Within = nameof(BuildingId))]`, with a translated message. Rebuilt on 0.3.0, the app needs no translation
code and no unit-number rule (22 fewer lines), and the Arabic-message tests pass.

## Write your own

- Describe screens in business words: fields, which are required or unique, lookups, master-detail, who sees what.
- Write each rule as one sentence. The assistant turns each one into a page event and a test.
- Always ask for **tests for every rule**. In the CRM, a test found the one real mistake.
- Say which languages you need. Arabic comes with right to left, Hijri dates and Arabic-aware search.

More short prompts are on the [AI page](ai.md#prompts-that-work).

{% include faq.html %}
