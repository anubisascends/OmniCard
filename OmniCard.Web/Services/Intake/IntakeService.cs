using OmniCard.Shared.Pricing;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Storage;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services.BuyList;

namespace OmniCard.Web.Services.Intake;

/// <summary>An intake request that can't be done. <see cref="StatusCode"/> is the HTTP status to answer
/// with; <see cref="Quote"/> carries the fresh quote when the prices moved under the staff member (409).</summary>
public sealed class IntakeException(string message, int statusCode = 400, IntakeQuoteDto? quote = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public IntakeQuoteDto? Quote { get; } = quote;
}

/// <summary>
/// Buying singles over the counter. <see cref="Quote"/> prices scanned cards from the catalog (market or
/// low) with the admin's <see cref="IntakeSettings"/>; <see cref="Accept"/> prices them again, records the
/// buy (<see cref="IntakeRecord"/> + lines, for the audit), credits the customer for trade-paid cards and
/// puts the copies into the intake location as lots costed at what was paid. Like a scan commit, the
/// cards carry the tags settled during scan review (rule tags included, minus any the reviewer removed),
/// so tag rules aren't run again here. Copies still wanted on the Buy List price at its rate, go to its
/// set-aside location and count down; a line only partly wanted is split so each part keeps its own cost.
/// </summary>
public sealed class IntakeService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IIntakeSettingsService settingsService,
    ICardService cardService,
    ScanCommitService commits,
    StoreCreditService storeCredit,
    BuyListService buyList,
    ILogger<IntakeService> logger,
    IBulkPricingSettingsService? bulkPricing = null)
{
    private sealed record PricedLine(
        IntakeQuoteLineRequest Request, CardGame Game, IntakePricingInput Input, IntakePricedLine Priced, BuyListAllocation BuyList);

    /// <summary>What a bought line becomes: all of it, or its wanted and ordinary copies separately.</summary>
    private sealed record BoughtPart(PricedLine Line, int Quantity, bool OnBuyList, decimal UnitPaid);

    /// <summary>The lots an intake made (to match them to customer buy lists).</summary>
    public IReadOnlyList<int> LotIdsOf(int intakeId)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.IntakeLines.AsNoTracking().Where(l => l.IntakeId == intakeId && l.LotId != null)
            .Select(l => l.LotId!.Value).Distinct().ToList();
    }

    public IntakeQuoteDto Quote(IntakeQuoteRequest request) =>
        Quote(request.PriceBasis, request.Lines, settingsService.Get(), request.SiteId ?? Site.DefaultSiteId).Dto;

    /// <summary>The intake location of <paramref name="siteId"/>: its own entry in
    /// <see cref="IntakeSettings.SiteLocationIds"/>, else the older single location when that is at this
    /// site; null when the site has none (or it was deleted or moved to another site).</summary>
    public int? LocationFor(IntakeSettings settings, int siteId)
    {
        using var db = dbFactory.CreateDbContext();
        return LocationFor(db, settings, siteId);
    }

    public static int? LocationFor(OmniCardDbContext db, IntakeSettings settings, int siteId)
    {
        bool AtSite(int locationId) => db.StorageContainers.Any(c => c.Id == locationId && c.SiteId == siteId);
        if (settings.SiteLocationIds.TryGetValue(siteId, out var own) && AtSite(own)) return own;
        return settings.LocationId is int legacy && AtSite(legacy) ? legacy : null;
    }

    /// <summary>Saves Settings ▸ Intake. <paramref name="incoming"/>'s <see cref="IntakeSettings.LocationId"/>
    /// is the intake location of <paramref name="siteId"/> (null = that location's own site, else the
    /// default site); every other site keeps its own.</summary>
    /// <returns>The site whose location was saved.</returns>
    /// <exception cref="IntakeException">The location isn't at that site.</exception>
    public int SaveSettings(IntakeSettings incoming, int? siteId)
    {
        var current = settingsService.Get();
        using var db = dbFactory.CreateDbContext();
        int? SiteOf(int locationId) =>
            db.StorageContainers.Where(c => c.Id == locationId).Select(c => (int?)c.SiteId).FirstOrDefault();

        var wanted = incoming.LocationId;
        var site = siteId ?? (wanted is int chosen ? SiteOf(chosen) : null) ?? Site.DefaultSiteId;
        incoming.LocationId = current.LocationId;
        incoming.SiteLocationIds = new Dictionary<int, int>(current.SiteLocationIds);
        if (LocationFor(db, current, site) != wanted)
        {
            if (wanted is int location)
            {
                if (SiteOf(location) != site)
                    throw new IntakeException("That location isn't at this site.");
                incoming.SiteLocationIds[site] = location;
            }
            else
                incoming.SiteLocationIds.Remove(site);
            // The older single location gives way once its site has its own (or it's gone).
            if (incoming.LocationId is int legacy && (SiteOf(legacy) is not int legacySite || legacySite == site))
                incoming.LocationId = null;
        }
        settingsService.Save(incoming);
        return site;
    }

    private (IntakeQuoteDto Dto, List<PricedLine> Lines, IntakeTotals Totals) Quote(
        string priceBasis, IReadOnlyList<IntakeQuoteLineRequest> lines, IntakeSettings settings, int siteId)
    {
        var basis = ParseBasis(priceBasis);
        var games = new List<CardGame>(lines.Count);
        foreach (var line in lines)
            games.Add(LocationsController.ParseGame(line.Item.Game)
                ?? throw new IntakeException($"Unknown game '{line.Item.Game}'"));

        var (market, low) = LookupPrices(lines, games);
        // Bought cards go to the buying site's intake location, so its want list applies (with the global one).
        int? site = siteId;
        // A card left out claims no wanted copies, so a later copy of it can take them.
        var allocations = buyList.Allocate(lines.Select((l, i) => new BuyListCandidate(
            games[i], l.Item.Name, l.Item.GameCardId, l.Item.IsFoil, l.Excluded == true ? 0 : Math.Max(1, l.Item.Quantity),
            site)).ToList());
        var bulkRules = bulkPricing?.Rules ?? BulkRules.None;
        var priced = new List<PricedLine>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var key = (games[i], line.Item.GameCardId, line.Item.IsFoil);
            var input = new IntakePricingInput(
                // A card the catalog has no price for stays null (not 0) so it's flagged for a manual price.
                market.TryGetValue(key, out var marketPrice) ? marketPrice : null,
                low.TryGetValue(key, out var lowPrice) ? lowPrice : null,
                line.ManualPrice is { } m ? Math.Round(m, 2) : null,
                line.Item.Condition, Math.Max(1, line.Item.Quantity), line.Excluded, ParsePayout(line.Payout),
                allocations[i].Copies,
                bulkRules.RuleFor(games[i], line.Item.IsFoil, line.Item.FoilType)?.Threshold);
            priced.Add(new PricedLine(line, games[i], input, IntakePricing.PriceLine(input, settings, basis), allocations[i]));
        }

        var hasBuyListCopies = priced.Any(p => !p.Priced.Excluded && p.Priced.BuyListCopies > 0);
        var buyListCash = settings.BuyListCashPercent ?? settings.CashPercent;
        var buyListTrade = settings.BuyListTradePercent ?? settings.TradePercent;
        var totals = IntakePricing.Totals(priced.Select(p => (p.Input, p.Priced)).ToList(), settings);
        var dto = new IntakeQuoteDto
        {
            Lines = priced.Select(p => new IntakeQuoteLineDto
            {
                MarketPrice = p.Input.MarketPrice,
                LowPrice = p.Input.LowPrice,
                BasePrice = p.Priced.BasePrice,
                IsManualPrice = p.Priced.IsManualPrice,
                UsedMarketFallback = p.Priced.UsedMarketFallback,
                ConditionPercent = p.Priced.ConditionPercent,
                IsBulk = p.Priced.IsBulk,
                Excluded = p.Priced.Excluded,
                NeedsPrice = p.Priced.NeedsPrice,
                CashUnit = p.Priced.CashTotal(p.Input.Quantity) / p.Input.Quantity,
                TradeUnit = p.Priced.TradeTotal(p.Input.Quantity) / p.Input.Quantity,
                BuyList = p.BuyList.Hit,
                BuyListCopies = p.Priced.BuyListCopies,
            }).ToList(),
            CardCount = totals.CardCount,
            MarketTotal = totals.MarketTotal,
            CashOffer = totals.CashOffer,
            TradeOffer = totals.TradeOffer,
            CashPaid = totals.CashPaid,
            TradePaid = totals.TradePaid,
            CashPercent = settings.CashPercent,
            TradePercent = settings.TradePercent,
            SingleOffer = settings.CashPercent == settings.TradePercent && (!hasBuyListCopies || buyListCash == buyListTrade),
            NeedsPrices = priced.Any(p => p.Priced.NeedsPrice),
            BuyListRateApplied = hasBuyListCopies
                && (buyListCash != settings.CashPercent || buyListTrade != settings.TradePercent),
        };
        return (dto, priced, totals);
    }

    /// <summary>Per-copy market and low prices keyed by (game, card id, foil), one lookup per game+finish.</summary>
    private (Dictionary<(CardGame, string, bool), decimal> Market, Dictionary<(CardGame, string, bool), decimal> Low)
        LookupPrices(IReadOnlyList<IntakeQuoteLineRequest> lines, List<CardGame> games)
    {
        var market = new Dictionary<(CardGame, string, bool), decimal>();
        var low = new Dictionary<(CardGame, string, bool), decimal>();
        var groups = lines.Select((l, i) => (Game: games[i], l.Item.GameCardId, l.Item.IsFoil))
            .Where(k => !string.IsNullOrEmpty(k.GameCardId))
            .GroupBy(k => (k.Game, k.IsFoil));
        foreach (var group in groups)
        {
            var (game, isFoil) = group.Key;
            var ids = group.Select(k => k.GameCardId).Distinct().ToList();
            var service = cardService.GetGameService(game);
            foreach (var (id, price) in service.GetCurrentPrices(ids, isFoil))
                market[(game, id, isFoil)] = price;
            if (service is ILowPriceSource lows)
                foreach (var (id, price) in lows.GetLowPrices(ids, isFoil))
                    low[(game, id, isFoil)] = price;
        }
        return (market, low);
    }

    /// <summary>Buys the included cards into the buying site's intake location (<see cref="LocationFor"/>).
    /// The caller has checked the user may write to it; <paramref name="canWriteLocation"/> decides whether wanted
    /// copies may go to a Buy List set-aside location (refused, they stay in the intake location).</summary>
    /// <exception cref="IntakeException">Nothing to buy, missing prices/customer/location (400/409), or the
    /// totals no longer match what the seller was shown (409, with the fresh quote).</exception>
    public IntakeAcceptResultDto Accept(IntakeAcceptRequest request, int? userId, string userName, Func<int, bool>? canWriteLocation = null)
    {
        var settings = settingsService.Get();
        var siteId = request.SiteId ?? Site.DefaultSiteId;
        int locationId;
        using (var lookup = dbFactory.CreateDbContext())
            locationId = LocationFor(lookup, settings, siteId)
                ?? throw new IntakeException("No intake location is set for this site. An administrator can choose one in Settings ▸ Intake.", 409);

        var (quote, lines, totals) = Quote(request.PriceBasis, request.Lines, settings, siteId);
        var bought = lines.Where(l => !l.Priced.Excluded).ToList();
        if (bought.Count == 0)
            throw new IntakeException("There are no cards to buy.");
        if (quote.NeedsPrices)
            throw new IntakeException("Every card needs a price before it can be bought.");
        if (totals.CashPaid != request.ExpectedCashPaid || totals.TradePaid != request.ExpectedTradePaid)
            throw new IntakeException("Prices changed since the quote was shown. Review the new totals.", 409, quote);

        using var db = dbFactory.CreateDbContext();
        var location = db.StorageContainers.AsNoTracking().FirstOrDefault(c => c.Id == locationId)
            ?? throw new IntakeException("The intake location no longer exists. An administrator can choose another in Settings ▸ Intake.", 409);

        string? customerName = null;
        if (request.CustomerId is int customerId)
            customerName = db.Customers.AsNoTracking().Where(c => c.Id == customerId).Select(c => c.Name).FirstOrDefault()
                ?? throw new IntakeException("Customer not found.", 404);
        if (totals.TradePaid > 0 && request.CustomerId is null)
            throw new IntakeException("Choose a customer to receive the store credit.");

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (note is { Length: > IntakeRecord.MaxNoteLength }) note = note[..IntakeRecord.MaxNoteLength];

        var record = new IntakeRecord
        {
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = userId,
            CreatedByName = userName,
            CustomerId = request.CustomerId,
            CustomerName = customerName,
            PriceBasis = ParseBasis(request.PriceBasis),
            CashPercent = settings.CashPercent,
            TradePercent = settings.TradePercent,
            SiteId = location.SiteId,
            LocationId = locationId,
            LocationName = location.Name,
            CardCount = totals.CardCount,
            MarketTotal = totals.MarketTotal,
            CashPaid = totals.CashPaid,
            TradePaid = totals.TradePaid,
            Note = note,
            SettingsJson = JsonSerializer.Serialize(settings, IntakeSettingsService.JsonOptions),
        };

        var parts = bought.SelectMany(SplitForBuyList).ToList();
        var setAside = bought.Select(l => l.Game).Distinct().ToDictionary(g => g, g => buyList.SetAsideLocation(g, location.SiteId));
        var targets = parts.Select(p => SetAsideTarget(p, setAside, canWriteLocation)).ToList();

        var recordLines = parts.Select((part, i) =>
        {
            var l = part.Line;
            return new IntakeLine
            {
                Game = l.Game,
                GameCardId = l.Request.Item.GameCardId,
                Name = l.Request.Item.Name,
                SetCode = l.Request.Item.SetCode,
                SetName = l.Request.Item.SetName,
                CollectorNumber = l.Request.Item.CollectorNumber,
                IsFoil = l.Request.Item.IsFoil,
                FoilType = l.Request.Item.IsFoil ? l.Request.Item.FoilType : null,
                Condition = string.IsNullOrWhiteSpace(l.Request.Item.Condition) ? "NM" : l.Request.Item.Condition,
                Language = CardLanguages.ToStored(CardLanguages.Normalize(l.Request.Item.Language)),
                Quantity = part.Quantity,
                MarketPrice = l.Input.MarketPrice,
                LowPrice = l.Input.LowPrice,
                BasePrice = l.Priced.BasePrice!.Value,
                IsManualPrice = l.Priced.IsManualPrice,
                ConditionPercent = l.Priced.ConditionPercent,
                IsBulk = l.Priced.IsBulk,
                Payout = l.Input.Payout,
                UnitPaid = part.UnitPaid,
                OnBuyList = part.OnBuyList,
                SetAsideLocationName = targets[i]?.Name,
            };
        }).ToList();

        // The record and its lines land together.
        using (var tx = db.Database.BeginTransaction())
        {
            db.Intakes.Add(record);
            db.SaveChanges();
            foreach (var line in recordLines) line.IntakeId = record.Id;
            db.IntakeLines.AddRange(recordLines);
            db.SaveChanges();
            tx.Commit();
        }

        // Then the cards themselves, costed at what was paid per copy, each location's lots written together.
        // A failure here undoes the record and any lots already written, so the audit never shows a buy whose
        // cards aren't in inventory. The store credit comes last: once in the ledger, an entry is never taken out.
        decimal? balance = null;
        var lotIds = new int[parts.Count];
        try
        {
            var groups = Enumerable.Range(0, parts.Count).GroupBy(i => targets[i]?.Id ?? locationId);
            foreach (var group in groups)
            {
                var indexes = group.ToList();
                var created = commits.Commit(group.Key, indexes.Select(i => parts[i].Line.Request.Item with
                {
                    Quantity = parts[i].Quantity,
                    PurchasePrice = parts[i].UnitPaid,
                    Tags = parts[i].Line.Request.Item.Tags,
                }).ToList());
                for (var i = 0; i < indexes.Count; i++) lotIds[indexes[i]] = created[i];
            }
            if (request.CustomerId is int sellerId)
                balance = storeCredit.Locked(() =>
                {
                    if (totals.TradePaid <= 0) return StoreCreditService.Balance(db, sellerId);
                    var after = StoreCreditService.Post(db, sellerId, totals.TradePaid, StoreCreditType.TradeInBuylist,
                        $"Intake #{record.Id}", userId, userName, intakeId: record.Id);
                    db.SaveChanges();
                    return after;
                });
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            db.Intakes.Where(i => i.Id == record.Id).ExecuteDelete();
            var written = lotIds.Where(id => id != 0).ToList();
            db.Lots.Where(l => written.Contains(l.Id)).ExecuteDelete();
            if (ex is LocationRuleException)
                throw new IntakeException(ex.Message, 409);
            throw;
        }

        buyList.Consume(bought.Select(l => l.BuyList));

        try
        {
            for (var i = 0; i < recordLines.Count; i++) recordLines[i].LotId = lotIds[i];
            db.SaveChanges();
            var source = $"Intake #{record.Id}";
            var bookedLots = lotIds.ToList();
            db.Lots.Where(l => bookedLots.Contains(l.Id)).ExecuteUpdate(s => s.SetProperty(l => l.Source, source));
        }
        catch (Exception ex)
        {
            // The buy is complete; only its cross-links failed — log rather than fail the request.
            logger.LogWarning(ex, "Intake {IntakeId}: linking lines to their lots failed", record.Id);
        }

        logger.LogInformation("Intake {IntakeId} by {User}: {Cards} card(s), cash {Cash}, trade {Trade}",
            record.Id, userName, totals.CardCount, totals.CashPaid, totals.TradePaid);
        return new IntakeAcceptResultDto(record.Id, totals.CardCount, totals.CashPaid, totals.TradePaid, balance,
            BuyListSummary(parts, targets, setAside))
        {
            CustomerId = record.CustomerId,
        };
    }

    private static IEnumerable<BoughtPart> SplitForBuyList(PricedLine line)
    {
        var wanted = line.Priced.BuyListCopies;
        var ordinary = line.Input.Quantity - wanted;
        if (wanted > 0) yield return new BoughtPart(line, wanted, true, line.Priced.BuyListPaidUnit(line.Input.Payout));
        if (ordinary > 0) yield return new BoughtPart(line, ordinary, false, line.Priced.PaidUnit(line.Input.Payout));
    }

    private static (int Id, string Name)? SetAsideTarget(
        BoughtPart part, Dictionary<CardGame, (int Id, string Name)?> setAside, Func<int, bool>? canWriteLocation)
    {
        if (!part.OnBuyList || setAside[part.Line.Game] is not { } location) return null;
        return canWriteLocation?.Invoke(location.Id) == false ? null : location;
    }

    private static BuyListCommitResultDto? BuyListSummary(
        List<BoughtPart> parts, List<(int Id, string Name)?> targets, Dictionary<CardGame, (int Id, string Name)?> setAside)
    {
        var wanted = parts.Where(p => p.OnBuyList).ToList();
        if (wanted.Count == 0) return null;
        var names = targets.OfType<(int Id, string Name)>().Select(t => t.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var moved = parts.Where((_, i) => targets[i] is not null).Sum(p => p.Quantity);
        var refused = parts.Where((p, i) => p.OnBuyList && targets[i] is null && setAside[p.Line.Game] is not null).Sum(p => p.Quantity);
        return new BuyListCommitResultDto(wanted.Sum(p => p.Quantity), moved, names, refused);
    }

    /// <summary>Intake history, newest first, optionally narrowed to one customer or staff member, and to
    /// buys at <paramref name="siteIds"/> (null = every site).</summary>
    public IntakePageDto List(int page, int pageSize, int? customerId, int? userId, DateTime? from, DateTime? to,
        IReadOnlyCollection<int>? siteIds = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 200);
        page = Math.Max(0, page);
        using var db = dbFactory.CreateDbContext();
        var query = db.Intakes.AsNoTracking();
        if (siteIds is not null) query = query.Where(i => siteIds.Contains(i.SiteId));
        if (customerId is int c) query = query.Where(i => i.CustomerId == c);
        if (userId is int u) query = query.Where(i => i.CreatedByUserId == u);
        if (from is DateTime f) query = query.Where(i => i.CreatedAt >= f);
        if (to is DateTime t) query = query.Where(i => i.CreatedAt < t);
        var total = query.Count();
        var siteNames = SiteNames(db);
        var items = query.OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Skip(page * pageSize).Take(pageSize).AsEnumerable().Select(r => ToSummary(r, siteNames)).ToList();
        return new IntakePageDto(items, total);
    }

    public IntakeDetailDto? Get(int id)
    {
        using var db = dbFactory.CreateDbContext();
        var record = db.Intakes.AsNoTracking().FirstOrDefault(i => i.Id == id);
        if (record is null) return null;
        var lines = db.IntakeLines.AsNoTracking().Where(l => l.IntakeId == id).OrderBy(l => l.Id).ToList();

        IntakeSettings? settings = null;
        try { settings = JsonSerializer.Deserialize<IntakeSettings>(record.SettingsJson, IntakeSettingsService.JsonOptions); }
        catch (JsonException) { }

        return new IntakeDetailDto
        {
            Summary = ToSummary(record, SiteNames(db)),
            CashPercent = record.CashPercent,
            TradePercent = record.TradePercent,
            LocationId = record.LocationId,
            Note = record.Note,
            Settings = settings is null ? null : ToDto(settings, locationName: record.LocationName),
            Lines = lines.Select(l => new IntakeLineDto
            {
                Id = l.Id,
                Game = l.Game.ToString(),
                GameCardId = l.GameCardId,
                Name = l.Name,
                SetCode = l.SetCode,
                SetName = l.SetName,
                CollectorNumber = l.CollectorNumber,
                IsFoil = l.IsFoil,
                FoilType = l.FoilType,
                Condition = l.Condition,
                Language = l.Language,
                Quantity = l.Quantity,
                MarketPrice = l.MarketPrice,
                LowPrice = l.LowPrice,
                BasePrice = l.BasePrice,
                IsManualPrice = l.IsManualPrice,
                ConditionPercent = l.ConditionPercent,
                IsBulk = l.IsBulk,
                Payout = l.Payout.ToString(),
                UnitPaid = l.UnitPaid,
                LotId = l.LotId,
                OnBuyList = l.OnBuyList,
                SetAsideLocationName = l.SetAsideLocationName,
            }).ToList(),
        };
    }

    private static Dictionary<int, string> SiteNames(OmniCardDbContext db) =>
        db.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);

    private static IntakeSummaryDto ToSummary(IntakeRecord r, IReadOnlyDictionary<int, string> siteNames) => new()
    {
        Id = r.Id,
        // SQL Server hands DateTimes back unspecified; mark them UTC so the browser shows local time.
        CreatedAt = DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc),
        CreatedByName = r.CreatedByName,
        CustomerId = r.CustomerId,
        CustomerName = r.CustomerName,
        PriceBasis = r.PriceBasis.ToString(),
        LocationName = r.LocationName,
        SiteId = r.SiteId,
        SiteName = siteNames.GetValueOrDefault(r.SiteId),
        CardCount = r.CardCount,
        MarketTotal = r.MarketTotal,
        CashPaid = r.CashPaid,
        TradePaid = r.TradePaid,
    };

    public static IntakeSettingsDto ToDto(IntakeSettings s, string? locationName) => new()
    {
        CashPercent = s.CashPercent,
        TradePercent = s.TradePercent,
        BuyListCashPercent = s.BuyListCashPercent,
        BuyListTradePercent = s.BuyListTradePercent,
        ConditionPercents = s.ConditionPercents,
        BulkThreshold = s.BulkThreshold,
        BulkMode = s.BulkMode.ToString(),
        BulkRate = s.BulkRate,
        RoundingStep = s.RoundingStep,
        RoundingScope = s.RoundingScope.ToString(),
        LocationId = s.LocationId,
        LocationName = locationName,
        CustomerView = new IntakeCustomerViewDto
        {
            ShowCardImages = s.CustomerView.ShowCardImages,
            ShowCardDetails = s.CustomerView.ShowCardDetails,
            ShowCardPrices = s.CustomerView.ShowCardPrices,
            ShowCardOffers = s.CustomerView.ShowCardOffers,
            ShowMarketTotal = s.CustomerView.ShowMarketTotal,
        },
    };

    public static IntakeSettings FromDto(IntakeSettingsDto d) => new()
    {
        CashPercent = d.CashPercent,
        TradePercent = d.TradePercent,
        BuyListCashPercent = d.BuyListCashPercent,
        BuyListTradePercent = d.BuyListTradePercent,
        ConditionPercents = new Dictionary<string, decimal>(d.ConditionPercents, StringComparer.OrdinalIgnoreCase),
        BulkThreshold = d.BulkThreshold,
        BulkMode = Enum.TryParse<IntakeBulkMode>(d.BulkMode, true, out var mode) ? mode : IntakeBulkMode.FlatRate,
        BulkRate = d.BulkRate,
        RoundingStep = d.RoundingStep,
        RoundingScope = Enum.TryParse<IntakeRoundingScope>(d.RoundingScope, true, out var scope) ? scope : IntakeRoundingScope.Total,
        LocationId = d.LocationId,
        CustomerView = new IntakeCustomerView
        {
            ShowCardImages = d.CustomerView.ShowCardImages,
            ShowCardDetails = d.CustomerView.ShowCardDetails,
            ShowCardPrices = d.CustomerView.ShowCardPrices,
            ShowCardOffers = d.CustomerView.ShowCardOffers,
            ShowMarketTotal = d.CustomerView.ShowMarketTotal,
        },
    };

    private static IntakePriceBasis ParseBasis(string? value) =>
        Enum.TryParse<IntakePriceBasis>(value, true, out var basis) ? basis : IntakePriceBasis.Market;

    private static IntakePayout ParsePayout(string? value) =>
        Enum.TryParse<IntakePayout>(value, true, out var payout) ? payout : IntakePayout.Cash;
}
