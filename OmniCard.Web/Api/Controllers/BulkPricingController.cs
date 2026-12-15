using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Bulk pricing rules (Settings ▸ Pricing ▸ Bulk pricing, <see cref="BulkRules"/>). Anyone signed in reads
/// them (card rows and scan tiles mark bulk cards); changing them needs <c>sales.pricing.manage</c>.</summary>
[Route("api/bulk-pricing")]
public sealed class BulkPricingController(IBulkPricingSettingsService settings) : ApiControllerBase
{
    [HttpGet]
    public ActionResult<BulkPricingDto> Get() => ToDto(settings.Get());

    [HttpPut]
    [RequirePermission(Permissions.SalesPricing)]
    public ActionResult<BulkPricingDto> Save([FromBody] BulkPricingDto request)
    {
        var rules = new List<BulkPricingRule>();
        foreach (var r in request.Rules ?? [])
        {
            CardGame? game = null;
            if (!string.IsNullOrWhiteSpace(r.Game) && !r.Game.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                game = LocationsController.ParseGame(r.Game);
                if (game is null) return BadRequest(new { error = $"Unknown game '{r.Game}'" });
            }
            if (!Enum.TryParse<BulkFinish>(r.Finish, ignoreCase: true, out var finish) || !Enum.IsDefined(finish))
                return BadRequest(new { error = $"Unknown finish '{r.Finish}' (NonFoil, Foil or FoilType)" });
            if (finish == BulkFinish.FoilType && string.IsNullOrWhiteSpace(r.FoilType))
                return BadRequest(new { error = "A foil-type rule needs the foil type." });
            if (r.Threshold < 0m || r.Price < 0m) return BadRequest(new { error = "Prices can't be negative." });
            if (r.PerCards <= 0) return BadRequest(new { error = "Bulk is priced per one card or more." });
            rules.Add(new BulkPricingRule
            {
                Game = game, Finish = finish, FoilType = r.FoilType, Threshold = r.Threshold, Price = r.Price, PerCards = r.PerCards,
            });
        }
        var saved = new BulkPricingSettings { Rules = rules };
        settings.Save(saved);
        return ToDto(saved);
    }

    private static BulkPricingDto ToDto(BulkPricingSettings s) => new(s.Rules
        .Select(r => new BulkPricingRuleDto(r.Game?.ToString(), r.Finish.ToString(), r.FoilType, r.Threshold, r.Price, r.PerCards,
            r.UnitValue))
        .ToList());
}
