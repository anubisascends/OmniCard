using Microsoft.AspNetCore.Mvc;
using OmniCard.CardNexus;
using OmniCard.Shared.CardNexus;
using OmniCard.Web.Services.CardNexus;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Api.Infrastructure;

/// <summary>What the CardNexus money and offer pages share.</summary>
internal static class CardNexusRefusal
{
    /// <summary>The answer to give for a refusal (null for any other exception). <c>code</c> is CardNexus's own.</summary>
    public static ActionResult? Of(Exception ex) => ex switch
    {
        CheckoutException c => new ObjectResult(c.Body) { StatusCode = c.StatusCode },
        CardNexusSettingsException s => new ConflictObjectResult(new { error = s.Message, reason = "notConnected" }),
        CardNexusApiException { Code: "FORBIDDEN" } f => new ConflictObjectResult(new
        {
            error = $"The CardNexus API key may not do this. It needs {string.Join(", ", f.RequiredScopes.DefaultIfEmpty("another permission"))}.",
            reason = "missingScope", scopes = f.RequiredScopes,
        }),
        CardNexusApiException a => new ObjectResult(new { error = CardNexusSettingsService.Describe(a), reason = "cardNexusRefused", code = a.Code })
        {
            StatusCode = StatusCodes.Status502BadGateway,
        },
        _ => null,
    };

    /// <summary>The active accounts used at a site, or without one the store's and those of the sites the user may use.</summary>
    public static List<CardNexusSettings> Accounts(IReadOnlyList<CardNexusSettings> active, int? siteId, Func<int, bool> may) =>
        siteId is int site ? CardNexusStockSync.AccountOf(active, site) is { } used ? [used] : []
        : active.Where(a => a.SiteId is not int own || may(own)).ToList();

    /// <summary>The scopes a part of the page lacks: what CardNexus refused, and what the last connection test said.</summary>
    public static IReadOnlyList<string> Missing(CardNexusSettings a, string? refused, params string[] needed)
    {
        var granted = a.GrantedScopes?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return needed.Where(s => (refused?.Split(' ').Contains(s) ?? false)
            || (granted is not null && !granted.Contains(CardNexusScopes.All) && !granted.Contains(s))).ToList();
    }

    public static DateTime? Utc(DateTime? d) => d is DateTime v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;
}
