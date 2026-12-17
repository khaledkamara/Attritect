# Attritect for PHP: rules for AI assistants

Read this when the code you're changing is a PHP project whose `composer.json` requires `khaledkamara/attritect`
(see `AGENTS.md` at the repository root). This project is built on **Attritect.PHP**, an attribute-driven CRUD engine
for PHP 8.2+ (a port of Attritect for .NET). It has everything a typical feature needs: you don't need to open the
files in `vendor/khaledkamara/attritect`. The `.claude/skills/attritect-*` skills are for .NET: don't use them here.

## How it works (30 seconds)

A **page** is one class with `#[CrudPage]`. Its attributes describe the list (`#[Grid]`), the filters (`#[Search]`),
the writable fields (`#[Field]`) and the validation (`#[Required]`, `#[SafeText]`, `#[Unique]`, ...). From those
classes the engine serves the whole API at `/api/crud/{page}`: list with filters, sort and paging, get, create,
update, delete, schema and lookups. On every operation it enforces permissions (deny by default), the tenant, lookups
and validation, and answers 400 / 403 / 404 / 409 itself.

The page model is also what is stored: the engine derives the table from it (table `Product` for `ProductModel`),
adding the tenant and audit columns itself. Write a separate entity class (`entity:`) only when the table must hold
columns the screen doesn't show. With `PdoStore::sqlite(...)` the engine creates the SQLite tables: no migrations, no
SQL.

## Rules

**Do**

- One `#[CrudPage]` model class (`src/Page/`) per screen, one class per file. No entity class.
  Business rules go in a `CrudPageEvents` subclass (`src/Events/`).
- Type every property and give it a default: `public string $name = '';`, `public ?int $limit = null;`.
  Types: `string`, `int`, `float`, `bool`, `DateTimeImmutable`, or a backed enum; `?` for optional.
- Use a **backed enum** for a fixed set of values (`enum Access: string { case Free = 'Free'; ... }`). The API takes
  and returns the value, and anything else is a 400 on that field.
- Mark every writable property with `#[Field]`. Only `#[Field]` properties are ever written from a request.
- Keep the template's `public/index.php` and sign-in. Change only the entities, pages, events and the registration
  in `src/App.php`.
- Run `composer test` once when the change is written, and again only to confirm a fix.

**Don't** (the engine already does it, and tested)

- Don't write routing, request parsing, list/filter/sort/paging code, SQL, a repository or a service for CRUD.
- Don't add tenant filters, tenant stamping or permission checks to pages or events. An `id` or `tenantId` in a
  request body is already ignored; don't strip it yourself.
- Don't check that a lookup id exists or belongs to the tenant: the engine answers 400 on that field.
- Don't check "is it still used" before a delete: the engine answers 409 when lookups point to the row.
- Don't put `#[Field]` on the key or the tenant property (CRUD022).

## Page model reference

```php
// src/Page/Kind.php
enum Kind: string
{
    case Physical = 'Physical';
    case Digital = 'Digital';
}

// src/Page/ProductModel.php: the screen and the stored row (table "Product", plus tenantId and the audit columns)
use Attritect\Attributes\{CrudPage, EmptyWhen, Field, Grid, Lookup, Range, Required, RequiredWhen, SafeText, Search,
    SetOnCreate, Unique};

#[CrudPage('products', title: 'Products', defaultSort: 'name')]
class ProductModel
{
    public int $id = 0;                     // the key: "id", or mark one property #[Key]
    public ?int $tenantId = null;           // optional: shows the tenant in responses; set by the engine; never #[Field]

    #[Grid(sortable: true), Search('contains'), Field, Required, SafeText(200), Unique]
    public string $name = '';

    #[Grid, Search, Field(label: 'Brand'), Required, Lookup(BrandModel::class)]
    public int $brandId = 0;

    #[Grid, Search, Field]
    public Kind $kind = Kind::Physical;

    // optional (rules skip null), but required for a physical product and not allowed for a digital one
    #[Grid, Field, Range(0.01, 1000), RequiredWhen('kind', Kind::Physical), EmptyWhen('kind', Kind::Digital)]
    public ?float $weightKg = null;

    // every new product starts as Draft, whatever the request says; editable on update
    #[Grid, Search, Field, SetOnCreate(State::Draft)]
    public State $state = State::Draft;

    #[Grid, Field, Range(0, 10000)]
    public int $reorderLevel = 5;           // the default is the value for new rows
}
```

