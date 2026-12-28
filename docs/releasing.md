# Releasing

Everything is automated except the steps that need a person. Package IDs on nuget.org are permanent, so the
first four steps happen once, before the first publish.

## Once

0. **A clean machine and fresh secrets first.** Publishing keys must never live on a computer that may be
   compromised. Before any of the steps below:
   - publish from a clean (reinstalled or scanned and verified) machine, or from CI only;
   - create **new** GitHub and NuGet credentials there (tokens with the smallest scope, 2FA on every account);
   - generate a **new license signing key** there (`license-tool keygen --out <path outside every repo>`), put its
     public key in `Attritect.Pro/src/Licensing/LicenseVerifier.cs` (`VendorPublicKey`), and never reuse an older key.
1. **Product name: done.** The name is **Attritect** ("the architecture engine for attribute-driven .NET apps").
   USPTO and WIPO screening found no identical mark; nuget.org, GitHub and attritect.com were free (attritect.io was bought) when checked.
   On the same day, before announcing anything: register **attritect.io**, create the **Attritect** GitHub
   organization, and reserve the **Attritect** prefix on nuget.org (step 3). Have a trademark lawyer confirm, then
   file the mark in classes 9 and 42. (`./scripts/rename.ps1 -NewName <Name>` remains for a later rename.)
2. **Repositories.** Push `Attritect` (public), `Attritect.Pro` (private) and `Attritect.Examples` (public). Then set
   `EngineRepositoryUrl` in `src/Directory.Build.props` so packages link to the repository.
3. **nuget.org.** Create the organization; request an **ID prefix reservation** for `Attritect.*` so nobody
   else can publish under the name; create an API key limited to that prefix.
4. **GitHub settings.**
   - Engine: an environment named `nuget` with *required reviewers* and the secret `NUGET_USER` (your nuget.org
     profile name). No API key: publishing uses nuget.org **Trusted Publishing**. On nuget.org, under your name,
     **Trusted Publishing**, add a policy with package owner **Attritect**, GitHub Actions, repository owner
     `khaledkamara`, repository `Attritect`, workflow file `release.yml`, environment `nuget`.
   - Pro: the variable `ENGINE_REPOSITORY` (`owner/Attritect`).
   - Examples: the variables `ENGINE_REPOSITORY` and `PRO_REPOSITORY`, and the secret `PRO_REPOSITORY_TOKEN`
     (read access to the private pro repository).
5. **Pro license text.** `LICENSE.txt` in the pro repository is a placeholder. The draft in
   `Attritect.Pro/docs/legal/EULA-DRAFT.md` lists the business decisions and the points for a lawyer; replace
   `LICENSE.txt` with the reviewed agreement before selling.
6. **Pro distribution.** Decide where customers get pro packages (nuget.org with license acceptance, which the pro
   packages already require, or a private feed). `Attritect.Pro.All` gives them every pro package in one reference.

## Each release

1. Update `CHANGELOG.md` (engine and pro): move "unreleased" to the version and date.
2. Tag: `git tag v0.2.0 && git push --tags`.
3. The **Release** workflow builds, tests, packs and verifies that version, then waits in the `nuget` environment.
4. Review and **approve** the publish job; it pushes the seven free packages.
5. After the release, set `PackageValidationBaselineVersion` (`src/Directory.Build.props`) to it, so later versions
   are checked for breaking changes against it. At the same time raise the development versions above it (they
   must not be lower than the baseline): `VersionPrefix` in `Directory.Build.props`, the default in `build.ps1`, the
   CI version in `.github/workflows/ci.yml`, `EngineVersion` in the pro repository's `Directory.Packages.props` and
   `build.ps1`, and the local engine version in the examples' `build.ps1`.

Locally, the same steps: `./build.ps1 -Version 0.2.0`, then `./scripts/publish.ps1 -Version 0.2.0`
(a dry run), then with `-Push` and `NUGET_API_KEY` set.

## What the checks guarantee

`scripts/verify-packages.ps1` (run by every build) fails unless each package has its assembly and XML docs, the
README, MIT license metadata, a description and a symbols package; `Abstractions` carries the analyzers and
generator; and no free package depends on a pro package. The pro repository's version also requires the license
file, license acceptance, and that the vendor's license tool was not packed.
