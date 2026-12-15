using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Pricing;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Pricing rules (Settings ▸ Pricing rules), the automatic reprice's settings, and Reprice (Sales ▸
/// Listings, Inventory): everything needs <c>sales.pricing.manage</c>. A reprice reads and writes listings in the
/// sites the user can read / write; changing sealed shelf prices also needs <c>inventory.edit</c>.</summary>
[Route("api/pricing")]
[RequirePermission(Permissions.SalesPricing)]
public sealed class PricingController(
    PricingRuleService rules,
    RepriceService reprice,
    PricingSettingsService settings,
    PermissionService permissions,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    // ---- Rules ----

    [HttpGet("rules")]
    public ActionResult<IReadOnlyList<PricingRuleDto>> List([FromQuery] string? game)
    {
        if (game is not null && LocationsController.ParseGame(game) is null)
            return BadRequest(new { error = $"Unknown game '{game}'" });
        return Ok(rules.List(LocationsController.ParseGame(game)));
    }

    [HttpPost("rules")]
    public ActionResult<PricingRuleDto> Create([FromBody] PricingRuleInput input) =>
        Validated(() => Ok(rules.Create(input)));

    [HttpPut("rules/{id:int}")]
    public ActionResult<PricingRuleDto> Update(int id, [FromBody] PricingRuleInput input) =>
        Validated(() => rules.Update(id, input) is { } dto ? Ok(dto) : NotFound());

    [HttpDelete("rules/{id:int}")]
    public IActionResult Delete(int id) => rules.Delete(id) ? NoContent() : NotFound();

    /// <summary>Puts a game's rules in a new order (first tried first).</summary>
    [HttpPut("rules/order")]
    public IActionResult Reorder([FromBody] PricingRuleOrderRequest request)
    {
        if (LocationsController.ParseGame(request.Game) is not { } game)
            return BadRequest(new { error = $"Unknown game '{request.Game}'" });
        rules.Reorder(game, request.Ids);
        return NoContent();
    }

    /// <summary>What a draft rule would price among what the store holds.</summary>
    [HttpPost("rules/preview")]
    public ActionResult<PricingRulePreviewDto> Preview([FromBody] PricingRuleInput input) => Ok(rules.Preview(input));

    // ---- Automatic reprice settings ----

    [HttpGet("settings")]
    public ActionResult<PricingSettingsDto> GetSettings()
    {
        var s = settings.Get();
        return new PricingSettingsDto(s.AutoRepriceSiteIds, s.AutoRepriceSealed, s.MaxChangePercent);
    }

    [HttpPut("settings")]
    public ActionResult<PricingSettingsDto> SaveSettings([FromBody] PricingSettingsDto request)
    {
        if (request.MaxChangePercent is <= 0 or > 100)
            return BadRequest(new { error = "The largest change must be more than 0 % and at most 100 %." });
        settings.Save(new PricingSettings
        {
            AutoRepriceSiteIds = request.AutoRepriceSiteIds.ToList(),
            AutoRepriceSealed = request.AutoRepriceSealed,
            MaxChangePercent = request.MaxChangePercent,
        });
        return GetSettings();
    }

    // ---- Reprice ----

    /// <summary>The prices a reprice would change, in the sites the user can read (just <c>SiteId</c> when given).</summary>
    [HttpPost("reprice/preview")]
    public async Task<ActionResult<RepricePreviewDto>> RepricePreview([FromBody] RepriceRequest request)
    {
        if (request.Game is not null && LocationsController.ParseGame(request.Game) is null)
            return BadRequest(new { error = $"Unknown game '{request.Game}'" });
        var channels = new List<SalesChannel>();
        foreach (var name in request.Channels ?? [])
        {
            if (!Enum.TryParse<SalesChannel>(name, ignoreCase: true, out var channel) || !SalesChannels.IsListingChannel(channel))
                return BadRequest(new { error = $"Invalid channel '{name}'" });
            channels.Add(channel);
        }
        if (request.Products && !await CanEditProducts())
            return StatusCode(403, new { error = "Changing shelf prices needs the right to edit inventory." });

        return Ok(reprice.Preview(new RepriceScope(
            LocationsController.ParseGame(request.Game), siteAccess.Current.ScopeTo(request.SiteId),
            request.Listings, request.Products, channels, request.IncludeLocked)));
    }

    /// <summary>Sets the chosen prices (each only while it is still what the preview showed) and logs the run.</summary>
    [HttpPost("reprice/apply")]
    public async Task<ActionResult<RepriceRunDto>> RepriceApply([FromBody] RepriceApplyRequest request)
    {
        if (request.Items.Count == 0)
            return BadRequest(new { error = "Choose the prices to change." });
        if (request.Items.Any(i => i.Kind is not ("listing" or "product")))
            return BadRequest(new { error = "Unknown kind of price." });
        if (request.Items.Any(i => i.Kind == "product") && !await CanEditProducts())
            return StatusCode(403, new { error = "Changing shelf prices needs the right to edit inventory." });

        var access = siteAccess.Current;
        return Ok(await reprice.ApplyAsync(request.Items, AppAuthGate.CurrentUserId(HttpContext), access.CanWrite));
    }

    [HttpGet("runs")]
    public ActionResult<IReadOnlyList<RepriceRunDto>> Runs([FromQuery] int take = 50) => Ok(reprice.Runs(take));

    [HttpGet("runs/{id:long}")]
    public ActionResult<RepriceRunDto> Run(long id) => reprice.Run(id) is { } run ? Ok(run) : NotFound();

    private async Task<bool> CanEditProducts() =>
        AppAuthGate.CurrentUserId(HttpContext) is not int userId
        || await permissions.HasPermissionAsync(userId, Permissions.InventoryEdit);

    private ActionResult Validated(Func<ActionResult> action)
    {
        try
        {
            return action();
        }
        catch (PricingRuleValidationException ex)
        {
            return BadRequest(new { error = ex.Message, errors = ex.Errors });
        }
    }
}
