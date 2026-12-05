using System.Globalization;
using Attritect.Abstractions;
using Attritect.Core.Metadata;
using Attritect.Core.Schema;
using Attritect.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.AspNetCore;

/// <summary>Dependencies of <see cref="CrudController{TModel}"/>, bundled so subclass constructors stay stable.</summary>
/// <typeparam name="TModel">Page model.</typeparam>
public class CrudControllerContext<TModel>(
    ICrudService<TModel> service,
    PageRegistry registry,
    ICrudPermissionProvider permissions,
    PageSchemaBuilder schemaBuilder,
    ICrudLookups lookups)
    where TModel : class
{
    /// <summary>All pages.</summary>
    public virtual PageRegistry Registry { get; } = registry;

    /// <summary>Lookup options (for preloaded dropdowns).</summary>
    public virtual ICrudLookups Lookups { get; } = lookups;

    /// <summary>The page's service.</summary>
    public virtual ICrudService<TModel> Service { get; } = service;

    /// <summary>The page.</summary>
    public virtual PageMetadata Page { get; } = (registry ?? throw new ArgumentNullException(nameof(registry))).GetByModel(typeof(TModel));

    /// <summary>Permission checks.</summary>
    public virtual ICrudPermissionProvider Permissions { get; } = permissions;

    /// <summary>Schema building.</summary>
    public virtual PageSchemaBuilder SchemaBuilder { get; } = schemaBuilder;
}

