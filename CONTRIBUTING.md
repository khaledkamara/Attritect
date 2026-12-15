# Contributing to Attritect

Thanks for helping. Bug reports, ideas, docs fixes and code are all welcome.

## Before you start

- **Security problems** go through private reporting, never a public issue. See [SECURITY.md](SECURITY.md).
- **Bugs and ideas:** open an issue with the matching template. For a bug, a small project or a failing test is the
  fastest way to a fix.
- **Larger changes** (a new attribute, a change to the HTTP API or the page schema): open an issue first so we can
  agree on the design before you write code. Attritect is before 1.0, but public APIs still change only on purpose.
- **First time?** Issues labelled **good first issue** are small and well described.

## Build and test

Requires the .NET 10 SDK (pinned in `global.json`) and PowerShell 7.

```powershell
./build.ps1                # restore, build, test, pack → artifacts/packages
```

CI runs the same script on Ubuntu and Windows, plus a check that the AI kit download is up to date
(`./scripts/pack-ai-kit.ps1 -Check`). If you change anything under `ai/`, run `./scripts/pack-ai-kit.ps1` and commit
the result.

CI also has a PostgreSQL job. To run those tests yourself, point `ATTRITECT_TEST_POSTGRES` at a server where you may create
databases (each test makes and drops its own), for example
`$env:ATTRITECT_TEST_POSTGRES = "Host=localhost;Username=postgres;Password=..."`, then run `dotnet test`. Without it,
the PostgreSQL tests are skipped and the HTTP API tests use SQLite.

| Path | What it is |
|---|---|
| `src/` | The packages, plus the analyzers and code fixes |
| `tests/` | Unit and integration tests |
| `docs/` | The guide, the design and the website |
| `ai/` | The AI kit: rules and skills for coding assistants |

## Pull requests

- Keep each pull request to one change, with tests for new behavior and for every bug fix.
- Engine guarantees (tenant isolation, deny-by-default permissions, row rules) must stay covered by tests. A change
  that weakens one needs a clear reason in the description.
- Follow `.editorconfig`. The build treats warnings as errors, so a clean `./build.ps1` run is the bar.
- Add a line under **Unreleased** in [CHANGELOG.md](CHANGELOG.md) for anything a user would notice.
- Update the guide in `docs/` when behavior or an attribute changes.

## Code of conduct

Everyone taking part follows the [code of conduct](CODE_OF_CONDUCT.md).

## License

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
