using Attritect.Abstractions;
using Attritect.Core;
using Attritect.Core.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace Attritect.AspNetCore;

/// <summary>HTTP options, set in <c>AddHttpApi(o =&gt; ...)</c>.</summary>
public class CrudHttpOptions
{
    /// <summary>Route prefix for all pages. Default <c>api/crud</c>.</summary>
    public virtual string RoutePrefix { get; set; } = "api/crud";

    /// <summary>Open generic app-wide controller base (e.g. <c>typeof(AppCrudController&lt;&gt;)</c>), or null.</summary>
    public virtual Type? ControllerBase { get; private set; }

    /// <summary>
    /// Claim type holding permissions. Values: <c>crud:{page}:{view|create|update|delete}</c>, with
    /// wildcards <c>crud:{page}:*</c> and <c>crud:*</c>. Default <c>permission</c>.
    /// </summary>
    public virtual string PermissionClaimType { get; set; } = "permission";

    /// <summary>
    /// Development only: allow every action without checking claims (a warning is logged). Default false,
    /// so the claims-based permission check is on unless you register your own <c>ICrudPermissionProvider</c>.
    /// </summary>
    public virtual bool AllowAllPermissions { get; set; }

    /// <summary>Role of the host (super-admin): all permissions, and may work without a tenant across tenants. Null = no host role.</summary>
    public virtual string? HostRole { get; set; }

    /// <summary>
    /// Permanent deletes of soft-deleted rows need <c>crud:{page}:purge</c> itself (or the host role); wildcards such
    /// as <c>crud:*</c> don't grant it. Default true.
    /// </summary>
    public virtual bool PurgeNeedsExplicitPermission { get; set; } = true;

    /// <summary>Claim type listing the tenants a user belongs to (one claim per tenant). Default <c>tenant_id</c>.</summary>
    public virtual string TenantClaimType { get; set; } = "tenant_id";

    /// <summary>Request header selecting the active tenant when a user belongs to several. Default <c>X-Tenant</c>.</summary>
    public virtual string TenantHeader { get; set; } = "X-Tenant";

    /// <summary>
    /// Split the page menu (<c>GET {RoutePrefix}/pages</c>) by the caller's tenant: a caller with no active tenant (the host)
    /// is offered only pages that don't belong to tenants (<c>Shared</c> and untenanted), while a caller inside a tenant
    /// sees every page their permissions allow. Default false: the host's menu lists every page it may open, as
    /// before, because the host may read tenant pages across tenants. For finer control override
    /// <c>CrudPagesController.IsInMenu</c>.
    /// </summary>
    public virtual bool SplitMenuByTenant { get; set; }

    /// <summary>App exception types mapped to HTTP status codes (e.g. domain rule violations → 409).</summary>
    public virtual IDictionary<Type, int> ExceptionStatusCodes { get; } = new Dictionary<Type, int>();

    /// <summary>
    /// Maps an app exception (e.g. a domain exception) to an HTTP status, with its message as the problem
    /// detail. The Domain never needs to reference engine exception types.
    /// </summary>
    public virtual CrudHttpOptions MapException<TException>(int statusCode) where TException : Exception
    {
        ExceptionStatusCodes[typeof(TException)] = statusCode;
        return this;
    }

    /// <summary>
    /// Uses an app-wide controller base for every page that has no page-specific controller.
    /// Must be an open generic with one type parameter deriving from <see cref="CrudController{TModel}"/>.
    /// </summary>
    public virtual CrudHttpOptions UseControllerBase(Type openGenericControllerType)
    {
        ArgumentNullException.ThrowIfNull(openGenericControllerType);
        if (!openGenericControllerType.IsGenericTypeDefinition || openGenericControllerType.GetGenericArguments().Length != 1
            || CrudControllerTypes.FindModelType(openGenericControllerType.MakeGenericType(typeof(object))) is null)
            throw new ArgumentException(
                $"'{openGenericControllerType.Name}' must be an open generic like AppCrudController<TModel> deriving from CrudController<TModel>.",
                nameof(openGenericControllerType));

        ControllerBase = openGenericControllerType;
        return this;
    }
}

/// <summary>Helpers to recognize page controllers.</summary>
public static class CrudControllerTypes
{
    /// <summary>The <c>TModel</c> of a type deriving from <see cref="CrudController{TModel}"/>, or null.</summary>
    public static Type? FindModelType(Type type)
    {
        for (var t = type; t is not null && t != typeof(object); t = t.BaseType)
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(CrudController<>))
                return t.GetGenericArguments()[0];
        return null;
    }
}

