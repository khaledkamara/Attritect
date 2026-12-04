# Localization

```csharp
builder.Services.AddLocalization();
builder.Services.AddCrudEngine(o => o
    .AddPagesFrom(asm)
    .UseLocalization<SharedResource>());     // any IStringLocalizer source, e.g. SharedResource.ar.resx

app.UseRequestLocalization(o => o.SetDefaultCulture("en").AddSupportedCultures("en", "ar-SA").AddSupportedUICultures("en", "ar-SA"));
```

- **Texts are keys with a fallback**: titles, labels, placeholders, row-action labels and every engine message
  (`"{0} is required."`, `"{0} '{1}' is already used."`, ...) are looked up in your resources; when a key is missing
  the English text is used. So you translate only what you need.
- **The schema carries the culture**: `culture` (e.g. `ar-SA`), `direction` (`rtl`/`ltr`) and `calendar`, taken
  from the request culture. UIs use them; the pro Blazor UI switches to right-to-left and Hijri dates by itself.
- **Calendar**: `o.DisplayCalendar = DisplayCalendar.FromCulture` (default), `Gregorian` or `UmAlQura` (Hijri).
  Values in the API stay ISO/Gregorian; only display changes.
- **Times**: audit times are UTC (`...Z`); UIs show them in the reader's time zone.

The engine never builds HTML, so nothing it translates can inject markup.

## Which text is the key

Every key is the **English text exactly as the engine shows it**, so the `.resx` entry's name must match it character
for character:

| Text | Key |
|---|---|
| Page title, item title, group | `[CrudPage(Title = ..., ItemTitle = ..., Group = ...)]` as written; without `Title`, the page id |
| Field and column label | the first of `[Field(Label = ...)]`, `[Display(Name = ...)]`, `[Grid(Title = ...)]`, else the **property name as written** (`LengthMeters`, not "Length meters") |
| Search label | `[Search(Label = ...)]`, else the field label above |
| Enum value | `[Display(Name = ...)]` on the member, else the **member name as written** (`LowerIsBetter`) |
| Placeholder, row-action label | as written in the attribute |
| Messages from page events | the text passed to `e.AddError(...)` or `e.Cancel(...)` |
| Engine messages | the English message with `{0}` placeholders, e.g. `{0} is required.` |

To show friendlier English and a translation, give the text once in the attribute (`[Field(Label = "Length (m)")]`,
`[Display(Name = "Lower is better")]`) and use that as the key.

