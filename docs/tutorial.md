---
title: "Tutorial: a secure multi-tenant API"
parent: Guide
nav_order: 11
description: Build a secure multi-tenant CRUD API in .NET 10 with one class per screen. Deny-by-default permissions, tenant isolation, validation and build-time checks, without writing controllers or services.
---

# A secure multi-tenant CRUD API in .NET 10 with one class per screen

Most .NET business apps I've worked on over 16 years had the same shape: dozens of admin screens, each one a list, a
search, a form and a delete, and each one needing the same tenant filter and the same permission checks. I built
Attritect so that each of those screens is one class, and the security is done once, in an engine, for all of them.
This is a walk through building a small multi-tenant API with it.

## Start from a template

You need the .NET 10 SDK.

```bash
dotnet new install Attritect.Templates
dotnet new attritect-cleanarch -n MyApp
dotnet run --project MyApp/src/MyApp.Web
```

There are also templates for N-tier (`attritect-ntier`), DDD (`attritect-ddd`) and a one-project start
(`attritect-minimal`). See [Start a project](templates.md).

## One class per screen

Your entity stays as it is. The screen is a separate class:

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

Register the engine once:

```csharp
builder.Services
    .AddCrudEngine(o => o.AddPagesFrom(typeof(PoolModel).Assembly))
    .UseEntityFrameworkCore<AppDbContext>()
    .AddHttpApi();

app.MapCrudEngine();
```

That is the whole screen. It answers list, search, get, create, update and delete under `/api/crud/pools`, and it
publishes a schema any front end can render.

## What you get without writing it

- **Search in SQL:** 11 operators, filters, sorting and paging, all as parameterized SQL. Nothing is filtered in memory.
- **Permissions, deny by default:** every page and action has its own claim, such as `crud:pools:update`. Anonymous
  callers get 401, signed-in callers without the right get 403. Purging soft-deleted rows needs the exact purge right,
  never a wildcard.
- **Tenancy:** tenant pages, shared pages and shared-plus-tenant rows, with protection against a forged tenant. Tenants
  can share a database or each have their own.
- **Row rules:** `[OwnRows]` and `[ScopeBy]` apply on every read and write, and `[Restricted]` hides fields from users
  without the right.
- **Validation:** DataAnnotations plus `[SafeText]` and `[Unique]`, returned together as one 400 with messages per field.
- **Relations:** `[Lookup]` turns a foreign key into a tenant-safe drop-down, `[Parent]` gives master-detail pages, and
  `[RowAction]` adds custom actions.
- **Soft delete and audit fields:** restore and purge, with created, modified and deleted at and by filled in.
- **Arabic and right to left:** every label goes through `IStringLocalizer`, and the schema carries the text direction
  and the Hijri Umm al-Qura calendar.

## When the plain case isn't enough

Page events (`CrudPageEvents<T>`) let you validate, cancel or change values. Behaviors wrap every operation, and
`CrudUnitOfWork` puts several saves in one transaction. Every engine class is unsealed and every member is virtual, so
you can replace one step and keep the rest.

## Mistakes fail the build

Analyzers CRUD001 to CRUD017 check the attributes in the editor, with quick fixes. A source generator writes typed names
for pages and fields and a page catalog, so startup doesn't scan types.

## What stays your job

Attritect doesn't sign people in. Your own EF queries and raw SQL, background jobs and code that calls the service
directly need their own checks, unless you turn on `EnforcePermissionsInService`. [Security by design](security-by-design.md)
lists all of it.

## Where it fits

It is for the many plain CRUD screens in a business app, not for screens with heavy custom behavior. It has no
third-party dependencies, only .NET and Microsoft packages, and it is MIT licensed. If you are weighing it against ABP or
ASP.NET Zero, [Compared with others](compare.md) is honest about where those are the better choice.

The pattern behind it is in [The pattern behind Attritect](pattern.md), and I wrote about where CRUD security should live
on [dev.to](https://dev.to/khaled_kamara_570969fd5ed/where-should-security-live-in-a-crud-screen-45md).

Questions and issues are welcome on [GitHub](https://github.com/khaledkamara/Attritect).

*Written with help from an AI assistant, and checked against the library.*