/// <summary>
/// The HTTP API of one page. The engine adds one automatically for every page; define a subclass only to
/// change behavior, and override just the actions or steps you need. Every member is virtual.
/// Routes: <c>{prefix}/{page}</c>, set by the engine's route convention.
/// </summary>
/// <typeparam name="TModel">Page model.</typeparam>
public class CrudController<TModel>(CrudControllerContext<TModel> context) : ControllerBase
    where TModel : class
{
    /// <summary>Dependencies.</summary>
    protected virtual CrudControllerContext<TModel> Context { get; } = context ?? throw new ArgumentNullException(nameof(context));

    /// <summary>The page.</summary>
    protected virtual PageMetadata PageMetadata => Context.Page;

    /// <summary>Lists rows: <c>?page=&amp;size=&amp;sort=name:asc,id:desc&amp;f.name=...</c>.</summary>
    [HttpGet("")]
    public virtual async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.View, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        var result = await Context.Service.ListAsync(ReadPageQuery(), cancellationToken).ConfigureAwait(false);
        return ToActionResult(result);
    }

    /// <summary>Gets one row.</summary>
    [HttpGet("{id}")]
    public virtual async Task<IActionResult> Get(string id, CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.View, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        var model = await Context.Service.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return ToActionResult(model);
    }

    /// <summary>Creates a row (201 with Location).</summary>
    [HttpPost("")]
    public virtual async Task<IActionResult> Create([FromBody] TModel model, CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.Create, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        EnsureValidBody(model);
        var created = await Context.Service.CreateAsync(model, cancellationToken).ConfigureAwait(false);
        return ToCreatedResult(created);
    }

    /// <summary>Updates a row.</summary>
    [HttpPut("{id}")]
    public virtual async Task<IActionResult> Update(string id, [FromBody] TModel model, CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.Update, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        EnsureValidBody(model);
        var updated = await Context.Service.UpdateAsync(id, model, cancellationToken).ConfigureAwait(false);
        return ToActionResult(updated);
    }

    /// <summary>
    /// Stops a request whose JSON body doesn't fit the page model (a value of the wrong type, such as <c>""</c> or
    /// <c>null</c> for a number or enum, or no body) with a 400 naming each field, instead of failing later.
    /// </summary>
    protected virtual void EnsureValidBody(TModel? model)
    {
        // Only JSON binding errors ("$.field"): rules such as [Required] are the engine's validation, with its messages.
        var binding = ModelState.Where(e => e.Value is { Errors.Count: > 0 } && e.Key.StartsWith('$')).ToList();
        if (model is not null && binding.Count == 0) return;
        var text = HttpContext?.RequestServices.GetService(typeof(Attritect.Core.Localization.CrudText)) as Attritect.Core.Localization.CrudText;
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, _) in binding)
        {
            if (!key.StartsWith("$.", StringComparison.Ordinal)) continue;
            var field = key[2..];
            errors[field] = [text?.Format("'{0}' has a value of the wrong type.", field) ?? $"'{field}' has a value of the wrong type."];
        }

        if (errors.Count == 0)
            errors["body"] = [text?.Translate("The request needs a JSON object with the page's fields.") ?? "The request needs a JSON object with the page's fields."];
        throw new CrudValidationException(errors);
    }

    /// <summary>Deletes a row (204).</summary>
    [HttpDelete("{id}")]
    public virtual async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.Delete, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        await Context.Service.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        return NoContent();
    }

    /// <summary>Soft-deleted rows (soft-delete pages), with the list's filters, sort and paging. Needs Restore or Purge.</summary>
    [HttpGet("deleted")]
    public virtual async Task<IActionResult> ListDeleted(CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(CrudAction.Restore, cancellationToken).ConfigureAwait(false)
            && !await IsAllowedAsync(CrudAction.Purge, cancellationToken).ConfigureAwait(false))
            return ToDeniedResult();
        return ToActionResult(await Context.Service.ListDeletedAsync(ReadPageQuery(), cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Restores a soft-deleted row (200, the row). Needs Restore.</summary>
    [HttpPost("deleted/{id}/restore")]
    public virtual async Task<IActionResult> Restore(string id, CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.Restore, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        return ToActionResult(await Context.Service.RestoreAsync(id, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Permanently deletes a soft-deleted row (204). Needs Purge.</summary>
    [HttpDelete("deleted/{id}")]
    public virtual async Task<IActionResult> Purge(string id, CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.Purge, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        await Context.Service.PurgeAsync(id, cancellationToken).ConfigureAwait(false);
        return NoContent();
    }

    /// <summary>The page schema for the current caller.</summary>
    [HttpGet("schema")]
    public virtual async Task<IActionResult> Schema(CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.View, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        var permissions = await GetPermissionsAsync(cancellationToken).ConfigureAwait(false);
        var access = await HttpContext.RequestServices.GetRequiredService<Attritect.Core.Security.CrudAccess>()
            .FieldsAsync(PageMetadata, cancellationToken).ConfigureAwait(false);
        var schema = Context.SchemaBuilder.Build(PageMetadata, permissions, access);
        return ToActionResult(await PreloadLookupsAsync(schema, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Fills the options of <c>[Lookup(Preload = true)]</c> fields, when the caller may view the lookup page
    /// (otherwise the field keeps pointing at the lookup endpoint, which checks permissions itself).
    /// </summary>
    protected virtual async Task<PageSchema> PreloadLookupsAsync(PageSchema schema, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var fields = new List<FieldSchema>(schema.Fields.Count);
        foreach (var field in schema.Fields)
        {
            var preload = PageMetadata.Find(field.Name)?.Lookup?.Preload == true
                          && field.Lookup is { } lookup
                          && Context.Registry.FindById(lookup.Page) is { } target
                          && await Context.Permissions.IsAllowedAsync(target.Permission, CrudAction.View, cancellationToken).ConfigureAwait(false);

            fields.Add(preload
                ? field with { Lookup = field.Lookup! with { Options = await Context.Lookups.GetAsync(field.Lookup.Page, cancellationToken: cancellationToken).ConfigureAwait(false) } }
                : field);
        }

        return schema with { Fields = fields };
    }

    /// <summary>
    /// Options for dropdowns/autocomplete on other pages: <c>?q=text&amp;take=20</c>, or <c>?ids=1&amp;ids=2</c>
    /// to label existing values. Only rows the caller may see.
    /// </summary>
    [HttpGet("lookup")]
    public virtual async Task<IActionResult> Lookup([FromQuery] string? q, [FromQuery] string[]? ids, [FromQuery] int? take, CancellationToken cancellationToken)
    {
        if (await AuthorizeAsync(CrudAction.View, cancellationToken).ConfigureAwait(false) is { } denied) return denied;
        var items = await Context.Service.LookupAsync(q, ids, take ?? 20, cancellationToken).ConfigureAwait(false);
        return ToActionResult(items);
    }

    /// <summary>Remote unique check for forms: <c>true</c> when the value is free.</summary>
    [HttpGet("unique/{field}")]
    public virtual async Task<IActionResult> Unique(string field, [FromQuery] string? value, [FromQuery] string? id, CancellationToken cancellationToken)
    {
        var allowed = await IsAllowedAsync(CrudAction.Create, cancellationToken).ConfigureAwait(false)
                      || await IsAllowedAsync(CrudAction.Update, cancellationToken).ConfigureAwait(false);
        if (!allowed) return ToDeniedResult();

        // Other query values carry the scope of a [Unique(Within = ...)] field, e.g. ?value=12&buildingId=3.
        var others = Request.Query.Where(q => q.Key is not "value" and not "id")
            .ToDictionary(q => q.Key, q => (string?)q.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        var unique = await Context.Service.IsUniqueAsync(field, value, string.IsNullOrEmpty(id) ? null : id, others, cancellationToken)
            .ConfigureAwait(false);
        return ToActionResult(unique);
    }

    // ---------------------------------------------------------------- steps

    /// <summary>Returns null when allowed, otherwise the result to send.</summary>
    protected virtual async Task<IActionResult?> AuthorizeAsync(CrudAction action, CancellationToken cancellationToken)
    {
        if (IsReadOnlyOverApi(action)) return ToReadOnlyResult();   // before any permission check: the host included
        return await IsAllowedAsync(action, cancellationToken).ConfigureAwait(false) ? null : ToDeniedResult();
    }

    /// <summary>True for a write on a page the HTTP API only reads (<see cref="PageMetadata.ApiReadOnly"/>).</summary>
    protected virtual bool IsReadOnlyOverApi(CrudAction action) => PageMetadata.ApiReadOnly && action != CrudAction.View;

    /// <summary>The 403 response for a write on a page the HTTP API only reads.</summary>
    protected virtual IActionResult ToReadOnlyResult() =>
        Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden", detail: Text("'{0}' is read-only over the API.", PageMetadata.Id));

    /// <summary>Translates (and formats) a message for the request's language.</summary>
    protected virtual string Text(string template, params object?[] args) =>
        HttpContext?.RequestServices.GetService(typeof(Attritect.Core.Localization.CrudText)) is Attritect.Core.Localization.CrudText text
            ? text.Format(template, args)
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, template, args);

    /// <summary>401 for anonymous callers (they should sign in), 403 for signed-in callers without the permission.</summary>
    protected virtual IActionResult ToDeniedResult() =>
        User.Identity?.IsAuthenticated == true ? ToForbiddenResult() : ToUnauthorizedResult();

    /// <summary>The 401 response.</summary>
    protected virtual IActionResult ToUnauthorizedResult() =>
        Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized", detail: Text("Sign in to use this page."));

    /// <summary>Asks the permission provider.</summary>
    protected virtual ValueTask<bool> IsAllowedAsync(CrudAction action, CancellationToken cancellationToken) =>
        Context.Permissions.IsAllowedAsync(PageMetadata.Permission, action, cancellationToken);

    /// <summary>The caller's permissions for this page (for the schema).</summary>
    protected virtual async Task<PermissionsSchema> GetPermissionsAsync(CancellationToken cancellationToken) => new(
        await IsAllowedAsync(CrudAction.View, cancellationToken).ConfigureAwait(false),
        !IsReadOnlyOverApi(CrudAction.Create) && await IsAllowedAsync(CrudAction.Create, cancellationToken).ConfigureAwait(false),
        !IsReadOnlyOverApi(CrudAction.Update) && await IsAllowedAsync(CrudAction.Update, cancellationToken).ConfigureAwait(false),
        !IsReadOnlyOverApi(CrudAction.Delete) && await IsAllowedAsync(CrudAction.Delete, cancellationToken).ConfigureAwait(false))
    {
        Restore = PageMetadata.IsSoftDelete && !IsReadOnlyOverApi(CrudAction.Restore) && await IsAllowedAsync(CrudAction.Restore, cancellationToken).ConfigureAwait(false),
        Purge = PageMetadata.IsSoftDelete && !IsReadOnlyOverApi(CrudAction.Purge) && await IsAllowedAsync(CrudAction.Purge, cancellationToken).ConfigureAwait(false),
    };

    /// <summary>Reads paging, sorting (<c>sort=name:asc,id:desc</c>) and <c>f.*</c> filters from the query string.</summary>
    protected virtual PageQuery ReadPageQuery()
    {
        var query = Request.Query;
        var filters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in query)
        {
            if (key.StartsWith("f.", StringComparison.OrdinalIgnoreCase) && key.Length > 2)
                filters[key[2..]] = value.ToString();
        }

        var sort = query["sort"].ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s =>
            {
                var parts = s.Split(':', StringSplitOptions.TrimEntries);
                return new SortSpec(parts[0], parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase));
            })
            .ToList();

        return new PageQuery
        {
            Page = ReadInt("page"),
            Size = ReadInt("size"),
            Sort = sort,
            Filters = filters,
        };
    }

    /// <summary>Reads an optional integer query parameter, or throws a validation error.</summary>
    protected virtual int? ReadInt(string name)
    {
        var text = Request.Query[name].ToString();
        if (string.IsNullOrEmpty(text)) return null;
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? n
            : throw new CrudValidationException(name, $"'{text}' isn't a whole number.");
    }

    /// <summary>Wraps a successful result (200). Override for a response envelope.</summary>
    protected virtual IActionResult ToActionResult(object? result) => Ok(result);

    /// <summary>The 201 response for a created row.</summary>
    protected virtual IActionResult ToCreatedResult(TModel created)
    {
        var key = PageMetadata.Key.Property.GetValue(created);
        var location = $"{Request.Path.Value?.TrimEnd('/')}/{Uri.EscapeDataString(Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty)}";
        return Created(location, created);
    }

    /// <summary>The 403 response.</summary>
    protected virtual IActionResult ToForbiddenResult() =>
        Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden", detail: $"You may not perform this action on '{PageMetadata.Id}'.");
}