| Attribute | Meaning |
|---|---|
| `#[CrudPage(id, title:, defaultSort:, tenancy:, delete:, entity:, table:)]` | A page at `/api/crud/{id}`. `tenancy`: `'auto'` (tenant rows when `multiTenancy: true`), `'tenant'`, `'shared'`, `'sharedWithTenantRows'`. `delete: 'soft'` keeps deleted rows. `entity:` only for a stored class that differs from the model |
| `#[Grid(sortable: true)]` | Returned in lists; `sortable` allows `sort=field:asc` |
| `#[Search(op)]` | Allows `f.{field}=value`. `'contains'`, `'startsWith'` (text), `'eq'` (the default), `'between'` (`f.x.from`, `f.x.to`), `'in'` |
| `#[Field(label:)]` | Writable on create and update |
| `#[Required]`, `#[MaxLength(n)]`, `#[MinLength(n)]`, `#[Range(min, max)]`, `#[Pattern('/regex/', 'message')]`, `#[Email]` | Validation; all errors, wrong-type values included, come back together as one 400 keyed by field. Each takes an optional `message:` |
| `#[SafeText(n)]` | Max length n and no `<` or `>`, for free text |
| `#[Unique]` | Unique within the tenant (`Unique(perTenant: false)`: across all tenants) |
| `#[Unique(within: 'courseId', when: ['status', 'Pending', 'Active'], message:)]` | Unique per value of another property, counting and checking only rows whose `status` is one of the values (one open enrollment per email per course) |
| `#[RequiredWhen('access', 'Paid')]`, `#[EmptyWhen('access', ['Free', 'Trial'])]` | Required, or must be empty, while another property has one of the values. Prefer them to an event |
| `#[SetOnCreate(value)]` | New rows get the value whatever the request sends (status Draft). With `#[Field]` it's editable on update |
| `#[Lookup(OtherModel::class)]` | A foreign key to another page; checked inside the tenant |
| `#[ServerSet]` | Returned but never written from a request (no `#[Field]`); set it in an event |
| `#[Restricted(name)]`, `#[OwnRows]`, `#[ScopeBy(prop, claim)]`, `#[RowAction(id)]` | Field permissions, own rows only, row scope by claim, row buttons |

Several attributes go in one `#[...]`, separated by commas. Text filters ignore case when `src/App.php` sets
`caseInsensitiveText: true` (it does in the template). A master-detail child is a page with a `#[Lookup]` to the
parent and `#[Search]` on it: the parent's children are `GET /api/crud/{child}?f.parentId=5`. A required `int`
lookup sent as `null` answers "is required"; left out or `0` answers "isn't a valid choice". Both are a 400 on it.

## Business rules: page events

```php
use Attritect\Events\{Creating, CrudPageEvents, Validating};
use Attritect\Predicate;
use Attritect\Store\CrudStore;

class ProductEvents extends CrudPageEvents
{
    public function __construct(private readonly CrudStore $store)
    {
    }

    // Runs on create and update, after the attribute checks. $e->isNew() tells which; $e->id is the row's id on update.
    // Use attributes first (RequiredWhen, EmptyWhen, SetOnCreate, Unique(within:, when:)); events are for the rest.
    public function onValidating(Validating $e): void
    {
        /** @var ProductModel $m */
        $m = $e->model;
        // A rule that reads another page: $e->id is already inside the caller's tenant, so its children are too.
        if (!$e->isNew() && $m->state === State::Listed && $this->store->count('Review', Predicate::eq('productId', $e->id)) === 0) {
            $e->addError('state', "A product can't be listed until it has a review.");
        }
    }
}

class ReviewEvents extends CrudPageEvents
{
    public function __construct(private readonly CrudStore $store)
    {
    }

    // A value the server decides from another row: onCreating runs after the lookup check, so productId is a row of
    // the caller's tenant. (A fixed value needs no event: #[SetOnCreate].)
    public function onCreating(Creating $e): void
    {
        [$product] = $this->store->find('Product', Predicate::eq('id', $e->model->productId), take: 1) + [null];
        $e->model->state = $product !== null && $product['kind'] === Kind::Digital ? ReviewState::Open : ReviewState::Pending;
    }
}

#[CrudPage('reviews', title: 'Reviews')]
class ReviewModel
{
    public int $id = 0;
    public ?int $tenantId = null;
    #[Grid, Search, Field, Required, Lookup(ProductModel::class)]
    public int $productId = 0;
    // one open review per email per product: no event needed
    #[Grid, Search, Field, Required, Email,
      Unique(within: 'productId', when: ['state', 'Open', 'Pending'], message: 'This email already has an open review.')]
    public string $email = '';
    #[Grid, Search, Field]
    public ReviewState $state = ReviewState::Pending;
}
```

- `$e->addError(field, message)` in any "before" event (`onValidating`, `onCreating`, `onUpdating`, `onDeleting`)
  makes a 400 keyed by that field. `$e->cancel(reason)` stops the operation: 403 on reads, 409 on writes.
- `$e->model` is the page model after the request's `#[Field]` values were applied, with real types (enums are enum
  cases, not strings). Changes to it in `onCreating` / `onUpdating` are saved. `Updating` also has `$e->original`.
