---
mode: agent
description: Add a complete Attritect CRUD feature to a .NET project (entity, page, rules, translations, tests)
---

Add a complete CRUD feature to this project's Attritect for .NET code: ${input:feature:What should the feature manage? e.g. "pools: name, length, indoor"}.

Follow `.claude/skills/attritect-add-feature/SKILL.md` step by step, and the rules in `AGENTS.md` and `.attritect/dotnet.md`. Finish only when
`dotnet build` and `dotnet test` pass, then report the files you changed.
