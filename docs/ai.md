---
title: AI and vibe coding
nav_order: 6
description: Attritect for AI coding assistants and vibe coders. Less code to generate, fewer tokens, fewer mistakes, plus a free AI kit of rules and skills.
faq:
  - q: "How does Attritect help AI coding assistants?"
    a: "The assistant writes one small class of about 30 to 40 lines per screen instead of 6 to 8 files, and the engine does the rest. The tenant filter and permission checks live in the engine, so the assistant cannot forget them, and many mistakes fail the build through the compile-time checks."
  - q: "How many tokens does it save?"
    a: "Our pilot runs measured about 2 times fewer output tokens (33,966 against 67,135 for the same app). We expect the saving to grow with the share of plain CRUD screens, roughly 2 to 5 times. A published benchmark is coming."
  - q: "Which AI assistants does the AI kit work with?"
    a: "Claude Code, Cursor, GitHub Copilot, Windsurf, Codex and Gemini. The kit is rules and skills, with instructions only, no scripts or servers."
  - q: "Do I need to download the AI kit for a new project?"
    a: "No. Every Attritect template already includes the kit. Download or install it only to add it to an existing project."
---

# AI and vibe coding

AI assistants write CRUD screens quickly, but they write *all* of it: DTOs, validators, controllers, queries,
permission checks, tenant filters, every time, slightly differently. That's a lot of tokens, and a lot of places to get
something wrong.

With Attritect, the assistant writes one small class per screen, and the engine does the rest.

| | AI writes plain .NET | AI writes Attritect |
|---|---|---|
| Code generated per screen | ≈ 650–950 lines in 6–8 files | ≈ 30–40 lines in one class |
| Tokens | All of it, every screen | Roughly 2–5× fewer: about 2× fewer output tokens in our pilot runs, and the saving grows with the share of plain CRUD screens (a published benchmark is coming) |
| Tenant filter and permission checks | Written by the AI on every screen, and easy to forget | In the engine, tested once, can't be forgotten |
| Mistakes | Found at runtime, or in review | Many caught at build time (compile-time checks CRUD001–CRUD017) |
| Every screen behaves the same | Depends on the prompt | Yes: same paging, errors and permissions |

The line counts come from [Why Attritect](why-attritect.md).

## The AI kit

Free rules and skills that teach your assistant how Attritect works, what the engine already guarantees and where its
guarantees end, so it writes the small class, not the 900 lines. One kit covers all four libraries: C#, TypeScript, PHP
and Python. Its `AGENTS.md` looks at the project file nearest the code and sends the assistant to that language's guide
only ([one pattern, four languages](languages.md)).

