using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Collection.Settings;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Settings;
using OmniCard.Tests.Fakes;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>Scanner profile resolution (asked-for → admin default → fi-8170) and its settings file.</summary>
public sealed class ScanNormalizationServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-scanner-cal-" + Guid.NewGuid().ToString("N"));
    private readonly ScannerCalibrationSettingsService _settings;
    private readonly ScanNormalizationService _service;

    public ScanNormalizationServiceTests()
    {
        Directory.CreateDirectory(_dir);
        var dataPath = new Mock<IDataPathService>();
        dataPath.SetupGet(d => d.DataDirectory).Returns(_dir);
        _settings = new ScannerCalibrationSettingsService(dataPath.Object);
        _service = new ScanNormalizationService(_settings, NullLogger<ScanNormalizationService>.Instance);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static byte[] Rs40Sample => File.ReadAllBytes(TestImages.Fixture("ScannerMargins", "RS40", "0001.png"));

    [Fact]
    public void NothingSaved_DefaultsToTheReferenceScanner()
    {
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id, _settings.Get().DefaultProfileId);
        Assert.Equal(ScannerCalibrationProfiles.Fi8170Id, _service.Resolve(null).Id);
        Assert.False(_service.Normalize(Rs40Sample, CardGame.Lorcana, null).Applied);
    }

    [Fact]
    public void AdminDefault_AppliesWhenTheScanDoesNotSay()
    {
        Assert.Empty(_settings.Save(new ScannerCalibrationSettings { DefaultProfileId = "RS40" }));
        Assert.Equal(ScannerCalibrationProfiles.Rs40Id, _settings.Get().DefaultProfileId); // stored canonically
        Assert.True(_service.Normalize(Rs40Sample, CardGame.Lorcana, null).Applied);
    }

    [Fact]
    public void AskedForProfile_BeatsTheDefault()
    {
        _settings.Save(new ScannerCalibrationSettings { DefaultProfileId = ScannerCalibrationProfiles.Fi8170Id });
        Assert.True(_service.Normalize(Rs40Sample, CardGame.Lorcana, ScannerCalibrationProfiles.Rs40Id).Applied);
    }

    [Fact]
    public void ReferenceRequest_IsNeverNormalized()
    {
        // Webcam / photo captures: already in the reference layout, whatever the default is.
        _settings.Save(new ScannerCalibrationSettings { DefaultProfileId = ScannerCalibrationProfiles.Rs40Id });
        var image = Rs40Sample;
        var result = _service.Normalize(image, CardGame.Lorcana, ScannerCalibrationProfiles.ReferenceId);
        Assert.False(result.Applied);
        Assert.Same(image, result.Image);
    }

    [Fact]
    public void UnknownProfile_FallsBackToTheDefault_AndCannotBeSaved()
    {
        _settings.Save(new ScannerCalibrationSettings { DefaultProfileId = ScannerCalibrationProfiles.Rs40Id });
        Assert.Equal(ScannerCalibrationProfiles.Rs40Id, _service.Resolve("no-such-scanner").Id);
        Assert.NotEmpty(_settings.Save(new ScannerCalibrationSettings { DefaultProfileId = "no-such-scanner" }));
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
    public void ProfileDto_LinksItsSettingsDownload()
    {
        var dto = ScannerProfilesController.ToDto(ScannerCalibrationProfiles.Fi8170);
        Assert.True(dto.IsReference && dto.Verified && dto.BuiltIn);
        Assert.Equal("/downloads/scanner-settings/OmniCard_fi-8170_TCG_Default.pav", dto.SettingsDownloadUrl);
        Assert.Null(ScannerProfilesController.ToDto(ScannerCalibrationProfiles.Rs40).SettingsDownloadUrl);
    }
}
