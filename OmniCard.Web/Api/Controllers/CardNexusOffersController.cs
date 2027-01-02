using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardNexus;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;

using OmniCard.Web.Services.CardNexus;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;
using static OmniCard.Web.Api.Infrastructure.CardNexusRefusal;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Sales ▸ CardNexus offers: buyers' offers and answering them (<see cref="CardNexusOffers"/>).</summary>
[Route("api/cardnexus/offers")]
[ServerEditionOnly]
public sealed class CardNexusOffersController(
    CardNexusOffers offers, CardNexusSettingsService settings, SellableStockService stock, PermissionService permissions,
    IDbContextFactory<OmniCardDbContext> factory, RequestSiteAccess siteAccess) : ApiControllerBase
{
    /// <param name="status">"toAnswer" (waiting for the store), "open", "closed", or blank for all.</param>
    [HttpGet]
    [RequirePermission(Permissions.SalesListingsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public async Task<ActionResult<CardNexusOfferPageDto>> List([FromQuery] int? siteId = null, [FromQuery] string? status = null,
        [FromQuery] int skip = 0, [FromQuery] int take = 25)
    {
        take = Math.Clamp(take, 1, 100);
        skip = Math.Max(0, skip);
        var accounts = Accounts(settings.Active(), siteId, siteAccess.Current.CanRead);
        var ids = accounts.Select(a => a.Id).ToList();
        using var ctx = factory.CreateDbContext();
        var mine = ctx.CardNexusOffers.AsNoTracking().Where(o => ids.Contains(o.SettingsId));
        var toAnswer = mine.Where(o => CardNexusOfferStatus.Open.Contains(o.Status) && o.AwaitingResponseFrom == "seller");
        var shown = status switch
        {
            "toAnswer" => toAnswer,
            "open" => mine.Where(o => CardNexusOfferStatus.Open.Contains(o.Status)),
            "closed" => mine.Where(o => !CardNexusOfferStatus.Open.Contains(o.Status)),
            _ => mine,
        };
        var page = shown.Include(o => o.Lines).OrderByDescending(o => o.UpdatedAt).ThenByDescending(o => o.Id).Skip(skip).Take(take).ToList();
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        return new CardNexusOfferPageDto(shown.Count(), skip, take, await ToDtos(ctx, page, accounts, sites), toAnswer.Count(),
            accounts.Select(a => new CardNexusOfferAccountDto(a.Id, a.SiteId is int own ? sites.GetValueOrDefault(own) : null, Utc(a.LastOfferSyncAt),
                a.LastOfferSyncError, Missing(a, a.OfferMissingScopes, "offers:read", "offers:write"))).ToList());
    }

    /// <summary>Reads the offers from CardNexus now.</summary>
    [HttpPost("sync")]
    [RequirePermission(Permissions.SalesListingsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public async Task<IActionResult> Sync([FromQuery] int? siteId = null, CancellationToken ct = default)
    {
        foreach (var account in Accounts(settings.Active(), siteId, siteAccess.Current.CanRead)) await offers.SyncAsync(account, ct);
        return NoContent();
    }

    /// <summary>Answers an offer. A 409 <c>offerChanged</c> brings the offer as it is now; nothing was answered then.</summary>
    [HttpPost("{id:int}/answer")]
    [RequirePermission(Permissions.SalesListingsOffers)]
    public async Task<ActionResult<CardNexusOfferDto>> Answer(int id, [FromBody] AnswerCardNexusOfferRequest request)
    {
        if (await Find(id) is not { } offer) return NotFound(new { error = "Offer not found." });
        if (!MayAnswer(offer.Account)) return RequireSiteAccessAttribute.Forbidden();
        try
        {
            // Runs to its end even when the browser goes away: OmniCard has to hear what CardNexus answers.
            await offers.AnswerAsync(id, request.Action, request.ProposalId, request.Total,
                AuditActor.Of(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? ""));
        }
        catch (CardNexusOfferChangedException ex)
        {
            return Conflict(new { error = ex.Message, reason = "offerChanged", offer = (await Find(id))?.Dto });
        }
        catch (Exception ex) when (Of(ex) is { } refusal)
        {
            return refusal;
        }
        return (await Find(id))!.Value.Dto;
    }

    private async Task<(CardNexusSettings Account, CardNexusOfferDto Dto)?> Find(int id)
    {
        var accounts = Accounts(settings.Active(), null, siteAccess.Current.CanRead);
        using var ctx = factory.CreateDbContext();
        var row = ctx.CardNexusOffers.AsNoTracking().Include(o => o.Lines).FirstOrDefault(o => o.Id == id);
        if (row is null || accounts.FirstOrDefault(a => a.Id == row.SettingsId) is not { } account) return null;
        return (account, (await ToDtos(ctx, [row], accounts, ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name))).Single());
    }

    /// <summary>The store's shared account belongs to no site: who may answer offers may answer its.</summary>
    private bool MayAnswer(CardNexusSettings account) => account.SiteId is not int site || siteAccess.Current.CanWrite(site);

    private async Task<List<CardNexusOfferDto>> ToDtos(OmniCardDbContext ctx, IReadOnlyList<CardNexusOffer> rows, IReadOnlyList<CardNexusSettings> accounts,
        Dictionary<int, string> sites)
    {
        var mayAnswer = await Can(Permissions.SalesListingsOffers);
        var mayCost = await Can(Permissions.ReportsFinancials);
        // OmniCard's copies, where the user may see them.
        var listingIds = rows.SelectMany(r => r.Lines).Select(l => l.ListingId).Distinct().ToList();
        var lots = (from l in ctx.CardNexusListings.AsNoTracking()
                    where l.InventoryLineId != null && listingIds.Contains(l.InventoryLineId)
                    join lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteAccess.Current.ScopeTo(null)) on l.LotId equals lot.Id
                    select new { l.SettingsId, LineId = l.InventoryLineId!, lot.Id, lot.UnitCost }).ToList()
            .GroupBy(l => (l.SettingsId, l.LineId)).ToDictionary(g => g.Key, g => g.First());
        var copies = stock.FindMany(lots.Values.Select(l => l.Id).ToList());
        return rows.Select(o =>
        {
            var account = accounts.First(a => a.Id == o.SettingsId);
            var lines = o.Lines.OrderBy(l => l.Id).Select(l =>
            {
                var lot = lots.GetValueOrDefault(((int?)o.SettingsId, l.ListingId));
                var copy = lot is null ? null : copies.GetValueOrDefault(lot.Id);
                return new CardNexusOfferLineDto(l.ProductName, l.ImageUrl, l.Quantity, l.OriginalUnitPrice, l.OfferedUnitPrice)
                {
                    LotId = lot?.Id, SetCode = copy?.SetCode, CollectorNumber = copy?.CollectorNumber, Condition = copy?.Condition,
                    IsFoil = copy?.IsFoil ?? false, Language = copy?.Language, Free = copy?.Available, MarketPrice = copy?.MarketPrice,
                    UnitCost = mayCost ? lot?.UnitCost : null,
                };
            }).ToList();
            return new CardNexusOfferDto
            {
                Id = o.Id, SiteName = account.SiteId is int own ? sites.GetValueOrDefault(own) : null, BuyerUsername = o.BuyerUsername,
                Status = o.Status, VoidReason = o.VoidReason, ProposalId = o.ProposalId, ProposalBy = o.ProposalBy, OfferedAmount = o.OfferedAmount,
                OriginalAmount = o.OriginalAmount, Currency = o.Currency, TotalQuantity = o.TotalQuantity, AwaitingResponseFrom = o.AwaitingResponseFrom,
                CreatedAt = Utc(o.CreatedAt)!.Value, UpdatedAt = Utc(o.UpdatedAt)!.Value, ExpiresAt = Utc(o.ExpiresAt),
                Actions = mayAnswer && MayAnswer(account) ? o.ActionList.Where(a => a is "accept" or "decline" or "counter" or "cancel").ToList() : [],
                MinCounter = Math.Ceiling(o.OriginalAmount * CardNexusOffers.MinShare * 100m) / 100m,
                MarketTotal = Sum(lines, l => l.MarketPrice), CostTotal = Sum(lines, l => l.UnitCost), Lines = lines,
            };
        }).ToList();
    }

    private static decimal? Sum(IReadOnlyCollection<CardNexusOfferLineDto> lines, Func<CardNexusOfferLineDto, decimal?> of) =>
        lines.Count > 0 && lines.All(l => of(l) is not null) ? lines.Sum(l => l.Quantity * of(l)!.Value) : null;

    private async Task<bool> Can(string permission) =>
        AppAuthGate.CurrentUserId(HttpContext) is int userId && await permissions.HasPermissionAsync(userId, permission);
}
