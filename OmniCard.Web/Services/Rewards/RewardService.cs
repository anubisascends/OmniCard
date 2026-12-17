using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Rewards;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Rewards;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.Rewards;

/// <summary>Who to write on a points entry.</summary>
public sealed record RewardActor(int? UserId, string Name)
{
    /// <summary>A change nobody signed for (an order's status moving).</summary>
    public static readonly RewardActor None = new(null, "");
}

/// <summary>What completing a sale did: the points it earned (the per-sale bonus included), the customer's points now
/// and the name of the level it took them to (null: the same level).</summary>
public sealed record RewardOutcome(int Earned, int Balance, string? NewLevel);

/// <summary>
/// The points ledger (<see cref="RewardPointTransaction"/>) and the levels it leads to: the only writer of
/// <c>Customer.PointsBalance</c>, <c>LifetimePointsEarned</c> and <c>RewardLevelId</c>.
/// <para>Methods taking a context add to the caller's unit of work and save nothing: call them, and save, inside
/// <see cref="Locked"/>, which comes after the store credit and gift card locks and before
/// <see cref="RegisterShiftService.Locked"/>.</para>
/// <para>Counter sales and pre-order pickups earn when they're paid, manual orders when they're first shipped or
/// completed; marketplace orders and the walk-in customer never do. Levels only go up by themselves, except that
/// taking a sale back undoes the levels that sale had reached.</para>
/// </summary>
public sealed class RewardService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    RewardProgramService program,
    CounterSettingsService counterSettings,
    TimeProvider? clock = null) : IOrderRewards
{
    public const int MaxAdjustment = 10_000_000;
    private static readonly object WriteLock = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>Runs <paramref name="write"/> under the ledger's lock, so a balance can't be spent twice.</summary>
    public static T Locked<T>(Func<T> write)
    {
        lock (WriteLock)
            return write();
    }

    T IOrderRewards.Locked<T>(Func<T> write) => Locked(() => RegisterShiftService.Locked(write));

    // ── At the checkout ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// What the checkout shows for a sale that isn't paid yet: the customer's level and points, how many could pay for
    /// it (<paramref name="most"/>: <see cref="RewardMath.Payable"/>), what <paramref name="wanted"/> points come to and what the sale would earn. Null when
    /// the program is off or nobody is named.
    /// </summary>
    public RewardPreviewDto? Preview(OmniCardDbContext ctx, Order order, IReadOnlyList<OrderLine> lines, decimal most, int wanted)
    {
        var settings = program.Get();
        if (!settings.Enabled || IsWalkIn(ctx, order.CustomerId)) return null;
        var customer = ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == order.CustomerId);
        if (customer is null) return null;

        var levels = LevelsOf(ctx);
        var level = Effective(customer, levels, EntriesOf(ctx, customer.Id), Now);
        var balance = Math.Max(0, customer.PointsBalance);
        RewardRedemption Redemption(int points) => settings.AllowRedemption
            ? RewardMath.Redeem(points, balance, most, settings.PointsPerDollar, settings.MinimumRedemptionPoints)
            : RewardRedemption.None;
        var max = Redemption(balance);
        var used = Redemption(wanted);
        var earning = Earning(ctx, lines, order.StoreCreditApplied + used.Credit, settings, level);
        return new RewardPreviewDto(ToRef(level), level?.PointMultiplier ?? 1m, customer.PointsBalance,
            RewardMath.CreditFor(balance, settings.PointsPerDollar), settings.PointsPerDollar, settings.AllowRedemption,
            settings.MinimumRedemptionPoints, max.Points, max.Credit, used.Points, used.Credit,
            EarnsOn(order) ? earning.Points + earning.Bonus : 0);
    }

    /// <summary>The points a <paramref name="credit"/> costs at today's rate.</summary>
    public int PointsFor(decimal credit) => RewardMath.PointsFor(CheckoutMath.Round(credit), program.Get().PointsPerDollar);

    /// <summary>Checks points a cashier wants to put on a cart (they're taken when the sale completes).</summary>
    /// <exception cref="CheckoutException">400 no customer or fewer than the minimum; 409 not enough points, or the
    /// program doesn't take them.</exception>
    public void CheckWanted(OmniCardDbContext ctx, Order order, int points)
    {
        if (points == 0) return;
        if (points < 0) throw new CheckoutException(400, "Points can't be negative.");
        Redeemable(ctx, order, points);
    }

    /// <summary>Takes the points <paramref name="credit"/> costs off the customer and notes them on
    /// <paramref name="order"/> (tracked). The caller writes the payment.</summary>
    /// <param name="most">What points can pay here (<see cref="RewardMath.Payable"/>): never the sale's tax.</param>
    /// <returns>The points used.</returns>
    /// <exception cref="CheckoutException">As <see cref="CheckWanted"/>, and 409 over <paramref name="most"/>; the
    /// balance is checked here, under the lock.</exception>
    public int Redeem(OmniCardDbContext ctx, Order order, decimal credit, decimal most, RewardActor who, string note, DateTime now)
    {
        if (credit > most)
            throw new CheckoutException(409, $"Points can pay at most {most:0.00} here. They can't pay tax.");
        var points = PointsFor(credit);
        var customer = Redeemable(ctx, order, points);
        Write(ctx, customer, RewardTransactionType.Redeemed, -points, order.Id, note, who, now);
        order.PointsRedeemed += points;
        order.StoreCreditApplied += credit;
        return points;
    }

    /// <summary>Gives back the points behind <paramref name="credit"/> of what was redeemed on the order (all of them
    /// once all of it is). Works with the program off.</summary>
    /// <param name="took">The points that credit took, when a whole payment goes back (else its share of them all).</param>
    /// <returns>The points given back.</returns>
    public int GiveBack(OmniCardDbContext ctx, Order order, decimal credit, RewardActor who, string note, DateTime now, int? took = null)
    {
        order = Tracked(ctx, order);
        if (credit <= 0m || order.StoreCreditApplied <= 0m) return 0;
        credit = Math.Min(credit, order.StoreCreditApplied);
        var points = credit == order.StoreCreditApplied
            ? order.PointsRedeemed
            : Math.Min(order.PointsRedeemed, took ?? RewardMath.Whole(order.PointsRedeemed * credit / order.StoreCreditApplied));
        Write(ctx, CustomerOf(ctx, order.CustomerId), RewardTransactionType.RedemptionReversal, points, order.Id, note, who, now);
        order.PointsRedeemed -= points;
        order.StoreCreditApplied -= credit;
        return points;
    }

    private Customer Redeemable(OmniCardDbContext ctx, Order order, int points)
    {
        var settings = program.Get();
        if (!settings.Enabled || !settings.AllowRedemption)
            throw new CheckoutException(409, "Reward points can't be used right now.");
        if (IsWalkIn(ctx, order.CustomerId))
            throw new CheckoutException(400, "Choose the customer whose points pay for this.");
        var customer = CustomerOf(ctx, order.CustomerId);
        if (points > customer.PointsBalance)
            throw new CheckoutException(409, $"The customer only has {Math.Max(0, customer.PointsBalance)} points.");
        if (points < settings.MinimumRedemptionPoints)
            throw new CheckoutException(400, $"At least {settings.MinimumRedemptionPoints} points are used at a time.");
        return customer;
    }

    /// <summary>A points payment's reference on the order and the receipt, e.g. "500 points".</summary>
    public static string Reference(int points) => $"{points} points";

    // ── Earning ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Gives the customer what <paramref name="order"/> (sold, its discounts and redeemed points written) earns,
    /// once: an order that has earned already earns nothing more. Null when there's nothing to earn on it (the
    /// program is off, a walk-in, a marketplace order).</summary>
    public RewardOutcome? Earn(OmniCardDbContext ctx, Order order, IReadOnlyList<OrderLine> lines, RewardActor who, DateTime now)
    {
        var settings = program.Get();
        if (!settings.Enabled || !EarnsOn(order) || IsWalkIn(ctx, order.CustomerId)) return null;
        if (OnOrder(EntriesOf(ctx, order.CustomerId), order.Id).Sum(e => e.QualifyingSpend) != 0m) return null;

        var customer = CustomerOf(ctx, order.CustomerId);
        var before = customer.RewardLevelId;
        var levels = LevelsOf(ctx);
        // First the level they already qualify for (one everyone has, or whose rules changed): the sale earns at it.
        LevelUp(ctx, customer, levels, order.Id, who, now);
        var level = levels.FirstOrDefault(l => l.Id == customer.RewardLevelId);
        var full = Earning(ctx, lines, order.StoreCreditApplied, settings, level);
        // An order shipped again after a return earns on what the customer kept.
        var earning = RewardMath.After(full, Refunded(ctx, order, lines, creditBack: 0m));
        // Points an earlier take-back of this order let go are still with the customer: not given twice.
        var kept = Waived(EntriesOf(ctx, customer.Id), e => e.OrderId == order.Id && e.RewardLevelId is null);
        var number = order.OrderNumber ?? $"#{order.Id}";
        if (earning.Spend > 0m)
            Write(ctx, customer, RewardTransactionType.Earned, earning.Points, order.Id,
                earning.Multiplier == 1m ? $"Sale {number}" : $"Sale {number} ({earning.Multiplier:0.####}×)", who, now,
                spend: earning.Spend, details: JsonSerializer.Serialize(full, Json));
        if (earning.Bonus > 0)
            Write(ctx, customer, RewardTransactionType.OrderBonus, earning.Bonus, order.Id, $"{level!.Name} bonus on sale {number}", who, now);
        kept = Math.Min(kept, earning.Points + earning.Bonus);
        if (kept > 0)
            Write(ctx, customer, RewardTransactionType.ReversalWaived, -kept, order.Id, $"Kept before from sale {number}", who, now);
        LevelUp(ctx, customer, levels, order.Id, who, now);

        return new RewardOutcome(earning.Points + earning.Bonus - kept, customer.PointsBalance,
            customer.RewardLevelId == before ? null : levels.FirstOrDefault(l => l.Id == customer.RewardLevelId)?.Name);
    }

    /// <summary>After a return was written (its lines saved, its points given back): takes back what the returned items
    /// earned, at the rates of the day they were sold, and undoes levels the sale no longer reaches.</summary>
    public void AfterReturn(OmniCardDbContext ctx, Order order, IReadOnlyList<OrderLine> lines, RewardActor who, string note, DateTime now)
    {
        order = Tracked(ctx, order);
        var earned = OnOrder(EntriesOf(ctx, order.CustomerId), order.Id);
        if (earned.LastOrDefault(e => e.Details is not null)?.Details is not string details
            || JsonSerializer.Deserialize<RewardEarning>(details, Json) is not { } earning) return;
        var refunded = Refunded(ctx, order, lines, creditBack: earning.Credit - order.StoreCreditApplied);
        TakeBack(ctx, order, earned, RewardMath.After(earning, refunded), who, note, now);
    }

    /// <summary>Takes back everything <paramref name="order"/> earned (cancelled or voided), levels it reached
    /// included. Points already spent take the balance below zero, or are let go
    /// (<see cref="RewardSettings.AllowNegativeBalance"/>): give points that paid back first.</summary>
    public void Reverse(OmniCardDbContext ctx, Order order, RewardActor who, string note, DateTime now) =>
        TakeBack(ctx, order, OnOrder(EntriesOf(ctx, order.CustomerId), order.Id), keeps: null, who, note, now);

    private void TakeBack(OmniCardDbContext ctx, Order order, IReadOnlyList<Entry> earned, RewardEarning? keeps,
        RewardActor who, string note, DateTime now)
    {
        var points = (keeps is null ? 0 : keeps.Points + keeps.Bonus) - earned.Sum(e => e.Points);
        var spend = (keeps?.Spend ?? 0m) - earned.Sum(e => e.QualifyingSpend);
        if (points >= 0 && spend >= 0m) return;
        var customer = CustomerOf(ctx, order.CustomerId);
        TakeOff(ctx, customer, Math.Max(0, -points), order.Id, note, who, now, spend: Math.Min(0m, spend));
        UndoLevels(ctx, customer, order.Id, who, note, now);
    }

    /// <summary>Takes points back (<see cref="RewardTransactionType.EarnedReversal"/>). When balances can't go below
    /// zero, what the customer no longer has is let go first, as an entry of its own: the reversal stays complete, so
    /// levels and a later return or re-shipment count right.</summary>
    private void TakeOff(OmniCardDbContext ctx, Customer customer, int points, int orderId, string note, RewardActor who, DateTime now,
        decimal spend = 0m, int? levelId = null)
    {
        var spent = (int)Math.Min(points, Math.Max(0L, (long)points - customer.PointsBalance));
        if (spent > 0 && !program.Get().AllowNegativeBalance)
            Write(ctx, customer, RewardTransactionType.ReversalWaived, spent, orderId, $"{note}: already spent", who, now, levelId: levelId);
        Write(ctx, customer, RewardTransactionType.EarnedReversal, -points, orderId, note, who, now, spend, levelId);
    }

    /// <summary>Points let go (see <see cref="TakeOff"/>) and not made up for since.</summary>
    private static int Waived(IEnumerable<Entry> entries, Func<Entry, bool> of) =>
        Math.Max(0, entries.Where(e => e.Type == RewardTransactionType.ReversalWaived && of(e)).Sum(e => e.Points));

    public void StatusChanged(OmniCardDbContext ctx, Order order)
    {
        var now = Now;
        var label = order.OrderNumber ?? $"#{order.Id}";
        if (order.Status is OrderStatus.Shipped or OrderStatus.Completed)
        {
            // A counter sale earned when it was paid: here it only earns again after it was moved back.
            if (order.Channel == SalesChannel.Counter
                && !ctx.RewardPointTransactions.Any(t => t.OrderId == order.Id && t.Type == RewardTransactionType.Earned))
                return;
            Earn(ctx, order, ctx.OrderLines.Where(l => l.OrderId == order.Id).ToList(), RewardActor.None, now);
            return;
        }
        var cancelled = order.Status == OrderStatus.Cancelled;
        // The points that paid go back first: they cover what the order earned.
        if (cancelled && order.StoreCreditApplied > 0m)
        {
            var credit = order.StoreCreditApplied;
            var points = GiveBack(ctx, order, credit, RewardActor.None, $"Order {label} cancelled", now);
            ctx.OrderPayments.Add(new OrderPayment
            {
                OrderId = order.Id, Tender = PaymentTender.RewardPoints, Amount = -credit, Reference = Reference(points), PointsRedeemed = -points,
                CreatedAt = now, ShiftId = RegisterShiftService.Stamp(ctx, order.SiteId),
            });
        }
        Reverse(ctx, order, RewardActor.None, cancelled ? $"Order {label} cancelled" : $"Order {label} moved back to {order.Status.ToString().ToLowerInvariant()}", now);
    }

    /// <summary>Channels whose orders earn: the store's own sales.</summary>
    private static bool EarnsOn(Order order) => order.Channel is SalesChannel.Counter or SalesChannel.Manual;

    private static RewardEarning Earning(OmniCardDbContext ctx, IReadOnlyList<OrderLine> lines, decimal credit,
        RewardSettings settings, RewardLevel? level)
    {
        var departments = DepartmentLookup.ForLines(ctx, lines);
        var rates = RewardRates.From(settings, ctx.RewardDepartmentRules.AsNoTracking().ToList());
        return RewardMath.Earn(
            lines.Select(l => new RewardLine(l.DepartmentId ?? departments.Of(l)?.Id, l.DepartmentNameSnapshot ?? departments.Of(l)?.Name,
                l.NetTotal, Earns: l.GiftCardId is null)).ToList(),
            credit, rates, level?.PointMultiplier ?? 1m, level?.PerOrderBonusPoints ?? 0);
    }

    /// <summary>The money (before tax) given back on the order per department, less <paramref name="creditBack"/> of it
    /// that went back as points (which never counted as spend).</summary>
    private static Dictionary<int, decimal> Refunded(OmniCardDbContext ctx, Order order, IReadOnlyList<OrderLine> lines, decimal creditBack)
    {
        var refunds = (from l in ctx.OrderReturnLines.AsNoTracking()
                       join r in ctx.OrderReturns.AsNoTracking() on l.ReturnId equals r.Id
                       where r.OrderId == order.Id
                       select new { l.OrderLineId, l.Refund }).ToList();
        if (refunds.Count == 0) return [];
        var byId = lines.ToDictionary(l => l.Id);
        var paid = ReturnService.LinePaid(order, lines);
        var departments = DepartmentLookup.ForLines(ctx, lines);
        var amounts = refunds.Where(r => byId.ContainsKey(r.OrderLineId) && paid[r.OrderLineId] > 0m)
            .GroupBy(r => r.OrderLineId)
            .Select(g => (Line: byId[g.Key], Refund: g.Sum(r => r.Refund)))
            .Select(x => (Department: x.Line.DepartmentId ?? departments.Of(x.Line)?.Id ?? 0,
                Amount: CheckoutMath.Round(x.Refund * Math.Max(0m, x.Line.NetTotal) / paid[x.Line.Id])))
            .GroupBy(x => x.Department).Select(g => (Department: g.Key, Amount: g.Sum(x => x.Amount))).ToList();
        var back = CheckoutMath.Share(creditBack, amounts.Select(a => a.Amount).ToList());
        return amounts.Select((a, i) => (a.Department, Amount: a.Amount - back[i])).ToDictionary(a => a.Department, a => a.Amount);
    }

    // ── Levels ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Moves the customer up to the highest level they qualify for (never down, never when the level is
    /// locked), with the one-time bonus of every level on the way. Those bonuses don't count toward levels, so one
    /// can't set off the next.</summary>
    private static void LevelUp(OmniCardDbContext ctx, Customer customer, IReadOnlyList<RewardLevel> levels, int? orderId, RewardActor who, DateTime now)
    {
        if (customer.RewardLevelLocked || levels.Count == 0) return;
        var entries = EntriesOf(ctx, customer.Id);
        var target = Effective(customer, levels, entries, now);
        if (target is null || target.Id == customer.RewardLevelId) return;
        var from = levels.FirstOrDefault(l => l.Id == customer.RewardLevelId)?.SortOrder ?? int.MinValue;
        var reached = Reached(entries);
        foreach (var level in levels.Where(l => l.SortOrder > from && l.SortOrder <= target.SortOrder && !reached.Contains(l.Id)
                                                && Qualifies(l, customer, entries, now)).ToList())
        {
            Write(ctx, customer, RewardTransactionType.LevelUpBonus, level.LevelUpBonusPoints, orderId, $"Reached {level.Name}", who, now, levelId: level.Id);
            // A bonus that was let go when the level was undone is still with the customer.
            var kept = Math.Min(level.LevelUpBonusPoints, Waived(entries, e => e.RewardLevelId == level.Id));
            if (kept > 0)
                Write(ctx, customer, RewardTransactionType.ReversalWaived, -kept, orderId, $"Kept before from {level.Name}", who, now, levelId: level.Id);
        }
        customer.RewardLevelId = target.Id;
    }

    /// <summary>The level the customer's sales earn at now: the one they have, or a higher one they qualify for.</summary>
    private static RewardLevel? Effective(Customer customer, IReadOnlyList<RewardLevel> levels, IReadOnlyList<Entry> entries, DateTime now)
    {
        var current = levels.FirstOrDefault(l => l.Id == customer.RewardLevelId);
        if (customer.RewardLevelLocked) return current;
        var best = levels.LastOrDefault(l => Qualifies(l, customer, entries, now));
        return best is not null && (current is null || best.SortOrder > current.SortOrder) ? best : current;
    }

    /// <summary>Takes back the levels (and their bonuses) that <paramref name="orderId"/> had reached and the customer
    /// no longer qualifies for.</summary>
    private void UndoLevels(OmniCardDbContext ctx, Customer customer, int orderId, RewardActor who, string note, DateTime now)
    {
        if (customer.RewardLevelLocked) return;
        var entries = EntriesOf(ctx, customer.Id);
        var reached = Reached(entries);
        var levels = LevelsOf(ctx);
        var undone = new HashSet<int>();
        // The latest entry per level: one undone before and reached again has several.
        foreach (var entry in entries.Where(e => e.Type == RewardTransactionType.LevelUpBonus && e.RewardLevelId is int id && reached.Contains(id))
                     .GroupBy(e => e.RewardLevelId!.Value).Select(g => g.Last()).Where(e => e.OrderId == orderId).ToList())
        {
            var level = levels.FirstOrDefault(l => l.Id == entry.RewardLevelId);
            if (level is null || Qualifies(level, customer, entries, now)) continue;
            undone.Add(level.Id);
            TakeOff(ctx, customer, entry.Points, orderId, $"{note}: no longer {level.Name}", who, now, levelId: level.Id);
        }
        if (customer.RewardLevelId is int current && undone.Contains(current))
            customer.RewardLevelId = levels.LastOrDefault(l => !undone.Contains(l.Id)
                && (reached.Contains(l.Id) || Qualifies(l, customer, entries, now)))?.Id;
    }

    private static bool Qualifies(RewardLevel level, Customer customer, IReadOnlyList<Entry> entries, DateTime now) =>
        level.QualificationThreshold <= 0m || Progress(level, customer, entries, now) >= level.QualificationThreshold;

    /// <summary>How far the customer is toward the level, in its points or money. An order's entries count as one, from
    /// the day it earned, so a refund never outlives the sale it undoes.</summary>
    private static decimal Progress(RewardLevel level, Customer customer, IReadOnlyList<Entry> entries, DateTime now)
    {
        if (level.QualificationType == RewardQualification.LifetimePoints) return customer.LifetimePointsEarned;
        var counting = entries.Where(e => e.Counts);
        if (level.IsRolling)
        {
            var from = now.AddDays(-(level.QualificationDays ?? 0));
            counting = counting.GroupBy(e => (e.OrderId, Entry: e.OrderId is null ? e.Index : 0))
                .Where(g => g.Min(e => e.CreatedAt) >= from).SelectMany(g => g);
        }
        return level.IsSpend ? counting.Sum(e => e.QualifyingSpend) : counting.Sum(e => (decimal)e.Points);
    }

    /// <summary>The levels whose bonus was given and not taken back since.</summary>
    private static HashSet<int> Reached(IReadOnlyList<Entry> entries) =>
        entries.Where(e => e.RewardLevelId is not null && e.Type != RewardTransactionType.ReversalWaived).GroupBy(e => e.RewardLevelId!.Value)
            .Where(g => g.Sum(e => e.Type == RewardTransactionType.LevelUpBonus ? 1 : -1) > 0)
            .Select(g => g.Key).ToHashSet();

    private static List<RewardLevel> LevelsOf(OmniCardDbContext ctx) =>
        ctx.RewardLevels.AsNoTracking().OrderBy(l => l.SortOrder).ThenBy(l => l.Id).ToList();

    /// <summary>Deletes a level. Its customers go to the highest of the others they qualify for, without a bonus.</summary>
    public void DeleteLevel(int id) => Locked(() =>
    {
        using var ctx = dbFactory.CreateDbContext();
        var level = ctx.RewardLevels.FirstOrDefault(l => l.Id == id) ?? throw new RewardException(404, "That level no longer exists.");
        var rest = LevelsOf(ctx).Where(l => l.Id != id).ToList();
        var now = Now;
        foreach (var customer in ctx.Customers.Where(c => c.RewardLevelId == id).ToList())
        {
            customer.RewardLevelId = null;
            customer.RewardLevelLocked = false;
            customer.RewardLevelId = Effective(customer, rest, EntriesOf(ctx, customer.Id), now)?.Id;
        }
        ctx.RewardLevels.Remove(level);
        ctx.SaveChanges();
        return 0;
    });

    // ── A customer's points ──────────────────────────────────────────────────────────────────────────

    /// <summary>A customer's level, points, progress to the next level and points history (newest first).</summary>
    public CustomerRewardsDto Get(int customerId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var customer = ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == customerId)
                       ?? throw new RewardException(404, "Customer not found.");
        var settings = program.Get();
        var levels = LevelsOf(ctx);
        var current = levels.FirstOrDefault(l => l.Id == customer.RewardLevelId);
        var next = levels.FirstOrDefault(l => current is null || l.SortOrder > current.SortOrder);
        return new CustomerRewardsDto(customer.Id, settings.Enabled, IsWalkIn(ctx, customer.Id), ToRef(current), customer.RewardLevelLocked,
            customer.PointsBalance, RewardMath.CreditFor(customer.PointsBalance, settings.PointsPerDollar), customer.LifetimePointsEarned,
            next is null ? null : new RewardProgressDto(ToRef(next)!, next.QualificationType.ToString(), next.QualificationDays,
                Math.Max(0m, Progress(next, customer, EntriesOf(ctx, customerId), Now)), next.QualificationThreshold),
            levels.Select(l => ToRef(l)!).ToList(),
            ctx.RewardPointTransactions.AsNoTracking().Where(t => t.CustomerId == customerId)
                .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id).AsEnumerable()
                .Select(t => new RewardTransactionDto(t.Id, t.Type.ToString(), t.PointsDelta, t.BalanceAfter, t.Description,
                    DateTime.SpecifyKind(t.CreatedAt, DateTimeKind.Utc), t.CreatedByName, t.OrderId))
                .ToList());
    }

    /// <summary>Adds (or with a negative number, takes) points by hand, with a reason; they count toward levels.</summary>
    public CustomerRewardsDto Adjust(int customerId, int points, string? reason, RewardActor who)
    {
        if (points == 0) throw new RewardException(400, "Enter a number of points other than zero.");
        if (points is < -MaxAdjustment or > MaxAdjustment) throw new RewardException(400, $"At most {MaxAdjustment} points at a time.");
        var why = reason?.Trim() ?? "";
        if (why.Length == 0) throw new RewardException(400, "A reason is required.");
        Locked(() =>
        {
            using var ctx = dbFactory.CreateDbContext();
            var customer = Named(ctx, customerId);
            var before = customer.PointsBalance;
            if (points < 0 && before + points < 0)
                throw new RewardException(409, $"The customer only has {Math.Max(0, before)} points.");
            var now = Now;
            Write(ctx, customer, RewardTransactionType.ManualAdjustment, points, orderId: null, why, who, now);
            var after = customer.PointsBalance;
            AuditLog.Add(ctx, AuditKinds.PointsAdjust, AuditActor.Of(who.UserId, who.Name),
                $"Reward points for {customer.Name}: {(points > 0 ? "+" : "")}{points} (balance {after}).",
                customerId: customerId, reason: why, details: new { before, after }, at: now);
            if (program.Get().Enabled)
                LevelUp(ctx, customer, LevelsOf(ctx), orderId: null, who, now);
            ctx.SaveChanges();
            return 0;
        });
        return Get(customerId);
    }

    /// <summary>Puts the customer on a level by hand (null = none), without its bonus. <paramref name="locked"/>: sales
    /// never change it; otherwise their next sale can still move them up.</summary>
    public CustomerRewardsDto SetLevel(int customerId, int? levelId, bool locked, RewardActor who)
    {
        Locked(() =>
        {
            using var ctx = dbFactory.CreateDbContext();
            var customer = Named(ctx, customerId);
            var levels = LevelsOf(ctx);
            var level = levels.FirstOrDefault(l => l.Id == levelId);
            if (levelId is not null && level is null) throw new RewardException(404, "That level no longer exists.");
            if (customer.RewardLevelId == levelId && customer.RewardLevelLocked == locked) return 0;
            var before = levels.FirstOrDefault(l => l.Id == customer.RewardLevelId)?.Name;
            AuditLog.Add(ctx, AuditKinds.RewardLevel, AuditActor.Of(who.UserId, who.Name),
                $"Reward level of {customer.Name}: {before ?? "none"} → {level?.Name ?? "none"}{(locked ? " (locked)" : "")}.",
                customerId: customerId, details: new { before, after = level?.Name, wasLocked = customer.RewardLevelLocked, locked }, at: Now);
            customer.RewardLevelId = levelId;
            customer.RewardLevelLocked = locked;
            ctx.SaveChanges();
            return 0;
        });
        return Get(customerId);
    }

    private Customer Named(OmniCardDbContext ctx, int customerId)
    {
        if (IsWalkIn(ctx, customerId)) throw new RewardException(409, "The walk-in customer has no points.");
        return ctx.Customers.FirstOrDefault(c => c.Id == customerId) ?? throw new RewardException(404, "Customer not found.");
    }

    private bool IsWalkIn(OmniCardDbContext ctx, int customerId) => counterSettings.WalkInCustomerId(ctx) == customerId;

    private static RewardLevelRefDto? ToRef(RewardLevel? level) => level is null ? null : new(level.Id, level.Name, level.BadgeColor);

    // ── The ledger ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Whether an entry counts as points earned: not redemptions, and not level-up bonuses or their reversal.</summary>
    private static bool CountsToward(RewardTransactionType type, int? levelId) => levelId is null && type is
        RewardTransactionType.Earned or RewardTransactionType.OrderBonus or RewardTransactionType.ManualAdjustment or RewardTransactionType.EarnedReversal;

    private sealed record Entry(int Index, RewardTransactionType Type, int? OrderId, int Points, decimal QualifyingSpend, int? RewardLevelId,
        string? Details, DateTime CreatedAt)
    {
        public bool Counts => CountsToward(Type, RewardLevelId);
    }

    /// <summary>The customer's ledger, oldest first, the entries this unit of work hasn't saved yet included.</summary>
    private static List<Entry> EntriesOf(OmniCardDbContext ctx, int customerId) =>
        ctx.RewardPointTransactions.AsNoTracking().Where(t => t.CustomerId == customerId)
            .OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).AsEnumerable()
            .Concat(ctx.ChangeTracker.Entries<RewardPointTransaction>()
                .Where(e => e.State == EntityState.Added && e.Entity.CustomerId == customerId).Select(e => e.Entity).OrderBy(t => t.CreatedAt))
            .Select((t, i) => new Entry(i, t.Type, t.OrderId, t.PointsDelta, t.QualifyingSpend, t.RewardLevelId, t.Details, t.CreatedAt))
            .ToList();

    /// <summary>What the order earned and what was taken back of it (its levels' bonuses left out).</summary>
    private static List<Entry> OnOrder(IEnumerable<Entry> entries, int orderId) => entries.Where(e => e.OrderId == orderId && e.Counts).ToList();

    private static void Write(OmniCardDbContext ctx, Customer customer, RewardTransactionType type, int points, int? orderId,
        string description, RewardActor who, DateTime now, decimal spend = 0m, int? levelId = null, string? details = null)
    {
        customer.PointsBalance = (int)Math.Clamp((long)customer.PointsBalance + points, int.MinValue, int.MaxValue);
        if (CountsToward(type, levelId))
            customer.LifetimePointsEarned = (int)Math.Clamp((long)customer.LifetimePointsEarned + points, 0, int.MaxValue);
        // Always later than the customer's last entry, so the history reads in the order its balances were made.
        var last = ctx.RewardPointTransactions.Where(t => t.CustomerId == customer.Id).Max(t => (DateTime?)t.CreatedAt) ?? DateTime.MinValue;
        foreach (var t in ctx.RewardPointTransactions.Local)
            if (t.CustomerId == customer.Id && t.CreatedAt > last) last = t.CreatedAt;
        ctx.RewardPointTransactions.Add(new RewardPointTransaction
        {
            CustomerId = customer.Id,
            OrderId = orderId,
            Type = type,
            PointsDelta = points,
            BalanceAfter = customer.PointsBalance,
            QualifyingSpend = spend,
            RewardLevelId = levelId,
            Description = description.Length > RewardPointTransaction.MaxDescriptionLength
                ? description[..RewardPointTransaction.MaxDescriptionLength]
                : description,
            Details = details,
            CreatedAt = last >= now ? last.AddMicroseconds(1) : now,
            CreatedByUserId = who.UserId,
            CreatedByName = who.Name,
        });
    }

    private static Customer CustomerOf(OmniCardDbContext ctx, int customerId) =>
        ctx.Customers.Local.FirstOrDefault(c => c.Id == customerId) ?? ctx.Customers.First(c => c.Id == customerId);

    private static Order Tracked(OmniCardDbContext ctx, Order order) =>
        ctx.Orders.Local.FirstOrDefault(o => o.Id == order.Id) ?? ctx.Orders.First(o => o.Id == order.Id);
}
