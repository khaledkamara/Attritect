---
title: FAQ
nav_order: 8
permalink: /faq/
description: Frequently asked questions about Attritect, the free .NET 10 engine that turns one C# class into a secure CRUD API. Answers on code savings, AI assistants, security, multi-tenancy, packages, templates and Arabic support.
faq_pages:
  - index.md
  - why-attritect.md
  - compare.md
  - pattern.md
  - ai.md
  - cookbook.md
  - templates.md
  - README.md
  - guide/getting-started.md
  - guide/pages.md
  - guide/relations.md
  - guide/http-api.md
  - guide/rules.md
  - guide/security-and-tenancy.md
  - guide/delete-and-audit.md
  - guide/localization.md
  - guide/compile-time.md
  - guide/clean-architecture.md
  - guide/packages.md
  - security-by-design.md
  - story.md
  - roadmap.md
  - privacy.md
faq_extra:
  - q: "Does Attritect replace my entities or my database?"
    a: "No. The entity stays untouched. The page model says what the API shows and accepts, and the engine maps between the page model and your EF Core entity."
  - q: "Which databases does Attritect work with?"
    a: "Attritect saves through EF Core. The engine is tested on SQL Server, SQLite and PostgreSQL (the HTTP API tests, including tenant isolation, also run on a real PostgreSQL), and the templates use SQLite by default, with --db sqlserver for SQL Server."
  - q: "Can I add Attritect to an existing .NET project?"
    a: "Yes. Add Attritect.EntityFrameworkCore and Attritect.AspNetCore for a web app or API, and Attritect.Abstractions to the layer that holds your page models. The AI kit also has an install skill that does this for an existing project."
  - q: "Which .NET version does Attritect need?"
    a: "Attritect is built for and tested on .NET 10. .NET 11 is planned as a second target, and until its tests run on .NET 11 we do not promise it."
  - q: "Where do I ask a question or report a bug?"
    a: "Open an issue or a discussion in the Attritect repository on GitHub. For security problems, follow SECURITY.md and report privately."
---

# Frequently asked questions

Every question here is also on the page it belongs to. Pick a topic, or search the whole site with the search box.

<section class="faq" aria-label="General questions">

<h2>General</h2>

{% for item in page.faq_extra %}
<details class="faq-item">
<summary>{{ item.q | escape }}</summary>
<p>{{ item.a | escape }}</p>
</details>

{% endfor %}
</section>

{% for path in page.faq_pages %}
{% assign p = site.pages | where: "path", path | first %}
{% if p and p.faq %}
<section class="faq" aria-label="{{ p.title | escape }}">

<h2>{% if p.title == "Home" %}About Attritect{% else %}{{ p.title | escape }}{% endif %}</h2>

{% for item in p.faq %}
<details class="faq-item">
<summary>{{ item.q | escape }}</summary>
<p>{{ item.a | escape }}</p>
</details>

{% endfor %}
<p class="faq-more"><a href="{{ p.url | relative_url }}">Read the {{ p.title | escape }} page</a></p>

</section>

{% endif %}
{% endfor %}

{% assign sep = "" %}
{% capture ld %}{% for item in page.faq_extra %}{{ sep }}{"@type":"Question","name":{{ item.q | jsonify }},"acceptedAnswer":{"@type":"Answer","text":{{ item.a | jsonify }}}}{% assign sep = "," %}{% endfor %}{% for path in page.faq_pages %}{% assign p = site.pages | where: "path", path | first %}{% if p and p.faq %}{% for item in p.faq %}{{ sep }}{"@type":"Question","name":{{ item.q | jsonify }},"acceptedAnswer":{"@type":"Answer","text":{{ item.a | jsonify }}}}{% assign sep = "," %}{% endfor %}{% endif %}{% endfor %}{% endcapture %}
<script type="application/ld+json">
{"@context":"https://schema.org","@type":"FAQPage","mainEntity":[{{ ld | strip }}]}
</script>
