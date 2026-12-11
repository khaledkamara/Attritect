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

Attritect is a .NET engine, but the idea under it is not tied to .NET. This page names the idea, says which known
patterns it comes from, and says honestly how close each one is.

**This is our own assessment.** The percentages below are our judgment of how much of Attritect's idea each pattern
covers. They are not measured, and we did not do an exhaustive literature search. If we got one wrong or missed a
pattern, [open an issue](https://github.com/khaledkamara/Attritect/issues) and we'll fix it.

## The idea in one paragraph

You describe a screen as one small annotated class, the **page model**. A generic engine reads that class and runs the
list, search, create, update and delete behind it. The same engine enforces tenant isolation, permissions and row
rules, so no screen can forget them. The page model is separate from your entity, so the entity stays untouched. And
the declarations are checked at build time, so a wrong one fails the build instead of failing in production.

We call this the **Attritect Page Model pattern**, or in plain words a **declarative page model**.

## What it resembles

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

## What is combined

No single pattern above covers the whole idea. The Attritect Page Model puts five of them together:

1. **Metadata Mapping**, to describe the screen.
2. **A page model separate from the entity**, so the entity stays untouched.
3. **An interceptor pipeline and hooks**, so you can extend or override any step.
4. **Security in the engine**: tenant isolation, deny-by-default permissions and row rules, enforced in one place.
5. **Build-time checking** of the declarations (the [compile-time checks](guide/compile-time.md)).

The security and the build-time checking are what set the combination apart from plain scaffolding or a generic CRUD
framework. We don't know of another system in this family that fails the build on a wrong declaration, but we have not
searched exhaustively, so we say "we don't know of" and not "there is none".

## What is specific to .NET

The pattern needs a language where a class can carry annotations that an engine can read. That is true of Java
annotations, TypeScript decorators and Python type models as well. In Attritect for .NET, these parts are specific to
.NET:

- the C# attributes (`[CrudPage]`, `[Grid]`, `[Search]`, `[Field]` and the rest),
- EF Core as the data layer,
- the Roslyn analyzers and source generator that do the build-time checking,
- claims-based permissions and the ASP.NET Core wiring.

## Two names

- **The Attritect Page Model pattern** (a declarative page model): the idea, in any language.
- **Attritect for .NET**: the implementation you can install today.

A version in another language would be "Attritect for" that language, or it could use the pattern name without the
brand. Both are fine.

## When it is not the right fit

The pattern is for the plain CRUD screens, which in the systems we built were about half or more of the pages. It does
not replace hand-written code for screens with a lot of custom behaviour, and it does not replace a user interface or a
sign-in system. See [Compared with others](compare.md) and [Our story](story.md).

{% include faq.html %}
