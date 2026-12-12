---
title: The pattern behind Attritect
parent: Why Attritect
nav_order: 2
description: The idea behind Attritect is a pattern, the Attritect Page Model (a declarative page model). Which known patterns it builds on, how close each one is, and what is specific to .NET.
faq:
  - q: "Is Attritect a new design pattern?"
    a: "Not a brand-new one. It combines established patterns (metadata mapping, a view model kept separate from the entity, an interceptor pipeline, centralized security) and adds build-time checking of the declarations. The combination, applied to CRUD with security built in, is what we call the Attritect Page Model pattern. This is our own assessment, not a published classification."
  - q: "What is the Attritect Page Model pattern?"
    a: "One small annotated class describes a screen: its columns, search, form fields, validation and rules. A generic engine reads that class and runs the list, search, create, update and delete, and it also enforces tenant isolation, permissions and row rules. The class is separate from the entity, and the declarations are checked before anything runs."
  - q: "Does the pattern only work in .NET?"
    a: "No. The idea needs only a language where a class can carry annotations or decorators that an engine can read, such as Java annotations, TypeScript decorators or Python type models. In .NET the parts that are specific are C# attributes, EF Core, the Roslyn analyzers and generator, and claims-based permissions."
---

# The pattern behind Attritect

Attritect is a .NET engine, but the idea under it is not tied to .NET. This page describes the idea in the usual
pattern format: name, intent, problem, forces, solution, consequences, known uses and related patterns.

