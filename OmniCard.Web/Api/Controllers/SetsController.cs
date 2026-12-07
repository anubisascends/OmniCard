using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sets;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Set browser: the list of a game's sets, and the per-set completion checklist.</summary>
public sealed class SetsController(
    IEnumerable<ICardGameService> gameServices,
    ISetChecklistService checklistService,
    ISetChecklistPdfExporter wantListPdf,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    /// <summary>Printable want-list PDF (unowned cards) for a set. Ownership counts only copies in sites the
    /// user can read; <paramref name="siteId"/> narrows to one site.</summary>
    [HttpGet("{game}/{setCode}/wantlist.pdf")]
    [RequirePermission(Permissions.SetsExport)]
    public async Task<IActionResult> WantList(string game, string setCode, [FromQuery] int? siteId = null)
    {
        if (!Enum.TryParse<CardGame>(game, ignoreCase: true, out var g))
            return NotFound();
        var checklist = await checklistService.BuildAsync(g, setCode, siteAccess.Current.ScopeTo(siteId));
        var report = checklistService.BuildWantListReport(checklist);
        var bytes = TempFile.Produce(".pdf", p => wantListPdf.Export(report, p));
        return File(bytes, "application/pdf", $"wantlist-{setCode}.pdf");
    }

    private ICardGameService? Game(string game) =>
        Enum.TryParse<CardGame>(game, ignoreCase: true, out var g)
            ? gameServices.FirstOrDefault(s => s.Game == g)
            : null;

    /// <summary>All sets available for a game, newest catalog order.</summary>
    [HttpGet]
    [RequirePermission(Permissions.SetsView, Permissions.IntakeQuote)]
    public ActionResult<IReadOnlyList<SetInfoDto>> Get([FromQuery] string game)
    {
        var svc = Game(game);
        if (svc is null) return NotFound(new { error = $"Unknown game '{game}'." });
        return svc.GetAvailableSets().Select(DtoMapping.ToDto).ToList();
    }

    /// <summary>Lower-cased codes of the sets the user owns at least one card in (sites the user can read;
    /// <paramref name="siteId"/> narrows to one).</summary>
    [HttpGet("owned")]
    [RequirePermission(Permissions.SetsView)]
    public ActionResult<IReadOnlyList<string>> Owned([FromQuery] string game, [FromQuery] int? siteId = null)
    {
        if (!Enum.TryParse<CardGame>(game, ignoreCase: true, out var g))
            return NotFound(new { error = $"Unknown game '{game}'." });
        return checklistService.GetOwnedSetCodes(g, siteAccess.Current.ScopeTo(siteId)).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>The ownership checklist for one set (every printing + owned quantity + prices). Owned
    /// quantities count only copies in sites the user can read; <paramref name="siteId"/> narrows to one.</summary>
    [HttpGet("{game}/{setCode}")]
    [RequirePermission(Permissions.SetsView)]
    public async Task<ActionResult<SetChecklistDto>> Checklist(string game, string setCode, [FromQuery] int? siteId = null)
    {
        if (!Enum.TryParse<CardGame>(game, ignoreCase: true, out var g))
            return NotFound(new { error = $"Unknown game '{game}'." });

        var checklist = await checklistService.BuildAsync(g, setCode, siteAccess.Current.ScopeTo(siteId));
        return DtoMapping.ToDto(checklist);
    }
}