/// <summary>
/// Adds a controller for every page that has none: the app-wide base if configured, else
/// <see cref="CrudController{TModel}"/>. A page-specific subclass found in the app replaces the generated one.
/// </summary>
public class CrudControllerFeatureProvider(PageRegistry registry, CrudHttpOptions options) : IApplicationFeatureProvider<ControllerFeature>
{
    /// <inheritdoc />
    public virtual void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        ArgumentNullException.ThrowIfNull(feature);

        foreach (var page in registry.Pages)
        {
            var existing = feature.Controllers
                .Where(c => !c.IsAbstract && !c.ContainsGenericParameters && CrudControllerTypes.FindModelType(c) == page.ModelType)
                .ToList();

            if (existing.Count > 1)
                throw new InvalidOperationException(
                    $"Page '{page.Id}' has more than one controller: {string.Join(", ", existing.Select(c => c.FullName))}. Keep one.");

            if (existing.Count == 0)
                feature.Controllers.Add(CreateControllerType(page).GetTypeInfo());
        }
    }

    /// <summary>The generated controller type for a page.</summary>
    protected virtual Type CreateControllerType(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (options.ControllerBase ?? typeof(CrudController<>)).MakeGenericType(page.ModelType);
    }
}

/// <summary>Gives every page controller the route <c>{prefix}/{pageId}</c>, its page id as name, and OpenAPI visibility.</summary>
public class CrudRouteConvention(PageRegistry registry, CrudHttpOptions options) : IControllerModelConvention
{
    /// <inheritdoc />
    public virtual void Apply(ControllerModel controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        var prefix = options.RoutePrefix.Trim('/');

        if (controller.ControllerType == typeof(CrudPagesController))
        {
            SetRoute(controller, $"{prefix}/pages");
            return;
        }

        var model = CrudControllerTypes.FindModelType(controller.ControllerType);
        if (model is null || registry.FindByModel(model) is not { } page)
            return;

        controller.ControllerName = page.Id;
        SetRoute(controller, $"{prefix}/{page.Id}");
        controller.ApiExplorer.IsVisible = true;
        controller.ApiExplorer.GroupName ??= null;
    }

    /// <summary>Sets one attribute route on the controller.</summary>
    protected virtual void SetRoute(ControllerModel controller, string template)
    {
        ArgumentNullException.ThrowIfNull(controller);
        controller.Selectors.Clear();
        controller.Selectors.Add(new SelectorModel { AttributeRouteModel = new AttributeRouteModel(new RouteAttribute(template)) });
    }
}

/// <summary>Maps engine exceptions (400 / 403 / 404 / 409) and mapped app exceptions to RFC 9457 problem responses.</summary>
public class CrudExceptionFilter(CrudHttpOptions options) : IExceptionFilter
{
    /// <inheritdoc />
    public virtual void OnException(ExceptionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = context.Exception switch
        {
            CrudValidationException v => ToValidationResult(v),
            CrudForbiddenException f => ToProblem(StatusCodes.Status403Forbidden, "Forbidden", f.Message),
            CrudNotFoundException n => ToProblem(StatusCodes.Status404NotFound, "Not found", n.Message),
            CrudConflictException c => ToProblem(StatusCodes.Status409Conflict, "Conflict", c.Message),
            var other => FindMappedStatus(other) is { } status ? ToProblem(status, ReasonPhrase(status), other.Message) : null,
        };

        if (result is not null)
        {
            context.Result = result;
            context.ExceptionHandled = true;
        }
    }

    /// <summary>The 400 response.</summary>
    protected virtual IActionResult ToValidationResult(CrudValidationException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var problem = new ValidationProblemDetails(exception.Errors.ToDictionary(e => e.Key, e => e.Value))
        {
            Status = StatusCodes.Status400BadRequest,
            Title = exception.Message,
        };
        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    }

    /// <summary>The mapped status for an app exception (exact type, then base types), or null.</summary>
    protected virtual int? FindMappedStatus(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (var t = exception.GetType(); t is not null && t != typeof(object); t = t.BaseType)
            if (options.ExceptionStatusCodes.TryGetValue(t, out var status))
                return status;
        return null;
    }

