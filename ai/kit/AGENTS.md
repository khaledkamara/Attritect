# AGENTS.md: working on an Attritect project

This project is built on **Attritect**, a CRUD engine where each screen is one annotated class. Attritect comes for
four languages (C#, TypeScript, PHP and Python), with the same pattern and different code. Before changing code, find
which one the code you're changing uses, then read **only** that guide. Cursor, GitHub Copilot, Windsurf, Codex, Gemini and Claude Code all
load this file.

## Which guide

Look at the project file closest to the files you're changing (the same folder, or the nearest one above it):

| You find | Engine | Read | Build and test |
|---|---|---|---|
| A `.csproj` (or `.sln` / `.slnx`) with a `PackageReference` or `ProjectReference` to `Attritect.*` | Attritect for .NET (C#, attributes) | `.attritect/dotnet.md`, and the skills in `.claude/skills/attritect-*` | `dotnet build`, `dotnet test` |
| A `package.json` with `attritect` (or `attritect-ts`) in `dependencies` or `devDependencies`, or TypeScript code that imports from `"attritect"` | Attritect for TypeScript (decorators) | `.attritect/typescript.md` | `npm run build`, `npm test` |
| A `composer.json` that requires `khaledkamara/attritect`, or PHP code that uses the `Attritect\` namespace | Attritect for PHP (attributes) | `.attritect/php.md` | `composer test` |
| A `pyproject.toml` or `requirements.txt` that lists `attritect`, or Python code that imports `attritect` | Attritect for Python (`Annotated` markers) | `.attritect/python.md` | `python -m pytest -q` |

- A repository can hold more than one, for example a .NET API and a Python service. Decide per folder, by the files
  you change. If one task changes several, read each of their guides and keep each engine's code in its own project.
- Never mix them: write each project in its own language with its own guide's syntax and commands, never another
  engine's (no C# attributes in PHP, no TypeScript decorators in Python, no `dotnet` commands outside .NET).
- The `.claude/skills/attritect-*` skills are for .NET only.
- If none applies, the code you're changing doesn't use Attritect: don't apply any of these guides there.

## This project

<!-- Fill in once per project. The AI relies on these names. Leave out the rows of an engine the project doesn't use. -->

| | |
|---|---|
| Engines used, and where | e.g. .NET in `src/`, Python in `services/billing/` |
| .NET: Domain project (entities) | `src/<App>.Domain` |
| .NET: Application project (page models, events, resources) | `src/<App>.Application` |
| .NET: Infrastructure project (DbContext, configurations, migrations) | `src/<App>.Infrastructure` |
| .NET: Web/API project (composition root) | `src/<App>.Web` |
| .NET: Tests | `tests/<App>.Tests` |
| TypeScript: pages, events and app setup | `src/pages.ts`, `src/app.ts` |
| TypeScript: tests | `tests/` |
| PHP: pages, events and app setup | `src/Page/`, `src/Events/`, `src/App.php` |
| PHP: tests | `tests/` |
| Python: screens (page models and events) and app setup | `app/`, `engine()` in `app/main.py` |
| Python: tests | `tests/` |
| Tenant key | `TenantId` in .NET (`UseMultiTenancy<int>()`), `tenantId` in TypeScript and PHP, `tenant_id` in Python; write the real name here if different |
| Translations (.NET) | `src/<App>.Application/Localization/SharedResource.<culture>.resx` |
| Schema changes | who adds migrations (anyone, or one owner), and how |
| Custom data access | how custom code filters by tenant and checks permissions |
| Who the host is | the host role, and whether it may see tenant data |
| Build and test | .NET: `dotnet build` while working, `dotnet test` once at the end, with no other options. TypeScript: `npm run build`, `npm test`. PHP: `composer test`. Python: `python -m pytest -q` |
