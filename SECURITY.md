# Security policy

## Reporting a vulnerability

Please **don't open a public issue** for a security problem. Report it privately through GitHub:
**Security → Report a vulnerability** on this repository (private vulnerability reporting). Include:

- what an attacker could do, and under which configuration (multi-tenancy, permissions, Pro packages);
- the steps or a small project that shows it;
- the Attritect version.

You'll get an answer within a few days. Once a fix is released, the advisory is published with credit to you,
unless you prefer otherwise.

## Supported versions

Attritect is before 1.0. Security fixes go into the **latest 0.x release** only; please upgrade to it.

| Version | Supported |
|---|---|
| Latest `0.x` release | ✅ |
| Older releases and previews | ❌ |

## What the engine protects

See [Security by design](docs/security-by-design.md): what Attritect enforces on its own, what your code must still
do, and the tests that check each guarantee.