    /// <summary>A short title for a status code.</summary>
    protected virtual string ReasonPhrase(int status) =>
        Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status) is { Length: > 0 } phrase ? phrase : "Error";

    /// <summary>A problem response.</summary>
    protected virtual IActionResult ToProblem(int status, string title, string detail) =>
        new ObjectResult(new ProblemDetails { Status = status, Title = title, Detail = detail })
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" },
        };
}

/// <summary>
/// <c>GET {prefix}/pages</c>: the pages the caller may view (for menus). <c>GET {prefix}/pages/permissions</c>: every
/// permission there is to grant, by permission prefix (for role editors; needs <c>crud:permissions:view</c>).
/// </summary>
public class CrudPagesController(
    PageRegistry registry, ICrudPermissionProvider permissions, Attritect.Core.Localization.CrudText text,
    Attritect.Core.Security.CrudAccess access) : ControllerBase
{
    /// <summary>
    /// The permission catalog: one entry per permission prefix with its pages, the actions to grant
    /// (restore and purge on soft-delete pages) and the named rights (<c>all</c> on pages with row rules,
    /// <c>{restriction}:view</c> / <c>:edit</c> for restricted fields).
    /// </summary>
    [HttpGet("permissions")]
    public virtual async Task<IActionResult> Permissions(CancellationToken cancellationToken)
    {
        if (!await permissions.IsAllowedAsync(CrudPermissions.Management, CrudAction.View, cancellationToken).ConfigureAwait(false))
            return User.Identity?.IsAuthenticated == true ? Forbid() : Unauthorized();

        var catalog = registry.Pages
            .GroupBy(p => p.Permission, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var pages = g.ToList();
                var actions = new List<string> { "view", "create", "update", "delete" };
                if (pages.Any(p => p.IsSoftDelete)) actions.AddRange(["restore", "purge"]);
                var rights = new List<string>();
                if (pages.Any(access.HasRowRules)) rights.Add(Attritect.Core.Security.CrudAccess.AllRows);
                rights.AddRange(pages.SelectMany(p => p.Properties).Select(p => p.Restriction).OfType<string>()
                    .Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(r => new[] { $"{r}:view", $"{r}:edit" }));
                return new
                {
                    permission = g.Key,
                    title = text.Translate(pages[0].Title),
                    group = GroupOf(pages[0]) is { } group ? text.Translate(group) : null,
                    pages = pages.Select(p => p.Id).ToList(),
                    actions,
                    rights,
                };
            })
            .OrderBy(e => e.group ?? "", StringComparer.CurrentCulture).ThenBy(e => e.title, StringComparer.CurrentCulture)
            .ToList();
        return Ok(catalog);
    }

    /// <summary>A page's menu group; a child page without one takes its parent's.</summary>
    protected virtual string? GroupOf(PageMetadata page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Group ?? (page.ParentProperty is { } parent ? registry.GetReferencedPage(parent).Group : null);
    }

    /// <summary>
    /// Whether a page may appear in the caller's menu, before permissions are checked. With
    /// <see cref="CrudHttpOptions.SplitMenuByTenant"/> a caller with no active tenant gets only pages that don't
    /// belong to tenants. Override to decide it your own way.
    /// </summary>
    protected virtual bool IsInMenu(PageMetadata page, ITenantContext? tenant, CrudHttpOptions options)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(options);
        if (!options.SplitMenuByTenant || tenant is null || tenant.TenantId is not null) return true;
        return page.Tenancy is PageTenancy.None or PageTenancy.Shared;
    }

    /// <summary>Lists visible pages.</summary>
    [HttpGet("")]
    public virtual async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var visible = new List<object>();
        var services = HttpContext.RequestServices;
        var tenant = services.GetService<ITenantContext>();
        var httpOptions = services.GetRequiredService<CrudHttpOptions>();
        foreach (var page in registry.Pages)
        {
            if (!IsInMenu(page, tenant, httpOptions)) continue;
            if (await permissions.IsAllowedAsync(page.Permission, CrudAction.View, cancellationToken).ConfigureAwait(false))
                visible.Add(new
                {
                    id = page.Id,
                    tenancy = page.Tenancy.ToString(),
                    title = text.Translate(page.Title),
                    itemTitle = text.Translate(page.ItemTitle),
                    group = page.Group is null ? null : text.Translate(page.Group),
                    parent = page.ParentProperty is { } parent ? registry.GetReferencedPage(parent).Id : null,
                });
        }

        return Ok(visible);
    }
}

