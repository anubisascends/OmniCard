using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.CustomerHolds;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Lists;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;
using OmniCard.Shared.CustomerHolds;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Lists;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Services.CustomerHolds;

/// <summary>A customer buy list or hold request that can't be done; maps to HTTP <see cref="StatusCode"/>.</summary>
public sealed class CustomerHoldException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>A card a customer adds to their own list at a kiosk.</summary>
/// <param name="MaxOpen">Open requests the customer may have.</param>
/// <param name="Note">The customer's own words.</param>
public sealed record KioskWant(int MaxOpen, string? Note);

/// <summary>
/// Customer buy lists and the copies held for them. Cards coming into stock are matched to open requests
/// (<see cref="MatchNewLots"/>, called by every card-in path next to the tag rules) and flagged as pending holds; staff
/// confirm, contact, extend, fulfil or release them. Held copies are reserved
/// (<see cref="StockAvailability.CustomerHeldCopies"/>), and copies a released hold frees go to the next customer
/// waiting. Holds on lots that left stock are cancelled by <see cref="Reconcile"/>. Singleton: one lock covers every
/// write, so two card-ins can't hand the same copy to two customers.
/// </summary>
public sealed class CustomerHoldService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ICustomerHoldSettingsService settingsService,
    SellableStockService stock,
    ILogger<CustomerHoldService> logger,
    TimeProvider? clock = null,
    OmniCard.Web.Data.AppEdition? edition = null)
{
    /// <summary>The name written on holds the server let go by itself.</summary>
    public const string SystemName = "OmniCard";

    private const int HistoryTake = 50;

    private readonly object _lock = new();
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    // ── Requests ──────────────────────────────────────────────────────────────────────────────

    /// <summary>Requests of one customer or every customer: open ones, or the fulfilled and cancelled ones.</summary>
    public CustomerBuyListPageDto Items(int? customerId, CardGame? game, bool closed, int? siteId = null)
    {
        using var ctx = dbFactory.CreateDbContext();
        var scope = ctx.CustomerBuyListItems.AsNoTracking().AsQueryable();
        if (customerId is int c) scope = scope.Where(i => i.CustomerId == c);
        if (game is CardGame g) scope = scope.Where(i => i.Game == g);
        if (siteId is int s) scope = scope.Where(i => i.SiteId == null || i.SiteId == s);
        var open = scope.Where(i => i.Status == CustomerBuyListItemStatus.Active || i.Status == CustomerBuyListItemStatus.PartiallyMatched);
        var shut = scope.Where(i => i.Status == CustomerBuyListItemStatus.Fulfilled || i.Status == CustomerBuyListItemStatus.Cancelled);
        var rows = (closed ? shut : open).ToList();
        var items = ItemDtos(ctx, rows)
            .OrderBy(i => i.CustomerName, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(i => PriorityRank(i.Priority)).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new CustomerBuyListPageDto(items, closed ? open.Count() : items.Count, closed ? items.Count : shut.Count());
    }

    /// <summary>One customer's requests (open and closed), their holds now and the last ones resolved.</summary>
    public CustomerBuyListOverviewDto Overview(int customerId, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            if (!ctx.Customers.Any(c => c.Id == customerId)) throw new CustomerHoldException(404, "Customer not found.");
            Reconcile(ctx);
            var items = ctx.CustomerBuyListItems.AsNoTracking().Where(i => i.CustomerId == customerId).ToList();
            var active = ctx.CustomerBuyListMatches.AsNoTracking()
                .Where(m => m.CustomerId == customerId && CustomerBuyListMatch.ActiveStatuses.Contains(m.Status))
                .OrderBy(m => m.CreatedAt).ToList();
            var history = ctx.CustomerBuyListMatches.AsNoTracking()
                .Where(m => m.CustomerId == customerId && !CustomerBuyListMatch.ActiveStatuses.Contains(m.Status))
                .OrderByDescending(m => m.ResolvedAt).ThenByDescending(m => m.Id).Take(HistoryTake).ToList();
            var dtos = HoldDtos(ctx, active.Concat(history).ToList(), access);
            return new CustomerBuyListOverviewDto(
                ItemDtos(ctx, items)
                    .OrderBy(i => i.Status is "Fulfilled" or "Cancelled" ? 1 : 0)
                    .ThenByDescending(i => PriorityRank(i.Priority)).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                dtos.Where(d => d.Active).Where(d => Visible(d, access)).ToList(),
                dtos.Where(d => !d.Active).Where(d => Visible(d, access)).ToList());
        }
    }

    /// <summary>Adds a card to a customer's list. The same card asked for the same way (printing, finish) and still
    /// open gets its quantity raised instead.</summary>
    /// <param name="kiosk">Set when the customer adds it themselves at a kiosk: lower limits, and their own note.</param>
    public CustomerBuyListItemDto Add(CustomerBuyListItemCreateRequest request, string? userName, KioskWant? kiosk = null)
    {
        if (LocationsController.ParseGame(request.Game) is not { } game)
            throw new CustomerHoldException(400, $"Unknown game '{request.Game}'");
        var name = request.Name.Trim();
        var cardId = request.GameCardId.Trim();
        if (name.Length == 0 || cardId.Length == 0) throw new CustomerHoldException(400, "Pick a card to add.");
        if (name.Length > CustomerBuyListItem.MaxNameLength) throw new CustomerHoldException(400, "That card name is too long.");
        var specificity = ParseEnum(request.MatchSpecificity, CustomerBuyListMatchSpecificity.AnyPrinting);
        var finish = ParseEnum(request.Finish, CustomerBuyListFinish.Any);
        var maxQuantity = kiosk is null ? CustomerBuyListItem.MaxQuantity : CustomerBuyListItem.MaxKioskQuantity;
        var quantity = Math.Clamp(request.DesiredQuantity, 1, maxQuantity);
        var priority = ParseEnum(request.Priority, BuyListPriority.Normal);
        var matchName = BuyListMatcher.BaseName(name);
        var now = Now;

        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            if (!ctx.Customers.Any(c => c.Id == request.CustomerId)) throw new CustomerHoldException(404, "Customer not found.");
            RequireSite(ctx, request.SiteId);
            var same = ctx.CustomerBuyListItems.Where(i => i.CustomerId == request.CustomerId && i.Game == game
                && i.SiteId == request.SiteId && i.MatchSpecificity == specificity && i.Finish == finish && i.IncludeSlabs == request.IncludeSlabs
                && (i.Status == CustomerBuyListItemStatus.Active || i.Status == CustomerBuyListItemStatus.PartiallyMatched));
            // Asking again at a kiosk for something that lapsed starts a new request: a lapsed one takes no copies.
            if (kiosk is not null) same = same.Where(i => i.ExpiresAt == null || i.ExpiresAt > now);
            var existing = specificity == CustomerBuyListMatchSpecificity.ExactPrinting
                ? same.FirstOrDefault(i => i.GameCardId == cardId)
                : same.FirstOrDefault(i => i.MatchName == matchName);
            if (existing is not null)
            {
                // Staff may have written down more than a kiosk allows: never lower it.
                existing.DesiredQuantity = Math.Max(existing.DesiredQuantity, Math.Min(existing.DesiredQuantity + quantity, maxQuantity));
                if (kiosk is not null) existing.CustomerNote = CleanNote(kiosk.Note) ?? existing.CustomerNote;
                if (priority > existing.Priority) existing.Priority = priority;
                existing.Notes = CleanNote(request.Notes) ?? existing.Notes;
                existing.UpdatedAt = now;
                RefreshStatus(ctx, existing);
                ctx.SaveChanges();
                return ItemDtos(ctx, [existing])[0] with { Merged = true };
            }

            if (kiosk is not null && ctx.CustomerBuyListItems.Count(i => i.CustomerId == request.CustomerId
                    && (i.Status == CustomerBuyListItemStatus.Active || i.Status == CustomerBuyListItemStatus.PartiallyMatched)) >= kiosk.MaxOpen)
                throw new CustomerHoldException(409, $"Your list is full ({kiosk.MaxOpen} cards). Remove one to add another.");

            var item = new CustomerBuyListItem
            {
                CustomerId = request.CustomerId,
                CustomerNote = CleanNote(kiosk?.Note),
                AddedAtKiosk = kiosk is not null,
                Game = game,
                SiteId = request.SiteId,
                Name = name,
                MatchName = matchName,
                GameCardId = cardId,
                SetCode = request.SetCode,
                SetName = request.SetName,
                CollectorNumber = request.CollectorNumber,
                ImageUri = request.ImageUri,
                MatchSpecificity = specificity,
                Finish = finish,
                IncludeSlabs = request.IncludeSlabs,
                MinCondition = CustomerHoldMath.NormalizeCondition(request.MinCondition),
                MaxPrice = CleanPrice(request.MaxPrice),
                Priority = priority,
                DesiredQuantity = quantity,
                Notes = CleanNote(request.Notes),
                ExpiresAt = request.ExpiresAt?.ToUniversalTime(),
                CreatedByName = userName,
                CreatedAt = now,
                UpdatedAt = now,
            };
            ctx.CustomerBuyListItems.Add(item);
            ctx.SaveChanges();
            return ItemDtos(ctx, [item])[0];
        }
    }

    /// <summary>Edits a request. Cancelling it releases its holds (the copies go to the next customer, returned as
    /// new holds). The quantity can't drop below what was had plus what is held.</summary>
    public (CustomerBuyListItemDto Item, IReadOnlyList<CustomerHoldDto> Cascaded) Update(int id, CustomerBuyListItemUpdateRequest request,
        SiteAccess access, string? userName)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var item = ctx.CustomerBuyListItems.FirstOrDefault(i => i.Id == id) ?? throw new CustomerHoldException(404, "Request not found.");
            RequireSite(ctx, request.SiteId);
            var held = ActiveHolds(ctx, [item.Id]).ToList();
            var desired = Math.Clamp(request.DesiredQuantity, 1, CustomerBuyListItem.MaxQuantity);
            if (!request.Cancelled && desired < item.FulfilledQuantity + held.Sum(m => m.Quantity))
                throw new CustomerHoldException(409, $"{held.Sum(m => m.Quantity)} copies are held for this card and {item.FulfilledQuantity} were had already: release holds first to ask for fewer.");

            item.SiteId = request.SiteId;
            item.MatchSpecificity = ParseEnum(request.MatchSpecificity, CustomerBuyListMatchSpecificity.AnyPrinting);
            item.Finish = ParseEnum(request.Finish, CustomerBuyListFinish.Any);
            item.IncludeSlabs = request.IncludeSlabs;
            item.MinCondition = CustomerHoldMath.NormalizeCondition(request.MinCondition);
            item.MaxPrice = CleanPrice(request.MaxPrice);
            item.Priority = ParseEnum(request.Priority, BuyListPriority.Normal);
            item.DesiredQuantity = desired;
            item.Notes = CleanNote(request.Notes);
            item.ExpiresAt = request.ExpiresAt?.ToUniversalTime();
            item.UpdatedAt = Now;

            IReadOnlyList<CustomerHoldDto> cascaded = [];
            if (request.Cancelled)
            {
                item.Status = CustomerBuyListItemStatus.Cancelled;
                RequireWrite(ctx, held, access);
                Release(ctx, held, "Taken off the customer's list.", userName);
                ctx.SaveChanges();
                cascaded = HoldDtos(ctx, Cascade(ctx, held), access);
            }
            else
            {
                if (item.Status == CustomerBuyListItemStatus.Cancelled) item.Status = CustomerBuyListItemStatus.Active;
                RefreshStatus(ctx, item);
                ctx.SaveChanges();
            }
            return (ItemDtos(ctx, [item])[0], cascaded);
        }
    }

    /// <summary>Takes a card off a customer's list: its holds are released (the copies go to the next customer); a
    /// request with no history is deleted, else it stays on file as cancelled.</summary>
    public IReadOnlyList<CustomerHoldDto> Remove(int id, SiteAccess access, string? userName)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var item = ctx.CustomerBuyListItems.FirstOrDefault(i => i.Id == id) ?? throw new CustomerHoldException(404, "Request not found.");
            var held = ActiveHolds(ctx, [item.Id]).ToList();
            RequireWrite(ctx, held, access);
            Release(ctx, held, "Taken off the customer's list.", userName);
            var hasHistory = item.FulfilledQuantity > 0 || ctx.CustomerBuyListMatches.Any(m => m.ItemId == id
                && (m.Status == CustomerHoldStatus.Fulfilled || m.Status == CustomerHoldStatus.Released));
            if (hasHistory || held.Count > 0)
            {
                item.Status = CustomerBuyListItemStatus.Cancelled;
                item.UpdatedAt = Now;
            }
            else
            {
                ctx.CustomerBuyListItems.Remove(item);
            }
            ctx.SaveChanges();
            return HoldDtos(ctx, Cascade(ctx, held), access);
        }
    }

    // ── The customer's own list, at a kiosk ──────────────────────────────────────────────────────

    /// <summary>What a customer sees of their own list: open requests, then the latest fulfilled ones. No staff notes,
    /// priorities or places.</summary>
    public IReadOnlyList<KioskWantDto> Own(int customerId)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            Reconcile(ctx);
            var open = OwnOpen(ctx, customerId).AsNoTracking().OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id).ToList();
            var had = ctx.CustomerBuyListItems.AsNoTracking()
                .Where(i => i.CustomerId == customerId && i.Status == CustomerBuyListItemStatus.Fulfilled)
                .OrderByDescending(i => i.UpdatedAt).ThenByDescending(i => i.Id).Take(HistoryTake).ToList();
            return OwnDtos(ctx, [.. open, .. had]);
        }
    }

    public KioskWantDto AddOwn(CustomerBuyListItemCreateRequest request, KioskWant kiosk, string addedBy)
    {
        lock (_lock)
        {
            var added = Add(request, addedBy, kiosk);
            using var ctx = dbFactory.CreateDbContext();
            return OwnDtos(ctx, [ctx.CustomerBuyListItems.AsNoTracking().First(i => i.Id == added.Id)])[0] with { Merged = added.Merged };
        }
    }

    /// <summary>The customer changes what they want. Another customer's request (or a closed one) is "not found"; what
    /// staff set (site, priority, slabs, end date, their note) stays.</summary>
    public KioskWantDto UpdateOwn(int customerId, int id, KioskWantRequest request, string userName)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var item = OwnOpen(ctx, customerId).FirstOrDefault(i => i.Id == id) ?? throw new CustomerHoldException(404, "That card isn't on your list.");
            var taken = item.FulfilledQuantity + (ActiveHolds(ctx, [id]).Sum(m => (int?)m.Quantity) ?? 0);
            var desired = Math.Clamp(request.DesiredQuantity, 1, Math.Max(CustomerBuyListItem.MaxKioskQuantity, item.DesiredQuantity));
            if (desired < taken)
                throw new CustomerHoldException(409, $"You already have {taken} of these or they're on hold for you. Ask at the counter to change that.");
            item.CustomerNote = CleanNote(request.Note);
            ctx.SaveChanges();
            Update(id, new CustomerBuyListItemUpdateRequest
            {
                SiteId = item.SiteId,
                MatchSpecificity = request.MatchSpecificity ?? item.MatchSpecificity.ToString(),
                Finish = request.Finish ?? item.Finish.ToString(),
                IncludeSlabs = item.IncludeSlabs,
                MinCondition = request.MinCondition,
                MaxPrice = request.MaxPrice,
                Priority = item.Priority.ToString(),
                DesiredQuantity = desired,
                Notes = item.Notes,
                ExpiresAt = Utc(item.ExpiresAt),
            }, SiteAccess.Unrestricted, userName);
            using var after = dbFactory.CreateDbContext();
            return OwnDtos(after, [after.CustomerBuyListItems.AsNoTracking().First(i => i.Id == id)])[0];
        }
    }

    /// <summary>The customer takes a card off their own list; copies held for it go to the next customer waiting.</summary>
    public void RemoveOwn(int customerId, int id, string userName)
    {
        lock (_lock)
        {
            using (var ctx = dbFactory.CreateDbContext())
                if (!OwnOpen(ctx, customerId).Any(i => i.Id == id)) throw new CustomerHoldException(404, "That card isn't on your list.");
            Remove(id, SiteAccess.Unrestricted, userName);
        }
    }

    private static IQueryable<CustomerBuyListItem> OwnOpen(OmniCardDbContext ctx, int customerId) =>
        ctx.CustomerBuyListItems.Where(i => i.CustomerId == customerId
            && (i.Status == CustomerBuyListItemStatus.Active || i.Status == CustomerBuyListItemStatus.PartiallyMatched));

    private List<KioskWantDto> OwnDtos(OmniCardDbContext ctx, IReadOnlyList<CustomerBuyListItem> items)
    {
        var now = Now;
        var holds = ActiveHolds(ctx, items.Select(i => i.Id).ToList()).AsNoTracking().ToList().ToLookup(m => m.ItemId);
        return items.Select(i =>
        {
            var confirmed = holds[i.Id].Where(m => m.Status != CustomerHoldStatus.PendingHold).Sum(m => m.Quantity);
            return new KioskWantDto
            {
                Id = i.Id,
                Game = DtoMapping.GameId(i.Game),
                GameName = DtoMapping.GameDisplayName(i.Game),
                Name = i.Name,
                SetCode = i.SetCode,
                SetName = i.SetName,
                Number = i.CollectorNumber,
                ImageUri = i.ImageUri,
                MatchSpecificity = i.MatchSpecificity.ToString(),
                Finish = i.Finish.ToString(),
                MinCondition = i.MinCondition,
                MaxPrice = i.MaxPrice,
                DesiredQuantity = i.DesiredQuantity,
                FulfilledQuantity = i.FulfilledQuantity,
                OnHoldQuantity = confirmed,
                // A flagged copy isn't promised yet: staff may still turn it down.
                Status = i.Status == CustomerBuyListItemStatus.Fulfilled ? "Fulfilled"
                    : confirmed > 0 ? "OnHold"
                    : holds[i.Id].Any() ? "Matched"
                    : i.ExpiresAt is DateTime e && e <= now ? "Expired"
                    : "Active",
                Note = i.CustomerNote,
            };
        }).ToList();
    }

    /// <summary>Puts a pasted list on a customer's buy list: a line naming a set and number asks for that printing,
    /// the others for any printing of the card (the cheapest printing gives the art).</summary>
    public CustomerBuyListBulkResultDto Bulk(CustomerBuyListBulkRequest request, ICardGameService gameService,
        IDecklistService decklists, string? userName)
    {
        var entries = decklists.ParseDecklistPrintings(request.Text ?? "");
        if (entries.Count == 0) throw new CustomerHoldException(400, "No cards found. Write one card per line, like \"4 Lightning Bolt\".");
        if (entries.Count > 500) throw new CustomerHoldException(400, "Paste at most 500 cards at a time.");
        int added = 0, merged = 0;
        var unresolved = new List<string>();
        foreach (var entry in entries)
        {
            var match = DecklistPrintingResolver.Resolve(gameService, entry);
            if (match is null)
            {
                unresolved.Add(entry.Quantity > 1 ? $"{entry.Quantity} {entry.CardName}" : entry.CardName);
                continue;
            }
            var exact = !string.IsNullOrWhiteSpace(entry.SetCode) && !string.IsNullOrWhiteSpace(entry.CollectorNumber);
            var dto = Add(new CustomerBuyListItemCreateRequest
            {
                CustomerId = request.CustomerId,
                Game = request.Game,
                SiteId = request.SiteId,
                Name = match.Name,
                GameCardId = match.GameSpecificId ?? "",
                SetCode = match.SetCode,
                SetName = match.SetName,
                CollectorNumber = match.CollectorNumber,
                ImageUri = match.ImageUri,
                MatchSpecificity = exact ? nameof(CustomerBuyListMatchSpecificity.ExactPrinting) : nameof(CustomerBuyListMatchSpecificity.AnyPrinting),
                Finish = request.Finish,
                IncludeSlabs = request.IncludeSlabs,
                Priority = request.Priority,
                DesiredQuantity = entry.Quantity,
            }, userName);
            if (dto.Merged) merged++; else added++;
        }
        return new CustomerBuyListBulkResultDto(added, merged, unresolved);
    }

    /// <summary>Free copies in stock (in sites the caller can read) a request would take.</summary>
    public IReadOnlyList<CustomerHoldStockDto> StockFor(int itemId, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        var item = ctx.CustomerBuyListItems.AsNoTracking().FirstOrDefault(i => i.Id == itemId)
                   ?? throw new CustomerHoldException(404, "Request not found.");
        var candidates = Candidates(ctx, StockLotIds(ctx, item), ignoreHoldsOf: null);
        var siteNames = InventoryActions.SiteNames(ctx);
        var now = Now;
        candidates = candidates.Where(c => c.FreeCopies > 0 && access.CanRead(c.SiteId)
                                           && CustomerHoldMath.Takes(item, c with { MarketPrice = null }, now)).ToList();
        var lotIds = candidates.Select(c => c.LotId).ToList();
        var prices = PricesFor(lotIds);
        var places = Places(ctx, lotIds);
        var snapshots = Snapshots(ctx, lotIds);
        return candidates
            .Select(c => c with { MarketPrice = prices.GetValueOrDefault(c.LotId)?.MarketPrice })
            .Where(c => CustomerHoldMath.Takes(item, c, now))
            .Select(c =>
            {
                var place = places.GetValueOrDefault(c.LotId);
                return new CustomerHoldStockDto(c.LotId, snapshots[c.LotId].Name, place?.SetCode, place?.CollectorNumber,
                    snapshots[c.LotId].Condition, c.IsFoil,
                    c.FreeCopies, c.SiteId, siteNames.GetValueOrDefault(c.SiteId), place?.LocationName,
                    KnownPrice(prices, c.LotId));
            })
            .ToList();
    }

    /// <summary>Holds free copies already in stock for a request (staff asked, so they're held at once, not flagged).
    /// <see cref="CustomerHoldStockRequest.LotIds"/> picks the lots; none = every lot it takes.</summary>
    public CustomerHoldActionResultDto HoldStock(int itemId, CustomerHoldStockRequest request, SiteAccess access, string? userName)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var item = ctx.CustomerBuyListItems.AsNoTracking().FirstOrDefault(i => i.Id == itemId)
                       ?? throw new CustomerHoldException(404, "Request not found.");
            if (!CustomerHoldMath.IsOpen(item, Now)) throw new CustomerHoldException(409, "This request is closed.");
            var lotIds = request.LotIds is { Count: > 0 } picked ? picked.Distinct().ToList() : StockLotIds(ctx, item);
            var sites = LotSites(ctx, lotIds);
            if (lotIds.Any(id => sites.TryGetValue(id, out var site) && !access.CanWrite(site)))
                throw new CustomerHoldException(403, "You can only look at this site's stock.");
            var made = MatchLots(ctx, lotIds, onlyItemId: itemId, held: true, ignoreDeclined: true);
            if (made.Count == 0) throw new CustomerHoldException(409, "No free copies in stock match this request.");
            return new CustomerHoldActionResultDto(HoldDtos(ctx, made, access), [], []);
        }
    }

    // ── Matching ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Matches newly made lots to customers' open requests and flags the copies as pending holds. Call it from every
    /// path that creates cards (beside the tag rules). Best effort: the cards are in stock already, so a failure is
    /// logged, not thrown. Returns the holds it flagged, for the caller to show. OmniCard Personal has no customer buy
    /// lists, so nothing is held there.
    /// </summary>
    public IReadOnlyList<CustomerHoldDto> MatchNewLots(IReadOnlyCollection<int> lotIds, SiteAccess? access = null)
    {
        if (lotIds.Count == 0 || edition?.IsPersonal == true) return [];
        try
        {
            lock (_lock)
            {
                using var ctx = dbFactory.CreateDbContext();
                if (!ctx.CustomerBuyListItems.Any(i => i.Status == CustomerBuyListItemStatus.Active
                                                       || i.Status == CustomerBuyListItemStatus.PartiallyMatched))
                    return [];
                var made = MatchLots(ctx, lotIds.Distinct().ToList(), onlyItemId: null, held: false, ignoreDeclined: false);
                return made.Count == 0 ? [] : HoldDtos(ctx, made, access);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Matching {Count} new lot(s) to customer buy lists failed", lotIds.Count);
            return [];
        }
    }

    /// <summary>Matches <paramref name="lotIds"/> (in order) to open requests and writes the holds: pending, or held
    /// at once when <paramref name="held"/>. A request isn't offered a lot it let go before unless
    /// <paramref name="ignoreDeclined"/>.</summary>
    private List<CustomerBuyListMatch> MatchLots(OmniCardDbContext ctx, IReadOnlyList<int> lotIds, int? onlyItemId, bool held,
        bool ignoreDeclined)
    {
        var now = Now;
        var candidates = Candidates(ctx, lotIds, ignoreHoldsOf: null).Where(c => c.FreeCopies > 0).ToList();
        if (candidates.Count == 0) return [];
        var games = candidates.Select(c => c.Game).Distinct().ToList();
        var itemsQuery = ctx.CustomerBuyListItems.Where(i => games.Contains(i.Game)
            && (i.Status == CustomerBuyListItemStatus.Active || i.Status == CustomerBuyListItemStatus.PartiallyMatched));
        if (onlyItemId is int only) itemsQuery = itemsQuery.Where(i => i.Id == only);
        var items = itemsQuery.ToList().Where(i => CustomerHoldMath.IsOpen(i, now)).ToList();
        if (items.Count == 0) return [];

        // Only lots some request takes (price aside) are priced.
        candidates = candidates.Where(c => items.Any(i => CustomerHoldMath.Takes(i, c with { MarketPrice = null }, now))).ToList();
        if (candidates.Count == 0) return [];
        if (items.Any(i => i.MaxPrice is not null))
        {
            var prices = PricesFor(candidates.Select(c => c.LotId).ToList());
            candidates = candidates.Select(c => c with { MarketPrice = prices.GetValueOrDefault(c.LotId)?.MarketPrice }).ToList();
        }

        var itemIds = items.Select(i => i.Id).ToList();
        var heldPerItem = ActiveHolds(ctx, itemIds).AsNoTracking()
            .GroupBy(m => m.ItemId).Select(g => new { g.Key, Copies = g.Sum(m => m.Quantity) })
            .ToDictionary(x => x.Key, x => x.Copies);
        var candidateIds = candidates.Select(c => c.LotId).ToList();
        var declined = ignoreDeclined
            ? new HashSet<(int, int)>()
            : ctx.CustomerBuyListMatches.AsNoTracking()
                .Where(m => m.Status == CustomerHoldStatus.Released && candidateIds.Contains(m.LotId) && itemIds.Contains(m.ItemId))
                .Select(m => new { m.ItemId, m.LotId }).AsEnumerable().Select(m => (m.ItemId, m.LotId)).ToHashSet();

        var claims = CustomerHoldMath.Allocate(candidates, items, heldPerItem, declined, now);
        if (claims.Count == 0) return [];

        var settings = settingsService.Get();
        var snapshots = Snapshots(ctx, claims.Select(c => c.LotId).Distinct().ToList());
        var made = new List<CustomerBuyListMatch>();
        foreach (var claim in claims)
        {
            var snap = snapshots[claim.LotId];
            var match = new CustomerBuyListMatch
            {
                ItemId = claim.ItemId,
                CustomerId = claim.CustomerId,
                LotId = claim.LotId,
                Quantity = claim.Copies,
                Status = held ? CustomerHoldStatus.OnHold : CustomerHoldStatus.PendingHold,
                NameSnapshot = Truncate(snap.Name, CustomerBuyListItem.MaxNameLength),
                SetCodeSnapshot = snap.SetCode,
                CollectorNumberSnapshot = snap.CollectorNumber,
                ConditionSnapshot = snap.Condition,
                IsFoilSnapshot = snap.IsFoil,
                HoldStartedAt = held ? now : null,
                HoldExpiresAt = held ? CustomerHoldMath.ExpiryOnConfirm(settings, now) : null,
                CreatedAt = now,
            };
            ctx.CustomerBuyListMatches.Add(match);
            made.Add(match);
        }
        ctx.SaveChanges();
        foreach (var item in items.Where(i => claims.Any(c => c.ItemId == i.Id)))
            RefreshStatus(ctx, item);
        ctx.SaveChanges();
        return made;
    }

    /// <summary>The lots as hold candidates: singles still in stock, with copies nobody has (orders, kiosk and customer
    /// holds, listings) — <paramref name="ignoreHoldsOf"/>'s holds aside.</summary>
    private List<HoldCandidate> Candidates(OmniCardDbContext ctx, IReadOnlyList<int> lotIds, int? ignoreHoldsOf)
    {
        if (lotIds.Count == 0) return [];
        var ids = lotIds.Distinct().ToList();
        var rows = (from lot in ctx.Lots.AsNoTracking()
                    where ids.Contains(lot.Id) && lot.Quantity > 0 && !lot.IsMissing && !lot.IsTraded
                    join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                    where p.Category == ProductCategory.Single
                    join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                    from c in cj.DefaultIfEmpty()
                    select new
                    {
                        lot.Id, lot.Quantity, lot.Condition, Game = p.Game!.Value, GameCardId = p.GameCardId ?? "", p.Name, p.Foil,
                        SiteId = c == null ? Site.DefaultSiteId : c.SiteId, IsSlab = lot.GradingCompany != null,
                    }).ToList();
        if (rows.Count == 0) return [];
        var reserved = stock.ReservedCopies(ctx, ignoreHoldsOf);
        var listed = InventoryActions.ListedCopies(ctx, ids);
        var order = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        return rows
            .OrderBy(r => order[r.Id])
            .Select(r => new HoldCandidate(r.Id, r.Game, r.GameCardId, r.Name, r.Foil, r.Condition, r.SiteId,
                InventoryActions.Free(r.Quantity, reserved.GetValueOrDefault(r.Id), listed.GetValueOrDefault(r.Id)), IsSlab: r.IsSlab))
            .ToList();
    }

    /// <summary>Lots in stock that could be the card a request asks for (filtered exactly by <see cref="CustomerHoldMath.Takes"/> later).</summary>
    private static List<int> StockLotIds(OmniCardDbContext ctx, CustomerBuyListItem item)
    {
        var exact = item.MatchSpecificity == CustomerBuyListMatchSpecificity.ExactPrinting;
        var pattern = EscapeLike(item.MatchName) + "%";
        return (from lot in ctx.Lots.AsNoTracking()
                where lot.Quantity > 0 && !lot.IsMissing && !lot.IsTraded
                      && (item.IncludeSlabs || lot.GradingCompany == null)
                join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                where p.Category == ProductCategory.Single && p.Game == item.Game
                      && (p.GameCardId == item.GameCardId || (!exact && EF.Functions.Like(p.Name, pattern, "\\")))
                orderby lot.Id
                select lot.Id)
            .Take(500)
            .ToList();
    }

    private Dictionary<int, SellableStock> PricesFor(IReadOnlyCollection<int> lotIds) =>
        lotIds.Count == 0 ? [] : stock.FindMany(lotIds);

    /// <summary>A copy's price, null when nobody knows it (a slab that isn't listed).</summary>
    private static decimal? KnownPrice(Dictionary<int, SellableStock> prices, int lotId) =>
        prices.GetValueOrDefault(lotId)?.Price is > 0 and var price ? price : null;

    private sealed record Snapshot(string Name, string? SetCode, string? CollectorNumber, string? Condition, bool IsFoil);

    private static Dictionary<int, Snapshot> Snapshots(OmniCardDbContext ctx, List<int> lotIds) =>
        (from lot in ctx.Lots.AsNoTracking()
         where lotIds.Contains(lot.Id)
         join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
         select new { Lot = lot, p.Name, p.SetCode, p.CollectorNumber, p.Foil })
        .ToDictionary(x => x.Lot.Id, x => new Snapshot(LotName(x.Name, x.Lot), x.SetCode, x.CollectorNumber,
            x.Lot.IsSlab() ? null : x.Lot.Condition, x.Foil));

    /// <summary>A slab is named with its grade and certificate, so staff pull the right one.</summary>
    private static string LotName(string name, ISlabbed lot) => lot.IsSlab() ? $"{name} ({lot.SlabLabel()})" : name;

    // ── Holds ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>The holds queue: active holds (or, with <paramref name="history"/>, the latest resolved ones) of lots in
    /// sites the caller can read, narrowed to <paramref name="siteId"/> / <paramref name="customerId"/>.</summary>
    public IReadOnlyList<CustomerHoldDto> Holds(SiteAccess access, int? siteId, int? customerId, bool history)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            Reconcile(ctx);
            var query = ctx.CustomerBuyListMatches.AsNoTracking().AsQueryable();
            if (customerId is int c) query = query.Where(m => m.CustomerId == c);
            var rows = history
                ? query.Where(m => !CustomerBuyListMatch.ActiveStatuses.Contains(m.Status))
                    .OrderByDescending(m => m.ResolvedAt).ThenByDescending(m => m.Id).Take(200).ToList()
                : query.Where(m => CustomerBuyListMatch.ActiveStatuses.Contains(m.Status)).OrderBy(m => m.CreatedAt).ToList();
            var scope = access.ScopeTo(siteId);
            return HoldDtos(ctx, rows, access)
                .Where(d => Visible(d, access) && (siteId is null || d.SiteId is null || d.SiteId == siteId)
                            && (scope is null || d.SiteId is null || scope.Contains(d.SiteId.Value)))
                .ToList();
        }
    }

    /// <summary>Counts for the sidebar badge (holds whose lot is still in stock, in sites the caller can read).</summary>
    public CustomerHoldCountDto Count(SiteAccess access, int? siteId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var now = Now;
        var scope = access.ScopeTo(siteId);
        var rows = (from m in ctx.CustomerBuyListMatches.AsNoTracking()
                    where CustomerBuyListMatch.ActiveStatuses.Contains(m.Status)
                    join lot in ctx.Lots.AsNoTracking() on m.LotId equals lot.Id
                    join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                    from c in cj.DefaultIfEmpty()
                    select new { m.Status, m.HoldExpiresAt, SiteId = c == null ? Site.DefaultSiteId : c.SiteId })
                   .ToList()
                   .Where(r => scope is null || scope.Contains(r.SiteId))
                   .ToList();
        return new CustomerHoldCountDto(
            rows.Count(r => r.Status == CustomerHoldStatus.PendingHold),
            rows.Count(r => r.Status != CustomerHoldStatus.PendingHold && r.HoldExpiresAt is DateTime e && e <= now),
            rows.Count);
    }

    /// <summary>Confirms flagged holds: their timer starts (or they're held until <see cref="CustomerHoldConfirmRequest.ExpiresAt"/>,
    /// which also resets the time of holds already confirmed). With <see cref="CustomerHoldConfirmRequest.MoveToHoldLocation"/>
    /// the copies move to their site's hold location.</summary>
    public CustomerHoldActionResultDto Confirm(CustomerHoldConfirmRequest request, SiteAccess access, string? userName)
    {
        var now = Now;
        var until = request.ExpiresAt?.ToUniversalTime();
        if (until is DateTime u && u <= now) throw new CustomerHoldException(400, "Pick a time in the future.");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            Reconcile(ctx);
            var matches = LoadActive(ctx, request.MatchIds, access);
            var settings = settingsService.Get();
            foreach (var m in matches)
            {
                if (m.Status == CustomerHoldStatus.PendingHold)
                {
                    m.Status = CustomerHoldStatus.OnHold;
                    m.HoldStartedAt = now;
                    m.HoldExpiresAt = CustomerHoldMath.ExpiryOnConfirm(settings, now, until);
                    m.ExpiresSetByHand = until is not null;
                }
                else if (until is not null)
                {
                    m.HoldExpiresAt = until;
                    m.ExpiresSetByHand = true;
                }
            }
            if (request.MoveToHoldLocation) MoveToHoldLocations(ctx, matches, settings, access);
            ctx.SaveChanges();
            return new CustomerHoldActionResultDto(HoldDtos(ctx, matches, access), [], []);
        }
    }

    /// <summary>Records that the customer was told. A flagged hold is confirmed by it; with the timer starting on
    /// contact, the countdown starts now (unless staff set the time).</summary>
    public CustomerHoldActionResultDto Contact(CustomerHoldContactRequest request, SiteAccess access)
    {
        var now = Now;
        var note = InventoryActions.Text(request.Note, CustomerBuyListMatch.MaxNoteLength);
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            Reconcile(ctx);
            var matches = LoadActive(ctx, request.MatchIds, access);
            var settings = settingsService.Get();
            foreach (var m in matches)
            {
                if (m.Status == CustomerHoldStatus.PendingHold)
                {
                    m.HoldStartedAt = now;
                    m.HoldExpiresAt = CustomerHoldMath.ExpiryOnConfirm(settings, now);
                }
                m.HoldExpiresAt = CustomerHoldMath.ExpiryOnContact(m, settings, now);
                m.Status = CustomerHoldStatus.Contacted;
                m.ContactedAt ??= now;
                m.LastContactedAt = now;
                m.ContactCount++;
                if (note is not null) m.ContactNote = note;
            }
            ctx.SaveChanges();
            return new CustomerHoldActionResultDto(HoldDtos(ctx, matches, access), [], []);
        }
    }

    /// <summary>Keeps confirmed holds longer: some hours past their expiry, or until a time.</summary>
    public CustomerHoldActionResultDto Extend(CustomerHoldExtendRequest request, SiteAccess access)
    {
        var now = Now;
        var until = request.Until?.ToUniversalTime();
        if (until is null && request.Hours is not (> 0 and <= CustomerHoldSettings.MaxHoldHours))
            throw new CustomerHoldException(400, "Say how many hours to add, or until when.");
        if (until is DateTime u && u <= now) throw new CustomerHoldException(400, "Pick a time in the future.");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            Reconcile(ctx);
            var matches = LoadActive(ctx, request.MatchIds, access);
            if (matches.Any(m => m.Status == CustomerHoldStatus.PendingHold))
                throw new CustomerHoldException(409, "Confirm the hold first: a flagged hold doesn't expire.");
            foreach (var m in matches)
            {
                m.HoldExpiresAt = until ?? CustomerHoldMath.Extend(m, now, TimeSpan.FromHours(request.Hours!.Value));
                m.ExpiresSetByHand = true;
            }
            ctx.SaveChanges();
            return new CustomerHoldActionResultDto(HoldDtos(ctx, matches, access), [], []);
        }
    }

    /// <summary>Lets holds go. The copies are offered to the next customer waiting (returned as
    /// <see cref="CustomerHoldActionResultDto.CustomerHolds"/>); <see cref="CustomerHoldReleaseRequest.StopWanting"/> also
    /// cancels the requests (and their other holds).</summary>
    public CustomerHoldActionResultDto Release(CustomerHoldReleaseRequest request, SiteAccess access, string? userName)
    {
        var note = InventoryActions.Text(request.Note, CustomerBuyListMatch.MaxNoteLength);
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            Reconcile(ctx);
            var matches = LoadActive(ctx, request.MatchIds, access);
            if (request.StopWanting)
            {
                var itemIds = matches.Select(m => m.ItemId).Distinct().ToList();
                var others = ActiveHolds(ctx, itemIds).Where(m => !request.MatchIds.Contains(m.Id)).ToList();
                RequireWrite(ctx, others, access);
                matches.AddRange(others);
                foreach (var item in ctx.CustomerBuyListItems.Where(i => itemIds.Contains(i.Id)))
                {
                    item.Status = CustomerBuyListItemStatus.Cancelled;
                    item.UpdatedAt = Now;
                }
            }
            Release(ctx, matches, note ?? (request.StopWanting ? "The customer doesn't want it any more." : null), userName);
            ctx.SaveChanges();
            var cascaded = Cascade(ctx, matches);
            return new CustomerHoldActionResultDto(HoldDtos(ctx, matches, access), HoldDtos(ctx, cascaded, access), []);
        }
    }

    /// <summary>The customer has the copies. With <see cref="CustomerHoldFulfillRequest.CreateOrder"/> an open Manual order
    /// is made for them (one per customer and site, the copies on it at their listing or market price), which keeps them
    /// reserved until it ships; otherwise the hold just ends (sold some other way).</summary>
    public CustomerHoldActionResultDto Fulfill(CustomerHoldFulfillRequest request, SiteAccess access, string? userName)
    {
        var now = Now;
        var note = InventoryActions.Text(request.Note, CustomerBuyListMatch.MaxNoteLength);
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            Reconcile(ctx);
            var matches = LoadActive(ctx, request.MatchIds, access);
            using var tx = ctx.Database.BeginTransaction();
            var orderIds = new List<int>();
            if (request.CreateOrder)
            {
                var lotIds = matches.Select(m => m.LotId).Distinct().ToList();
                var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionary(l => l.Id);
                var productIds = lots.Values.Select(l => l.ProductId).Distinct().ToList();
                var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);
                var sites = LotSites(ctx, lotIds);
                var prices = PricesFor(lotIds);
                foreach (var group in matches.GroupBy(m => (m.CustomerId, Site: sites.GetValueOrDefault(m.LotId, Site.DefaultSiteId))))
                {
                    var order = new Order
                    {
                        CustomerId = group.Key.CustomerId,
                        SiteId = group.Key.Site,
                        Channel = SalesChannel.Manual,
                        Status = OrderStatus.Created,
                        StageKey = OrderStatus.Created.ToString().ToLowerInvariant(),
                        OrderDate = now,
                        CreatedAt = now,
                        Notes = note ?? "Cards held for the customer.",
                    };
                    ctx.Orders.Add(order);
                    ctx.SaveChanges();
                    foreach (var m in group)
                    {
                        var lot = lots[m.LotId];
                        ctx.OrderLines.Add(OrderLineFactory.For(order.Id, lot, products.GetValueOrDefault(lot.ProductId), m.Quantity,
                            prices.GetValueOrDefault(m.LotId)?.Price ?? 0m));
                        m.OrderId = order.Id;
                    }
                    orderIds.Add(order.Id);
                }
            }

            var itemIds = matches.Select(m => m.ItemId).Distinct().ToList();
            var items = ctx.CustomerBuyListItems.Where(i => itemIds.Contains(i.Id)).ToDictionary(i => i.Id);
            foreach (var m in matches)
            {
                m.Status = CustomerHoldStatus.Fulfilled;
                m.ResolvedAt = now;
                m.ResolvedByName = userName;
                m.ResolvedNote = note ?? (m.OrderId is int id ? $"Order #{id}" : null);
                var item = items[m.ItemId];
                item.FulfilledQuantity = Math.Min(item.FulfilledQuantity + m.Quantity, CustomerBuyListItem.MaxQuantity);
                item.UpdatedAt = now;
            }
            ctx.SaveChanges();
            foreach (var item in items.Values) RefreshStatus(ctx, item);
            ctx.SaveChanges();
            tx.Commit();
            return new CustomerHoldActionResultDto(HoldDtos(ctx, matches, access), [], orderIds);
        }
    }

    /// <summary>Releases expired holds when the store lets OmniCard do it (and offers the copies to the next customer).
    /// Also cancels holds whose copies left stock. Run by <see cref="CustomerHoldSweepService"/>.</summary>
    public int Sweep()
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            Reconcile(ctx);
            if (!settingsService.Get().AutoReleaseExpired) return 0;
            var now = Now;
            var expired = ctx.CustomerBuyListMatches
                .Where(m => (m.Status == CustomerHoldStatus.OnHold || m.Status == CustomerHoldStatus.Contacted)
                            && m.HoldExpiresAt != null && m.HoldExpiresAt <= now)
                .ToList();
            if (expired.Count == 0) return 0;
            Release(ctx, expired, "The hold expired.", SystemName);
            ctx.SaveChanges();
            var cascaded = Cascade(ctx, expired);
            if (cascaded.Count > 0)
                logger.LogInformation("Released {Expired} expired customer hold(s); {Cascaded} flagged for the next customer", expired.Count, cascaded.Count);
            return expired.Count;
        }
    }

    /// <summary>OmniCard Personal, at startup: lets go every hold made before customer buy lists became a store-only
    /// feature. They would keep copies from being sold, listed or opened with no page left to release them on. The
    /// requests and the holds' history stay (they move to OmniCard Server with a transfer). Nobody is offered the copies.</summary>
    public int ReleaseAll()
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var active = ctx.CustomerBuyListMatches.Where(m => CustomerBuyListMatch.ActiveStatuses.Contains(m.Status)).ToList();
            if (active.Count == 0) return 0;
            Release(ctx, active, "OmniCard Personal doesn't hold copies for customers.", SystemName);
            ctx.SaveChanges();
            logger.LogInformation("Released {Count} customer hold(s): OmniCard Personal doesn't have them", active.Count);
            return active.Count;
        }
    }

    /// <summary>
    /// Cancels holds whose copies left stock some other way — the lot was sold out, deleted, merged away, marked missing
    /// or traded — and shrinks holds (newest first) on a lot that now has fewer copies than are held. Runs before the
    /// holds are read or changed.
    /// </summary>
    public void Reconcile(OmniCardDbContext ctx)
    {
        var active = ctx.CustomerBuyListMatches.Where(m => CustomerBuyListMatch.ActiveStatuses.Contains(m.Status)).ToList();
        if (active.Count == 0) return;
        var lotIds = active.Select(m => m.LotId).Distinct().ToList();
        var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id))
            .Select(l => new { l.Id, l.Quantity, l.IsMissing, l.IsTraded }).ToDictionary(l => l.Id);
        var now = Now;
        var touched = new HashSet<int>();
        foreach (var group in active.GroupBy(m => m.LotId))
        {
            var copies = lots.TryGetValue(group.Key, out var lot) && !lot.IsMissing && !lot.IsTraded ? lot.Quantity : 0;
            var over = group.Sum(m => m.Quantity) - copies;
            foreach (var m in group.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id))
            {
                if (over <= 0) break;
                var cut = Math.Min(over, m.Quantity);
                m.Quantity -= cut;
                over -= cut;
                touched.Add(m.ItemId);
                if (m.Quantity > 0) continue;
                m.Quantity = cut; // keep what was held, for the history
                m.Status = CustomerHoldStatus.Cancelled;
                m.ResolvedAt = now;
                m.ResolvedByName = SystemName;
                m.ResolvedNote = "The copies left stock (sold, removed or moved into another stack).";
            }
        }
        if (touched.Count == 0) return;
        ctx.SaveChanges();
        foreach (var item in ctx.CustomerBuyListItems.Where(i => touched.Contains(i.Id)).ToList()) RefreshStatus(ctx, item);
        ctx.SaveChanges();
    }

    // ── Internals ─────────────────────────────────────────────────────────────────────────────

    private static IQueryable<CustomerBuyListMatch> ActiveHolds(OmniCardDbContext ctx, IReadOnlyCollection<int> itemIds) =>
        ctx.CustomerBuyListMatches.Where(m => itemIds.Contains(m.ItemId) && CustomerBuyListMatch.ActiveStatuses.Contains(m.Status));

    /// <summary>The active holds asked for, tracked, checking each exists and its site can be written.</summary>
    private List<CustomerBuyListMatch> LoadActive(OmniCardDbContext ctx, IReadOnlyList<int>? ids, SiteAccess access)
    {
        var wanted = (ids ?? []).Distinct().ToList();
        if (wanted.Count == 0) throw new CustomerHoldException(400, "Pick at least one hold.");
        var matches = ctx.CustomerBuyListMatches.Where(m => wanted.Contains(m.Id)).ToList();
        if (matches.Count != wanted.Count) throw new CustomerHoldException(404, "A hold wasn't found.");
        if (matches.FirstOrDefault(m => !m.IsActive) is { } done)
            throw new CustomerHoldException(409, $"The hold on {done.NameSnapshot} has already ended ({done.Status}).");
        RequireWrite(ctx, matches, access);
        return matches;
    }

    private static void RequireWrite(OmniCardDbContext ctx, IReadOnlyCollection<CustomerBuyListMatch> matches, SiteAccess access)
    {
        if (matches.Count == 0) return;
        var sites = LotSites(ctx, matches.Select(m => m.LotId).Distinct().ToList());
        foreach (var m in matches)
        {
            if (!sites.TryGetValue(m.LotId, out var site)) continue;
            if (!access.CanRead(site)) throw new CustomerHoldException(404, "A hold wasn't found.");
            if (!access.CanWrite(site)) throw new CustomerHoldException(403, "You can only look at this site's stock.");
        }
    }

    private void Release(OmniCardDbContext ctx, IEnumerable<CustomerBuyListMatch> matches, string? note, string? userName)
    {
        var now = Now;
        var list = matches.Where(m => m.IsActive).ToList();
        foreach (var m in list)
        {
            m.Status = CustomerHoldStatus.Released;
            m.ResolvedAt = now;
            m.ResolvedByName = userName;
            m.ResolvedNote = note;
        }
        var itemIds = list.Select(m => m.ItemId).Distinct().ToList();
        if (itemIds.Count == 0) return;
        ctx.SaveChanges();
        foreach (var item in ctx.CustomerBuyListItems.Where(i => itemIds.Contains(i.Id)).ToList()) RefreshStatus(ctx, item);
    }

    /// <summary>Offers the copies of released holds to the next customers waiting (never the same request again).</summary>
    private List<CustomerBuyListMatch> Cascade(OmniCardDbContext ctx, IEnumerable<CustomerBuyListMatch> released)
    {
        var lotIds = released.Select(m => m.LotId).Distinct().ToList();
        return lotIds.Count == 0 ? [] : MatchLots(ctx, lotIds, onlyItemId: null, held: false, ignoreDeclined: false);
    }

    private static void RefreshStatus(OmniCardDbContext ctx, CustomerBuyListItem item)
    {
        var held = ctx.CustomerBuyListMatches
            .Where(m => m.ItemId == item.Id && CustomerBuyListMatch.ActiveStatuses.Contains(m.Status))
            .Sum(m => (int?)m.Quantity) ?? 0;
        // Holds not saved yet count too.
        held += ctx.ChangeTracker.Entries<CustomerBuyListMatch>()
            .Where(e => e.State == EntityState.Added && e.Entity.ItemId == item.Id && e.Entity.IsActive)
            .Sum(e => e.Entity.Quantity);
        item.Status = CustomerHoldMath.StatusOf(item, held);
    }

    /// <summary>Moves held copies to their site's hold location: the whole lot when every copy is held, else the held
    /// copies split off into a lot of their own (with the lot's tags) which the hold then points at.</summary>
    private void MoveToHoldLocations(OmniCardDbContext ctx, List<CustomerBuyListMatch> matches, CustomerHoldSettings settings, SiteAccess access)
    {
        var lotIds = matches.Select(m => m.LotId).Distinct().ToList();
        var lots = ctx.Lots.Include(l => l.Product).Where(l => lotIds.Contains(l.Id)).ToDictionary(l => l.Id);
        var sites = LotSites(ctx, lotIds);
        var locations = InventoryActions.Locations(ctx, settings.SiteHoldLocationIds.Values.Cast<int?>());
        var placer = new LanePlacer(ctx);
        var splits = new List<(CustomerBuyListMatch Match, int FromLotId, InventoryLot Split)>();
        foreach (var m in matches)
        {
            if (!lots.TryGetValue(m.LotId, out var lot)) continue;
            var site = sites.GetValueOrDefault(m.LotId, Site.DefaultSiteId);
            if (!settings.SiteHoldLocationIds.TryGetValue(site, out var destination)
                || !locations.TryGetValue(destination, out var place) || place.SiteId != site || lot.LocationId == destination)
                continue;
            if (!access.CanWrite(site)) throw new CustomerHoldException(403, "You can only look at this site's stock.");
            string? section;
            try
            {
                section = placer.SectionFor(destination, lot.Product.Game, null, LaneChoice.Lenient, department: LocationDepartments.Of(lot.Product));
            }
            catch (LocationRuleException ex)
            {
                throw new CustomerHoldException(409, $"{place.Name} can't take {lot.Product.Name}: {ex.Message}");
            }

            if (m.Quantity >= lot.Quantity)
            {
                DeckOrigin.BeforeMove(ctx, lot, destination);
                lot.LocationId = destination;
                lot.Page = null;
                lot.Slot = null;
                lot.Section = section;
                ctx.Movements.Add(new InventoryMovement
                {
                    ProductId = lot.ProductId, LotId = lot.Id, Type = MovementType.Move, Quantity = lot.Quantity, Note = "Held for a customer",
                });
                continue;
            }
            lot.Quantity -= m.Quantity;
            var split = new InventoryLot
            {
                ProductId = lot.ProductId,
                Quantity = m.Quantity,
                UnitCost = lot.UnitCost,
                AcquisitionDate = lot.AcquisitionDate,
                Source = lot.Source,
                Condition = lot.Condition,
                Language = lot.Language,
                Note = lot.Note,
                LocationId = destination,
                Section = section,
            };
            DeckOrigin.ForSplit(ctx, lot, split, destination);
            ctx.Lots.Add(split);
            splits.Add((m, lot.Id, split));
        }
        if (splits.Count == 0) return;
        ctx.SaveChanges();
        var fromIds = splits.Select(s => s.FromLotId).Distinct().ToList();
        var tags = ctx.LotTags.AsNoTracking().Where(t => fromIds.Contains(t.LotId)).ToList();
        foreach (var (match, fromLotId, split) in splits)
        {
            match.LotId = split.Id;
            foreach (var tag in tags.Where(t => t.LotId == fromLotId))
                ctx.LotTags.Add(new LotTag { LotId = split.Id, TagId = tag.TagId });
            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = split.ProductId, LotId = split.Id, Type = MovementType.Move, Quantity = split.Quantity, Note = "Held for a customer",
            });
        }
    }

    /// <summary>Each lot's site (no location = the default site); lots gone are left out.</summary>
    private static Dictionary<int, int> LotSites(OmniCardDbContext ctx, IReadOnlyCollection<int> lotIds) =>
        (from lot in ctx.Lots.AsNoTracking()
         where lotIds.Contains(lot.Id)
         join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
         from c in cj.DefaultIfEmpty()
         select new { lot.Id, SiteId = c == null ? Site.DefaultSiteId : c.SiteId })
        .ToDictionary(x => x.Id, x => x.SiteId);

    private sealed record Place(int? LocationId, string? LocationName, int SiteId, string? Section, int? Page, int? Slot,
        string? Language, string? SetCode, string? SetName, string? CollectorNumber, string? ImageUri, CardGame? Game);

    private static Dictionary<int, Place> Places(OmniCardDbContext ctx, IReadOnlyCollection<int> lotIds) =>
        (from lot in ctx.Lots.AsNoTracking()
         where lotIds.Contains(lot.Id)
         join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
         join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
         from c in cj.DefaultIfEmpty()
         select new
         {
             lot.Id, lot.LocationId, LocationName = c == null ? null : c.Name, SiteId = c == null ? Site.DefaultSiteId : c.SiteId,
             lot.Section, lot.Page, lot.Slot, lot.Language, p.SetCode, p.SetName, p.CollectorNumber, p.ImageUri, p.Game,
         })
        .ToDictionary(x => x.Id, x => new Place(x.LocationId, x.LocationName, x.SiteId, x.Section, x.Page, x.Slot, x.Language,
            x.SetCode, x.SetName, x.CollectorNumber, x.ImageUri, x.Game));

    private static bool Visible(CustomerHoldDto hold, SiteAccess? access) =>
        access is null || hold.SiteId is not int site || access.CanRead(site);

    private List<CustomerHoldDto> HoldDtos(OmniCardDbContext ctx, IReadOnlyList<CustomerBuyListMatch> matches, SiteAccess? access)
    {
        if (matches.Count == 0) return [];
        var now = Now;
        var soon = TimeSpan.FromHours(Math.Max(0, settingsService.Get().ExpiringSoonHours));
        var itemIds = matches.Select(m => m.ItemId).Distinct().ToList();
        var items = ctx.CustomerBuyListItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionary(i => i.Id);
        var customerIds = matches.Select(m => m.CustomerId).Distinct().ToList();
        var customers = ctx.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.Email, c.Phone, c.Notes }).ToDictionary(c => c.Id);
        var lotIds = matches.Select(m => m.LotId).Distinct().ToList();
        var places = Places(ctx, lotIds);
        var prices = PricesFor(matches.Where(m => m.IsActive).Select(m => m.LotId).Distinct().ToList());
        var siteNames = InventoryActions.SiteNames(ctx);
        return matches.Select(m =>
        {
            var item = items.GetValueOrDefault(m.ItemId);
            var customer = customers.GetValueOrDefault(m.CustomerId);
            var place = places.GetValueOrDefault(m.LotId);
            int? site = place?.SiteId;
            return new CustomerHoldDto
            {
                Id = m.Id,
                ItemId = m.ItemId,
                CustomerId = m.CustomerId,
                CustomerName = customer?.Name ?? "",
                CustomerEmail = customer?.Email,
                CustomerPhone = customer?.Phone,
                CustomerNotes = customer?.Notes,
                Game = DtoMapping.GameId(place?.Game ?? item?.Game ?? default),
                LotId = m.LotId,
                Quantity = m.Quantity,
                Status = m.Status.ToString(),
                Active = m.IsActive,
                Expired = CustomerHoldMath.IsExpired(m, now),
                ExpiringSoon = CustomerHoldMath.IsExpiringSoon(m, now, soon),
                Name = m.NameSnapshot,
                SetCode = m.SetCodeSnapshot ?? place?.SetCode,
                SetName = place?.SetName ?? item?.SetName,
                CollectorNumber = m.CollectorNumberSnapshot ?? place?.CollectorNumber,
                Condition = m.ConditionSnapshot,
                Language = place?.Language,
                IsFoil = m.IsFoilSnapshot,
                ImageUri = place?.ImageUri ?? item?.ImageUri,
                SiteId = site,
                SiteName = site is int s ? siteNames.GetValueOrDefault(s) : null,
                LocationId = place?.LocationId,
                LocationName = place?.LocationName,
                Section = place?.Section,
                Page = place?.Page,
                Slot = place?.Slot,
                UnitPrice = KnownPrice(prices, m.LotId),
                Priority = (item?.Priority ?? BuyListPriority.Normal).ToString(),
                DesiredQuantity = item?.DesiredQuantity ?? 0,
                HoldStartedAt = Utc(m.HoldStartedAt),
                HoldExpiresAt = Utc(m.HoldExpiresAt),
                ExpiresSetByHand = m.ExpiresSetByHand,
                ContactedAt = Utc(m.ContactedAt),
                LastContactedAt = Utc(m.LastContactedAt),
                ContactCount = m.ContactCount,
                ContactNote = m.ContactNote,
                ResolvedAt = Utc(m.ResolvedAt),
                ResolvedByName = m.ResolvedByName,
                ResolvedNote = m.ResolvedNote,
                OrderId = m.OrderId,
                CreatedAt = Utc(m.CreatedAt)!.Value,
                CanWrite = m.IsActive && (access is null || site is not int w || access.CanWrite(w)),
            };
        }).ToList();
    }

    private List<CustomerBuyListItemDto> ItemDtos(OmniCardDbContext ctx, IReadOnlyList<CustomerBuyListItem> items)
    {
        if (items.Count == 0) return [];
        var now = Now;
        var ids = items.Select(i => i.Id).ToList();
        var held = ActiveHolds(ctx, ids).AsNoTracking()
            .GroupBy(m => m.ItemId).Select(g => new { g.Key, Copies = g.Sum(m => m.Quantity) })
            .ToDictionary(x => x.Key, x => x.Copies);
        var customerIds = items.Select(i => i.CustomerId).Distinct().ToList();
        var names = ctx.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Name);
        var siteNames = InventoryActions.SiteNames(ctx);
        return items.Select(i => new CustomerBuyListItemDto
        {
            Id = i.Id,
            CustomerId = i.CustomerId,
            CustomerName = names.GetValueOrDefault(i.CustomerId, ""),
            Game = DtoMapping.GameId(i.Game),
            SiteId = i.SiteId,
            SiteName = i.SiteId is int s ? siteNames.GetValueOrDefault(s) : null,
            Name = i.Name,
            GameCardId = i.GameCardId,
            SetCode = i.SetCode,
            SetName = i.SetName,
            CollectorNumber = i.CollectorNumber,
            ImageUri = i.ImageUri,
            MatchSpecificity = i.MatchSpecificity.ToString(),
            Finish = i.Finish.ToString(),
            IncludeSlabs = i.IncludeSlabs,
            MinCondition = i.MinCondition,
            MaxPrice = i.MaxPrice,
            Priority = i.Priority.ToString(),
            DesiredQuantity = i.DesiredQuantity,
            FulfilledQuantity = i.FulfilledQuantity,
            HeldQuantity = held.GetValueOrDefault(i.Id),
            Status = i.Status.ToString(),
            Notes = i.Notes,
            CustomerNote = i.CustomerNote,
            AddedAtKiosk = i.AddedAtKiosk,
            ExpiresAt = Utc(i.ExpiresAt),
            Expired = i.ExpiresAt is DateTime e && e <= now,
            CreatedAt = Utc(i.CreatedAt)!.Value,
            CreatedByName = i.CreatedByName,
        }).ToList();
    }

    private static void RequireSite(OmniCardDbContext ctx, int? siteId)
    {
        if (siteId is int id && !ctx.Sites.Any(s => s.Id == id))
            throw new CustomerHoldException(404, "That site doesn't exist.");
    }

    private static int PriorityRank(string priority) =>
        Enum.TryParse<BuyListPriority>(priority, out var p) ? (int)p : 0;

    private static T ParseEnum<T>(string? value, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(value, true, out var parsed) && Enum.IsDefined(parsed) ? parsed : fallback;

    private static string? CleanNote(string? note) => InventoryActions.Text(note, CustomerBuyListItem.MaxNoteLength);

    private static decimal? CleanPrice(decimal? price) =>
        price is decimal p && p > 0 ? Math.Round(Math.Min(p, InventoryActions.MaxMoney), 2) : null;

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");

    // SQL Server hands DateTimes back unspecified; mark them UTC so the browser shows local time.
    private static DateTime? Utc(DateTime? value) => value is DateTime d ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : null;
}
