using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.CardNexus;
using OmniCard.Collection.Notifications;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Security;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.CardNexus;

/// <summary>An offer isn't what the user saw any more; OmniCard's copy of it has been read again.</summary>
public sealed class CardNexusOfferChangedException(string message) : Exception(message);

/// <summary>
/// Buyers' offers on CardNexus (issue #348). A webhook only says that something changed; the offers are then read from
/// CardNexus. An answer is given to the proposal the user saw and to no other: the offer is read first, and when another
/// proposal is on the table, or CardNexus says so itself, nothing is answered and the user sees the new one.
/// </summary>
public sealed class CardNexusOffers(
    CardNexusApiClient api, CardNexusSettingsService settings, IDbContextFactory<OmniCardDbContext> factory, TimeProvider clock,
    ILogger<CardNexusOffers> logger)
{
    public const string Link = "/sales/cardnexus-offers";
    /// <summary>CardNexus takes no counter-offer below this share of the full price.</summary>
    public const decimal MinShare = 0.6m;
    private const int MaxSingleReads = 20;
    /// <summary>After a webhook whose read failed.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(2);
    /// <summary>How far back a new connection's closed offers are read.</summary>
    private static readonly TimeSpan History = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim _gate = new(1, 1);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // ── Reading ──

    /// <summary>Notes a verified webhook about an offer made to the seller. False for anything else.</summary>
    public bool Accept(CardNexusSettings account, JsonElement payload)
    {
        if (!account.IsEnabled || Text(payload, "type") is not ("offer.created" or "offer.updated") || Text(payload, "recipientRole") != "seller") return false;
        var now = Now;
        using var ctx = factory.CreateDbContext();
        return ctx.CardNexusSettings.Where(s => s.Id == account.Id).ExecuteUpdate(s => s.SetProperty(x => x.OfferSyncRequestedAt, now)) > 0;
    }

    public async Task RunDueAsync(CancellationToken ct = default)
    {
        foreach (var account in settings.Active().Where(IsDue))
            await SyncAsync(account, ct);
    }

    private bool IsDue(CardNexusSettings s)
    {
        var since = s.LastOfferSyncAt is DateTime last ? Now - last : TimeSpan.MaxValue;
        if (s.OfferSyncRequestedAt is DateTime asked && (s.LastOfferSyncAt is not DateTime at || asked > at || since >= RetryAfter)) return true;
        return s.PollingIntervalMinutes > 0 && since >= TimeSpan.FromMinutes(s.PollingIntervalMinutes);
    }

    /// <summary>Reads the account's offers. Returns what went wrong, other than a scope the key lacks.</summary>
    public async Task<string?> SyncAsync(CardNexusSettings account, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var started = Now;
            string? error = null, missing = null;
            var again = false;
            try
            {
                await ReadAsync(account, settings.ApiKey(account) ?? throw new CardNexusSettingsException(CardNexusOrderSync.KeyUnreadable), ct);
            }
            catch (CardNexusApiException ex) when (ex.Status == HttpStatusCode.Forbidden && ex.Code == "FORBIDDEN")
            {
                missing = string.Join(' ', ex.RequiredScopes.DefaultIfEmpty("offers:read"));
            }
            catch (CardNexusApiException ex)
            {
                error = CardNexusSettingsService.Describe(ex);
                again = true;
            }
            catch (CardNexusSettingsException ex)
            {
                error = ex.Message;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reading the CardNexus offers failed");
                error = "Something went wrong; see the server log.";
                again = true;
            }
            using var ctx = factory.CreateDbContext();
            var mine = ctx.CardNexusSettings.Where(s => s.Id == account.Id && s.EncryptedApiKey == account.EncryptedApiKey);
            mine.ExecuteUpdate(s => s
                .SetProperty(x => x.LastOfferSyncAt, started).SetProperty(x => x.LastOfferSyncError, Cut(error, CardNexusSettings.MaxErrorLength))
                .SetProperty(x => x.OfferMissingScopes, Cut(missing, 200)));
            // One that came in while this ran is for the next one.
            if (!again) mine.Where(s => s.OfferSyncRequestedAt <= started).ExecuteUpdate(s => s.SetProperty(x => x.OfferSyncRequestedAt, (DateTime?)null));
            return error;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ReadAsync(CardNexusSettings account, string key, CancellationToken ct)
    {
        var listed = (await api.GetOffersAsync(key, CardNexusOfferStatus.Open, ct: ct)).ToList();
        if (account.LastOfferSyncAt is null)
            listed.AddRange(await api.GetOffersAsync(key, createdFrom: Now - History, ct: ct));
        foreach (var offer in listed.DistinctBy(o => o.Id)) Save(account, offer);

        // Ones that stopped being open are in no list, and the lists leave the items out.
        List<string> single;
        using (var ctx = factory.CreateDbContext())
        {
            var now = Now;
            var ids = listed.Select(o => o.Id).ToHashSet();
            single = ctx.CardNexusOffers.AsNoTracking().Where(o => o.SettingsId == account.Id).Where(o =>
                    CardNexusOfferStatus.Open.Contains(o.Status) || o.LinesProposalId == null
                    // Agreed to, and the time to buy ran out since it was last read.
                    || (o.Status == CardNexusOfferStatus.Accepted && o.ExpiresAt < now && o.SyncedAt < o.ExpiresAt))
                .OrderBy(o => o.SyncedAt).ToList()
                .Where(o => !CardNexusOfferStatus.Open.Contains(o.Status) || !ids.Contains(o.OfferId) || o.LinesProposalId != (o.ProposalId ?? ""))
                .OrderByDescending(o => CardNexusOfferStatus.Open.Contains(o.Status))
                .Select(o => o.OfferId).Take(MaxSingleReads).ToList();
        }
        foreach (var id in single) await ReadOneAsync(account, key, id, ct);
    }

    /// <summary>Reads one offer; null when CardNexus doesn't have it for this account (it is then closed here).</summary>
    private async Task<CardNexusOfferInfo?> ReadOneAsync(CardNexusSettings account, string key, string offerId, CancellationToken ct)
    {
        try
        {
            var offer = await api.GetOfferAsync(key, offerId, ct);
            Save(account, offer);
            return offer;
        }
        catch (CardNexusApiException ex) when (ex.Status == HttpStatusCode.NotFound)
        {
            var now = Now;
            using var ctx = factory.CreateDbContext();
            ctx.CardNexusOffers.Where(o => o.SettingsId == account.Id && o.OfferId == offerId).ExecuteUpdate(s => s
                .SetProperty(o => o.Status, CardNexusOfferStatus.Voided).SetProperty(o => o.Actions, "").SetProperty(o => o.SyncedAt, now)
                .SetProperty(o => o.LinesProposalId, o => o.LinesProposalId ?? "").SetProperty(o => o.AwaitingResponseFrom, (string?)null));
            return null;
        }
    }

    private void Save(CardNexusSettings account, CardNexusOfferInfo o)
    {
        if (o.Id.Length is 0 or > CardNexusOffer.MaxIdLength) return;
        using var ctx = factory.CreateDbContext();
        if (!ctx.CardNexusSettings.Any(s => s.Id == account.Id && s.EncryptedApiKey == account.EncryptedApiKey)) return;
        var row = ctx.CardNexusOffers.Include(x => x.Lines).FirstOrDefault(x => x.SettingsId == account.Id && x.OfferId == o.Id);
        var isNew = row is null;
        if (row is null) ctx.CardNexusOffers.Add(row = new CardNexusOffer { SettingsId = account.Id, OfferId = o.Id });
        else if (Utc(o.UpdatedAt) < row.UpdatedAt) return; // a slow answer overtaken by another

        row.Status = Cut(o.Status, 20)!;
        row.BuyerUsername = Cut(o.Buyer.Username, 200) ?? "";
        row.ProposalId = Cut(o.CurrentProposal?.Id, CardNexusOffer.MaxIdLength);
        row.ProposalBy = Cut(o.CurrentProposal?.AuthorRole, 10);
        row.OfferedAmount = o.CurrentProposal?.Total.Amount ?? row.OfferedAmount;
        row.OriginalAmount = o.OriginalTotal.Amount;
        row.Currency = Cut(o.OriginalTotal.Currency, 3)!;
        row.ItemCount = o.ItemCount;
        row.TotalQuantity = o.TotalQuantity;
        row.AwaitingResponseFrom = Cut(o.AwaitingResponseFrom, 10);
        row.BuyerProposalCount = o.BuyerProposalCount;
        row.VoidReason = Cut(o.VoidReason, 40);
        row.CreatedAt = Utc(o.CreatedAt);
        row.UpdatedAt = Utc(o.UpdatedAt);
        row.ExpiresAt = o.ExpiresAt is DateTime expires ? Utc(expires) : null;
        row.Actions = Cut(string.Join(' ', (o.Actions ?? []).Select(a => a.Id)), 200)!;
        row.SyncedAt = Now;
        if (o.Items is { } items)
        {
            var current = o.Proposals?.FirstOrDefault(p => p.Id == o.CurrentProposal?.Id)?.Items ?? o.CurrentProposal?.Items;
            ctx.CardNexusOfferLines.RemoveRange(row.Lines);
            row.Lines = items.Select(i => new CardNexusOfferLine
            {
                ListingId = Cut(i.ListingId, 200)!,
                ProductName = Cut(i.ProductName, 300)!,
                ImageUrl = i.ImageUrl is { Length: <= 1000 } url && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url : null,
                Quantity = i.Quantity,
                OriginalUnitPrice = i.OriginalUnitPrice.Amount,
                OfferedUnitPrice = current?.FirstOrDefault(p => p.ListingId == i.ListingId)?.OfferedUnitPrice?.Amount,
            }).ToList();
            row.LinesProposalId = row.ProposalId ?? "";
        }
        Notify(ctx, account, row, isNew);
        ctx.SaveChanges();
    }

    /// <summary>Tells staff once about each proposal waiting for them, and when the buyer agrees to theirs.</summary>
    private void Notify(OmniCardDbContext ctx, CardNexusSettings account, CardNexusOffer row, bool isNew)
    {
        var (kind, what) = row.AwaitingResponseFrom == "seller" && CardNexusOfferStatus.Open.Contains(row.Status)
            ? (NotificationKinds.CardNexusOfferReceived, row.ProposalId ?? row.Status)
            : row is { Status: CardNexusOfferStatus.Accepted, ProposalBy: "seller" } ? (NotificationKinds.CardNexusOfferAccepted, "accepted")
            : (null, null);
        if (kind is null || row.Notified == what) return;
        row.Notified = what;
        // An old one a new connection reads for the first time is no news.
        if (isNew && kind == NotificationKinds.CardNexusOfferAccepted) return;
        Notifier.Add(ctx, kind, new { buyer = row.BuyerUsername, amount = row.OfferedAmount, original = row.OriginalAmount, currency = row.Currency, items = row.TotalQuantity },
            Link, Permissions.SalesListingsView, account.SiteId, at: Now);
    }

    // ── Answering ──

    /// <summary>
    /// Accepts, declines, counters (<paramref name="total"/>) or cancels the offer, which the user saw with
    /// <paramref name="proposalId"/> on the table. Throws <see cref="CardNexusOfferChangedException"/> when that isn't so any
    /// more, else <see cref="CheckoutException"/>, <see cref="CardNexusSettingsException"/> or <see cref="CardNexusApiException"/>.
    /// </summary>
    public async Task AnswerAsync(int id, string action, string? proposalId, decimal? total, AuditActor who)
    {
        if (action is not ("accept" or "decline" or "counter" or "cancel")) throw new CheckoutException(400, "Unknown answer.");
        await _gate.WaitAsync();
        try
        {
            var row = Load(id);
            if (action == "counter") CheckTotal(row, total);
            var account = settings.Active().FirstOrDefault(a => a.Id == row.SettingsId)
                ?? throw new CardNexusSettingsException("The CardNexus account this offer came from isn't connected any more.");
            var key = settings.ApiKey(account) ?? throw new CardNexusSettingsException(CardNexusOrderSync.KeyUnreadable);

            // CardNexus checks the proposal too, but not for a cancellation, and this way a stale answer is never sent.
            var fresh = await ReadOneAsync(account, key, row.OfferId, default)
                ?? throw new CardNexusOfferChangedException("CardNexus doesn't have this offer any more.");
            if (fresh.CurrentProposal?.Id != proposalId || fresh.CurrentProposal is null)
                throw new CardNexusOfferChangedException("The offer changed in the meantime: another amount is on the table. Look at it again.");
            if ((fresh.Actions ?? []).All(a => a.Id != action))
                throw new CardNexusOfferChangedException("The offer changed in the meantime, and this can't be done any more.");

            var money = action == "counter" ? new CardNexusMoney(total!.Value, row.Currency) : null;
            CardNexusOfferInfo answer;
            try
            {
                answer = await api.AnswerOfferAsync(key, row.OfferId, action, proposalId, money);
            }
            catch (CardNexusApiException ex)
            {
                answer = await AfterFailureAsync(account, key, row.OfferId, action, money, ex);
            }
            Log(row, account, action, total, who);
            Save(account, answer);
            // The answer has no items, whose share of a new amount changed.
            if (action == "counter")
                try
                {
                    await ReadOneAsync(account, key, row.OfferId, default);
                }
                catch (CardNexusApiException)
                {
                    // The next sync reads it.
                }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>A refusal, or no answer: reads the offer again and returns it when the answer got through after all. Never
    /// answers a second time.</summary>
    private async Task<CardNexusOfferInfo> AfterFailureAsync(CardNexusSettings account, string key, string offerId, string action, CardNexusMoney? total,
        CardNexusApiException failure)
    {
        CardNexusOfferInfo? now;
        try
        {
            now = await ReadOneAsync(account, key, offerId, default);
        }
        catch (CardNexusApiException)
        {
            throw failure;
        }
        // Only without an answer: a refusal means it was someone else's doing.
        var unanswered = failure.Status is null || (int)failure.Status >= 500 || failure.Code == "IDEMPOTENCY_IN_PROGRESS";
        if (unanswered && now is not null && action switch
            {
                "accept" => now.Status == CardNexusOfferStatus.Accepted,
                "decline" => now.Status == CardNexusOfferStatus.Declined,
                "cancel" => now.Status == CardNexusOfferStatus.Cancelled,
                _ => now.CurrentProposal is { AuthorRole: "seller" } p && p.Total.Amount == total!.Amount,
            })
            return now;
        throw failure.Status switch
        {
            HttpStatusCode.Conflict => new CardNexusOfferChangedException("The offer changed in the meantime. Look at it again before you answer."),
            HttpStatusCode.NotFound => new CardNexusOfferChangedException("CardNexus doesn't have this offer any more."),
            HttpStatusCode.UnprocessableEntity => new CardNexusOfferChangedException($"CardNexus can't take that answer: {failure.Message}"),
            _ => failure,
        };
    }

    private static void CheckTotal(CardNexusOffer row, decimal? total)
    {
        if (total is not decimal amount || amount <= 0m || decimal.Round(amount, 2) != amount)
            throw new CheckoutException(400, "Type an amount with two decimals at most.");
        if (amount > row.OriginalAmount || amount < row.OriginalAmount * MinShare)
            throw new CheckoutException(400, $"A counter-offer is between {row.OriginalAmount * MinShare:0.00} and {row.OriginalAmount:0.00} {row.Currency}.");
    }

    private void Log(CardNexusOffer row, CardNexusSettings account, string action, decimal? total, AuditActor who)
    {
        var what = action switch
        {
            "accept" => $"accepted at {row.OfferedAmount:0.00} {row.Currency}",
            "decline" => $"of {row.OfferedAmount:0.00} {row.Currency} declined",
            "counter" => $"of {row.OfferedAmount:0.00} countered with {total:0.00} {row.Currency}",
            _ => "cancelled",
        };
        AuditLog.Write(factory, AuditKinds.CardNexus, who, $"CardNexus offer from {row.BuyerUsername} {what}.", siteId: account.SiteId,
            amount: action == "counter" ? total : row.OfferedAmount,
            details: new { offerId = row.OfferId, proposalId = row.ProposalId, action, original = row.OriginalAmount });
    }

    private CardNexusOffer Load(int id)
    {
        using var ctx = factory.CreateDbContext();
        return ctx.CardNexusOffers.AsNoTracking().FirstOrDefault(o => o.Id == id) ?? throw new CheckoutException(404, "Offer not found.");
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static DateTime Utc(DateTime d) => d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : DateTime.SpecifyKind(d, DateTimeKind.Utc);
    private static string? Cut(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
