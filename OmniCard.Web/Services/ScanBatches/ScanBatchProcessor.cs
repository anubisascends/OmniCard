using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Scanning;

namespace OmniCard.Web.Services.ScanBatches;

/// <summary>
/// Matches batch images in the background across every started batch. Batches start in
/// <see cref="ScanFolderIngestor"/> (or a Scan-page / zip upload), which takes their files in and sets
/// them Matching; items are matched oldest batch first, in ingest order, and a batch with nothing left
/// pending becomes Ready. <see cref="ProcessAsync"/> keeps up to N images in flight at once (Settings ▸
/// Scan ▸ images matched at once): the matcher's OCR runs in parallel and only its short catalog lookup
/// takes turns. The in-flight set lives only in memory, so after a restart any Pending item is simply
/// matched again.
/// </summary>
public sealed class ScanBatchProcessor(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IScanMatcher matcher,
    Func<Shared.Cards.CardGame, string, bool> isNewCard,
    ScanBatchStorage storage,
    TimeProvider clock,
    ILogger<ScanBatchProcessor> logger,
    IScanNormalizer? normalizer = null)
{
    private sealed record Next(ScanBatchItem Item, ScanBatch Batch);

    /// <summary>Mark finished batches Ready and match the next pending item. Returns false when there
    /// was nothing to match.</summary>
    public async Task<bool> ProcessNextAsync(CancellationToken ct = default)
    {
        await MarkReadyAsync(ct);
        var next = await NextPendingAsync([], ct);
        if (next is null)
            return false;
        await MatchAsync(next, ct);
        return true;
    }

    /// <summary>Match pending items with up to <paramref name="workers"/> at a time until nothing is
    /// pending or <paramref name="budget"/> runs out (then the ones in flight finish). Returns true when
    /// it stopped for time with work still left, so the caller can loop straight back.</summary>
    public async Task<bool> ProcessAsync(int workers, TimeSpan budget, CancellationToken ct = default)
    {
        workers = Math.Max(1, workers);
        var deadline = clock.GetUtcNow() + budget;
        var inFlight = new Dictionary<Task, int>();
        try
        {
            await MarkReadyAsync(ct);
            while (true)
            {
                // Top the pool up while there's time; after that the ones in flight just finish.
                while (inFlight.Count < workers && clock.GetUtcNow() < deadline
                       && await NextPendingAsync([.. inFlight.Values], ct) is { } next)
                {
                    // Off the loop's thread: the matcher decodes and hashes synchronously before its first await.
                    inFlight.Add(Task.Run(() => MatchAsync(next, ct), ct), next.Item.Id);
                }
                if (inFlight.Count == 0)
                    break;
                var done = await Task.WhenAny(inFlight.Keys);
                inFlight.Remove(done);
                await done; // MatchAsync records its own failures; only cancellation comes out
            }
        }
        finally
        {
            // Never leave a match running past the call (a cancelled shutdown included).
            if (inFlight.Count > 0)
                await Task.WhenAll(inFlight.Keys.Select(t => t.ContinueWith(_ => { }, TaskScheduler.Default)));
        }
        await MarkReadyAsync(ct);
        return clock.GetUtcNow() >= deadline && await NextPendingAsync([], ct) is not null;
    }

    /// <summary>Matching → Ready once nothing open is still pending.</summary>
    private async Task MarkReadyAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        await ctx.ScanBatches
            .Where(b => b.Status == ScanBatchStatus.Matching
                        && !ctx.ScanBatchItems.Any(i => i.ScanBatchId == b.Id
                                                        && i.Status == ScanBatchItemStatus.Pending
                                                        && i.State == ScanBatchItemState.Open))
            .ExecuteUpdateAsync(u => u
                .SetProperty(b => b.Status, ScanBatchStatus.Ready)
                .SetProperty(b => b.ReadyUtc, now), ct);
    }

    /// <summary>The oldest pending item of a matching batch that isn't already being matched.</summary>
    private async Task<Next?> NextPendingAsync(List<int> exclude, CancellationToken ct)
    {
        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        var query =
            from i in ctx.ScanBatchItems.AsNoTracking()
            join b in ctx.ScanBatches.AsNoTracking() on i.ScanBatchId equals b.Id
            where b.Status == ScanBatchStatus.Matching
                  && i.Status == ScanBatchItemStatus.Pending
                  && i.State == ScanBatchItemState.Open
            select new { Item = i, Batch = b };
        if (exclude.Count > 0)
            query = query.Where(x => !exclude.Contains(x.Item.Id));
        var next = await query.OrderBy(x => x.Batch.Id).ThenBy(x => x.Item.Sequence).FirstOrDefaultAsync(ct);
        return next is null ? null : new Next(next.Item, next.Batch);
    }

    private async Task MatchAsync(Next next, CancellationToken ct)
    {
        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        var item = next.Item;
        var batch = next.Batch;
        try
        {
            var bytes = await File.ReadAllBytesAsync(storage.ItemPath(batch.Id, item.StoredFileName), ct);
            // Into the layout the OCR is calibrated on, for the scanner the image came from: the item's own (a
            // batch saved from the Scan page), the folder's, else the default of the destination's site.
            var scanner = item.ScannerProfileId ?? batch.ScannerProfileId;
            var reading = normalizer?.Normalize(bytes, batch.Game, scanner, batch.DefaultContainerId);
            var match = await matcher.MatchAsync(reading?.Image ?? bytes, batch.Game, item.IsFoil, batch.SetCodeList, batch.Language, ct,
                photo: string.Equals(scanner, ScannerCalibrationProfiles.ReferenceId, StringComparison.OrdinalIgnoreCase));
            match = match with { Scanner = reading?.ToDto() };
            if (match.Matched && !string.IsNullOrEmpty(match.GameCardId))
                match = match with { IsNew = isNewCard(batch.Game, match.GameCardId) };

            // Browsers can't show TIFF, so keep a JPEG preview beside it (as a file, not a data URI in the row).
            string? previewName = null;
            if (ScanBatchStorage.IsTiff(item.StoredFileName) && WebScanMatchingService.RenderPreviewJpeg(bytes) is { } jpeg)
            {
                previewName = $"{item.Id}.preview.jpg";
                await File.WriteAllBytesAsync(storage.ItemPath(batch.Id, previewName), jpeg, ct);
            }
            match = match with { ScanPreviewDataUri = null };

            var json = JsonSerializer.Serialize(match, ScanBatchStorage.Json);
            var include = match.Matched;
            var language = match.Language;
            // The finish read off the card (MTG ★/•, FFTCG Premium sparkle) replaces the batch default; a non-foil drops
            // its finish, a foil without one takes the game's basic finish.
            var foil = match.FoilDetected;
            var foilType = match.FoilType;
            // Only a still-pending row is written: a reviewer who removed the item meanwhile wins.
            await ctx.ScanBatchItems
                .Where(i => i.Id == item.Id && i.Status == ScanBatchItemStatus.Pending)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(i => i.MatchJson, json)
                    .SetProperty(i => i.Status, ScanBatchItemStatus.Matched)
                    .SetProperty(i => i.Error, (string?)null)
                    .SetProperty(i => i.Include, include)
                    .SetProperty(i => i.Language, i => language ?? i.Language)
                    .SetProperty(i => i.IsFoil, i => foil ?? i.IsFoil)
                    .SetProperty(i => i.FoilType, i => foil == false ? null : i.FoilType ?? foilType)
                    .SetProperty(i => i.PreviewFileName, previewName), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Matching scan {File} in batch {Batch} failed", item.OriginalFileName, batch.Name);
            var message = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
            await ctx.ScanBatchItems
                .Where(i => i.Id == item.Id && i.Status == ScanBatchItemStatus.Pending)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(i => i.Status, ScanBatchItemStatus.Error)
                    .SetProperty(i => i.Error, message), CancellationToken.None);
        }
    }
}
