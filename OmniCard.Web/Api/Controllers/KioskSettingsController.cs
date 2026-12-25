using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Kiosk;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Kiosk;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Settings ▸ Kiosk (admin only): what customers can browse, the idle timeout, and the enrolled
/// kiosk devices (revoke / delete).</summary>
[ServerEditionOnly]
[ApiController]
[ApiAuth(RequireAdmin = true)]
[Route("api/kiosk-settings")]
public sealed class KioskSettingsController(IKioskSettingsService settings, KioskService kiosk, SiteService sites) : ControllerBase
{
    [HttpGet]
    public ActionResult<KioskSettingsDto> Get() => ToDto(settings.Get());

    [HttpPut]
    public ActionResult<KioskSettingsDto> Put([FromBody] KioskSettingsDto request)
    {
        settings.Save(new KioskSettings
        {
            Enabled = request.Enabled,
            LocationIds = request.LocationIds?.ToList() ?? [],
            IdleTimeoutMinutes = request.IdleTimeoutMinutes,
            ShowPrices = request.ShowPrices,
            ShowBuyList = request.ShowBuyList,
            ShowSlabs = request.ShowSlabs,
            CustomerAccounts = request.CustomerAccounts,
            AllowSignUp = request.AllowSignUp,
            CustomerTimeoutSeconds = request.CustomerTimeoutSeconds,
            AllowAddressEdit = request.AllowAddressEdit,
            MaxActiveBuyListItems = request.MaxActiveBuyListItems,
            WelcomeMessage = request.WelcomeMessage,
            PublicBrowsing = request.PublicBrowsing,
            PublicTitle = request.PublicTitle,
            PublicMessage = request.PublicMessage,
        });
        return ToDto(settings.Get());
    }

    [HttpGet("devices")]
    public ActionResult<IReadOnlyList<KioskDeviceDto>> Devices()
    {
        var siteNames = sites.GetAll().ToDictionary(s => s.Id, s => s.Name);
        return kiosk.ListDevices()
            .Select(d => new KioskDeviceDto(d.Id, d.Name, d.CreatedAt, d.CreatedBy, d.LastSeenAt, d.RevokedAt is not null,
                d.SiteId, siteNames.GetValueOrDefault(d.SiteId), d.SearchOtherSites))
            .ToList();
    }

    /// <summary>Which site a kiosk stands in, and whether its customers may search other sites too.</summary>
    [HttpPut("devices/{id:int}")]
    public IActionResult UpdateDevice(int id, [FromBody] UpdateKioskDeviceRequest request)
    {
        try
        {
            return kiosk.UpdateDevice(id, request.SiteId, request.SearchOtherSites) ? NoContent() : NotFound();
        }
        catch (KioskException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("devices/{id:int}/revoke")]
    public IActionResult Revoke(int id) => kiosk.Revoke(id) ? NoContent() : NotFound();

    [HttpDelete("devices/{id:int}")]
    public IActionResult Delete(int id)
    {
        try
        {
            return kiosk.Delete(id) ? NoContent() : NotFound();
        }
        catch (KioskException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }

    private static KioskSettingsDto ToDto(KioskSettings s) => new()
    {
        Enabled = s.Enabled,
        LocationIds = s.LocationIds,
        IdleTimeoutMinutes = s.IdleTimeoutMinutes,
        ShowPrices = s.ShowPrices,
        ShowBuyList = s.ShowBuyList,
        ShowSlabs = s.ShowSlabs,
        CustomerAccounts = s.CustomerAccounts,
        AllowSignUp = s.AllowSignUp,
        CustomerTimeoutSeconds = s.CustomerTimeoutSeconds,
        AllowAddressEdit = s.AllowAddressEdit,
        MaxActiveBuyListItems = s.MaxActiveBuyListItems,
        WelcomeMessage = s.WelcomeMessage,
        PublicBrowsing = s.PublicBrowsing,
        PublicTitle = s.PublicTitle,
        PublicMessage = s.PublicMessage,
    };
}
