using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.CustomerHolds;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.Inventory;

/// <summary>
/// Remove from inventory: copies that leave without a sale (a gift, giveaway or prize, damage, a loss or theft,
/// personal use, a pack opened and not kept). Each is an <see cref="InventoryWriteOff"/> keeping the copies' cost and
/// market price then, when it happened (<see cref="InventoryWriteOff.OccurredAt"/>) and where the copies were; the lot
/// gives them up with a WriteOff movement and the audit log gets a line. A gift names its recipient (a customer or a
/// name such as "Walk-in") and why. Only free copies can go (not on an order, pre-order, kiosk or customer hold, not
/// listed). Theft, loss and damage are <b>shrinkage</b> (<see cref="WriteOffReasons.Shrinkage"/>): the realized P&amp;L
/// subtracts their cost and Reports ▸ Shrinkage follows them over time. A write-off made by mistake is
/// <see cref="Void">voided</see>: the copies come back (into their lot, else a lot made again where they were) and it
/// stops counting, but stays on record.
/// </summary>
public sealed class InventoryWriteOffService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SellableStockService stock,
    TimeProvider? clock = null,
    CustomerHoldService? customerHolds = null)
{
    /// <summary>The most lots one batch removes.</summary>
    public const int MaxLines = 500;

    /// <summary>How far ahead of the server's clock a "when it happened" may be (a browser's clock runs a little off).</summary>
    private static readonly TimeSpan FutureSlack = TimeSpan.FromMinutes(10);

    private static readonly DateTime Earliest = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly object _lock = new();
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ── Targets ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A lot copies can be removed from, with its free copies and what one costs and is worth.</summary>
    public WriteOffTargetDto Target(int lotId, SiteAccess access) =>
        Targets([lotId], access).FirstOrDefault() ?? throw new InventoryActionException(404, "Those copies are gone.");

    /// <summary>The lots of <paramref name="lotIds"/> the caller can see, in the order asked (gone or unreadable ones
    /// left out).</summary>
    public IReadOnlyList<WriteOffTargetDto> Targets(IReadOnlyCollection<int> lotIds, SiteAccess access)
    {
        var ids = lotIds.Distinct().Take(MaxLines).ToList();
        if (ids.Count == 0) return [];
        using var ctx = dbFactory.CreateDbContext();
        var lots = ctx.Lots.AsNoTracking().Include(l => l.Product).Where(l => ids.Contains(l.Id)).ToDictionary(l => l.Id);
        var locations = InventoryActions.Locations(ctx, lots.Values.Select(l => l.LocationId));
        var reserved = stock.ReservedCopies(ctx);
        var listed = InventoryActions.ListedCopies(ctx, ids);
        var result = new List<WriteOffTargetDto>();
        foreach (var id in ids)
        {
            if (!lots.TryGetValue(id, out var lot)) continue;
            var (siteId, location) = lot.LocationId is int loc && locations.TryGetValue(loc, out var l) ? l : (Site.DefaultSiteId, null);
            if (!access.CanRead(siteId)) continue;
            var free = lot.IsMissing || lot.IsTraded
                ? 0
                : InventoryActions.Free(lot.Quantity, reserved.GetValueOrDefault(lot.Id), listed.GetValueOrDefault(lot.Id));
            result.Add(new WriteOffTargetDto(lot.Id, lot.ProductId, lot.Product.Name, lot.Product.SetCode, lot.Product.Category.ToString(),
                DtoMapping.GameId(lot.Product.Game) ?? "", lot.Quantity, free, lot.UnitCost, Market(lot), siteId,
                location is null ? null : lot.Section is { Length: > 0 } section ? $"{location} ▸ {section}" : location));
        }
        return result;
    }

    /// <summary>Lots matching a search (name, set, collector number, UPC or a card label link) in
    /// <paramref name="siteIds"/>, for recording shrinkage from Reports ▸ Shrinkage.</summary>
    public IReadOnlyList<WriteOffTargetDto> Search(string? query, string? game, IReadOnlyCollection<int>? siteIds, SiteAccess access)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var g = Enum.TryParse<Shared.Cards.CardGame>(game, true, out var parsed) && Enum.IsDefined(parsed) ? parsed : (Shared.Cards.CardGame?)null;
        var found = stock.Search(new SellableStockQuery(query, g, siteIds, ListedOnly: false, Take: 25));
        return Targets(found.Select(f => f.LotId).ToList(), access);
    }

    /// <summary>What one copy is worth now: a single's catalog price for its printing and finish, a sealed product's
    /// market price.</summary>
    public decimal? Market(InventoryLot lot)
    {
        if (lot.Product.Category != ProductCategory.Single) return lot.Product.LastMarketPrice;
        var market = stock.Find(lot.Id)?.MarketPrice;
        return market is > 0m ? market : null;
    }

    // ── Recording ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Removes copies of one lot: see the class summary.</summary>
    /// <exception cref="InventoryActionException">404 unknown lot / customer; 403 a site the caller can't change; 400 a
    /// bad quantity, reason or date, a gift without a recipient or note; 409 too few free copies.</exception>
    public WriteOffDto WriteOff(WriteOffRequest request, SiteAccess access, InventoryActor who) =>
        WriteOff(new WriteOffBatchRequest([new WriteOffLineRequest(request.LotId, request.Quantity)], request.Reason,
            request.CustomerId, request.RecipientName, request.Note, request.OccurredAt), access, who)[0];

    /// <summary>Removes copies of several lots for one reason, all or nothing (one write-off per lot).</summary>
    /// <exception cref="InventoryActionException">As <see cref="WriteOff(WriteOffRequest, SiteAccess, InventoryActor)"/>;
    /// 400 when no lot or the same lot twice is named.</exception>
    public IReadOnlyList<WriteOffDto> WriteOff(WriteOffBatchRequest request, SiteAccess access, InventoryActor who)
    {
        var lines = request.Lines ?? [];
        if (lines.Count == 0) throw new InventoryActionException(400, "Pick the copies to remove.");
        if (lines.Count > MaxLines) throw new InventoryActionException(400, $"Remove at most {MaxLines} lots at a time.");
        if (lines.Select(l => l.LotId).Distinct().Count() != lines.Count)
            throw new InventoryActionException(400, "The same copies are named twice.");
        if (lines.Any(l => l.Quantity is < 1 or > InventoryActions.MaxQuantity))
            throw new InventoryActionException(400, "Remove at least one copy.");
        if (!Enum.TryParse<WriteOffReason>(request.Reason, true, out var reason) || !Enum.IsDefined(reason))
            throw new InventoryActionException(400, "Pick why the copies are leaving.");
        var note = InventoryActions.Text(request.Note, InventoryWriteOff.MaxNoteLength);
        if (reason is WriteOffReason.Gift or WriteOffReason.Other && note is null)
            throw new InventoryActionException(400, reason == WriteOffReason.Gift ? "Say why it was a gift." : "Say why the copies are leaving.");
        var now = Now;
        var occurredAt = OccurredAt(request.OccurredAt, now);

        // Market prices first (they read the catalog, outside the lock).
        var markets = new Dictionary<int, decimal?>();
        using (var read = dbFactory.CreateDbContext())
        {
            var ids = lines.Select(l => l.LotId).ToList();
            foreach (var lot in read.Lots.AsNoTracking().Include(l => l.Product).Where(l => ids.Contains(l.Id)).ToList())
                markets[lot.Id] = Market(lot);
        }

        var made = new List<int>();
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();

            int? customerId = null;
            var recipient = InventoryActions.Text(request.RecipientName, InventoryWriteOff.MaxRecipientLength);
            if (request.CustomerId is int cid)
            {
                var name = ctx.Customers.AsNoTracking().Where(c => c.Id == cid).Select(c => c.Name).FirstOrDefault()
                           ?? throw new InventoryActionException(404, "That customer no longer exists.");
                customerId = cid;
                recipient = InventoryActions.Text(name, InventoryWriteOff.MaxRecipientLength);
            }
            if (reason == WriteOffReason.Gift && recipient is null)
                throw new InventoryActionException(400, "Say who got the gift (a customer, or Walk-in).");

            var reserved = stock.ReservedCopies(ctx);
            var listedAll = InventoryActions.ListedCopies(ctx, lines.Select(l => l.LotId).ToList());
            foreach (var line in lines)
            {
                var lot = ctx.Lots.Include(l => l.Product).FirstOrDefault(l => l.Id == line.LotId)
                          ?? throw new InventoryActionException(404, "Those copies are gone.");
                var product = lot.Product;
                var siteId = InventoryActions.SiteOf(ctx, lot.LocationId);
                InventoryActions.CheckWrite(access, siteId, "Those copies were");

                var held = reserved.GetValueOrDefault(lot.Id);
                var listed = listedAll.GetValueOrDefault(lot.Id);
                var free = lot.IsMissing || lot.IsTraded ? 0 : InventoryActions.Free(lot.Quantity, held, listed);
                if (line.Quantity > free)
                    throw new InventoryActionException(409, (lines.Count > 1 ? $"{product.Name}: " : "")
                        + ProductOpeningService.FreeMessage(lot.Quantity, free, held, listed));

                var writeOff = NewRecord(ctx, lot, line.Quantity, reason, markets.GetValueOrDefault(lot.Id), customerId, recipient,
                    note, siteId, now, occurredAt, who);
                ctx.InventoryWriteOffs.Add(writeOff);
                ctx.SaveChanges();
                Log(ctx, writeOff, who, now);

                lot.Quantity -= line.Quantity;
                if (lot.Quantity <= 0) ctx.Lots.Remove(lot);
                ctx.SaveChanges();
                made.Add(writeOff.Id);
            }
            tx.Commit();
        }

        using var done = dbFactory.CreateDbContext();
        var rows = done.InventoryWriteOffs.AsNoTracking().Where(w => made.Contains(w.Id)).ToList();
        return ToDtos(done, made.Select(id => rows.First(r => r.Id == id)).ToList());
    }

    /// <summary>
    /// A write-off of <paramref name="quantity"/> copies of <paramref name="lot"/> (its product loaded), snapshotting
    /// the copy, where it was and its tags. Read before the lot is changed or removed; not added to the context.
    /// </summary>
    internal static InventoryWriteOff NewRecord(OmniCardDbContext ctx, InventoryLot lot, int quantity, WriteOffReason reason,
        decimal? market, int? customerId, string? recipient, string? note, int siteId, DateTime now, DateTime occurredAt,
        InventoryActor who)
    {
        var product = lot.Product;
        var location = lot.LocationId is int locId
            ? ctx.StorageContainers.AsNoTracking().Where(c => c.Id == locId).Select(c => c.Name).FirstOrDefault()
            : null;
        return new InventoryWriteOff
        {
            ProductId = product.Id, ProductName = product.Name, Category = product.Category, Game = product.Game, LotId = lot.Id,
            Quantity = quantity, Reason = reason, UnitCost = lot.UnitCost, UnitMarket = market,
            CustomerId = customerId, RecipientName = recipient, Note = note, SiteId = siteId, CreatedAt = now,
            OccurredAt = occurredAt, CreatedByUserId = who.UserId, CreatedByName = who.Name, SetCode = product.SetCode,
            LocationId = location is null ? null : lot.LocationId, LocationName = location, Section = location is null ? null : lot.Section,
            LotSnapshot = SnapshotOf(ctx, lot),
        };
    }

    /// <summary>The WriteOff movement and audit event of a saved <paramref name="writeOff"/> (saved by the caller).</summary>
    internal static void Log(OmniCardDbContext ctx, InventoryWriteOff writeOff, InventoryActor who, DateTime now)
    {
        ctx.Movements.Add(new InventoryMovement
        {
            ProductId = writeOff.ProductId, LotId = writeOff.LotId, Type = MovementType.WriteOff, Quantity = writeOff.Quantity,
            UnitValue = writeOff.UnitCost, Timestamp = now, WriteOffId = writeOff.Id,
            Note = ReasonText(writeOff.Reason) + (writeOff.Note is null ? "" : $": {writeOff.Note}"),
        });
        AuditLog.Add(ctx, AuditKinds.WriteOff, AuditActor.Of(who.UserId, who.Name), Summary(writeOff),
            siteId: writeOff.SiteId, customerId: writeOff.CustomerId, amount: ShrinkageMath.Loss(writeOff.Quantity, writeOff.UnitCost),
            reason: writeOff.Note,
            details: new
            {
                writeOff.Reason, writeOff.Quantity, writeOff.UnitCost, writeOff.UnitMarket, writeOff.LotId, writeOff.ProductId,
                Recipient = writeOff.RecipientName, writeOff.OccurredAt, Location = writeOff.LocationName,
            },
            at: now);
    }

    /// <summary>When a write-off happened: the time given (UTC; never before 2000 or in the future), else now.</summary>
    private static DateTime OccurredAt(DateTime? given, DateTime now)
    {
        if (given is not DateTime at) return now;
        var utc = at.Kind switch
        {
            DateTimeKind.Local => at.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(at, DateTimeKind.Utc),
            _ => at,
        };
        if (utc > now + FutureSlack) throw new InventoryActionException(400, "When it happened can't be in the future.");
        if (utc < Earliest) throw new InventoryActionException(400, "Pick when it happened.");
        return utc > now ? now : utc;
    }

    private static string Summary(InventoryWriteOff w) => w.Reason switch
    {
        WriteOffReason.Gift => $"Gave {w.Quantity} × {w.ProductName} to {w.RecipientName}",
        WriteOffReason.Giveaway => $"Gave away {w.Quantity} × {w.ProductName}" + (w.RecipientName is null ? "" : $" to {w.RecipientName}"),
        _ => $"Removed {w.Quantity} × {w.ProductName} ({ReasonText(w.Reason).ToLowerInvariant()})",
    };

    /// <summary>How a reason reads in movements, the audit log, the journal and the exports (the SPA's labels).</summary>
    public static string ReasonText(WriteOffReason reason) => reason switch
    {
        WriteOffReason.Gift => "Gift",
        WriteOffReason.Giveaway => "Giveaway or prize",
        WriteOffReason.Damaged => "Damaged",
        WriteOffReason.Lost => "Lost",
        WriteOffReason.Stolen => "Stolen",
        WriteOffReason.PersonalUse => "Personal use",
        WriteOffReason.OpenedNotKept => "Opened, not kept",
        _ => "Other",
    };

    // ── Voiding ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Voids a write-off made by mistake. Its copies come back: into the lot they left when it is still there (same
    /// product, not missing or traded away), else into a lot made again from what the copies were (condition, language,
    /// tags, cost) where they were — in their binder pocket while it is free, in a lane the location still takes, and
    /// unplaced when the location is gone. A Restore movement records it (not a purchase), the write-off keeps its
    /// record with who voided it and why, it no longer counts in reports or the P&amp;L, and the audit log gets a line.
    /// </summary>
    /// <exception cref="InventoryActionException">404 unknown (or at a site the caller can't see); 403 can't change that
    /// site; 400 no reason; 409 already voided or its product has been deleted.</exception>
    public WriteOffDto Void(int id, string? reason, SiteAccess access, InventoryActor who)
    {
        var why = InventoryActions.Text(reason, InventoryWriteOff.MaxVoidReasonLength)
                  ?? throw new InventoryActionException(400, "Say why this is being voided.");
        int restoredLot;
        bool newLot;
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var writeOff = ctx.InventoryWriteOffs.FirstOrDefault(w => w.Id == id)
                           ?? throw new InventoryActionException(404, "Write-off not found.");
            InventoryActions.CheckWrite(access, writeOff.SiteId, "Write-off");
            if (writeOff.IsVoided) throw new InventoryActionException(409, "This has already been voided.");
            var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == writeOff.ProductId)
                          ?? throw new InventoryActionException(409, $"{writeOff.ProductName} has been deleted, so its copies can't come back.");

            var now = Now;
            var lot = writeOff.LotId is int lotId
                ? ctx.Lots.FirstOrDefault(l => l.Id == lotId && l.ProductId == writeOff.ProductId && !l.IsMissing && !l.IsTraded)
                : null;
            if (lot is not null && lot.GradingCompany is null && InTransitStock.Snapshot(writeOff.LotSnapshot)?.Slab is null)
            {
                if (!access.CanWrite(InventoryActions.SiteOf(ctx, lot.LocationId)))
                    throw new InventoryActionException(403, "Those copies' lot is now at a site you can't change.");
                lot.Quantity += writeOff.Quantity;
                newLot = false;
            }
            else
            {
                lot = Remake(ctx, product, writeOff.Quantity, writeOff.UnitCost, writeOff.LocationId, writeOff.Section,
                    InTransitStock.Snapshot(writeOff.LotSnapshot), $"Write-off #{writeOff.Id} voided", access, now);
                newLot = true;
            }
            ctx.SaveChanges();

            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = writeOff.ProductId, LotId = lot.Id, Type = MovementType.Restore, Quantity = writeOff.Quantity,
                UnitValue = writeOff.UnitCost, Timestamp = now, WriteOffId = writeOff.Id, Note = $"Write-off #{writeOff.Id} voided: {why}",
            });
            writeOff.VoidedAt = now;
            writeOff.VoidedByUserId = who.UserId;
            writeOff.VoidedByName = who.Name;
            writeOff.VoidReason = why;
            writeOff.RestoredLotId = lot.Id;
            AuditLog.Add(ctx, AuditKinds.WriteOffVoid, AuditActor.Of(who.UserId, who.Name),
                $"Voided removing {writeOff.Quantity} × {writeOff.ProductName} ({ReasonText(writeOff.Reason).ToLowerInvariant()})",
                siteId: writeOff.SiteId, customerId: writeOff.CustomerId, amount: ShrinkageMath.Loss(writeOff.Quantity, writeOff.UnitCost),
                reason: why, details: new { WriteOffId = writeOff.Id, writeOff.Reason, writeOff.Quantity, LotId = lot.Id, NewLot = newLot }, at: now);
            ctx.SaveChanges();
            tx.Commit();
            restoredLot = lot.Id;
        }

        // Copies back in stock may be what a customer is waiting for (like any copies coming in).
        if (newLot) customerHolds?.MatchNewLots([restoredLot], access);

        using var done = dbFactory.CreateDbContext();
        return ToDtos(done, done.InventoryWriteOffs.AsNoTracking().Where(w => w.Id == id).ToList())[0];
    }

    /// <summary>Makes a lot again whose copies left (a voided write-off, a transfer called back) when theirs is gone:
    /// its copy details from the snapshot, back where it was when that location still exists and the caller can change
    /// its site (else unplaced at the default site, which everyone can change). Saves.</summary>
    internal static InventoryLot Remake(OmniCardDbContext ctx, Product product, int quantity, decimal? unitCost, int? locationId,
        string? oldSection, WriteOffLotSnapshot? snapshot, string source, SiteAccess access, DateTime now)
    {
        var location = locationId is int locId ? ctx.StorageContainers.AsNoTracking().FirstOrDefault(c => c.Id == locId) : null;
        if (location is not null && !access.CanWrite(location.SiteId)) location = null;

        string? section = null;
        if (location is not null)
        {
            try
            {
                var placer = new LanePlacer(ctx);
                if (product.Category == ProductCategory.Single)
                    section = placer.SectionFor(location.Id, product.Game, oldSection, LaneChoice.Lenient);
                else
                    placer.ValidateGames(location.Id, [product.Game], LocationDepartments.Of(product));
            }
            catch (LocationRuleException)
            {
                location = null; // the location no longer takes this game: back unplaced
                section = null;
            }
        }

        var lot = new InventoryLot
        {
            ProductId = product.Id,
            Quantity = quantity,
            UnitCost = unitCost,
            AcquisitionDate = snapshot?.AcquisitionDate ?? now,
            Source = snapshot?.Source ?? source,
            LocationId = location?.Id,
            Section = section,
            Condition = snapshot?.Condition,
            Language = snapshot?.Language,
            Note = snapshot?.Note,
            Slab = snapshot?.Slab,
        };
        // A binder copy takes its old pocket back while nothing else is in it.
        if (location is { ContainerType: ContainerType.Binder } && snapshot is { Page: int page, Slot: int slot }
            && page >= 1 && page <= location.TotalPages && slot >= 0 && slot < location.SlotsPerPage
            && !ctx.Lots.Any(l => l.LocationId == location.Id && l.Page == page && l.Slot == slot))
        {
            lot.Page = page;
            lot.Slot = slot;
        }
        ctx.Lots.Add(lot);
        ctx.SaveChanges();

        RestoreTags(ctx, lot.Id, snapshot);
        return lot;
    }

    /// <summary>The copy's own details, to make its lot again later. Read before the lot is changed.</summary>
    internal static string SnapshotOf(OmniCardDbContext ctx, InventoryLot lot)
    {
        var tagIds = ctx.LotTags.AsNoTracking().Where(t => t.LotId == lot.Id).Select(t => t.TagId).ToList();
        return JsonSerializer.Serialize(new WriteOffLotSnapshot(lot.Condition, lot.Language, lot.Note, lot.Source,
            lot.AcquisitionDate, lot.Page, lot.Slot, tagIds.Count == 0 ? null : tagIds, lot.Slab), Json);
    }

    /// <summary>Gives a lot made again its tags, those that still exist. The caller saves.</summary>
    internal static void RestoreTags(OmniCardDbContext ctx, int lotId, WriteOffLotSnapshot? snapshot)
    {
        IReadOnlyList<int> tagIds = snapshot?.TagIds ?? [];
        if (tagIds.Count > 0)
            foreach (var tagId in ctx.Tags.AsNoTracking().Where(t => tagIds.Contains(t.Id)).Select(t => t.Id).ToList())
                ctx.LotTags.Add(new LotTag { LotId = lotId, TagId = tagId });
    }

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Write-offs that occurred between two UTC instants in <paramref name="siteIds"/> (null = every site),
    /// newest first, voided ones included (they're marked).</summary>
    public IReadOnlyList<WriteOffDto> Between(DateTime fromUtc, DateTime toUtc, IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.InventoryWriteOffs.AsNoTracking().Where(w => w.OccurredAt >= fromUtc && w.OccurredAt < toUtc);
        if (siteIds is not null) query = query.Where(w => siteIds.Contains(w.SiteId));
        return ToDtos(ctx, query.OrderByDescending(w => w.OccurredAt).ThenByDescending(w => w.Id).Take(5000).ToList());
    }

    /// <summary>What a customer was given, in <paramref name="siteIds"/> (null = every site), newest first.</summary>
    public IReadOnlyList<WriteOffDto> ForCustomer(int customerId, IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.InventoryWriteOffs.AsNoTracking().Where(w => w.CustomerId == customerId);
        if (siteIds is not null) query = query.Where(w => siteIds.Contains(w.SiteId));
        return ToDtos(ctx, query.OrderByDescending(w => w.OccurredAt).ThenByDescending(w => w.Id).Take(500).ToList());
    }

    internal static List<WriteOffDto> ToDtos(OmniCardDbContext ctx, List<InventoryWriteOff> rows)
    {
        var sites = InventoryActions.SiteNames(ctx);
        return rows.Select(w => ToDto(w, sites.GetValueOrDefault(w.SiteId))).ToList();
    }

    internal static WriteOffDto ToDto(InventoryWriteOff w, string? siteName) =>
        new(w.Id, DateTime.SpecifyKind(w.CreatedAt, DateTimeKind.Utc), w.Reason.ToString(),
            w.ProductId, w.ProductName, w.Category.ToString(), DtoMapping.GameId(w.Game) ?? "", w.LotId, w.Quantity, w.UnitCost,
            ShrinkageMath.Loss(w.Quantity, w.UnitCost), w.UnitMarket,
            Math.Round((w.UnitMarket ?? 0m) * w.Quantity, 2, MidpointRounding.AwayFromZero), w.CustomerId, w.RecipientName, w.Note,
            w.SiteId, siteName, w.CreatedByName, DateTime.SpecifyKind(w.OccurredAt, DateTimeKind.Utc), w.SetCode,
            w.LocationName is null ? null : w.Section is { Length: > 0 } section ? $"{w.LocationName} ▸ {section}" : w.LocationName,
            WriteOffReasons.IsShrinkage(w.Reason), ShrinkageMath.MissingCost(w.UnitCost),
            w.VoidedAt is { } voided ? DateTime.SpecifyKind(voided, DateTimeKind.Utc) : null, w.VoidedByName, w.VoidReason);
}
