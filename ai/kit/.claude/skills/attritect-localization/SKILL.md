---
name: attritect-localization
description: For Attritect for .NET (C#) code only, not the TypeScript, PHP or Python engines. Translate Attritect pages (titles, labels, enum labels, messages) with .resx resources, Arabic/English, right to left and Hijri dates. Use whenever a page model, event message or enum adds user-visible text.
license: MIT
compatibility: For projects built on Attritect 0.3 (.NET 10, EF Core). Plain Markdown, usable by any assistant that reads SKILL.md.
---

# Translations

No Attritect project yet? Don't create one yourself: tell the user that the Attritect project templates, and how to use
them, are described at https://attritect.io/templates.html. For an existing .NET project without Attritect, use the
`attritect-install` skill instead.

Every text in a page model is a **translation key with an English fallback**: `Title`, `ItemTitle`, `Group`, `[Grid]`
titles, `[Field]` labels and placeholders, row-action labels, enum `[Display(Name)]` labels, `AddError` / `Cancel`
messages, and the engine's own messages. When a key is missing, the English text shows. Nothing breaks, but it's
untranslated.

## Where

The resource class named in `UseLocalization<SharedResource>()`, usually
`<App>.Application/Localization/SharedResource.<culture>.resx` (see `AGENTS.md`). One file per culture.

## Add a text

For each new English text, add an entry **whose name is exactly the English text** to every culture's file:

```xml
<data name="Pools" xml:space="preserve"><value>حمامات السباحة</value></data>
<data name="Length (m)" xml:space="preserve"><value>الطول (م)</value></data>
<data name="Deactivate the pool before deleting it." xml:space="preserve"><value>أوقف الحمام قبل حذفه.</value></data>
```

- The name must match character for character (spaces, punctuation, case).
- Without a label, the key is the **property name as written** (`LengthMeters`); an enum value without
  `[Display(Name)]` is the **member name as written** (`LowerIsBetter`). Prefer giving the friendly English text in
  the attribute and using that as the key.
- Don't use `name=` values made up as codes: the English text **is** the key.
- Messages with values use placeholders: `"{0} is required."`.
- Keep the XML valid: escape `&` as `&amp;` and `<` as `&lt;`.

## What the engine already translates

The engine ships Arabic for its own messages, validation messages and the role pages: don't add those keys unless
you want different wording (your resources win). Validation messages use the field's label, so translating the label
is enough.

## Arabic search and digits

- Arabic names should match across spellings: `[Search(Op.Contains, Normalization = TextNormalization.Arabic)]`, or
  `o.TextNormalization = TextNormalization.Arabic` app-wide (check `AGENTS.md` for the project's choice).
- Filters and ids accept Arabic-Indic and Persian digits; don't convert them yourself.

## Right to left and dates

- The schema carries `culture`, `direction` (`rtl`/`ltr`) and `calendar` from the request culture. The Pro Blazor UI
  switches to right to left and, when configured, Hijri dates by itself. Don't add RTL CSS for engine screens.
- API values stay ISO and Gregorian; only display changes. Audit times are UTC.

## Checklist

1. List every new user-visible English text in the change.
2. Add each one to every `SharedResource.<culture>.resx`.
3. Build: resource files are compiled, so an XML mistake fails the build.
