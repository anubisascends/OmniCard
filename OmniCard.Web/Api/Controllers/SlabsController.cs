using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Slabs;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Security;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Slabs;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Graded cards (slabs): the PSA token in Settings, checking a certificate, and saving slabs. In both editions.</summary>
[ApiController]
[ApiAuth]
[Route("api/slabs")]
public sealed class SlabsController(
    SlabVerificationService verification, SlabService slabs, SlabSettingsService settings, ICredentialStore credentials,
    IDbContextFactory<OmniCardDbContext> dbFactory, IEnumerable<ICardGameService> gameServices, RequestSiteAccess siteAccess) : ControllerBase
{
    private const int MaxTokenLength = 4000;

    [HttpGet("settings")]
    [RequirePermission(Permissions.SettingsView, Permissions.CollectionEdit, Permissions.ScanCommit)]
    public ActionResult<SlabSettingsDto> GetSettings() => Settings();

    [HttpPut("settings")]
    [RequirePermission(Permissions.SettingsEdit)]
    public ActionResult<SlabSettingsDto> SaveSettings([FromBody] SlabSettingsRequest request)
    {
        settings.Save(new SlabSettings { CacheDays = request.CacheDays });
        return Settings();
    }

    /// <summary>Saves the PSA token, encrypted. It is never sent back.</summary>
    [HttpPut("token")]
    [RequirePermission(Permissions.SettingsEdit)]
    public ActionResult<SlabSettingsDto> SaveToken([FromBody] SlabTokenRequest request)
    {
        var token = request.Token?.Trim() ?? "";
        if (token.Split(' ', 2)[0].Equals("Bearer", StringComparison.OrdinalIgnoreCase)) token = token[6..].Trim();
        if (token.Length == 0) return BadRequest(new { error = "Paste the token first." });
        // It goes in a header, so anything but printable ASCII is a copying mistake.
        if (token.Length > MaxTokenLength || token.Any(c => c is < '!' or > '~'))
            return BadRequest(new { error = "That doesn't look like a PSA token. Copy just the token, without spaces." });
        credentials.Set(PsaSlabVerificationProvider.TokenKey, token);
        return Settings();
    }

    [HttpDelete("token")]
    [RequirePermission(Permissions.SettingsEdit)]
    public ActionResult<SlabSettingsDto> DeleteToken()
    {
        credentials.Delete(PsaSlabVerificationProvider.TokenKey);
        return Settings();
    }

    /// <summary>Makes one call with the saved token. A refused token is an answer, not an error.</summary>
    [HttpPost("test")]
    [RequirePermission(Permissions.SettingsEdit)]
    public async Task<ActionResult<SlabTestResultDto>> Test(CancellationToken ct)
    {
        try
        {
            await verification.TestAsync(GradingCompany.Psa, ct);
            return new SlabTestResultDto("ok");
        }
        catch (SlabVerificationException ex)
        {
            return new SlabTestResultDto(Code(ex.Error), ex.Message);
        }
    }

    [HttpPost("verify")]
    [RequirePermission(Permissions.CollectionEdit, Permissions.ScanCommit)]
    public async Task<ActionResult<VerifySlabResultDto>> Verify([FromBody] VerifySlabRequest request, CancellationToken ct)
    {
        if (ReadCert(request.Company, request.Code, out var company, out var cert) is { } invalid) return invalid;
        SlabLookup lookup;
        try
        {
            lookup = await verification.VerifyAsync(company, cert, request.Refresh, ct);
        }
        catch (SlabVerificationException ex)
        {
            return Failed(ex);
        }

        var existing = Existing(company, cert);
        if (lookup.Result is not { } result)
            return new VerifySlabResultDto { CertNumber = cert, FromCache = lookup.FromCache, ExistingLotId = existing?.Id, ExistingName = existing?.Name };

        var match = SlabCatalogMatcher.Match(result, gameServices.ToDictionary(s => s.Game));
        return new VerifySlabResultDto
        {
            CertNumber = cert,
            Found = true,
            Cert = DtoMapping.ToDto(result),
            FromCache = lookup.FromCache,
            Game = DtoMapping.GameId(match.Game),
            Language = match.Language,
            Confident = match.Confident,
            ExistingLotId = existing?.Id,
            ExistingName = existing?.Name,
            Candidates = match.Candidates.Select(m =>
            {
                var (foil, foilType) = PrintingFinish.Of(m.Source);
                return new ScanSearchResultDto(m.GameSpecificId, m.Name, m.SetCode, m.SetName, m.CollectorNumber, m.Rarity, m.ImageUri,
                    m.Language, foil, foilType);
            }).ToList(),
        };
    }

    /// <summary>The company's pictures of a slab (a separate call, so only when asked for).</summary>
    [HttpPost("images")]
    [RequirePermission(Permissions.CollectionView, Permissions.ScanCommit)]
    public async Task<ActionResult<IReadOnlyList<string>>> Images([FromBody] VerifySlabRequest request, CancellationToken ct)
    {
        if (ReadCert(request.Company, request.Code, out var company, out var cert) is { } invalid) return invalid;
        try
        {
            return Ok(await verification.ImagesAsync(company, cert, ct));
        }
        catch (SlabVerificationException ex)
        {
            return Failed(ex);
        }
    }

    [HttpPost]
    [RequirePermission(Permissions.CollectionEdit, Permissions.ScanCommit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public ActionResult<AddSlabResultDto> Add([FromBody] AddSlabRequest request)
    {
        if (request.ContainerId <= 0) return BadRequest(new { error = "Choose a location." });
        return Run<AddSlabResultDto>(() => slabs.Add(request, siteAccess.Current, siteAccess.CanWriteLocation));
    }

    [HttpPut("lots/{lotId:int}")]
    [RequirePermission(Permissions.CollectionEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "lotId")]
    public IActionResult Set(int lotId, [FromBody] SetSlabRequest request) =>
        Run<object>(() => { slabs.Set(lotId, request); return null; }).Result!;

    [HttpDelete("lots/{lotId:int}")]
    [RequirePermission(Permissions.CollectionEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "lotId")]
    public IActionResult Remove(int lotId) =>
        Run<object>(() => { slabs.Remove(lotId); return null; }).Result!;

    private ActionResult<T> Run<T>(Func<T?> action) where T : class
    {
        try
        {
            return action() is { } value ? Ok(value) : NoContent();
        }
        catch (SlabException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
        catch (LocationRuleException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    private ActionResult? ReadCert(string companyName, string code, out GradingCompany company, out string cert)
    {
        cert = "";
        company = GradingCompanies.Parse(companyName) ?? GradingCompany.Other;
        if (GradingCompanies.Parse(companyName) is null) return BadRequest(new { error = "Choose the grading company." });
        if (SlabCertParser.Parse(company, code) is not { } parsed)
            return BadRequest(new { error = $"That isn't a {GradingCompanies.Label(company)} certification number.", code = "invalidCert" });
        cert = parsed;
        return null;
    }

    /// <summary>Never 401 or 403 for PSA's: those would mean the user's own sign-in to the browser.</summary>
    private ObjectResult Failed(SlabVerificationException ex) => StatusCode(ex.Error switch
    {
        SlabVerificationError.NotConfigured => 409,
        SlabVerificationError.RateLimited => 429,
        _ => 502,
    }, new { error = ex.Message, code = Code(ex.Error) });

    private static string Code(SlabVerificationError error) => char.ToLowerInvariant(error.ToString()[0]) + error.ToString()[1..];

    private (int Id, string Name)? Existing(GradingCompany company, string cert)
    {
        using var ctx = dbFactory.CreateDbContext();
        var lot = ctx.Lots.AsNoTracking()
            .Where(l => l.GradingCompany == company && l.CertNumber == cert && !l.IsTraded)
            .Select(l => new { l.Id, l.Product.Name }).FirstOrDefault();
        return lot is not null && siteAccess.SitesOfLots([lot.Id]).All(siteAccess.Current.CanRead) ? (lot.Id, lot.Name) : null;
    }

    private SlabSettingsDto Settings()
    {
        var token = credentials.Get(PsaSlabVerificationProvider.TokenKey);
        var configured = !string.IsNullOrWhiteSpace(token);
        // The end of a short token would be most of it.
        return new SlabSettingsDto(configured, configured ? "••••••••" + (token!.Length >= 12 ? token[^4..] : "") : null, settings.Get().CacheDays);
    }
}
