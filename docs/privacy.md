---
title: Privacy
nav_order: 10
description: What data Attritect's packages, templates, AI kit, Claude plugin and website collect. In short, none.
faq:
  - q: "Does Attritect collect personal data?"
    a: "No. Attritect collects no personal data. The page covers the packages, templates, AI kit, Claude plugin and website one by one."
  - q: "Do the packages and templates send telemetry?"
    a: "No. They run inside your application on your servers and send nothing to Attritect or anyone else: no telemetry, no usage reporting and no license calls. The data your application stores stays in your database."
  - q: "Does the Attritect website use cookies or tracking?"
    a: "No. attritect.io is a static site on GitHub Pages that sets no cookies and runs no advertising or tracking scripts. GitHub, as the host, may keep standard server logs such as IP addresses for security."
  - q: "Does the AI kit send my code anywhere?"
    a: "The AI kit and the Attritect plugin for Claude contain instructions only, with no scripts, hooks, servers or connectors, and Attritect receives nothing when you use them. What your AI assistant does with your code is governed by that assistant's own privacy policy."
---

# Privacy

Attritect collects no personal data. This page covers each part of the project.

## The packages and templates

The Attritect NuGet packages and the `dotnet new` templates run inside your application, on your servers. They send
nothing to Attritect or anyone else: no telemetry, no usage reporting, no license calls. The data your application
stores stays in your database, under your control.

## The AI kit and the Claude plugin

The AI kit (`AGENTS.md`, rules files and skills) and the Attritect plugin for Claude contain instructions only: no
scripts, hooks, servers or connectors. They don't read, store or send personal data, and Attritect receives nothing
when you install or use them. What your AI assistant does with your code and data is governed by that assistant's own
privacy policy (for Claude, [Anthropic's privacy policy](https://www.anthropic.com/legal/privacy)).

## This website

attritect.io is a static site hosted on GitHub Pages. It sets no cookies and runs no advertising or tracking scripts.
GitHub, as the host, may keep standard server logs (such as IP addresses) for security; see
[GitHub's privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).
If we add visitor statistics, they'll be cookie-free and anonymous, and this page will say so first.

## Downloads

NuGet.org and GitHub count package and release downloads under their own privacy policies. Attritect sees only the
totals.

## Contact

Questions about privacy: open an issue at
[github.com/khaledkamara/Attritect](https://github.com/khaledkamara/Attritect/issues). Security problems: follow
[SECURITY.md](https://github.com/khaledkamara/Attritect/blob/main/SECURITY.md).

*Last updated: 7 December 2026.*

{% include faq.html %}