**This is our own assessment.** We are describing a pattern we think we found in our own work. It is not a published
or peer-reviewed classification. The similarity percentages below are our judgment, not measurements, and we did not
do an exhaustive literature search. If we got one wrong or missed a pattern,
[open an issue](https://github.com/khaledkamara/Attritect/issues) and we'll fix it.

## Name

**Attritect Page Model** (in plain words, a **declarative page model**).

Also known as: attribute-driven CRUD, annotated page model.

## Intent

Describe each CRUD screen as one small annotated class, and let a generic engine run it, secure it and check it, so
the repeated parts of the screen are written once instead of once per screen.

## Context and problem

Use it in business applications where a large share of the screens are plain CRUD: list, search, create, update and
delete over one entity. In the systems we built, that was about half or more of the pages.

Written by hand, each of those screens repeats the same pieces (DTOs, validator, controller, service, query code, list
page and form), typically 650 to 950 lines (our estimate). The repetition causes two problems:

- **Volume.** The same code is written, read and changed again for every screen, and an AI assistant writes it again
  too, token by token.
- **Drift.** Because each screen is written separately, the rules that must hold on every screen (tenant filter,
  permission check, input rules) are easy to forget on one of them. Those are the bugs that matter most.

## Forces

- A screen needs many small decisions (columns, search, fields, validation, rules), and they should live in one place.
- Changing the screen should not mean changing five to seven files.
- Security rules must be enforced everywhere, so they cannot depend on each author remembering them.
- The entity (the database shape) and the screen (what users see and send) change for different reasons and at
  different speeds.
- The 20% of screens that are not plain CRUD still need full control, so the approach cannot lock the developer in.
- Mistakes in the declarations should be found when you build, not when a user hits them.

## Solution

Put the decisions in a **page model**: a small class, separate from the entity, whose annotations describe the screen.
A generic **engine** reads the page models and runs everything behind them.

**Participants**

| Part | Role |
|---|---|
| **Entity** | Your data class. It stays untouched |
| **Page model** | One annotated class per screen: columns, search, form fields, validation, parent and lookups |
| **Engine** | Reads the page models and runs list, search, get, create, update and delete |
| **Security layer, inside the engine** | Tenant isolation, deny-by-default permissions and row rules, applied to every page |
| **Hooks and behaviors** | Extension points to validate, cancel, change values or override one step |
| **Build-time checker** | Rejects wrong declarations when you build |

**How to implement it**

1. Define the annotations (for a page, a grid column, a search operator, a form field, validation, a parent).
2. Write the engine that discovers the page models, maps page model to entity, and runs each operation. Keep the
   mapping by convention, so same-name properties need no code.
3. Enforce tenant, permission and row rules in the engine, never in the page model, so a page cannot skip them.
4. Add hooks at each step, and let every part be overridden, so the unusual screen is still possible.
5. Add a build-time checker for the declarations, such as a missing required key or a mismatched type.

**Example** (Attritect for .NET, shortened from a real page):

```csharp
[CrudPage("pools", Entity = typeof(Pool), Title = "Pools", Tenancy = TenantScope.Tenant)]
public class PoolModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(100)]
    public string Name { get; set; } = "";

    [Grid(Title = "Length (m)"), Field, Range(1, 200)]
    public int LengthMeters { get; set; } = 25;
}
```

## Consequences

**Benefits**

- Far less code per screen: about 30 to 40 lines instead of an estimated 650 to 950.
- Security is enforced in one place, so one screen cannot forget it.
- The entity is not changed to suit a screen.
- Wrong declarations fail the build.
- A short, regular format is easy for an AI assistant to write correctly (about 2× fewer output tokens in our one-run
  pilots).

**Costs and limits**

- The engine decides how the plain case works. You learn its attributes and its extension points.
- It is for plain CRUD. Screens with a lot of custom behaviour still need hand-written code, though the hooks cover
  many of them.
- It is one more layer between your code and the database, so there is something to learn when debugging.
- The page model and the entity are two classes to keep in step, and the engine only checks what it can see.
- A generic engine will be slower than a hand-tuned query for a very hot path.

See [Compared with others](compare.md) for when another tool is the better choice.

## Known uses

This is the honest part: the verified uses are ours.

- **Attritect for .NET**, the open-source engine on this site.
- A multi-tenant SaaS for swimming academies built on it in December 2026: 19 admin pages in 649 lines of page models.

We know of no independent implementation yet. If you build one, in any language, tell us and we'll list it here.

## What is specific to .NET

The pattern needs a language where a class can carry annotations that an engine can read. That is true of Java
annotations, TypeScript decorators and Python type models as well. In Attritect for .NET, these parts are specific to
.NET:

- the C# attributes (`[CrudPage]`, `[Grid]`, `[Search]`, `[Field]` and the rest),
- EF Core as the data layer,
- the Roslyn analyzers and source generator that do the build-time checking,
- claims-based permissions and the ASP.NET Core wiring.

## Other languages

We have built the pattern only in .NET. We have not tested it in any other language, so this is our reasoning about what
a language needs, not a report of working ports.

**What a language needs**

The first three are required. The last three are what make it the full pattern, and not just a CRUD generator.

| # | Criterion | Why it is needed |
|---|---|---|
| 1 | **Declarations attached to a class or property** (annotations, attributes, decorators or tags) that carry values, such as a search operator | The page model is the annotations |
| 2 | **The engine can read them**, at runtime by reflection or at build time by code generation | Otherwise nothing can run the screen |
| 3 | **A data layer the engine can query generically**, such as an ORM or query builder with composable queries | Filter, sort, paging and saving need no per-screen code |
| 4 | **A central request pipeline** (middleware or filters) with a user identity and claims | Tenant, permission and row rules can only be enforced in one place if every request passes through it |
| 5 | **Overridable and extensible types** (classes, interfaces or hooks) | "Override any step" needs it |
| 6 | **A build-time hook** (compiler plugin, annotation processor or linter) | Failing the build on a wrong declaration needs it. Without it you have the pattern, but not its safety feature |

**Where it looks possible**

Languages with annotations or decorators and a mature ORM look like the best candidates: Java and Kotlin
(annotations, JPA, annotation processors), TypeScript (decorators, with extra metadata for runtime types), PHP 8
(attributes, Doctrine), Python (decorators and type hints, SQLAlchemy) and Rust (derive macros, which check at compile
time). Go struct tags are plain strings, so a typo is not caught until runtime unless you add a tool. A language
without annotations, such as Ruby, can use a class-level DSL instead, but that is a different form.

## Two names

- **The Attritect Page Model pattern** (a declarative page model): the idea, in any language.
- **Attritect for .NET**: the implementation you can install today.

A version in another language would be "Attritect for" that language, or it could use the pattern name without the
brand. Both are fine.

## Related patterns

No single pattern covers the whole idea. The Attritect Page Model combines five of them: Metadata Mapping to describe
the screen, a page model separate from the entity, an interceptor pipeline and hooks, security in the engine, and
build-time checking of the declarations. The security and the build-time checking are what set the combination apart
from plain scaffolding or a generic CRUD framework. We don't know of another system in this family that fails the
build on a wrong declaration, but we have not searched exhaustively, so we say "we don't know of" and not "there is
none".

### How close each one is

| Pattern or approach | What it shares | What is different | Similarity |
|---|---|---|---|
| **Metadata Mapping** (Fowler) | Metadata drives the mapping, and a generic engine reads it | Attritect's metadata also drives the API, search and form fields, not only the database mapping | High, about 70% |
| **Naked Objects** (Pawson) | You write the object and the framework generates the behaviour | It exposes the domain objects themselves and generates a UI. Attritect keeps a page model apart from the entity and generates an API | High, about 60% |
| **View Model / DTO with a mapper** | The page model is a purpose-built shape mapped onto the entity | Here the mapping is declared with attributes and run by the engine, not hand-written | Medium, about 50% |
| **Interceptor / middleware pipeline** | Behaviors wrap each operation | Only the extension mechanism, not the core idea | Medium, about 50% for that part |
| **Template Method with hooks** | Page events are hooks you override at set points | Same: part of the design, not the idea | Medium, about 50% for that part |
| **Policy or attribute-based access control, with row-level tenancy** | Permissions and tenant rules enforced in one place | Usually kept apart from CRUD generation. Attritect fuses them | Medium, about 50% for the security part |
| **Convention over Configuration** | Names map by convention (a `CategoryName` property reads `Category.Name`) | A supporting trait, not the core | Medium, about 40% |
| **Model-driven architecture and low-code** | A model, not code, defines the app | MDA mostly generates code from the model. Attritect runs the model at runtime | Medium, about 40% |
| **Scaffolding** | You describe a screen and get a working CRUD | Scaffolding writes code once, and then it is yours to maintain. Attritect keeps nothing generated for you to maintain | Low, about 30% |
| **Specification** | `[Search(Op.Contains)]` builds a query from a declaration | Narrow: only the search part | Low, about 30% |
| **CQRS** | A read model can be kept apart from the write model | Optional and small in Attritect | Low, about 25% |

Products that embody parts of the same family include Django admin, Spring Data REST, PostgREST, Hasura, Directus and
Strapi. They are examples of the family, not patterns.

{% include faq.html %}
