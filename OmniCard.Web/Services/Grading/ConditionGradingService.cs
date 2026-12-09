using System.Collections.Concurrent;
using OmniCard.Api.Contracts;
using OmniCard.Imaging.Grading;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Scanning;

namespace OmniCard.Web.Services.Grading;

/// <summary>
/// Runs the condition grader (<see cref="ConditionGrader"/>) for the scan pages: recognises a duplex scan's
/// card back (<see cref="IsCardBack"/>) and estimates a card's condition from its front and, when paired,
/// its back (<see cref="GradeAsync"/>). Supplies what the grader can't know itself: the scanner the image
/// came from (which decides whether its edges are in the image, and how far to trust it), the clean art of
/// the matched printing (from the card-image cache) and the game's clean card back. Grading is CPU work of
/// up to a second per card, so only a few run at once.
/// </summary>
public sealed class ConditionGradingService
{
    private readonly IScanNormalizer _normalizer;
    private readonly ICardService _cards;
    private readonly CardImageCacheService _images;
    private readonly ILogger<ConditionGradingService> _logger;
    private readonly string? _webRoot;
    private readonly ConcurrentDictionary<CardGame, byte[]?> _backs = new();
    private readonly SemaphoreSlim _gate = new(Math.Max(1, Environment.ProcessorCount / 2));

    public ConditionGradingService(IScanNormalizer normalizer, ICardService cards, CardImageCacheService images,
        IWebHostEnvironment environment, ILogger<ConditionGradingService> logger)
    {
        _normalizer = normalizer;
        _cards = cards;
        _images = images;
        _logger = logger;
        _webRoot = environment.WebRootPath;
    }

    /// <summary>Whether <paramref name="image"/> is <paramref name="game"/>'s card back. False when the game
    /// has no back image or the image can't be read (it then goes through matching as before).</summary>
    public bool IsCardBack(byte[] image, CardGame game)
    {
        if (BackReference(game) is not { } back) return false;
        try
        {
            return CardBackDetector.Detect(image, back, game).IsBack;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Card-back check skipped: image not readable");
            return false;
        }
    }

    /// <summary>Estimates the condition of the card in <paramref name="front"/> (and <paramref name="back"/>,
    /// its duplex reverse). <paramref name="gameCardId"/> is the matched printing, whose art is the clean
    /// reference for the surface; <paramref name="scanner"/> / <paramref name="locationId"/> pick the scanner
    /// profile as the match did.</summary>
    public async Task<ConditionEstimateDto> GradeAsync(byte[] front, byte[]? back, CardGame game, string? gameCardId,
        bool isFoil, string? scanner, int? locationId, CancellationToken ct = default)
    {
        var (source, dpi) = SourceOf(front, game, scanner, locationId);
        var reference = await FrontReferenceAsync(game, gameCardId, ct);
        var input = new GradingInput(front, game, source, isFoil, back, reference, back is null ? null : BackReference(game), dpi);

        await _gate.WaitAsync(ct);
        try
        {
            var estimate = await Task.Run(() => ConditionGrader.Grade(input), ct);
            return ConditionEstimateMapping.ToDto(estimate, back is not null);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Where the image came from: a webcam / photo capture, a scanner that crops into the card, or
    /// one that keeps a margin round it; and the profile's resolution for files that don't record one.</summary>
    private (GradingSource Source, double? Dpi) SourceOf(byte[] front, CardGame game, string? scanner, int? locationId)
    {
        if (string.Equals(scanner, ScannerCalibrationProfiles.ReferenceId, StringComparison.OrdinalIgnoreCase))
            return (GradingSource.Camera, null);
        var profile = _normalizer.Normalize(front, game, scanner, locationId).Profile;
        return profile?.Calibration switch
        {
            null => (GradingSource.Flatbed, null),
            { IsReference: false, MaxCoverage: <= 1.0 } c => (GradingSource.FlatbedCropped, c.DefaultDpi),
            var c => (GradingSource.Flatbed, c.DefaultDpi),
        };
    }

    /// <summary>The matched printing's catalog art (cached locally), or null when it can't be had.</summary>
    private async Task<byte[]?> FrontReferenceAsync(CardGame game, string? gameCardId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(gameCardId)) return null;
        try
        {
            var url = ImageUrlOf(_cards.GetGameService(game).FindCardById(gameCardId));
            if (url is null || !await _images.EnsureCachedAsync(game, gameCardId, url, ct)) return null;
            var path = Path.Combine(_images.Root, _images.RelativePath(game, gameCardId, url));
            return await File.ReadAllBytesAsync(path, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "No reference art for {Game} card {CardId}", game, gameCardId);
            return null;
        }
    }

    /// <summary>The art URL of a catalog row as <see cref="ICardGameService.FindCardById"/> returns it.</summary>
    internal static string? ImageUrlOf(object? row) => row switch
    {
        RiftboundCard r => r.CardImageUri,
        TcgCsvCard t => t.ImageUrl,
        _ => CardImageUriResolver.From(row),
    };

    /// <summary>The game's clean card back (<c>wwwroot/img/card-back-{slug}.png</c>), read once.</summary>
    private byte[]? BackReference(CardGame game) => _backs.GetOrAdd(game, g =>
    {
        if (_webRoot is null) return null;
        var path = Path.Combine(_webRoot, "img", $"card-back-{CardBackAssets.Slug(g)}.png");
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    });
}
