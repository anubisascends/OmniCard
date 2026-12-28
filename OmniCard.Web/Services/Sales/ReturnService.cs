using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Storage;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Rewards;
using OmniCard.Web.Services.TagRules;

using OmniCard.Web.Services.Staff;
using OmniCard.Shared.Security;
using OmniCard.Shared.Slabs;

namespace OmniCard.Web.Services.Sales;

/// <summary>Who is taking a return back, and whether they may give money back on a counter sale
/// (<c>sales.counter.refund</c>, which also allows a void).</summary>
/// <summary>Who takes the return. <see cref="AtRegister"/>: a manager could approve what they can't do alone.</summary>
public sealed record Returner(int? UserId, string Name, bool CanRefundCounter, StaffApproval? Approval = null, bool AtRegister = false);

/// <summary>
/// Returns, refunds and voids on shipped / completed orders. A return picks lines and copies; each line either goes
/// back into stock (into the copy's own lot when it's still where the copies go, else a new lot built from the
/// line's snapshots at the cost it had, placed through <see cref="LanePlacer"/> and given the tag rules) or not
/// (damaged, kept, never sent). Money goes back as negative <see cref="OrderPayment"/>s by tender, store credit and
/// gift cards through their ledgers. On the lot the sale came from it writes a <see cref="MovementType.Return"/>
/// (restocked) or <see cref="MovementType.Refund"/> (not), so realized profit loses the refunded proceeds and, for
/// restocked copies, their cost. Reward points the returned items earned are taken back, and points that paid for them
/// can go back as points. A void takes a whole same-day counter sale back the way it was paid.
/// </summary>
public sealed class ReturnService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    StoreCreditService storeCredit,
    GiftCardService giftCards,
    CounterSettingsService counterSettings,
    IIntakeSettingsService intakeSettings,
    TagRuleService? tagRules = null,
    TimeProvider? clock = null,
    RewardService? rewards = null,
    CustomerHolds.CustomerHoldService? customerHolds = null)
{
    private readonly object _lock = new();
    private TimeProvider Clock => clock ?? TimeProvider.System;

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>What the Return dialog needs: each line's returnable copies, their refund and where they'd go.</summary>
    public ReturnPreviewDto Preview(int orderId, SiteAccess access, Returner who)
    {
        using var ctx = dbFactory.CreateDbContext();
        var order = Returnable(ctx, orderId);
        var lines = ctx.OrderLines.AsNoTracking().Where(l => l.OrderId == orderId).OrderBy(l => l.Id).ToList();
        var returned = ReturnedCopies(ctx, orderId);
        var paid = LinePaid(order, lines);
        var taxes = OrderTax.LineShares(order, lines);
        var products = ProductsOf(ctx, lines);
        var payments = ctx.OrderPayments.AsNoTracking().Where(p => p.OrderId == orderId).OrderBy(p => p.Id).ToList();

        var result = new List<ReturnLinePreviewDto>();
        foreach (var line in lines)
        {
            var back = returned.GetValueOrDefault(line.Id);
            var left = Math.Max(0, line.Quantity - back);
            var why = NotReturnable(line, products, left);
            var steps = why is null
                ? Enumerable.Range(1, left).Select(k => RefundFor(paid[line.Id], line.Quantity, back, k)).ToList()
                : [];
            int? locationId = null;
            string? locationName = null;
            if (why is null && !line.IsAdHoc && products.TryGetValue(line.ProductId!.Value, out var product)
                && DefaultLocation(ctx, order, line, product, access) is { } target)
                (locationId, locationName) = (target.Id, target.Name);
            result.Add(new ReturnLinePreviewDto(line.Id, line.NameSnapshot, line.SetSnapshot, line.ConditionSnapshot,
                line.IsFoilSnapshot, line.LanguageSnapshot, line.Quantity, back, why is null ? left : 0, steps,
                locationId, locationName, why)
            {
                RefundOnly = line.IsAdHoc,
                TaxSteps = steps.Select((_, i) => RefundFor(taxes.GetValueOrDefault(line.Id), line.Quantity, back, i + 1)).ToList(),
            });
        }

        var walkIn = counterSettings.WalkInCustomerId(ctx);
        return new ReturnPreviewDto(order.Id, result,
            MaxRefund(payments),
            CanVoid: (who.CanRefundCounter || who.AtRegister) && Voidable(ctx, order) is null,
            CanRefund: order.Channel != SalesChannel.Counter || who.CanRefundCounter || who.AtRegister,
            CustomerCredit: order.CustomerId == walkIn ? null : StoreCreditService.Balance(ctx, order.CustomerId),
            PaymentDtos.From(Standing(payments.Where(p => p.ReturnId is null).ToList())))
        {
            RefundNeedsApproval = order.Channel == SalesChannel.Counter && !who.CanRefundCounter,
            PointsCredit = order.StoreCreditApplied,
            PointsRedeemed = order.PointsRedeemed,
            TaxKept = TaxKept(order, lines, returned),
        };
    }

    /// <summary>The returns of an order, oldest first, for its panel.</summary>
    public static IReadOnlyList<OrderReturnDto> ReturnsOf(OmniCardDbContext ctx, int orderId)
    {
        var returns = ctx.OrderReturns.AsNoTracking().Include(r => r.Lines)
            .Where(r => r.OrderId == orderId).OrderBy(r => r.Id).ToList();
        if (returns.Count == 0) return [];
        var names = ctx.OrderLines.AsNoTracking().Where(l => l.OrderId == orderId)
            .ToDictionary(l => l.Id, l => l.NameSnapshot);
        var refunds = ctx.OrderPayments.AsNoTracking().Where(p => p.OrderId == orderId && p.ReturnId != null)
            .OrderBy(p => p.Id).ToList();
        return returns.Select(r => new OrderReturnDto(r.Id, r.CreatedAt.AsUtc(), r.CreatedByName, r.Reason, r.RefundTotal, r.IsVoid,
                r.Lines.OrderBy(l => l.Id).Select(l => new OrderReturnLineDto(l.OrderLineId, names.GetValueOrDefault(l.OrderLineId) ?? "",
                    l.Quantity, l.Refund, l.Restocked, l.LocationName)).ToList(),
                PaymentDtos.From(refunds.Where(p => p.ReturnId == r.Id))))
            .ToList();
    }

    /// <summary>Copies of each line of the order that came back (line id → copies).</summary>
    public static Dictionary<int, int> ReturnedCopies(OmniCardDbContext ctx, int orderId) =>
        (from l in ctx.OrderReturnLines.AsNoTracking()
         join r in ctx.OrderReturns.AsNoTracking() on l.ReturnId equals r.Id
         where r.OrderId == orderId
         select new { l.OrderLineId, l.Quantity })
        .AsEnumerable()
        .GroupBy(x => x.OrderLineId)
        .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

    /// <summary>The return receipt: the sale's receipt header with the returned copies and where the money went.</summary>
    public static ReceiptDocument ReturnReceipt(ReceiptDocument sale, OrderReturnDto ret, IReadOnlyList<OrderLine> lines)
    {
        var byId = lines.ToDictionary(l => l.Id);
        sale.IsReturn = true;
        sale.Title = ret.IsVoid ? "VOID" : "RETURN";
        sale.ReturnReason = ret.Reason;
        sale.OrderDate = ret.CreatedAt;
        sale.CashierName = ret.CreatedByName;
        sale.ShowPrices = true;
        sale.Lines = ret.Lines.Select(l =>
        {
            var line = byId.GetValueOrDefault(l.OrderLineId);
            return new ReceiptLine
            {
                Name = l.Name,
                Set = line?.SetSnapshot,
                Condition = line?.ConditionSnapshot,
                IsFoil = line?.IsFoilSnapshot ?? false,
                Quantity = l.Quantity,
                UnitSalePrice = l.Quantity > 0 ? l.Refund / l.Quantity : 0m,
                LineTotal = l.Refund,
            };
        }).ToList();
        sale.ItemsTotal = ret.RefundTotal;
        sale.GrandTotal = ret.RefundTotal;
        sale.Payments = ret.Refunds.Select(p => new ReceiptPayment
        {
            Tender = Enum.TryParse<PaymentTender>(p.Tender, out var tender) ? ReceiptService.TenderDisplay(tender) : p.Tender,
            Amount = -p.Amount,
            Reference = p.Reference,
        }).ToList();
        sale.Change = 0m;
        sale.BalanceDue = 0m;
        sale.RefundedTotal = 0m;
        sale.PointsEarned = null;
        sale.PointsBalance = null;
        return sale;
    }

    // ── Writing ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Takes copies back and refunds them.</summary>
    /// <exception cref="CheckoutException">404 unknown order/line/location/gift card; 403 no right to refund a counter
    /// sale or write to the location; 409 when the order or line can't take it back, the refund is too large, or a
    /// location won't take the card; 400 bad input.</exception>
    public OrderReturnDto Return(int orderId, ReturnRequest request, SiteAccess access, Returner who)
    {
        var refunds = ParseRefunds(request.Refunds);
        var reason = Reason(request.Reason);
        var (returnId, newLots) = Write(who, ctx =>
        {
            var order = Returnable(ctx, orderId);
            var lines = ctx.OrderLines.Where(l => l.OrderId == orderId).ToDictionary(l => l.Id);
            var returned = ReturnedCopies(ctx, orderId);
            var paid = LinePaid(order, lines.Values.ToList());
            var products = ProductsOf(ctx, lines.Values);

            if (request.Lines is not { Count: > 0 })
                throw new CheckoutException(400, "Pick what's coming back.");
            if (request.Lines.Select(l => l.OrderLineId).Distinct().Count() != request.Lines.Count)
                throw new CheckoutException(400, "Each line can be picked once.");

            var picks = new List<Pick>();
            foreach (var r in request.Lines)
            {
                var line = lines.GetValueOrDefault(r.OrderLineId)
                           ?? throw new CheckoutException(404, "That line isn't on this order.");
                var back = returned.GetValueOrDefault(line.Id);
                var left = Math.Max(0, line.Quantity - back);
                if (NotReturnable(line, products, left) is { } why)
                    throw new CheckoutException(409, $"{line.NameSnapshot}: {why}");
                if (r.Quantity < 1 || r.Quantity > left)
                    throw new CheckoutException(400, $"{line.NameSnapshot}: return 1 to {left} copies.");
                int? location = null;
                if (r.Restock && line.IsAdHoc)
                    throw new CheckoutException(409, $"{line.NameSnapshot} was rung up under a department: there's no stock to put back.");
                if (r.Restock)
                    location = r.LocationId ?? throw new CheckoutException(400, $"Pick where {line.NameSnapshot} goes back.");
                picks.Add(new Pick(line, line.IsAdHoc ? null : products[line.ProductId!.Value], r.Quantity, location,
                    RefundFor(paid[line.Id], line.Quantity, back, r.Quantity), paid[line.Id]));
            }

            var total = refunds.Sum(t => t.Amount);
            var most = picks.Sum(p => p.Default);
            if (total > most)
                throw new CheckoutException(409, $"These copies paid {most:0.00}: the refund can't be more.");
            var payments = ctx.OrderPayments.AsNoTracking().Where(p => p.OrderId == orderId).ToList();
            if (MaxRefund(payments) is decimal left2 && total > left2)
                throw new CheckoutException(409, $"Only {left2:0.00} was paid on this order (less refunds).");
            // Points go back as points: what they paid is never handed out as money.
            var points = refunds.Where(r => r.Tender == PaymentTender.RewardPoints).Sum(r => r.Amount);
            if (points > order.StoreCreditApplied)
                throw new CheckoutException(409, $"Only {order.StoreCreditApplied:0.00} was paid with points on this order (less what went back).");
            // Nor does money that has to stay for the tax on what the customer keeps: points don't pay tax.
            foreach (var pick in picks)
                returned[pick.Line.Id] = returned.GetValueOrDefault(pick.Line.Id) + pick.Quantity;
            var money = Math.Max(0m, payments.Where(p => p.Tender != PaymentTender.RewardPoints).Sum(p => p.Amount)
                                     - TaxKept(order, lines.Values.ToList(), returned));
            if (order.StoreCreditApplied > 0 && total - points > money)
                throw new CheckoutException(409, $"At most {money:0.00} of this can go back as money: give the rest back as reward points.");
            if (total > 0 && order.Channel == SalesChannel.Counter && !who.CanRefundCounter)
                throw new CheckoutException(403, "You don't have the right to refund counter sales.", Permissions.SalesCounterRefund);

            // Each line's share of the refund (in cents, by what it paid), for its record and its movement.
            var shares = CheckoutMath.Share(total, picks.Select(p => p.Default).ToList());
            for (var i = 0; i < picks.Count; i++)
                picks[i] = picks[i] with { Refund = shares[i] };
            return Apply(ctx, order, picks, refunds, reason, isVoid: false, access, who);
        });
        tagRules?.ApplyToNewLots(newLots);
        customerHolds?.MatchNewLots(newLots);
        using var read = dbFactory.CreateDbContext();
        return ReturnsOf(read, orderId).First(r => r.Id == returnId);
    }

    /// <summary>Takes a whole same-day counter sale back: every copy to where it came from (else the site's intake
    /// location), every payment back to its tender, gift cards it loaded unloaded.</summary>
    public OrderReturnDto Void(int orderId, string? reasonText, SiteAccess access, Returner who)
    {
        if (!who.CanRefundCounter)
            throw new CheckoutException(403, "You don't have the right to void sales.", Permissions.SalesCounterRefund);
        var reason = Reason(reasonText);
        var (returnId, newLots) = Write(who, ctx =>
        {
            var order = Returnable(ctx, orderId);
            if (Voidable(ctx, order) is { } why)
                throw new CheckoutException(409, why);
            var lines = ctx.OrderLines.Where(l => l.OrderId == orderId).OrderBy(l => l.Id).ToList();
            var paid = LinePaid(order, lines);
            var products = ProductsOf(ctx, lines);

            var picks = new List<Pick>();
            foreach (var line in lines)
            {
                if (line.GiftCardId is int cardId)
                {
                    // Unload what the sale loaded, while it's still on the card.
                    var load = CheckoutMath.Round(line.Quantity * line.UnitSalePrice);
                    var onCard = GiftCardService.Balance(ctx, cardId);
                    if (onCard < load)
                        throw new CheckoutException(409, $"The gift card this sale loaded has been spent ({onCard:0.00} left): it can't be voided.");
                    ctx.GiftCardEntries.Add(GiftCardService.NewEntry(cardId, -load, $"Sale #{order.Id} voided", who.UserId, who.Name, order.Id));
                    picks.Add(new Pick(line, null, line.Quantity, null, paid[line.Id], paid[line.Id]) { Refund = paid[line.Id] });
                    continue;
                }
                if (NotReturnable(line, products, line.Quantity) is not null)
                    continue;
                if (line.IsAdHoc)
                {
                    // Nothing to put back: the money only.
                    picks.Add(new Pick(line, null, line.Quantity, null, paid[line.Id], paid[line.Id]) { Refund = paid[line.Id] });
                    continue;
                }
                var product = products[line.ProductId!.Value];
                var target = DefaultLocation(ctx, order, line, product, access)
                             ?? throw new CheckoutException(409, $"There's no location to put {line.NameSnapshot} back into: return it instead.");
                picks.Add(new Pick(line, product, line.Quantity, target.Id, paid[line.Id], paid[line.Id]) { Refund = paid[line.Id] });
            }

            // Every payment goes back the way it came.
            var walkIn = counterSettings.WalkInCustomerId(ctx);
            var refunds = Standing(ctx.OrderPayments.AsNoTracking().Where(p => p.OrderId == orderId).ToList())
                .Select(p => new Refund(p.Tender, p.Amount, p.Reference, p.GiftCardId))
                .ToList();
            if (refunds.Any(r => r.Tender == PaymentTender.StoreCredit) && order.CustomerId == walkIn)
                throw new CheckoutException(409, "This sale was paid with store credit but has no customer.");
            return Apply(ctx, order, picks, refunds, reason, isVoid: true, access, who);
        });
        tagRules?.ApplyToNewLots(newLots);
        customerHolds?.MatchNewLots(newLots);
        using var read = dbFactory.CreateDbContext();
        return ReturnsOf(read, orderId).First(r => r.Id == returnId);
    }

    private sealed record Pick(OrderLine Line, Product? Product, int Quantity, int? LocationId, decimal Default, decimal LinePaid)
    {
        /// <summary>This pick's share of the refund (tax included).</summary>
        public decimal Refund { get; init; }
    }

    private sealed record Refund(PaymentTender Tender, decimal Amount, string? Reference, int? GiftCardId = null);

    private (int ReturnId, List<int> NewLots) Write(Returner who, Func<OmniCardDbContext, (int, List<int>)> write)
    {
        lock (_lock)
        {
            return storeCredit.Locked(() => giftCards.Locked(() => RewardService.Locked(() => RegisterShiftService.Locked(() =>
            {
                using var ctx = dbFactory.CreateDbContext();
                using var tx = ctx.Database.BeginTransaction();
                try
                {
                    var result = write(ctx);
                    tx.Commit();
                    return result;
                }
                catch (LocationRuleException ex)
                {
                    throw new CheckoutException(409, ex.Message);
                }
            }))));
        }
    }

    /// <summary>Writes the return: stock back, movements, refund payments and ledger entries. Validates every
    /// placement and tender before it saves.</summary>
    private (int, List<int>) Apply(OmniCardDbContext ctx, Order order, List<Pick> picks, IReadOnlyList<Refund> refunds,
        string? reason, bool isVoid, SiteAccess access, Returner who)
    {
        var now = Clock.GetUtcNow().UtcDateTime;
        var placer = new LanePlacer(ctx);
        var note = $"Return on {order.OrderNumber ?? $"order #{order.Id}"}";

        // Where each restocked pick goes (checked first: nothing is written until all of them fit).
        var placements = new Dictionary<Pick, (StorageContainer Location, string? Section)>();
        foreach (var pick in picks.Where(p => p.LocationId is not null))
        {
            var location = ctx.StorageContainers.AsNoTracking().FirstOrDefault(c => c.Id == pick.LocationId)
                           ?? throw new CheckoutException(404, "That location no longer exists.");
            if (!access.CanWrite(location.SiteId))
                throw new CheckoutException(403, $"You can't put copies into {location.Name}.");
            var product = pick.Product!;
            string? section;
            if (product.Category == ProductCategory.Single)
            {
                var requested = location.Id == pick.Line.LocationIdSnapshot ? pick.Line.SectionSnapshot : null;
                section = placer.SectionFor(location.Id, product.Game, requested, LaneChoice.Lenient);
            }
            else
            {
                placer.ValidateGames(location.Id, [product.Game], LocationDepartments.Of(product));
                section = null;
            }
            placements[pick] = (location, section);
        }

        // Tenders: store credit needs a real customer, a gift card must exist and be usable.
        var walkIn = counterSettings.WalkInCustomerId(ctx);
        var cards = new Dictionary<Refund, GiftCard>();
        foreach (var refund in refunds)
        {
            if (refund.Tender == PaymentTender.StoreCredit && order.CustomerId == walkIn)
                throw new CheckoutException(409, "Pick a customer on the order to refund to store credit.");
            if (refund.Tender != PaymentTender.GiftCard) continue;
            GiftCard? card;
            if (refund.GiftCardId is int id)
                card = ctx.GiftCards.AsNoTracking().FirstOrDefault(g => g.Id == id);
            else
            {
                var code = GiftCards.Normalize(refund.Reference)
                           ?? throw new CheckoutException(400, "Type or scan the gift card's number.");
                card = ctx.GiftCards.AsNoTracking().FirstOrDefault(g => g.Code == code)
                       ?? throw new CheckoutException(404, $"No gift card {GiftCards.Masked(code)}.");
            }
            if (card is null)
                throw new CheckoutException(404, "The gift card this was paid with no longer exists.");
            if (card.Disabled)
                throw new CheckoutException(409, $"Gift card {GiftCards.Masked(card.Code)} is disabled.");
            cards[refund] = card;
        }

        var ret = new OrderReturn
        {
            OrderId = order.Id,
            CreatedAt = now,
            CreatedByUserId = who.UserId,
            CreatedByName = who.Name,
            Reason = reason,
            RefundTotal = refunds.Sum(r => r.Amount),
            IsVoid = isVoid,
        };
        ctx.OrderReturns.Add(ret);

        var newLots = new List<(InventoryLot Lot, Pick Pick)>();
        var claimedPockets = new HashSet<(int Location, int Page, int Slot)>();
        foreach (var pick in picks)
        {
            var line = pick.Line;
            var returnLine = new OrderReturnLine
            {
                OrderLineId = line.Id,
                Quantity = pick.Quantity,
                Refund = pick.Refund,
                Restocked = placements.ContainsKey(pick),
            };
            ret.Lines.Add(returnLine);
            if (pick.Product is null) continue; // a gift card line (void: unloaded above) or an ad-hoc item (no stock)

            // The money off the sale's proceeds: the refund before tax (the Sell movement was before tax too).
            var preTax = pick.LinePaid == 0m ? 0m : pick.Refund * Math.Max(0m, line.NetTotal) / pick.LinePaid;
            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = pick.Product.Id,
                LotId = line.LotId,
                OrderLineId = line.Id,
                Type = returnLine.Restocked ? MovementType.Return : MovementType.Refund,
                Quantity = pick.Quantity,
                UnitValue = Math.Round(preTax / pick.Quantity, 4, MidpointRounding.AwayFromZero),
                Timestamp = now,
                Note = note,
            });

            if (!placements.TryGetValue(pick, out var place)) continue;
            returnLine.LocationName = place.Section is null ? place.Location.Name : $"{place.Location.Name} ▸ {place.Section}";

            // Back into the copy's own lot when it's still there (same location, lane and copy details); else a new
            // lot like the one sold, at what it cost.
            var own = line.LotId is int lotId ? ctx.Lots.FirstOrDefault(l => l.Id == lotId) : null;
            if (own is not null && own.GradingCompany is null && line.SlabSnapshot is null && own.LocationId == place.Location.Id && !own.IsTraded
                && StorageLane.NameKey(own.Section) == StorageLane.NameKey(place.Section)
                && own.Condition == line.ConditionSnapshot && own.Language == line.LanguageSnapshot)
            {
                own.Quantity += pick.Quantity;
                returnLine.RestockLotId = own.Id;
                continue;
            }
            var lot = new InventoryLot
            {
                ProductId = pick.Product.Id,
                Quantity = pick.Quantity,
                UnitCost = line.UnitCostSnapshot,
                AcquisitionDate = now,
                Source = note,
                LocationId = place.Location.Id,
                Section = place.Section,
                Condition = line.ConditionSnapshot,
                Language = line.LanguageSnapshot,
                Slab = SlabInfo.FromJson(line.SlabSnapshot),
            };
            // A single going back where it was sold from takes its old binder pocket while nothing else is in it.
            if (pick.Product.Category == ProductCategory.Single && place.Location.Id == line.LocationIdSnapshot
                && place.Location.ContainerType == ContainerType.Binder
                && line.PageSnapshot is int page && line.SlotSnapshot is int slot
                && page >= 1 && page <= place.Location.TotalPages && slot >= 0 && slot < place.Location.SlotsPerPage
                && claimedPockets.Add((place.Location.Id, page, slot))
                && !ctx.Lots.Any(l => l.LocationId == place.Location.Id && l.Page == page && l.Slot == slot))
            {
                lot.Page = page;
                lot.Slot = slot;
            }
            ctx.Lots.Add(lot);
            newLots.Add((lot, pick));
        }
        ctx.SaveChanges();

        foreach (var (lot, pick) in newLots)
        {
            ret.Lines.First(l => l.OrderLineId == pick.Line.Id).RestockLotId = lot.Id;
            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = lot.ProductId,
                LotId = lot.Id,
                Type = MovementType.Acquire,
                Quantity = lot.Quantity,
                UnitValue = lot.UnitCost,
                Timestamp = now,
                Note = note,
            });
        }

        // Refunds come out of the site's open register shift; cash can't leave a register that must be open.
        var shiftId = RegisterShiftService.Stamp(ctx, order.SiteId);
        if (shiftId is null && refunds.Any(r => r.Tender == PaymentTender.Cash) && counterSettings.Get().RequiresShift(order.SiteId))
            throw new CheckoutException(409, "Open the register before giving cash back.");
        var why = isVoid ? $"Sale #{order.Id} voided" : $"Refund on order #{order.Id}";
        var actor = new RewardActor(who.UserId, who.Name);
        foreach (var refund in refunds)
        {
            var card = cards.GetValueOrDefault(refund);
            var pointsBack = refund.Tender == PaymentTender.RewardPoints
                ? (rewards ?? throw new CheckoutException(409, "Reward points can't be given back right now.")).GiveBack(ctx, order, refund.Amount, actor, why, now)
                : 0;
            ctx.OrderPayments.Add(new OrderPayment
            {
                OrderId = order.Id,
                ReturnId = ret.Id,
                Tender = refund.Tender,
                Amount = -refund.Amount,
                Reference = card is not null ? GiftCards.Masked(card.Code)
                    : refund.Tender == PaymentTender.RewardPoints ? RewardService.Reference(pointsBack) : refund.Reference,
                GiftCardId = card?.Id,
                PointsRedeemed = refund.Tender == PaymentTender.RewardPoints ? -pointsBack : null,
                CreatedAt = now,
                CreatedByUserId = who.UserId,
                CreatedByName = who.Name,
                ShiftId = shiftId,
            });
            if (refund.Tender == PaymentTender.StoreCredit)
            {
                StoreCreditService.Post(ctx, order.CustomerId, refund.Amount,
                    isVoid ? StoreCreditType.OrderVoidReversal : StoreCreditType.ReturnRefund, why, who.UserId, who.Name, order.Id);
            }
            else if (card is not null)
            {
                ctx.GiftCardEntries.Add(GiftCardService.NewEntry(card.Id, refund.Amount, why, who.UserId, who.Name, order.Id));
            }
        }

        // The customer loses the points these items earned.
        if (isVoid)
            rewards?.Reverse(ctx, order, actor, why, now);
        else
            rewards?.AfterReturn(ctx, order, ctx.OrderLines.Where(l => l.OrderId == order.Id).ToList(), actor, $"Return on order #{order.Id}", now);

        // Voids, and returns that give money back, go in the audit log.
        if (isVoid || ret.RefundTotal > 0)
        {
            var label = order.OrderNumber ?? $"#{order.Id}";
            var items = picks.Sum(p => p.Quantity);
            var tenders = string.Join(", ", refunds.GroupBy(r => r.Tender).Select(g => $"{g.Key} {g.Sum(r => r.Amount):0.00}"));
            AuditLog.Add(ctx, isVoid ? AuditKinds.Void : AuditKinds.Refund,
                AuditActor.Of(who.UserId, who.Name, who.Approval?.Permission == Permissions.SalesCounterRefund ? who.Approval : null),
                isVoid
                    ? $"Sale {label} voided: {ret.RefundTotal:0.00} back ({tenders})."
                    : $"Return on order {label}: {items} item(s), {ret.RefundTotal:0.00} back ({tenders}).",
                siteId: order.SiteId, orderId: order.Id, customerId: order.CustomerId, amount: ret.RefundTotal, reason: reason,
                details: new
                {
                    returnId = ret.Id,
                    lines = picks.Select(p => new { orderLineId = p.Line.Id, name = p.Line.NameSnapshot, p.Quantity, p.Refund, restocked = p.LocationId != null }),
                    refunds = refunds.Select(r => new { tender = r.Tender.ToString(), r.Amount }),
                },
                at: now);
        }
        ctx.SaveChanges();
        // An event entry given back frees the seat (inside the ledgers' locks, which every other seat change holds too).
        Events.EventSeats.Refunded(ctx, picks.Select(p => p.Line).ToList(), now);
        return (ret.Id, newLots.Select(n => n.Lot.Id).ToList());
    }

    // ── Rules ────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The order, if it can take returns (shipped or completed; a counter sale once it's paid for).</summary>
    private static Order Returnable(OmniCardDbContext ctx, int orderId)
    {
        var order = ctx.Orders.AsNoTracking().FirstOrDefault(o => o.Id == orderId)
                    ?? throw new CheckoutException(404, "Order not found.");
        if (order.Status is not (OrderStatus.Shipped or OrderStatus.Completed) || CheckoutService.IsOpenCart(order))
            throw new CheckoutException(409, "Only a shipped or completed order can take returns.");
        return order;
    }

    /// <summary>Why the order can't be voided, or null when it can: a counter sale completed today with nothing
    /// returned yet.</summary>
    private string? Voidable(OmniCardDbContext ctx, Order order)
    {
        if (order.Channel != SalesChannel.Counter || order.CompletedAt is not DateTime completed)
            return "Only a counter sale can be voided.";
        var today = Clock.GetLocalNow().Date;
        var day = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(completed, DateTimeKind.Utc), Clock.LocalTimeZone).Date;
        if (day != today)
            return "Only a sale made today can be voided: take a return instead.";
        if (ctx.OrderReturns.Any(r => r.OrderId == order.Id))
            return "Part of this sale was already returned: take a return instead.";
        return null;
    }

    private static string? NotReturnable(OrderLine line, IReadOnlyDictionary<int, Product> products, int left)
    {
        if (line.GiftCardId is not null) return "Gift cards can't be returned.";
        if (line.StockRecordedAt is null) return "Its copies never left stock.";
        if (line.IsAdHoc) return left <= 0 ? "Every copy has come back." : null;
        if (line.ProductId is not int productId || !products.ContainsKey(productId)) return "Its product no longer exists.";
        if (left <= 0) return "Every copy has come back.";
        return null;
    }

    /// <summary>What each line paid in all: its net (after discounts) plus its share of the tax when the tax was
    /// added on top (its recorded tax, else shared by net value in cents, see <see cref="OrderTax.LineShares"/>).</summary>
    internal static Dictionary<int, decimal> LinePaid(Order order, IReadOnlyList<OrderLine> lines)
    {
        var tax = order.PricesIncludeTax ? new Dictionary<int, decimal>() : OrderTax.LineShares(order, lines);
        return lines.ToDictionary(l => l.Id, l => Math.Max(0m, l.NetTotal) + tax.GetValueOrDefault(l.Id));
    }

    /// <summary>The refund for <paramref name="copies"/> more of a line that paid <paramref name="linePaid"/> for
    /// <paramref name="quantity"/> copies, <paramref name="already"/> of which came back: the cents always add up to
    /// the line's total once every copy is back.</summary>
    private static decimal RefundFor(decimal linePaid, int quantity, int already, int copies)
    {
        decimal PaidFor(int n) => quantity <= 0 ? 0m : CheckoutMath.Round(linePaid * n / quantity);
        return PaidFor(already + copies) - PaidFor(already);
    }

    /// <summary>The tax on the copies that haven't come back (<paramref name="returned"/>: line id → copies that have).</summary>
    private static decimal TaxKept(Order order, IReadOnlyList<OrderLine> lines, IReadOnlyDictionary<int, int> returned)
    {
        var taxes = OrderTax.LineShares(order, lines);
        return lines.Sum(l => taxes.GetValueOrDefault(l.Id) is var tax && tax > 0m
            ? tax - RefundFor(tax, l.Quantity, 0, returned.GetValueOrDefault(l.Id))
            : 0m);
    }

    /// <summary>What was paid on the order less refunds, or null when it has no payments on record.</summary>
    private static decimal? MaxRefund(IReadOnlyList<OrderPayment> payments) =>
        payments.Count == 0 ? null : Math.Max(0m, payments.Sum(p => p.Amount));

    /// <summary>The payments that still stand, each with what's left of it: one voided before the sale was finished (a
    /// tab's), or given back since, isn't there to refund again.</summary>
    private static List<OrderPayment> Standing(IReadOnlyCollection<OrderPayment> payments)
    {
        var left = PaymentLedger.Left(payments);
        return payments.Where(p => left.GetValueOrDefault(p.Id) > 0m).OrderBy(p => p.Id)
            .Select(p => new OrderPayment
            {
                Id = p.Id, OrderId = p.OrderId, Tender = p.Tender, Amount = left[p.Id], Reference = p.Reference, GiftCardId = p.GiftCardId,
                Tendered = left[p.Id] == p.Amount ? p.Tendered : null, PointsRedeemed = left[p.Id] == p.Amount ? p.PointsRedeemed : null,
                CreatedAt = p.CreatedAt, CreatedByUserId = p.CreatedByUserId, CreatedByName = p.CreatedByName, ShiftId = p.ShiftId,
            }).ToList();
    }

    /// <summary>Where a line's copies go back by default: the lot they came from, else where they were when sold,
    /// else the site's intake location; the first that exists, that this user may change and that takes the card.</summary>
    private Target? DefaultLocation(OmniCardDbContext ctx, Order order, OrderLine line, Product product, SiteAccess access)
    {
        var candidates = new List<int>();
        if (line.LotId is int lotId
            && ctx.Lots.AsNoTracking().Where(l => l.Id == lotId).Select(l => l.LocationId).FirstOrDefault() is int lotLocation)
            candidates.Add(lotLocation);
        if (line.LocationIdSnapshot is int sold) candidates.Add(sold);
        if (IntakeService.LocationFor(ctx, intakeSettings.Get(), order.SiteId) is int intake) candidates.Add(intake);

        var placer = new LanePlacer(ctx);
        foreach (var id in candidates.Distinct())
        {
            var location = ctx.StorageContainers.AsNoTracking().FirstOrDefault(c => c.Id == id);
            if (location is null || !access.CanWrite(location.SiteId)) continue;
            try
            {
                placer.ValidateGames(id, [product.Game], LocationDepartments.Of(product));
            }
            catch (LocationRuleException)
            {
                continue;
            }
            return new Target(location.Id, location.Name);
        }
        return null;
    }

    private sealed record Target(int Id, string Name);

    private static Dictionary<int, Product> ProductsOf(OmniCardDbContext ctx, IEnumerable<OrderLine> lines)
    {
        var ids = lines.Select(l => l.ProductId).OfType<int>().Distinct().ToList();
        return ctx.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionary(p => p.Id);
    }

    private static List<Refund> ParseRefunds(IReadOnlyList<CounterPaymentRequest>? requests)
    {
        var result = new List<Refund>();
        foreach (var r in requests ?? [])
        {
            if (!Enum.TryParse<PaymentTender>(r.Tender, ignoreCase: true, out var tender) || !Enum.IsDefined(tender))
                throw new CheckoutException(400, $"Unknown payment type '{r.Tender}'.");
            var amount = CheckoutMath.Round(r.Amount);
            if (amount <= 0)
                throw new CheckoutException(400, "Each refund must be more than zero.");
            var reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim();
            if (reference is { Length: > OrderPayment.MaxReferenceLength })
                reference = reference[..OrderPayment.MaxReferenceLength];
            result.Add(new Refund(tender, amount, reference));
        }
        return result;
    }

    private static string? Reason(string? text)
    {
        var trimmed = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return trimmed is { Length: > OrderReturn.MaxReasonLength } ? trimmed[..OrderReturn.MaxReasonLength] : trimmed;
    }
}
