# Attritect AI kit (C#, TypeScript, PHP and Python)

One kit for all four Attritect engines. Rules, skills and a workflow that make AI coding assistants understand an
Attritect project from day one: Claude Code, Cursor, GitHub Copilot, Windsurf, Codex and Gemini.

The assistant reads `AGENTS.md` first. It looks at the project file nearest the code it's changing and opens only
the guide for that engine, so a C# project never sees the TypeScript, PHP or Python rules, and so on. A repository
with more than one (for example a .NET API and a Python service) is decided per folder.

## What's in `kit/`

| File | For |
|---|---|
| `AGENTS.md` | The router: which guide to read for which project, and the **This project** table. Read by most AI tools. |
| `CLAUDE.md` | Claude Code: imports `AGENTS.md` |
| `.attritect/dotnet.md` | Attritect for .NET (C#, attributes): how it works, do's and don'ts, the skills table, CRUD0xx fixes |
| `.attritect/typescript.md` | Attritect for TypeScript (decorators): how it works, do's and don'ts, examples, tests, CRUDxxx codes |
| `.attritect/php.md` | Attritect for PHP (attributes): how it works, do's and don'ts, attribute reference, events, tests, CRUDxxx fixes |
| `.attritect/python.md` | Attritect for Python (`Annotated` markers): how it works, do's and don'ts, reference, events, tests, CRUDxxx fixes |
| `.github/copilot-instructions.md` | GitHub Copilot: points to `AGENTS.md` |
| `.github/prompts/add-crud-feature.prompt.md` | Copilot prompt `/add-crud-feature` (.NET) |
| `.cursor/rules/attritect.mdc` | Cursor: points to `AGENTS.md` |
| `.windsurf/rules/attritect.md` | Windsurf: points to `AGENTS.md` |
| `.claude/skills/attritect-*/SKILL.md` | .NET skills: step-by-step recipes (Claude Code loads them as skills; other tools read them as Markdown) |

Skills (.NET only): `attritect-add-feature` (the full workflow), `attritect-crud-page`, `attritect-relations`,
`attritect-rules`, `attritect-security`, `attritect-localization`, `attritect-install`.

## Add it to a project

1. Copy everything in `kit/` (including the dot-folders) to the repository root. If the project already has
   `AGENTS.md`, `CLAUDE.md` or `.github/copilot-instructions.md`, merge instead of overwriting.
2. Fill in the **This project** table in `AGENTS.md`. Leave out the rows of an engine the project doesn't use.
3. A project can delete the guides of engines it doesn't use; a project without .NET can also delete `.claude/skills/`
   and `.github/prompts/`. Nothing breaks if they stay.
4. Commit. Every developer's AI assistant now follows the same rules.

## Keep it true

The kit describes the engine's public API. When an attribute, event or rule changes, update the matching skill (or
`.attritect/dotnet.md`) in the same change, as with the docs in `docs/guide/`. Then:

1. Run `scripts/pack-ai-kit.ps1` and commit `docs/downloads/attritect-ai-kit.zip` (CI fails if it's out of date). It
   stays at https://attritect.io/downloads/attritect-ai-kit.zip for links shared before the kit had its own repository.
2. Publish the kit: in https://github.com/khaledkamara/attritect-ai-kit run `scripts/sync.ps1`, commit, set `VERSION`,
   add a `CHANGELOG.md` entry and push a tag `v<VERSION>`. The release it creates is what the site's download button
   and the one-line installers fetch.

The PHP and Python guides are copies of `ai/kit/AGENTS.md` in https://github.com/khaledkamara/Attritect.PHP and
https://github.com/khaledkamara/Attritect.Python (from `## How it works` on), and the TypeScript guide follows the kit
in https://github.com/khaledkamara/Attritect.TypeScript. When one of those changes, update `.attritect/php.md`,
`.attritect/python.md` or `.attritect/typescript.md` here too.
