---
mode: agent
description: Add a complete Attritect CRUD feature (entity, migration, page, translations, tests)
---

Add a complete CRUD feature to this Attritect project: ${input:feature:What should the feature manage? e.g. "pools: name, length, indoor"}.

Follow `.claude/skills/attritect-add-feature/SKILL.md` step by step, and the rules in `AGENTS.md`. Finish only when
`dotnet build` and `dotnet test` pass, then report the files you changed.