[Download the AI kit (zip)](https://github.com/khaledkamara/attritect-ai-kit/releases/latest/download/attritect-ai-kit.zip){: .btn .btn-primary }
[See it on GitHub](https://github.com/khaledkamara/attritect-ai-kit){: .btn }

Works with **Claude Code, Cursor, GitHub Copilot, Windsurf, Codex and Gemini**.

**Starting a new project?** You don't need the download: every template already includes the kit.

```powershell
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp
```

### Add it to an existing project

Run one line in your repository's root folder.

PowerShell (Windows):

```powershell
irm https://raw.githubusercontent.com/khaledkamara/attritect-ai-kit/main/install.ps1 | iex
```

macOS / Linux:

```bash
curl -fsSL https://raw.githubusercontent.com/khaledkamara/attritect-ai-kit/main/install.sh | bash
```

That installs it for every assistant. For one only, add the assistant's name: `claude`, `cursor`, `copilot`,
`windsurf`, or `agents` (Codex, Gemini and other `AGENTS.md` readers):

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/khaledkamara/attritect-ai-kit/main/install.ps1))) -Tool cursor
```

```bash
curl -fsSL https://raw.githubusercontent.com/khaledkamara/attritect-ai-kit/main/install.sh | bash -s -- --tool cursor
```

**Your files are safe:** an `AGENTS.md`, `CLAUDE.md` or `.github/copilot-instructions.md` you already have is never
overwritten; the kit's version is saved next to it as `*.attritect-new` for you to merge. Run the same line again
later to update the kit.

Then:

1. Open `AGENTS.md` and fill in the **This project** table: your folders, tenant column, translation files and build
   command. Leave out the rows of languages you don't use.
2. Commit. Every developer's assistant now follows the same rules.
3. Project not on Attritect yet? Ask your assistant: *"Add Attritect to this project using the attritect-install
   skill."*

### What's inside

| File | Used by |
|---|---|
| `AGENTS.md` | Which guide to read for which project (C#, TypeScript, PHP or Python), and the **This project** table. Read by most AI tools. |
| `.attritect/dotnet.md` | Attritect for .NET: how it works, do's and don'ts, where the engine's guarantees end, fixes for CRUDxxx build errors |
| `.attritect/typescript.md`, `.attritect/php.md`, `.attritect/python.md` | The same for TypeScript, PHP and Python |
| `CLAUDE.md` | Claude Code (imports `AGENTS.md`) |
| `.github/copilot-instructions.md` | GitHub Copilot |
| `.github/prompts/add-crud-feature.prompt.md` | Copilot prompt `/add-crud-feature` |
| `.cursor/rules/attritect.mdc` | Cursor |
| `.windsurf/rules/attritect.md` | Windsurf |
| `.claude/skills/attritect-*/SKILL.md` | The .NET skills below. Claude Code loads them as skills; other tools read them as instructions. |

### The skills

The skills are for .NET (C#) projects. The TypeScript, PHP and Python guides each hold their examples in one file.

| Skill | What it does |
|---|---|
| [attritect-add-feature](https://github.com/khaledkamara/attritect-ai-kit/blob/main/kit/.claude/skills/attritect-add-feature/SKILL.md) | The full workflow: entity, EF configuration, migration, page model, rules, translations and tests, finished with a build and a test run |
| [attritect-crud-page](https://github.com/khaledkamara/attritect-ai-kit/blob/main/kit/.claude/skills/attritect-crud-page/SKILL.md) | Write or change a page: columns, search, form fields, validation, sorting, enums, fixed filters |
| [attritect-relations](https://github.com/khaledkamara/attritect-ai-kit/blob/main/kit/.claude/skills/attritect-relations/SKILL.md) | Lookups (drop-downs), master-detail pages, row actions, computed columns |
| [attritect-rules](https://github.com/khaledkamara/attritect-ai-kit/blob/main/kit/.claude/skills/attritect-rules/SKILL.md) | Business logic: page events, handlers for many pages, behaviors, several saves in one transaction |
| [attritect-security](https://github.com/khaledkamara/attritect-ai-kit/blob/main/kit/.claude/skills/attritect-security/SKILL.md) | Permissions, roles, the host role, multi-tenancy, restricted fields, row rules |
| [attritect-localization](https://github.com/khaledkamara/attritect-ai-kit/blob/main/kit/.claude/skills/attritect-localization/SKILL.md) | Translations, Arabic/English, right to left, Hijri dates |
| [attritect-install](https://github.com/khaledkamara/attritect-ai-kit/blob/main/kit/.claude/skills/attritect-install/SKILL.md) | Adds Attritect to an existing .NET project: packages, wiring, permissions, a first page |

## Prompts that work

Describe the screen in business words; the skills turn it into a page model, rules and tests.

> Add a **Products** page: name (required, unique, max 100), price (0–100,000), category as a lookup to Categories,
> active flag. Searchable by name and category, sortable by name and price. Arabic and English labels.

> Add a **Visits** page under **Patients** (master-detail): visit date, doctor as a lookup, notes. Only users with the
> Doctor role can edit. Each clinic sees only its own visits.

> Before saving an **Invoice**, refuse it if the total is negative, and send an email after it's saved.

Whole apps from one prompt, with the code size, the tests and every fix needed: the [prompt cookbook](cookbook.md).

## Before you ship

AI-written code still needs a human review and a test run. The engine guards its own operations: the HTTP API and
`ICrudService`. Custom EF queries, raw SQL and background jobs are your code; see
[Security by design](security-by-design.md) for exactly where the guarantees end. The kit tells the assistant the same
thing, but check it anyway.

Want the story behind the token savings? Read [Our story](story.md).

{% include faq.html %}
