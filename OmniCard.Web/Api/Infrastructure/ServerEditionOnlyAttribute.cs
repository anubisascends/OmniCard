using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using OmniCard.Web.Data;

namespace OmniCard.Web.Api.Infrastructure;

/// <summary>
/// Marks a controller or action that only one edition offers; in the other it answers 404, as if it
/// weren't there (the SPA hides it through <c>useEdition()</c>). Permission-gated features need no
/// attribute: <see cref="RequirePermissionAttribute"/> already closes
/// <see cref="AppEdition.ServerOnlyPermissions"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public abstract class EditionOnlyAttribute(Edition edition) : Attribute, IAuthorizationFilter, IOrderedFilter
{
    /// <summary>First of the authorization filters (sign-in, admin, permission), so the other edition
    /// never answers 401/403 here.</summary>
    public int Order => int.MinValue;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var running = context.HttpContext.RequestServices.GetService<AppEdition>()?.Edition ?? Edition.Server;
        if (running != edition)
            context.Result = new NotFoundObjectResult(new { error = "Not available in this edition." });
    }
}

/// <summary>Only OmniCard Server, the store edition, offers this: users, roles, sites admin, the kiosk, intake, the counter,
/// purchasing, customer buy lists, shrinkage and write-offs. The gate every store-only feature uses (CLAUDE.md, "Edition gate").</summary>
public sealed class ServerEditionOnlyAttribute() : EditionOnlyAttribute(Edition.Server);

/// <summary>Only OmniCard Personal offers this: its file backups.</summary>
public sealed class PersonalEditionOnlyAttribute() : EditionOnlyAttribute(Edition.Personal);
