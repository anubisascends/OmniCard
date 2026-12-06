using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Settings;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Web.ScanBatches;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>Scanner profile resolution (asked-for → the destination's site → overall default → fi-8170),
/// custom profiles and the settings file.</summary>
public sealed class ScanNormalizationServiceTests : IDisposable
{
    private readonly ScanBatchFixture _f = new();
    private readonly ScannerCalibrationSettingsService _settings;
    private readonly ScanNormalizationService _service;

    public ScanNormalizationServiceTests()
    {
        _settings = new ScannerCalibrationSettingsService(_f.Paths);
        _service = new ScanNormalizationService(_settings, NullLogger<ScanNormalizationService>.Instance, _f.Factory);
    }

    public void Dispose() => _f.Dispose();

    private static byte[] Rs40Sample => File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "RS40", "0001.png"));
    private static byte[] RicohSample => File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "Ricoh", "0001.png"));

    private static ScannerCalibrationProfile Draft(string name, ScannerCalibration? calibration = null) => new()
    {
        Id = "",
        Name = name,
        Calibration = calibration ?? ScannerCalibrationProfiles.Rs40.Calibration with { CenterOffsetXMm = 0.5 },
        Settings = [new("Resolution", "300 dpi")],
    };

    /// <summary>A second site holding one location; returns (site id, location id).</summary>
    private (int Site, int Location) SeedSiteWithLocation()
    {
        using var db = _f.Db();
        var site = new Site { Name = "Shop" };
        db.Sites.Add(site);
        db.SaveChanges();
        var box = new StorageContainer { Name = "Box", SiteId = site.Id };
        db.StorageContainers.Add(box);
        db.SaveChanges();
        return (site.Id, box.Id);
    }

    [Fact]
    public void NothingSaved_DefaultsToTheReferenceScanner()
    {
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id, _settings.Get().DefaultProfileId);
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id, _service.Resolve(null).Id);
        var reading = _service.Normalize(Rs40Sample, CardGame.Lorcana, null);
        Assert.False(reading.Applied);
        // …but the scan's framing says RS40, which the Scan page flags.
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id, reading.Profile!.Id);
        Assert.Equal(ScannerCalibrationProfiles.Rs40Id, reading.Suggested!.Id);
        var dto = reading.ToDto()!;
        Assert.Equal(("fi-8170", "Ricoh fi-8170", false, "rs40", "Canon RS40"),
            (dto.ProfileId, dto.ProfileName, dto.Detected, dto.SuggestedProfileId, dto.SuggestedProfileName));
    }

    [Fact]
    public void ScanReadAsItsOwnScanner_GetsNoSuggestion()
    {
        Assert.Null(_service.Normalize(Rs40Sample, CardGame.Lorcana, ScannerCalibrationProfiles.Rs40Id).Suggested);
        Assert.Null(_service.Normalize(RicohSample, CardGame.Lorcana, ScannerCalibrationProfiles.Fi8170Id).Suggested);
        // A Ricoh scan read as an RS40 is left alone (the profile's window) and flagged.
        var wrong = _service.Normalize(RicohSample, CardGame.Lorcana, ScannerCalibrationProfiles.Rs40Id);
        Assert.False(wrong.Applied);
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id, wrong.Suggested!.Id);
    }

    [Fact]
    public void DetectFromTheImage_PicksTheScannerPerScan()
    {
        Assert.Empty(_settings.SetDefault("AUTO"));
        Assert.Equal(ScannerCalibrationProfiles.AutoId, _settings.Get().DefaultProfileId);

        var rs40 = _service.Normalize(Rs40Sample, CardGame.Lorcana, null);
        Assert.True(rs40.Applied);
        Assert.Equal((ScannerCalibrationProfiles.Rs40Id, true), (rs40.Profile!.Id, rs40.Detected));
        Assert.Null(rs40.Suggested);

        var ricoh = _service.Normalize(RicohSample, CardGame.Lorcana, null);
        Assert.False(ricoh.Applied);
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id, ricoh.Profile!.Id);

        // A scan no scanner frames like that is used as it is.
        var page = TestImages.Png(2550 / 4, 3300 / 4, SkiaSharp.SKColors.White);
        var unknown = _service.Normalize(page, CardGame.Mtg, ScannerCalibrationProfiles.AutoId);
        Assert.False(unknown.Applied);
        Assert.Same(page, unknown.Image);
    }

    [Fact]
    public void DetectFromTheImage_IsAChoiceNotAScanner()
    {
        Assert.Same(ScannerCalibrationProfiles.Auto, _settings.Find("Auto"));
        Assert.Contains(_settings.Profiles, p => p.Detect);
        Assert.NotEmpty(_settings.SaveCustom(null, Draft("Detect from the image")).Errors);
        Assert.NotEmpty(_settings.SaveCustom(ScannerCalibrationProfiles.AutoId, Draft("Mine")).Errors);
        Assert.False(_settings.DeleteCustom(ScannerCalibrationProfiles.AutoId));
        Assert.True(ScannerProfilesController.ToDto(ScannerCalibrationProfiles.Auto).Detect);
    }

    [Fact]
    public void AdminDefault_AppliesWhenTheScanDoesNotSay()
    {
        Assert.Empty(_settings.SetDefault("RS40"));
        Assert.Equal(ScannerCalibrationProfiles.Rs40Id, _settings.Get().DefaultProfileId); // stored canonically
        Assert.True(_service.Normalize(Rs40Sample, CardGame.Lorcana, null).Applied);
    }

    [Fact]
    public void AskedForProfile_BeatsTheDefaults()
    {
        var (site, location) = SeedSiteWithLocation();
        _settings.SetSiteDefault(site, ScannerCalibrationProfiles.Fi8170Id);
        Assert.True(_service.Normalize(Rs40Sample, CardGame.Lorcana, ScannerCalibrationProfiles.Rs40Id, location).Applied);
    }

    [Fact]
    public void SiteDefault_FollowsTheDestinationLocation()
    {
        var (site, location) = SeedSiteWithLocation();
        Assert.Empty(_settings.SetSiteDefault(site, ScannerCalibrationProfiles.Rs40Id));

        Assert.True(_service.Normalize(Rs40Sample, CardGame.Lorcana, null, location).Applied);
        // Elsewhere (no location, or one on the default site) the overall default, the fi-8170, applies.
        Assert.False(_service.Normalize(Rs40Sample, CardGame.Lorcana, null).Applied);
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id, _settings.DefaultFor(Site.DefaultSiteId).Id);

        Assert.Empty(_settings.SetSiteDefault(site, null));
        Assert.Empty(_settings.Get().SiteDefaults);
        Assert.NotEmpty(_settings.SetSiteDefault(site, "no-such-scanner"));
    }

    [Fact]
    public void ReferenceRequest_IsNeverNormalized()
    {
        // Webcam / photo captures: already in the reference layout, whatever the default is.
        _settings.SetDefault(ScannerCalibrationProfiles.Rs40Id);
        var image = Rs40Sample;
        var result = _service.Normalize(image, CardGame.Lorcana, ScannerCalibrationProfiles.ReferenceId);
        Assert.False(result.Applied);
        Assert.Same(image, result.Image);
    }

    [Fact]
    public void UnknownProfile_FallsBackToTheDefault_AndCannotBeSaved()
    {
        _settings.SetDefault(ScannerCalibrationProfiles.Rs40Id);
        Assert.Equal(ScannerCalibrationProfiles.Rs40Id, _service.Resolve("no-such-scanner").Id);
        Assert.NotEmpty(_settings.SetDefault("no-such-scanner"));
        Assert.Equal(ScannerCalibrationProfiles.Rs40Id, _settings.Get().DefaultProfileId);
    }

    [Fact]
    public void UndecodableImage_ComesBackUnchanged()
    {
        byte[] junk = [1, 2, 3, 4, 5];
        var result = _service.Normalize(junk, CardGame.Mtg, ScannerCalibrationProfiles.Rs40Id);
        Assert.False(result.Applied);
        Assert.Same(junk, result.Image);
    }

    [Fact]
    public void CustomProfile_IsSavedUnverified_AndUsable()
    {
        var (saved, errors) = _settings.SaveCustom(null, Draft("Shop RS40") with { BuiltIn = true, Verified = true });
        Assert.Empty(errors);
        Assert.Equal("custom-shop-rs40", saved!.Id);
        Assert.False(saved.BuiltIn || saved.Verified);

        // Listed after the built-ins, found case-insensitively, survives a reload, and normalizes.
        var reloaded = new ScannerCalibrationSettingsService(_f.Paths);
        Assert.Equal(saved.Id, reloaded.Profiles[^1].Id);
        Assert.Equal(0.5, reloaded.Find("CUSTOM-SHOP-RS40")!.Calibration.CenterOffsetXMm);
        Assert.True(_service.Normalize(Rs40Sample, CardGame.Lorcana, saved.Id).Applied);

        // Renaming keeps the id; a second profile with the same name gets refused.
        var (renamed, _) = _settings.SaveCustom(saved.Id, Draft("Back room"));
        Assert.Equal(saved.Id, renamed!.Id);
        Assert.NotEmpty(_settings.SaveCustom(null, Draft("back ROOM")).Errors);
        Assert.NotEmpty(_settings.SaveCustom(null, Draft("Canon RS40")).Errors);
    }

    [Fact]
    public void BuiltInProfiles_CannotBeEdited()
    {
        var (saved, errors) = _settings.SaveCustom(ScannerCalibrationProfiles.Rs40Id, Draft("Mine"));
        Assert.Null(saved);
        Assert.Contains(errors, e => e.Contains("Built-in"));
        Assert.False(_settings.DeleteCustom(ScannerCalibrationProfiles.Rs40Id));
    }

    [Theory]
    [InlineData("offset")]
    [InlineData("stretch")]
    [InlineData("coverage")]
    [InlineData("dpi")]
    [InlineData("tone")]
    [InlineData("name")]
    public void CustomProfile_OutOfRangeNumbersAreRefused(string what)
    {
        var c = ScannerCalibrationProfiles.Rs40.Calibration;
        var draft = what switch
        {
            "offset" => Draft("x", c with { CenterOffsetYMm = 25 }),
            "stretch" => Draft("x", c with { StretchX = 2 }),
            "coverage" => Draft("x", c with { MinCoverage = 1.1, MaxCoverage = 1.0 }),
            "dpi" => Draft("x", c with { DefaultDpi = 10 }),
            "tone" => Draft("x", c with { Tone = new ToneCurve([255, .. new int[16]], c.Tone!.Green, c.Tone.Blue) }),
            _ => Draft("   "),
        };
        Assert.NotEmpty(_settings.SaveCustom(null, draft).Errors);
        Assert.DoesNotContain(_settings.Profiles, p => !p.BuiltIn);
    }

    [Fact]
    public void ReferenceCustomProfile_DropsItsNumbers()
    {
        var (saved, _) = _settings.SaveCustom(null, Draft("Shop Ricoh", ScannerCalibration.Reference with { StretchX = 1.1 }));
        Assert.Equal(ScannerCalibration.Reference, saved!.Calibration);
    }

    [Fact]
    public void DeletingACustomProfile_ClearsTheDefaultsThatNamedIt()
    {
        var (site, _) = SeedSiteWithLocation();
        var (saved, _) = _settings.SaveCustom(null, Draft("Shop RS40"));
        _settings.SetDefault(saved!.Id);
        _settings.SetSiteDefault(site, saved.Id);

        Assert.True(_settings.DeleteCustom(saved.Id));

        var s = _settings.Get();
        Assert.Equal(ScannerCalibrationProfiles.FallbackId, s.DefaultProfileId);
        Assert.Empty(s.SiteDefaults);
        Assert.Null(_settings.Find(saved.Id));
    }

    [Fact]
    public void HandEditedFile_WithABadCustomProfile_IsIgnored()
    {
        File.WriteAllText(Path.Combine(_f.DataDir, "scanner-calibration.json"), """
            { "CustomProfiles": [
                { "Id": "custom-bad", "Name": "Bad", "Calibration": { "StretchX": 9 } },
                { "Id": "rs40", "Name": "Fake RS40", "Calibration": { "IsReference": true } },
                { "Id": "custom-ok", "Name": "Ok", "BuiltIn": true, "Verified": true, "Calibration": { "IsReference": true } }
            ] }
            """);
        var profiles = new ScannerCalibrationSettingsService(_f.Paths).Profiles;
        var custom = Assert.Single(profiles, p => !p.BuiltIn);
        Assert.Equal("custom-ok", custom.Id);
        Assert.False(custom.Verified);
        Assert.Equal("Canon RS40", profiles.Single(p => p.Id == "rs40").Name);
    }

    [Fact]
    public void ProfileDto_LinksItsSettingsDownload_AndRoundTripsItsCalibration()
    {
        var dto = ScannerProfilesController.ToDto(ScannerCalibrationProfiles.Fi8170);
        Assert.True(dto.IsReference && dto.Verified && dto.BuiltIn);
        Assert.Equal("/downloads/scanner-settings/OmniCard_fi-8170_TCG_Default.pav", dto.SettingsDownloadUrl);

        var rs40 = ScannerProfilesController.ToDto(ScannerCalibrationProfiles.Rs40);
        Assert.Equal("/downloads/scanner-settings/OmniCard_RS40_TCG_Cards.cot", rs40.SettingsDownloadUrl);
        var back = ScannerProfilesController.FromRequest(new ScannerProfileSaveRequest(
            "Copy", null, rs40.Calibration, rs40.Settings));
        var original = ScannerCalibrationProfiles.Rs40.Calibration;
        Assert.Equal(original with { Tone = null }, back.Calibration with { Tone = null });
        Assert.Equal(original.Tone!.Blue, back.Calibration.Tone!.Blue);
        Assert.Equal(rs40.Settings.Count, back.Settings.Count);
    }
}