- `$this->store` reads tables by **model short name without "Model"** (`'Review'`) and property names; rows are arrays
  with typed values (enum cases, `DateTimeImmutable`). It does **not** filter by tenant: start from an id the
  engine has already checked (`$e->id`, a `#[Lookup]` value in `onCreating` / `onUpdating`).
  `find(table, where, orderBy: [], skip: 0, take: null)`, `count(table, where)`.
  `Predicate::compare(field, op, value, ignoreCase: false)` ops: `eq ne gt gte lt lte contains startsWith in isNull`;
  `Predicate::eq(field, value)`, `Predicate::in(field, [..])`, `Predicate::and(...)`, `Predicate::or(...)` (null
  items are skipped).
- Register events in `src/App.php`:

```php
$engine = (new CrudEngine($store, new CrudEngineOptions(multiTenancy: true, caseInsensitiveText: true)))
    ->addPages(BrandModel::class, ProductModel::class, ReviewModel::class)
    ->addEvents(ProductModel::class, new ProductEvents($store))
    ->addEvents(ReviewModel::class, new ReviewEvents($store))
    ->verify();                                  // checks every page at startup (CRUDxxx errors below)
```

## Tests

Test the rules through a session: it runs the same pipeline as the HTTP API (permissions, tenant, validation,
events) and is faster to write. Use a fresh in-memory SQLite database per test. Keep one small HTTP test for the
sign-in headers if you want one (`CrudHttp::handle($session, 'GET', '/products', CrudHttp::parseQuery('f.name=x'))`
returns `[status, body]`).

```php
use App\App;
use Attritect\{CrudNotFoundException, CrudValidationException};
use Attritect\Security\{CrudUser, TenantContext};
use Attritect\Store\PdoStore;
use PHPUnit\Framework\TestCase;

final class ProductTest extends TestCase
{
    private \Attritect\CrudEngine $engine;

    protected function setUp(): void
    {
        $this->engine = App::engine(PdoStore::sqlite(':memory:'));
    }

    private function as(int $tenant, array $permissions = ['crud:*']): \Attritect\CrudSession
    {
        $user = new CrudUser("u{$tenant}", [], ['permission' => $permissions, 'tenant' => [(string) $tenant]]);
        return $this->engine->session($user, TenantContext::resolve($user, null));
    }

    public function testADigitalProductCantHaveAWeight(): void
    {
        $a = $this->as(1);
        $brand = $a->page('brands')->create(['name' => 'Acme']);
        try {
            $a->page('products')->create(['name' => 'E-book', 'brandId' => $brand->id, 'kind' => 'Digital', 'weightKg' => 1]);
            $this->fail('expected a validation error');
        } catch (CrudValidationException $e) {
            $this->assertArrayHasKey('weightKg', $e->errors);
        }
    }

    public function testAnotherTenantCantReadTheRow(): void
    {
        $brand = $this->as(1)->page('brands')->create(['name' => 'Acme']);
        $this->expectException(CrudNotFoundException::class);
        $this->as(2)->page('brands')->get($brand->id);
    }
}
```

Service methods (`$session->page('id')` or `->page(Model::class)`): `list(['filters' => ['name' => 'x'], 'sort' =>
'name:desc', 'page' => 1, 'size' => 20])` returns `->items`, `->total`; `get($id)`, `create($body)`,
`update($id, $body)`, `delete($id)`. Errors: `CrudValidationException` (400, `->errors` by field),
`CrudForbiddenException` (403), `CrudNotFoundException` (404), `CrudConflictException` (409).

## When verify() stops with CRUDxxx

| Code | Usual fix |
|---|---|
| CRUD001 | `entity:` must be a class; or leave it out |
| CRUD002 | Give the model one key: `id`, or one `#[Key]` |
| CRUD003 | The property isn't on the entity: fix the name |
| CRUD004 | `contains` / `startsWith` work on text only: use `eq`, `between` or `in` |
| CRUD006 | `defaultSort` names a property that isn't on the page |
| CRUD008 | `#[Lookup]` points to a class that isn't a registered page: add it to `addPages` |
| CRUD018 | `#[ServerSet]` goes without `#[Field]` |
| CRUD020 | Give the entity property a type |
| CRUD021 | The entity needs `tenantId`, or set `multiTenancy: true` |
| CRUD022 | Remove `#[Field]` from `tenantId` |
| CRUD023 | A lookup's type differs from the target page's key type |
| CRUD024 | Give the property a default value (`= null` for optional ones) |
| CRUD025 | `RequiredWhen` / `EmptyWhen` / `Unique(within:, when:)` names a property that isn't on the page, or a value it can't hold |
| CRUD026 | `SetOnCreate` has a value the property's type can't hold |
