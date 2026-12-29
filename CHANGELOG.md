# Changelog

All notable changes to the free engine packages. Versions follow [Semantic Versioning](https://semver.org);
`0.x` versions may still change public APIs.

## Unreleased

- New optional package `Attritect.SignIn`: phones and other apps sign in once. JWT access tokens (15 minutes) and refresh
  tokens that change at every use, with theft detection, over ASP.NET Core Identity (lockout, authenticator codes) or your
  own users. `AddCrudSignIn<TContext, TUsers>()`, `modelBuilder.AddCrudSignIn()`, `app.MapCrudSignIn()`.
- `[CrudPage(ReadBackAfterSave = false)]`: after a create, update or restore the engine maps the entity it holds to the model
  instead of reading the row back, one SELECT less per write. Off by default. Pages with flattened columns, `[Computed]`,
  `Compute(...)` or a `ReadEntity` are refused at startup. `PageMetadata.ReadBackAfterSave`, `PageMapper<,>.ToModel`.
- Lists skip the COUNT when the page itself shows it is the last one (it has fewer rows than the page size): 1 statement
  instead of 2 for every short list.
- `PageQuery.KnownTotal`: code that reads one page after another passes the total it already has, and the engine doesn't
  count the rows again for every page. Never read from an HTTP request.
- Fixed: a huge `page` value wrapped around and returned the first rows; it now returns an empty page.
- Pages with row rules (`[OwnRows]`, `[ScopeBy]`, `ICrudRowRule<T>`): the in-memory check on create and update no longer
  compiles the rule each time (about 380 us to 5 us per check).
- `benchmarks/Perf` (time and allocations per operation) and the Performance guide page.

## 0.3.3 (2026-12-17)

Additive: every new option is off by default, so nothing changes for an existing app. Public APIs are compatible with
0.3.0 (package validation).

- Acting without a request: `CrudActing.Begin` / `RunAsync` set the user, tenant and claims for a block of work
  (`ActingIdentity`), and `NoCrudUser`, `NoTenantContext`, `HttpCrudUser`, `HttpTenantContext` and
  `ClaimsPermissionProvider` use it before the HTTP request, so background jobs act as a user in a tenant without
  replacing those classes. `AddCircuitActing()` does the same for every event of a Blazor Server circuit, from the
  circuit's signed-in user and a chosen tenant (`CircuitActingHandler`). Nothing changes when no identity is set (issue 3).

- PostgreSQL: restoring a row under its old key (`CreateWithKeyAsync`) now moves the key's sequence past that key
  (`EfCrudStore.AdvanceKeySequenceAsync`), so a later normal insert can't get a used key. The sequence never moves back.
  The CI has a PostgreSQL job (a `postgres` service) that runs the HTTP API tests, with tenant isolation, soft delete,
  unique checks and search, plus new PostgreSQL tests; run them yourself with `ATTRITECT_TEST_POSTGRES` set to a
  connection string for a server you may create databases on (issues 5 and 6).
- Database permissions: `IgnoreTenantlessRoles` (default false) counts only roles assigned to the active tenant, and
  `DatabasePermissionProvider.NarrowRoles` can be overridden to keep only the role the person is acting in. Nothing
  changes unless you use them (issue 4).
- Menu: `AddHttpApi(o => o.SplitMenuByTenant = true)` gives a caller with no active tenant (the host) a menu of only the
  pages that don't belong to tenants; a caller inside a tenant still sees every page they may view. The pages list
  gains a `tenancy` field, and `CrudPagesController.IsInMenu` can be overridden. Off by default, so nothing changes
  for existing apps. Attritect Pro's `CrudNav` needs no change (issue 10).
- Docs: `design.md` section 6 now agrees with 9.3: the tenant filter is the engine's own, only soft delete is an EF
  query filter, and an app's hand-written queries are not tenant-filtered (issue 7).
- Dependencies: Microsoft packages move from 10.0.15 to 10.0.16. The test-only ASP.NET Core Identity packages at
  10.0.15 are affected by GHSA-fq9x-gv3c-8fxr and GHSA-47j5-f64q-w7xc, which failed the build; the engine packages
  don't use Identity.
- Repository: contributing guide, code of conduct, and issue and pull request templates. The README gains NuGet
  and CI badges, a two-minute quick start and a short comparison with ABP, ASP.NET Zero and scaffolders.
- AI kit: `attritect-install` asks before changing the project's files, changes nothing outside the project, and
  suggests the rest of the kit to the user instead of installing it (kit 0.3.3).
- Site: the homepage now leads with the job (30 lines instead of about 650 per screen), shows a real page beside the
  hand-written equivalent, answers "why not a template or an AI", has its own coloured AI support and vibe coding
  section, and says who it is and is not for. The AI numbers
  on it are from a one-run pilot and say so.
- Site: new page "The pattern behind Attritect" names the idea (the Attritect Page Model pattern), compares it with
  the known patterns it builds on (labelled as our own assessment) and says what is specific to .NET.
- Site: on wide screens the content column now uses the available width (tables and code no longer squeezed between
  empty margins); the sidebar keeps its normal width.
- Site: the AI page no longer claims 15–20× fewer tokens; it says roughly 2–5×, with about 2× measured in the pilots.
- Site: every page has a FAQ (3 to 5 questions) with schema.org FAQPage JSON-LD, and a new FAQ page lists them all
  plus general questions. Google stopped showing FAQ rich results on 2026-05-07, so the markup is for other search
  engines and AI search.
- AI kit: the feature skills tell a user with no Attritect project how to create one from `Attritect.Templates`
  instead of leaving them stuck (kit 0.3.4).

## 0.3.2 (2026-12-06)

Unknown list filters are refused. Public APIs are compatible with 0.3.0 (checked by package validation); one behavior
changes, see Upgrading.

### Upgrading from 0.3.1
- **A filter on a field that isn't searchable answers 400** (`f.nope=1`, `f.price=5` on a `Between` field,
  `f.name.from=a` on a field that isn't a range), with the error under that key, like an unknown sort. Before, the
  engine ignored it and returned every row, so a typo in a filter looked like "no filter". A `Listing` handler that
  reads a key of its own accepts it with `e.AcceptFilter("key")`. To keep the old behavior, set
  `RejectUnknownFilters = false` in `AddCrudEngine` options.
- The same check applies to `ICrudReader<T>.ListAsync` and `ICrudService<T>.ListAsync` called from your code: a
  rule that filters on a field that isn't `[Search]` (lookups and parents are) now throws a validation error instead
  of silently reading every row. Add `[Search]` to that property, or filter another way.

### New public members
- `CrudEngineOptions.RejectUnknownFilters` (default true).
- `Listing<TModel>.AcceptFilter(string)` and `AcceptedFilters`.
- `CrudService.EnsureKnownFilters(PageQuery, IReadOnlyCollection<string>)` and `IsKnownFilter(string)` (virtual).

### Found by
The before/after benchmark: an API contract asked for 400 on an unknown filter, and the AI had to write a base class
for every page's events to get it.

## 0.3.1 (2026-12-06)

A fix for requests in languages that write numbers differently. Public APIs are compatible with 0.3.0 (checked by
package validation).

### Fixed
- `[Range]` limits written as text (`[Range(typeof(decimal), "0.01", "1000")]`) are read in the invariant culture,
  as they are written in code. Before, .NET read them in the request's culture, so every create or update of such a
  page failed with a FormatException (500) for Arabic, German, French and other languages that use a comma as the
  decimal separator. Fixed in both places a rule runs: the HTTP API's model validation and `CrudService`.

### New public members
- `InvariantRangeMetadataProvider` (AspNetCore), added to MVC by `AddHttpApi`; virtual `CreateValidationMetadata`
  and `Prepare`.
- `CrudService.PrepareRule(ValidationAttribute)` (virtual): sets up each validation attribute before it runs.

## 0.3.0 (2026-12-06)

Fixes and features found by building five apps with an AI assistant, one prompt each
([prompt cookbook](https://attritect.io/cookbook.html)). Public APIs are compatible with 0.2.0 (checked by package
validation); one security default changes, see Upgrading.

### Upgrading from 0.2.0
- **Child pages now follow their parent's row rules** (below). If a `[Parent]` page's parent has `[OwnRows]`,
  `[ScopeBy]` or a row rule class, its entity needs a navigation to the parent entity: startup and analyzer CRUD019
  say so. To keep the old behavior for a page, set `[Parent(typeof(...), InheritRowRules = false)]`.
- Rule messages are translated now. If your rules translated them already (`CrudText.Translate`), nothing changes;
  you can drop that call.
- Analyzer CRUD019 is a new build error for the case above, so existing code can stop building until the
  navigation is added or the page opts out.

### Security
- **Child pages follow their parent's row rules** (security). With `[OwnRows]`, `[ScopeBy]` or a row rule class on
  a parent page, a `[Parent]` child page now shows and changes only children of parents the caller can see. Before,
  `?f.dealId=` listed the activities of another rep's deal. Needs a navigation from the child entity to the parent
  entity: startup and the new analyzer CRUD019 report it when missing. Opt out per page with
  `[Parent(typeof(...), InheritRowRules = false)]`. `crud:{parent}:all` or `crud:{child}:all` lifts it.

### Rules
- Rule messages with values: `e.AddError(field, "Only {0} on hand.", onHand)` and `e.Cancel("Order {0} is shipped.",
  number)`. The text is translated first, then the values are filled in for the request's culture. New `CrudMessage`
  (text and values) on `BeforePageEvent.ErrorMessages` and `CancelMessage`; `Errors` and `CancelReason` keep giving the
  English text, values filled in. `CrudService.Translate(CrudMessage)` and `TranslateErrors` are virtual.
- `[ServerSet]`: a page-model value only the server sets (a closing date, a workflow status). Callers can't send
  it: new rows start with the default, updates keep the stored value; page events see that value and may set it, and
  the engine saves it. Before, such a value was saved only as a `[Field]`, which callers could also send. Startup
  check and analyzer CRUD018: not on the key, a `[Field]` or a `[Computed]` value. Field writers cover it.
- `ICrudReader<TModel>` in Abstractions: read another page from a rule (`GetAsync`, `FindAsync`, `ListAsync`) as the
  caller sees it, without referencing Core, so strict layers (a DDD Application) can use it. `FindAsync` returns null
  for an unknown or invisible row. Registered for every page; the engine's `CrudReader<TModel>` (virtual, delegates to
  the page's `ICrudService<TModel>`) can be subclassed like services.

### Unique values
- `[Unique(Within = nameof(BuildingId))]`: unique among rows with the same value of another page property (unit
  numbers per building), still per tenant. Message "{0} '{1}' is already used in this {2}." (Arabic included). The
  remote check takes the other value from the query (`GET {page}/unique/number?value=101&buildingId=7`). New
  `ICrudService.IsUniqueAsync` overload with the other values (default method, so other implementations keep
  compiling) and a virtual `CrudService.ExistsWithValueAsync` overload with the scope. Startup check and analyzer
  (CRUD003): `Within` must name another page property mapped to an entity column.

### Compile-time checks
- CRUD003 on a sortable `[Computed]` column now says "computed columns can't be sorted; remove Sortable", with a
  quick fix that removes it. Before, it asked for a matching entity property.

### Fixed
- Row rules that read through a navigation (`ICrudRowRule<Note>` returning `n => n.Folder.CreatedBy == id`) no longer
  fail creates and updates with a NullReferenceException (500). Navigations aren't loaded on the row being written, so
  such a rule is now checked in the database after the save, inside the save's transaction (rolled back with a 403
  when the row is outside it). Rules on the row's own columns are still checked before the save.
- Messages from page rules (`e.AddError`, `e.Cancel`) are translated, as the localization guide already said: the
  text is the key, as for every other text. They were passed through as written, so an Arabic request got English rule
  messages. Messages a rule already translated itself pass through unchanged.
- Arabic (Saudi) requests get the Umm al-Qura (Hijri) calendar on Linux, macOS and containers too. ICU defaults
  `ar-SA` to Gregorian, so the schema reported `gregorian` there; `CrudText.UsesUmAlQura` (virtual) now checks the region.

### New public members
- `ParentAttribute.InheritRowRules` (default true); virtual `PageRegistry.FindParentNavigation` and
  `MissingParentNavigation`, `CrudAccess.HasOwnRowRules`, `InheritedParent` and `ParentRowFilterAsync`.
- `CrudService`: virtual `RowScopeNeedsStore`, `EnsureInRowScopeInStoreAsync`, `ReadsThroughNavigation`,
  `OutsideRowScope`, and a `CommitAsync` overload with `inTransaction` (used only by writes that check row rules in
  the store; everything else still goes through the original `CommitAsync`).

## 0.2.0 (2026-12-05)

The first normal (non-prerelease) release: it shows up in NuGet searches without "include prerelease". As a 0.x
version, public APIs may still change before 1.0; breaking changes are checked against the previous release.

Fixes and options from the first real app built on Attritect.

### Security
- `[CrudPage(ApiReadOnly = true)]`, `o.MakeApiReadOnly(ids)`: the HTTP API only reads a page, for everyone including
  the host role (403, and the schema reports no writes); code still writes it.
- `o.AddPermissionPages(apiReadOnly: true)`: nobody can assign themselves a role through the API.
- `o.EnforcePermissionsInService` (default off): `ICrudService` checks page permissions for code that calls it.
- Database permissions stay current in long-lived scopes (Blazor circuits): reloaded after role-page changes
  (`CrudPermissionChanges.Notify()` for code that writes the role tables) and at most every `MaxCacheAge` (1 minute).

### Transactions
- After-commit handlers of engine saves inside the app's own EF Core transaction wait for its commit, and never run
  on rollback (also for a `CrudUnitOfWork` inside it). Handlers can save through the context.
- EF Core's retrying execution strategy (`EnableRetryOnFailure`) works: single operations run through it and are
  repeated whole after a transient failure, without duplicates.

### Fixes
- Global unique checks (`[Unique(PerTenant = false)]`) see rows the app's own query filters hide; soft-deleted rows
  still free their values.
- `ApplyCrudConventions` no longer breaks ASP.NET Identity (schema version 2: "IdentityPasskeyData requires a primary
  key"): it changes only what it needs, without promoting types EF found by convention.

### Languages
- Built-in translations of the engine's own texts (`BuiltInTexts`), Arabic first; the app's resources still win.
- Validation messages come from the engine's translatable templates with the field's translated label. English
  wording changes: "The Name field is required." is now "Name is required.".
- Arabic-aware search: `[Search(Normalization = TextNormalization.Arabic)]` or `o.TextNormalization` (alef forms,
  ة/ه, ى/ي, diacritics and tatweel), in SQL, for searches and lookups.
- Arabic-Indic and Persian digits, the Arabic decimal and thousands signs, and the Arabic comma in filters and ids.
- The value parser's messages are translated.

### Docs
- Translation key format, pages the API only reads, the host role's reach, code that calls the service, which classes
  read which options, your own transactions, retries, and what behaviors wrap.

### New public members
- `CrudPermissions.RolesPage`, `RolePermissionsPage`, `UserRolesPage`; `PageMetadata.ApiReadOnly`;
  `CrudEngineOptions.ApiReadOnlyPages`, `MakeApiReadOnly`, `EnforcePermissionsInService`;
  `ICrudWriteStore.QueryPastAppFilters`, `DeferUntilOuterCommit`, `ExecuteResilientAsync` (with defaults, so other stores
  keep compiling); `CrudTransactionInterceptor`; `CrudPermissionChanges`, `CrudPermissionPagesChangedHandler`,
  `DatabasePermissionOptions.MaxCacheAge`.

## 0.1.0-preview.1 (2026-12-01)

First preview.

### Pages and queries
- `[CrudPage]` models with `[Grid]`, `[Field]`, `[Search]` (11 operators), `[Filter]`, `[Unique]`, `[Computed]`,
  `[SafeText]`, flattened navigation properties, read models (`ReadEntity`).
- Every query is translated to SQL with parameters; nothing is evaluated in memory.
- Text case follows the database, or per field / app-wide.

### Relations
- `[Lookup]` foreign keys with a lookup endpoint and tenant-safe validation; `ICrudLookups` for server-side lists.
- `[Parent]` master-detail pages; `[RowAction]` custom actions.
- Enum properties list their choices (value + label from `[Display(Name)]` or the member name, translated) on
  form fields, search filters and grid columns of the schema.
- Non-nullable numbers, enums and dates are `required` in the schema; a page model's initial values are the
  fields' `default`.

### Rules
- `CrudUnitOfWork`: several saves in one transaction, after-commit handlers held until the commit, nothing kept
  without it. `ICrudService.FindKeyAsync(field, value)` finds a row by a unique value. A failed save no longer
  leaves its changes pending in EF.
- `CrudPageEvents<TModel>`, `ICrudEventHandler<T>` (page, cross-page, custom and domain events), after-commit or
  in-transaction; `ICrudBehavior<TModel>` around every operation.
- Every engine class non-sealed and every member virtual: override one step.

### HTTP API
- A create or update body with a value of the wrong type (or no body) is a 400 naming the field, not a 500.

### Security and tenancy
- Claims permissions (`crud:{page}:{action}`), deny by default, host role; purge needs its exact claim.
- New package `Permissions`: roles, role permissions and user roles (per tenant or everywhere) in the app's database,
  with pages to manage them (host-only changes under multi-tenancy) and a check that combines them with claims;
  `GET pages/permissions` lists everything there is to grant.
- Multi-tenancy with tenant, shared and shared-plus-tenant-rows pages, tenant switching, engine-enforced isolation.
- Tenant databases (dedicated and shared together), read replicas.

### Delete and audit fields
- `DeleteMode` Auto/Hard/Soft; soft delete hides rows everywhere, blocks deleting referenced rows, frees unique
  values; restore (same key) and purge; `CreateWithKeyAsync` (also on SQL Server identity columns: the EF store
  switches `IDENTITY_INSERT` on for that save).
- New package `Contracts`: `ISoftDelete`, `ICreationAudited`, `IModificationAudited`, `IDeletionAudited`,
  `IFullAudited`; your own interfaces via `MapAuditFields`; EF interceptor fills created/modified/deleted at and by;
  `ApplyCrudConventions` adds the `"SoftDelete"` named filter and filtered unique indexes.

### Field and row access
- `[Restricted("name")]` fields: hidden, read-only or editable by claims `crud:{page}:{name}:view/edit`.
- Row rules: `[OwnRows]`, `[ScopeBy(property, claim)]`, `ICrudRowRule<TEntity>`; skipped by `crud:{page}:all`.
- Named rights (restricted fields, all rows, purge) are never granted by wildcards.

### Localization
- Translated titles, labels and messages through `IStringLocalizer`; schema culture, direction and calendar
  (Hijri Umm al-Qura); UTC audit times.

### Domain and performance
- `ICrudDomainAdapter<TModel, TEntity>`: rich entities write themselves (factory on create, behavior methods on update,
  a hook before delete); works in Strict mode; domain events dispatched, also on delete.
- Generated field writers: saving uses direct assignments instead of reflection where the generator could write one.

### Tooling
- Analyzers CRUD001–CRUD017 (pages, soft delete, field and row access) with quick fixes for eight of them, and a source generator (page catalog, `CrudPages.*` names), inside `Abstractions`.
