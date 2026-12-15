using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.Inventory;

/// <summary>
/// Remove from inventory: copies that leave without a sale (a gift, giveaway or prize, damage, a loss, personal use,
/// a pack opened and not kept). Each is an <see cref="InventoryWriteOff"/> keeping the copies' cost and market price
/// then; the lot gives them up with a WriteOff movement and the audit log gets a line. A gift names its recipient (a
/// customer or a name such as "Walk-in") and why. Only free copies can go (not on an order, pre-order or kiosk hold,
/// not listed). Read back by Reports ▸ Write-offs &amp; gifts and a customer's gifts, the future P&amp;L's expense lines.
/// </summary>
public sealed class InventoryWriteOffService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SellableStockService stock,
    TimeProvider? clock = null)
{
    private readonly object _lock = new();
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>A lot copies can be removed from, with its free copies and what one costs and is worth.</summary>
    public WriteOffTargetDto Target(int lotId, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        var lot = ctx.Lots.AsNoTracking().Include(l => l.Product).FirstOrDefault(l => l.Id == lotId)
                  ?? throw new InventoryActionException(404, "Those copies are gone.");
        var siteId = InventoryActions.SiteOf(ctx, lot.LocationId);
        if (!access.CanRead(siteId)) throw new InventoryActionException(404, "Those copies are gone.");
        var free = FreeCopies(ctx, lot);
        var location = lot.LocationId is int id ? InventoryActions.Locations(ctx, [id]).GetValueOrDefault(id).Name : null;
        return new WriteOffTargetDto(lot.Id, lot.ProductId, lot.Product.Name, lot.Product.SetCode, lot.Product.Category.ToString(),
            DtoMapping.GameId(lot.Product.Game), lot.Quantity, free, lot.UnitCost, Market(lot), siteId, location);
    }

    private int FreeCopies(OmniCardDbContext ctx, InventoryLot lot) =>
        lot.IsMissing || lot.IsTraded
            ? 0
            : InventoryActions.Free(lot.Quantity, stock.ReservedCopies(ctx).GetValueOrDefault(lot.Id),
                InventoryActions.ListedCopies(ctx, [lot.Id]).GetValueOrDefault(lot.Id));

    /// <summary>What one copy is worth now: a single's catalog price for its printing and finish, a sealed product's
    /// market price.</summary>
    private decimal? Market(InventoryLot lot)
    {
        if (lot.Product.Category != ProductCategory.Single) return lot.Product.LastMarketPrice;
        var market = stock.Find(lot.Id)?.MarketPrice;
        return market is > 0m ? market : null;
    }

    /// <summary>Removes copies: see the class summary.</summary>
    /// <exception cref="InventoryActionException">404 unknown lot / customer; 403 a site the caller can't change; 400 a
    /// bad quantity or reason, a gift without a recipient or note; 409 too few free copies.</exception>
    public WriteOffDto WriteOff(WriteOffRequest request, SiteAccess access, InventoryActor who)
    {
        if (request.Quantity is < 1 or > InventoryActions.MaxQuantity)
            throw new InventoryActionException(400, "Remove at least one copy.");
        if (!Enum.TryParse<WriteOffReason>(request.Reason, true, out var reason) || !Enum.IsDefined(reason))
            throw new InventoryActionException(400, "Pick why the copies are leaving.");
        var note = InventoryActions.Text(request.Note, InventoryWriteOff.MaxNoteLength);
        if (reason is WriteOffReason.Gift or WriteOffReason.Other && note is null)
            throw new InventoryActionException(400, reason == WriteOffReason.Gift ? "Say why it was a gift." : "Say why the copies are leaving.");

        decimal? market;
        using (var read = dbFactory.CreateDbContext())
        {
            var lot = read.Lots.AsNoTracking().Include(l => l.Product).FirstOrDefault(l => l.Id == request.LotId)
                      ?? throw new InventoryActionException(404, "Those copies are gone.");
            market = Market(lot);
        }

        int id;
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var lot = ctx.Lots.Include(l => l.Product).FirstOrDefault(l => l.Id == request.LotId)
                      ?? throw new InventoryActionException(404, "Those copies are gone.");
            var product = lot.Product;
            var siteId = InventoryActions.SiteOf(ctx, lot.LocationId);
            InventoryActions.CheckWrite(access, siteId, "Those copies were");

            var reserved = stock.ReservedCopies(ctx).GetValueOrDefault(lot.Id);
            var listed = InventoryActions.ListedCopies(ctx, [lot.Id]).GetValueOrDefault(lot.Id);
            var free = lot.IsMissing || lot.IsTraded ? 0 : InventoryActions.Free(lot.Quantity, reserved, listed);
            if (request.Quantity > free)
                throw new InventoryActionException(409, ProductOpeningService.FreeMessage(lot.Quantity, free, reserved, listed));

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

            var now = Now;
            var writeOff = new InventoryWriteOff
            {
                ProductId = product.Id, ProductName = product.Name, Category = product.Category, Game = product.Game, LotId = lot.Id,
                Quantity = request.Quantity, Reason = reason, UnitCost = lot.UnitCost, UnitMarket = market, CustomerId = customerId,
                RecipientName = recipient, Note = note, SiteId = siteId, CreatedAt = now, CreatedByUserId = who.UserId,
                CreatedByName = who.Name,
            };
            ctx.InventoryWriteOffs.Add(writeOff);
            ctx.SaveChanges();

            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = product.Id, LotId = lot.Id, Type = MovementType.WriteOff, Quantity = request.Quantity, UnitValue = lot.UnitCost,
                Timestamp = now, WriteOffId = writeOff.Id, Note = ReasonText(reason) + (note is null ? "" : $": {note}"),
            });
            var cost = (lot.UnitCost ?? 0m) * request.Quantity;
            AuditLog.Add(ctx, AuditKinds.WriteOff, AuditActor.Of(who.UserId, who.Name), Summary(writeOff),
                siteId: siteId, customerId: customerId, amount: Math.Round(cost, 2, MidpointRounding.AwayFromZero), reason: note,
                details: new { writeOff.Reason, writeOff.Quantity, writeOff.UnitCost, writeOff.UnitMarket, writeOff.LotId, writeOff.ProductId, Recipient = recipient },
                at: now);

            lot.Quantity -= request.Quantity;
            if (lot.Quantity <= 0) ctx.Lots.Remove(lot);
            ctx.SaveChanges();
            tx.Commit();
            id = writeOff.Id;
        }

        using var done = dbFactory.CreateDbContext();
        return ToDtos(done, done.InventoryWriteOffs.AsNoTracking().Where(w => w.Id == id).ToList())[0];
    }

    private static string Summary(InventoryWriteOff w) => w.Reason switch
    {
        WriteOffReason.Gift => $"Gave {w.Quantity} × {w.ProductName} to {w.RecipientName}",
        WriteOffReason.Giveaway => $"Gave away {w.Quantity} × {w.ProductName}" + (w.RecipientName is null ? "" : $" to {w.RecipientName}"),
        _ => $"Removed {w.Quantity} × {w.ProductName} ({ReasonText(w.Reason).ToLowerInvariant()})",
    };

    private static string ReasonText(WriteOffReason reason) => reason switch
    {
        WriteOffReason.Gift => "Gift",
        WriteOffReason.Giveaway => "Giveaway or prize",
        WriteOffReason.Damaged => "Damaged",
        WriteOffReason.Lost => "Lost or stolen",
        WriteOffReason.PersonalUse => "Personal use",
        WriteOffReason.OpenedNotKept => "Opened, not kept",
        _ => "Other",
    };

    /// <summary>Write-offs between two UTC instants in <paramref name="siteIds"/> (null = every site), newest first.</summary>
    public IReadOnlyList<WriteOffDto> Between(DateTime fromUtc, DateTime toUtc, IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.InventoryWriteOffs.AsNoTracking().Where(w => w.CreatedAt >= fromUtc && w.CreatedAt < toUtc);
        if (siteIds is not null) query = query.Where(w => siteIds.Contains(w.SiteId));
        return ToDtos(ctx, query.OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id).Take(5000).ToList());
    }

    /// <summary>What a customer was given, in <paramref name="siteIds"/> (null = every site), newest first.</summary>
    public IReadOnlyList<WriteOffDto> ForCustomer(int customerId, IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.InventoryWriteOffs.AsNoTracking().Where(w => w.CustomerId == customerId);
        if (siteIds is not null) query = query.Where(w => siteIds.Contains(w.SiteId));
        return ToDtos(ctx, query.OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id).Take(500).ToList());
    }

    private static List<WriteOffDto> ToDtos(OmniCardDbContext ctx, List<InventoryWriteOff> rows)
    {
        var sites = InventoryActions.SiteNames(ctx);
        return rows.Select(w => new WriteOffDto(w.Id, DateTime.SpecifyKind(w.CreatedAt, DateTimeKind.Utc), w.Reason.ToString(),
            w.ProductId, w.ProductName, w.Category.ToString(), DtoMapping.GameId(w.Game), w.LotId, w.Quantity, w.UnitCost,
            Math.Round((w.UnitCost ?? 0m) * w.Quantity, 2, MidpointRounding.AwayFromZero), w.UnitMarket,
            Math.Round((w.UnitMarket ?? 0m) * w.Quantity, 2, MidpointRounding.AwayFromZero), w.CustomerId, w.RecipientName, w.Note,
            w.SiteId, sites.GetValueOrDefault(w.SiteId), w.CreatedByName)).ToList();
    }
}
