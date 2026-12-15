# AGENTS.md: working on an Attritect project

This project is built on **Attritect**, a CRUD engine where each screen is one annotated class. Attritect comes for
two languages, with the same pattern and different code. Before changing code, find which one the code you're
changing uses, then read **only** that guide. Cursor, GitHub Copilot, Windsurf, Codex, Gemini and Claude Code all
load this file.

## Which guide

Look at the project file closest to the files you're changing (the same folder, or the nearest one above it):

| You find | Engine | Read | Build and test |
|---|---|---|---|
| A `.csproj` (or `.sln` / `.slnx`) with a `PackageReference` or `ProjectReference` to `Attritect.*` | Attritect for .NET (C#, attributes) | `.attritect/dotnet.md`, and the skills in `.claude/skills/attritect-*` | `dotnet build`, `dotnet test` |
| A `package.json` with `attritect` in `dependencies` or `devDependencies`, or TypeScript code that imports from `"attritect"` | Attritect for TypeScript (decorators) | `.attritect/typescript.md` | `npm run build`, `npm test` |

- A repository can hold both, for example a .NET API and a TypeScript service. Decide per folder, by the files you
  change. If one task changes both, read both guides and keep each engine's code in its own project.
- Never mix them: no C# attributes or `dotnet` commands in the TypeScript project, no decorators or `npm` commands
  in the .NET one.
- If neither applies, the code you're changing doesn't use Attritect: don't apply either guide there.

## This project

<!-- Fill in once per project. The AI relies on these names. Leave out the rows of an engine the project doesn't use. -->

| | |
|---|---|
| Engines used, and where | e.g. .NET in `src/`, TypeScript in `services/billing/` |
| .NET: Domain project (entities) | `src/<App>.Domain` |
| .NET: Application project (page models, events, resources) | `src/<App>.Application` |
| .NET: Infrastructure project (DbContext, configurations, migrations) | `src/<App>.Infrastructure` |
| .NET: Web/API project (composition root) | `src/<App>.Web` |
| .NET: Tests | `tests/<App>.Tests` |
| TypeScript: pages, events and app setup | `src/pages.ts`, `src/app.ts` |
| TypeScript: tests | `tests/` |
| Tenant key | `TenantId` in .NET (`UseMultiTenancy<int>()`), `tenantId` in TypeScript; write the real name here if different |
| Translations (.NET) | `src/<App>.Application/Localization/SharedResource.<culture>.resx` |
| Schema changes | who adds migrations (anyone, or one owner), and how |
| Custom data access | how custom code filters by tenant and checks permissions |
| Who the host is | the host role, and whether it may see tenant data |
| Build and test | .NET: `dotnet build` while working, `dotnet test` once at the end, with no other options. TypeScript: `npm run build`, `npm test` |
