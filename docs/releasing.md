# Releasing

Everything is automated except the steps that need a person. Package IDs on nuget.org are permanent, so the
first four steps happen once, before the first publish.

## Once

1. **Final product name.** Set it with `./scripts/rename.ps1 -NewName <Name>` (engine, pro and examples), build,
   commit. Check the trademark and the domain first.
2. **Repositories.** Push `<Name>` (public), `<Name>.Pro` (private) and `<Name>.Examples` (public). Then set
   `EngineRepositoryUrl` in `src/Directory.Build.props` so packages link to the repository.
3. **nuget.org.** Create the account or organization; request an **ID prefix reservation** for `<Name>.*` so nobody
   else can publish under the name; create an API key limited to that prefix.
4. **GitHub settings.**
   - Engine: an environment named `nuget` with *required reviewers* and the secret `NUGET_API_KEY`.
   - Pro: the variable `ENGINE_REPOSITORY` (`owner/<Name>`).
   - Examples: the variables `ENGINE_REPOSITORY` and `PRO_REPOSITORY`, and the secret `PRO_REPOSITORY_TOKEN`
     (read access to the private pro repository).
5. **Pro license text.** `LICENSE.txt` in the pro repository is a placeholder; replace it with the real EULA
   (have it reviewed) before selling.

## Each release

1. Update `CHANGELOG.md` (engine and pro): move "unreleased" to the version and date.
2. Tag: `git tag v0.1.0-preview.1 && git push --tags`.
3. The **Release** workflow builds, tests, packs and verifies that version, then waits in the `nuget` environment.
4. Review and **approve** the publish job; it pushes the five free packages.
5. After the first release, set `PackageValidationBaselineVersion` to it, so later versions are checked for
   breaking changes against it.

Locally, the same steps: `./build.ps1 -Version 0.1.0-preview.1`, then `./scripts/publish.ps1 -Version 0.1.0-preview.1`
(a dry run), then with `-Push` and `NUGET_API_KEY` set.

## What the checks guarantee

`scripts/verify-packages.ps1` (run by every build) fails unless each package has its assembly and XML docs, the
README, MIT license metadata, a description and a symbols package; `Abstractions` carries the analyzers and
generator; and no free package depends on a pro package. The pro repository's version also requires the license
file, license acceptance, and that the vendor's license tool was not packed.
