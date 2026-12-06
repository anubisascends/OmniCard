using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Scanning;
using OmniCard.Web.Api.Infrastructure;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Scanner profiles (Settings ▸ Scan): the scanners the app knows how to read, each with the scanner-software
/// settings that frame a card the way its calibration expects. Anyone signed in may list them (the Scan page
/// offers them); choosing the default is admin-only.
/// </summary>
[ApiController]
[ApiAuth]
[Route("api/scan/scanner-profiles")]
public sealed class ScannerProfilesController(IScannerCalibrationSettingsService settings) : ControllerBase
{
    /// <summary>Where the profiles' scanner-software settings files are served (Program.cs).</summary>
    internal const string DownloadsPath = "/downloads/scanner-settings/";

    [HttpGet]
    public ActionResult<ScannerProfilesResponse> Get() =>
        new ScannerProfilesResponse(settings.Profiles.Select(ToDto).ToList(), settings.Get().DefaultProfileId!);

    [HttpPut("default")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult SetDefault([FromBody] ScannerProfileDefaultRequest request)
    {
        var errors = settings.Save(new ScannerCalibrationSettings { DefaultProfileId = request.ProfileId });
        return errors.Count == 0 ? NoContent() : BadRequest(new { error = string.Join(" ", errors), errors });
    }

    internal static ScannerProfileDto ToDto(ScannerCalibrationProfile p) => new(
        p.Id,
        p.Name,
        p.Software,
        p.BuiltIn,
        p.Verified,
        p.Calibration.IsReference,
        p.Settings.Select(s => new ScannerSettingLineDto(s.Setting, s.Value)).ToList(),
        p.SettingsDownload is { } file ? DownloadsPath + Uri.EscapeDataString(file) : null);
}
