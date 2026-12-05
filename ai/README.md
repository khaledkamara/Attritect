# Attritect AI kit

Rules, skills and a workflow that make AI coding assistants understand an Attritect project from day one:
Claude Code, Cursor, GitHub Copilot, Windsurf, Codex and Gemini.

## What's in `kit/`

| File | For |
|---|---|
| `AGENTS.md` | The rules: how Attritect works, do's and don'ts, the skills table, CRUD0xx fixes. Read by most AI tools. |
| `CLAUDE.md` | Claude Code: imports `AGENTS.md` |
| `.github/copilot-instructions.md` | GitHub Copilot: points to `AGENTS.md` |
| `.github/prompts/add-crud-feature.prompt.md` | Copilot prompt `/add-crud-feature` |
| `.cursor/rules/attritect.mdc` | Cursor: points to `AGENTS.md` |
| `.windsurf/rules/attritect.md` | Windsurf: points to `AGENTS.md` |
| `.claude/skills/attritect-*/SKILL.md` | Skills: step-by-step recipes (Claude Code loads them as skills; other tools read them as Markdown) |

Skills: `attritect-add-feature` (the full workflow), `attritect-crud-page`, `attritect-relations`, `attritect-rules`,
`attritect-security`, `attritect-localization`, `attritect-install` (adds Attritect to an existing project).

## Add it to a project

1. Copy everything in `kit/` (including the dot-folders) to the project's repository root. If the project already has
   `AGENTS.md`, `CLAUDE.md` or `.github/copilot-instructions.md`, merge instead of overwriting.
2. Fill in the **This project** table in `AGENTS.md`: project folders, tenant column, translation files, build command.
3. Commit. Every developer's AI assistant now follows the same rules.

## Keep it true

The kit describes the engine's public API. When an attribute, event or rule changes, update the matching skill in
the same change, as with the docs in `docs/guide/`. Then:

1. Run `scripts/pack-ai-kit.ps1` and commit `docs/downloads/attritect-ai-kit.zip` (CI fails if it's out of date). It
   stays at https://attritect.io/downloads/attritect-ai-kit.zip for links shared before the kit had its own repository.
2. Publish the kit: in https://github.com/khaledkamara/attritect-ai-kit run `scripts/sync.ps1`, commit, set `VERSION`,
   add a `CHANGELOG.md` entry and push a tag `v<VERSION>`. The release it creates is what the site's download button
   and the one-line installers fetch.
