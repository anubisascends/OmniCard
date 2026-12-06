using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Scanning;
using OmniCard.Web.Api.Infrastructure;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Scanner profiles (Settings ▸ Scan): the scanners the app knows how to read, each with the scanner-software
/// settings that frame a card the way its calibration expects. Anyone signed in may list them (the Scan page
/// offers them); choosing defaults and editing custom profiles is admin-only.
/// </summary>
[ApiController]
[ApiAuth]
[Route("api/scan/scanner-profiles")]
public sealed class ScannerProfilesController(
    IScannerCalibrationSettingsService settings,
    IDbContextFactory<OmniCardDbContext> dbFactory) : ControllerBase
{
    /// <summary>Where the profiles' scanner-software settings files are served (Program.cs).</summary>
    internal const string DownloadsPath = "/downloads/scanner-settings/";

    [HttpGet]
    public ActionResult<ScannerProfilesResponse> Get()
    {
        var s = settings.Get();
        return new ScannerProfilesResponse(
            settings.Profiles.Select(ToDto).ToList(),
            s.DefaultProfileId!,
            s.SiteDefaults.OrderBy(kv => kv.Key).Select(kv => new ScannerSiteDefaultDto(kv.Key, kv.Value)).ToList());
    }

    [HttpPut("default")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult SetDefault([FromBody] ScannerProfileDefaultRequest request) =>
        Result(settings.SetDefault(request.ProfileId));

    [HttpPut("sites/{siteId:int}")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult SetSiteDefault(int siteId, [FromBody] ScannerSiteDefaultRequest request)
    {
        using (var db = dbFactory.CreateDbContext())
            if (!db.Sites.Any(s => s.Id == siteId))
                return NotFound(new { error = "Unknown site." });
        return Result(settings.SetSiteDefault(siteId, request.ProfileId));
    }

    [HttpPost]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<ScannerProfileDto> Create([FromBody] ScannerProfileSaveRequest request) => Save(null, request);

    [HttpPut("{id}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<ScannerProfileDto> Update(string id, [FromBody] ScannerProfileSaveRequest request) => Save(id, request);

    [HttpDelete("{id}")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult Delete(string id) =>
        settings.DeleteCustom(id) ? NoContent() : NotFound(new { error = "No such custom scanner profile." });

    private ActionResult<ScannerProfileDto> Save(string? id, ScannerProfileSaveRequest request)
    {
        var (saved, errors) = settings.SaveCustom(id, FromRequest(request));
        if (saved is not null) return ToDto(saved);
        return id is not null && settings.Find(id) is null
            ? NotFound(new { error = string.Join(" ", errors), errors })
            : BadRequest(new { error = string.Join(" ", errors), errors });
    }

    private IActionResult Result(IReadOnlyList<string> errors) =>
        errors.Count == 0 ? NoContent() : BadRequest(new { error = string.Join(" ", errors), errors });

    internal static ScannerCalibrationProfile FromRequest(ScannerProfileSaveRequest r)
    {
        var c = r.Calibration;
        return new ScannerCalibrationProfile
        {
            Id = "",
            Name = r.Name ?? "",
            Software = r.Software,
            Settings = (r.Settings ?? []).Select(l => new ScannerSettingLine(l.Setting ?? "", l.Value ?? "")).ToList(),
            Calibration = c is null || c.IsReference
                ? ScannerCalibration.Reference
                : new ScannerCalibration
                {
                    CenterOffsetXMm = c.CenterOffsetXMm,
                    CenterOffsetYMm = c.CenterOffsetYMm,
                    StretchX = c.StretchX,
                    StretchY = c.StretchY,
                    DefaultDpi = c.DefaultDpi,
                    MinCoverage = c.MinCoverage,
                    MaxCoverage = c.MaxCoverage,
                    Tone = c.Tone is { } t ? new ToneCurve(t.Red ?? [], t.Green ?? [], t.Blue ?? []) : null,
                },
        };
    }

    internal static ScannerProfileDto ToDto(ScannerCalibrationProfile p)
    {
        var c = p.Calibration;
        return new(
            p.Id,
            p.Name,
            p.Software,
            p.BuiltIn,
            p.Verified,
            c.IsReference,
            p.Settings.Select(s => new ScannerSettingLineDto(s.Setting, s.Value)).ToList(),
            p.SettingsDownload is { } file ? DownloadsPath + Uri.EscapeDataString(file) : null,
            new ScannerCalibrationDto(c.IsReference, c.CenterOffsetXMm, c.CenterOffsetYMm, c.StretchX, c.StretchY,
                c.DefaultDpi, c.MinCoverage, c.MaxCoverage,
                c.Tone is { } t ? new ToneCurveDto(t.Red, t.Green, t.Blue) : null),
            p.Detect);
    }
}
