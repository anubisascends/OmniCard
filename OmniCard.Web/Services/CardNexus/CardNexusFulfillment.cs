using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardNexus;
using OmniCard.Collection.Notifications;
using OmniCard.Collection.Sales.CardNexus;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.CardNexus;

/// <summary>
/// Ships CardNexus orders (issue #347): labels, marking shipped alone or in a batch, tracking corrections, accepting a
/// cancellation and postponing pre-orders. CardNexus is told first; what it answers is taken in like any other read of the
/// sale, and only then does the OmniCard order follow. After a call without an answer the sale is read again before anything
/// is said to have failed. <see cref="RunAsync"/> does what needs no one waiting for it: an order shipped in OmniCard by any
/// route is marked shipped on CardNexus, one CardNexus says shipped is shipped here, and batches are followed to their end.
/// </summary>
public sealed partial class CardNexusFulfillment(
    CardNexusApiClient api, CardNexusOrderSync sync, IDbContextFactory<OmniCardDbContext> factory, IOrderService orders,
    ISalesSettingsService salesSettings, ReturnService returns, TimeProvider clock, ILogger<CardNexusFulfillment> logger)
{
    public const int MaxOrders = 100;
    public const int MaxPostponeDays = 90;
    public static readonly string[] DocumentKinds = ["label", "qr", "customs"];
    public static readonly string[] CorrectionReasons = ["typo", "wrong_tracking_number", "new_label_issued", "combined_shipment", "other"];
    /// <summary>How long CardNexus remembers an idempotency key.</summary>
    private static readonly TimeSpan KeyLife = TimeSpan.FromHours(23);

    [GeneratedRegex("^[A-Za-z0-9_-]{5,50}$")]
    private static partial Regex TrackingShape();

    /// <summary>One change at a time: two people can't ship the same order twice.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>A batch is running on CardNexus: worth looking again soon.</summary>
    public bool HasOpenBatches { get; private set; } = true;

    // ── Labels and documents ──

    public async Task<CardNexusShippingOptions> OptionsAsync(int orderId, CancellationToken ct = default)
    {
        var (row, _) = Load(orderId);
        return await api.GetShippingOptionsAsync(sync.KeyFor(row), row.OrderNumber, ct);
    }

    /// <summary>Makes the order's label, or takes over the one it turns out to have.</summary>
    public Task BuyLabelAsync(int orderId, string methodId, AuditActor who, CancellationToken ct = default) => Locked(async () =>
    {
        if (string.IsNullOrWhiteSpace(methodId) || methodId.Length > 200) throw new CheckoutException(400, "Pick a shipping service.");
        var (row, order) = Load(orderId);
        RequireOpen(order);
        if (!row.ShippingManagedByCardNexus) throw new CheckoutException(409, "You ship this order yourself: CardNexus has no label for it.");
        // An earlier request may have worked without OmniCard hearing of it, and somebody may have used the website.
        await sync.RefreshAsync(row, ct);
        (row, order) = Load(orderId);
        if (row.LabelState == CardNexusSaleStatus.LabelCreated) return true;
        if (!CardNexusSaleStatus.IsToShip(row.Status)) throw new CheckoutException(409, "This order isn't waiting to be shipped any more.");

        var key = row.LabelRequestMethodId == methodId && row.LabelRequestedAt > Now - KeyLife && row.LabelRequestKey is { } earlier
            ? earlier : Guid.NewGuid().ToString();
        // Kept before it is sent: a server that stops halfway asks with the same key again.
        Change(row.Id, r => { r.LabelRequestKey = key; r.LabelRequestMethodId = methodId; r.LabelRequestedAt = Now; });
        CardNexusLabel label;
        try
        {
            label = await api.CreateLabelAsync(sync.KeyFor(row), row.OrderNumber, methodId, key, ct);
        }
        catch (CardNexusApiException ex)
        {
            if (ex.Code == "LABEL_ALREADY_EXISTS")
            {
                await sync.RefreshAsync(row, ct);
                Change(row.Id, r => { r.LabelState = CardNexusSaleStatus.LabelCreated; ForgetLabelRequest(r); });
                return true;
            }
            // Refused for good: the next try is a new request. Everything else may still end in a label.
            if (ex.Code == "LABEL_GENERATION_FAILED" || (!MayHaveWorked(ex) && ex.Code is not ("LABEL_IN_PROGRESS" or "IDEMPOTENCY_IN_PROGRESS") && ex.Status != HttpStatusCode.TooManyRequests))
                Change(row.Id, ForgetLabelRequest);
            throw;
        }
        Change(row.Id, (ctx, r, o) =>
        {
            var (number, carrier) = (r.TrackingNumber, r.Carrier);
            ForgetLabelRequest(r);
            r.LabelState = CardNexusSaleStatus.LabelCreated;
            r.LabelService = Cut(label.Service, 200);
            r.LabelDocumentKind = Cut(label.DocumentKind, 20);
            r.LabelHasCustoms = label.CustomsDocument;
            r.TrackingNumber = Cut(label.TrackingNumber, 100) ?? r.TrackingNumber;
            r.Carrier = Cut(label.Carrier, 100) ?? r.Carrier;
            if (o is not null) CardNexusOrderImporter.FollowTracking(r, o, number, carrier);
            Audit(ctx, o, who, $"Label for CardNexus order {r.OrderNumber}: {label.Carrier} {label.Service}, {label.TrackingNumber}.");
        });
        return true;
    }, ct);

    private static void ForgetLabelRequest(CardNexusOrder r)
    {
        r.LabelRequestKey = r.LabelRequestMethodId = null;
        r.LabelRequestedAt = null;
    }

    /// <summary>A "label", "qr" or "customs" document, or the packing slip (<paramref name="kind"/> null), read afresh: its
    /// link on CardNexus dies after 15 minutes and opens for anyone.</summary>
    public async Task<(byte[] Bytes, string? ContentType)> DocumentAsync(int orderId, string? kind, bool french = false, CancellationToken ct = default)
    {
        var (row, _) = Load(orderId);
        var key = sync.KeyFor(row);
        var link = kind is null
            ? await api.GetPackingSlipUrlAsync(key, row.OrderNumber, french, ct)
            : await api.GetLabelDocumentUrlAsync(key, row.OrderNumber, kind, ct);
        return await api.DownloadAsync(link, ct);
    }

    // ── Shipping without a CardNexus label ──

    public Task MarkShippedAsync(int orderId, MarkCardNexusShippedRequest request, AuditActor who, CancellationToken ct = default) => Locked(async () =>
    {
        var (row, order) = Load(orderId);
        if (order.Status == OrderStatus.Cancelled) throw new CheckoutException(409, "This order was cancelled.");
        if (row.ShippedAt is null)
        {
            var shipment = Shipment(row, request.TrackingNumber, request.TrackingUrl, request.SignatureConfirmed);
            await TellShippedAsync(row, shipment, ct);
            Change(row.Id, (ctx, r, o) =>
            {
                if (o is not null)
                {
                    if (shipment.TrackingNumber is not null) o.TrackingNumber = shipment.TrackingNumber;
                    if (!string.IsNullOrWhiteSpace(request.Carrier)) o.Carrier = request.Carrier.Trim();
                }
                Audit(ctx, o, who, $"CardNexus order {r.OrderNumber} marked shipped{(shipment.TrackingNumber is { } n ? $" ({n})" : "")}.");
            });
        }
        await ShipHereAsync(row.Id, orderId);
        return true;
    }, ct);

    /// <summary>What to send, checked: CardNexus refuses the same things, but in a batch only minutes later.</summary>
    private static CardNexusShipment Shipment(CardNexusOrder row, string? number, string? url, bool signature)
    {
        if (!CardNexusSaleStatus.IsToShip(row.Status)) throw new CheckoutException(409, "This order isn't waiting to be shipped any more.");
        if (row.ShipBatchId is not null) throw new CheckoutException(409, "CardNexus is already marking this order shipped. Give it a moment.");
        if (row.ShippingManagedByCardNexus && row.LabelState == CardNexusSaleStatus.LabelCreated)
            throw new CheckoutException(409, "This order has a CardNexus label: it counts as shipped once the carrier scans it.");
        // Only a sale over €1,000 that leaves the EU ships without a label then, signed for on delivery.
        if (row.ShippingManagedByCardNexus && !signature)
            throw new CheckoutException(409, "CardNexus manages the shipping of this order: make a CardNexus label for it.");
        var tracking = CleanTracking(number);
        if (tracking is not null && !TrackingShape().IsMatch(tracking))
            throw new CheckoutException(400, "A tracking number has 5 to 50 letters, digits, - or _.");
        if (tracking is null && row.ShippingService != CardNexusSaleStatus.Untracked)
            throw new CheckoutException(400, "The buyer paid for tracked shipping: enter the tracking number.");
        url = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (url is not null && (url.Length > 2048 || !Uri.TryCreate(url, UriKind.Absolute, out var link) || link.Scheme != Uri.UriSchemeHttps))
            throw new CheckoutException(400, "The tracking page must be a link that starts with https://.");
        return new CardNexusShipment(tracking, url, signature ? true : null);
    }

    /// <summary>Without the spaces labels print in it; null when there is none.</summary>
    private static string? CleanTracking(string? number)
    {
        var clean = string.Concat((number ?? "").Where(c => !char.IsWhiteSpace(c)));
        return clean.Length == 0 ? null : clean;
    }

    private async Task TellShippedAsync(CardNexusOrder row, CardNexusShipment shipment, CancellationToken ct)
    {
        var key = sync.KeyFor(row);
        CardNexusSale sale;
        try
        {
            // Only over a stamp that is there: a new key could be one too many for the sale, and it wouldn't ship.
            var stage = row.StampedAt is null ? null : new Dictionary<string, string> { ["fulfillment_stage"] = "shipped" };
            sale = await api.MarkShippedAsync(key, row.OrderNumber, shipment, stage, ct);
        }
        catch (CardNexusApiException ex) when (MayHaveWorked(ex) || ex.Code == "INVALID_STATUS")
        {
            sale = await ReadAfterAsync(key, row, ex, s => s.ShippedAt is not null, ct);
        }
        await sync.ApplyAsync(sale, row.AccountSiteId, ct);
        Change(row.Id, r => { r.ShipError = null; r.ShipNextAttemptAt = null; });
    }

    /// <summary>Reads the sale to see whether a change without an answer (or refused because it was made already) is in.
    /// If not, <paramref name="failure"/> is what happened.</summary>
    private async Task<CardNexusSale> ReadAfterAsync(string key, CardNexusOrder row, CardNexusApiException failure, Func<CardNexusSale, bool> done, CancellationToken ct)
    {
        CardNexusSale sale;
        try
        {
            sale = await api.GetSaleAsync(key, row.OrderNumber, ct);
        }
        catch (CardNexusApiException)
        {
            throw failure;
        }
        if (done(sale)) return sale;
        await sync.ApplyAsync(sale, row.AccountSiteId, ct); // it may have changed on CardNexus meanwhile
        throw failure;
    }

    private static bool MayHaveWorked(CardNexusApiException ex) => ex.Status is not { } status || (int)status >= 500;

    /// <summary>Moves the OmniCard order to Shipped, which takes its copies out of stock.</summary>
    private async Task ShipHereAsync(int rowId, int orderId)
    {
        Change(rowId, r => r.ShipHandledAt ??= Now);
        if (orders.GetOrder(orderId) is not { Status: OrderStatus.Created or OrderStatus.Packed }) return;
        await orders.SetStatusAsync(orderId, OrderStatus.Shipped,
            salesSettings.GetWorkflowLanes().FirstOrDefault(l => l.Behavior == OrderStatus.Shipped)?.Key);
    }

    /// <summary>Starts marking several orders shipped; those that can't be are answered at once, the others when CardNexus
    /// got to them (<see cref="BatchStatus"/>).</summary>
    public Task<IReadOnlyList<CardNexusShipResultDto>> StartBatchAsync(IReadOnlyList<CardNexusBatchItem> items, AuditActor who, CancellationToken ct = default) =>
        Locked<IReadOnlyList<CardNexusShipResultDto>>(async () =>
    {
        if (items.Count is 0 or > MaxOrders) throw new CheckoutException(400, $"Pick 1 to {MaxOrders} orders.");
        if (items.DistinctBy(i => i.OrderId).Count() != items.Count) throw new CheckoutException(400, "Each order can be picked once.");
        var results = new List<CardNexusShipResultDto>();
        var ready = new List<(CardNexusOrder Row, int OrderId, CardNexusShipment Shipment)>();
        foreach (var item in items)
        {
            try
            {
                var (row, order) = Load(item.OrderId);
                RequireOpen(order);
                ready.Add((row, item.OrderId, Shipment(row, item.TrackingNumber, null, item.SignatureConfirmed)));
            }
            catch (CheckoutException ex)
            {
                results.Add(new CardNexusShipResultDto(item.OrderId, "failed", ex.Message));
            }
        }
        foreach (var group in ready.GroupBy(r => r.Row.AccountSiteId))
        {
            string? error = null;
            try
            {
                var batch = await api.StartShipBatchAsync(sync.KeyFor(group.First().Row),
                    group.Select(g => new CardNexusBatchShipment(g.Row.OrderNumber, g.Shipment.TrackingNumber, g.Shipment.TrackingUrl, g.Shipment.SignatureConfirmed)).ToList(), ct);
                foreach (var g in group)
                    Change(g.Row.Id, (ctx, r, o) =>
                    {
                        r.ShipBatchId = batch.Id;
                        r.ShipError = null;
                        if (o is not null && g.Shipment.TrackingNumber is { } n) o.TrackingNumber = n;
                        Audit(ctx, o, who, $"CardNexus order {r.OrderNumber} sent to CardNexus as shipped{(g.Shipment.TrackingNumber is { } t ? $" ({t})" : "")}.");
                    });
                HasOpenBatches = true;
            }
            catch (CardNexusApiException ex)
            {
                // If it did start after all, the order sync finds them shipped.
                error = Explain(ex);
            }
            catch (CardNexusSettingsException ex)
            {
                error = ex.Message;
            }
            results.AddRange(group.Select(g => new CardNexusShipResultDto(g.OrderId, error is null ? "waiting" : "failed", error)));
        }
        return results;
    }, ct);

    /// <summary>How far each of these orders is.</summary>
    public IReadOnlyList<CardNexusShipResultDto> BatchStatus(IReadOnlyCollection<int> orderIds)
    {
        using var ctx = factory.CreateDbContext();
        return ctx.CardNexusOrders.AsNoTracking().Where(r => r.OrderId != null && orderIds.Contains(r.OrderId.Value))
            .Select(r => new { r.OrderId, r.ShipBatchId, r.ShippedAt, r.ShipError }).ToList()
            .Select(r => new CardNexusShipResultDto(r.OrderId!.Value,
                r.ShipBatchId is not null ? "waiting" : r.ShippedAt is not null ? "shipped" : "failed", r.ShipError)).ToList();
    }

    public Task CorrectTrackingAsync(int orderId, CorrectCardNexusTrackingRequest request, AuditActor who, CancellationToken ct = default) => Locked(async () =>
    {
        var (row, order) = Load(orderId);
        if (CleanTracking(request.TrackingNumber) is not { } number || !TrackingShape().IsMatch(number))
            throw new CheckoutException(400, "A tracking number has 5 to 50 letters, digits, - or _.");
        if (!CorrectionReasons.Contains(request.Reason)) throw new CheckoutException(400, "Say why the number changes.");
        var details = string.IsNullOrWhiteSpace(request.ReasonDetails) ? null : request.ReasonDetails.Trim();
        if (details is { Length: < 10 or > 500 } || (details is null && request.Reason == "other"))
            throw new CheckoutException(400, "Explain the change in 10 to 500 characters.");
        if (row.Status != CardNexusSaleStatus.Shipped || row.ShippingManagedByCardNexus)
            throw new CheckoutException(409, "Only the number of a shipped order that you shipped without a CardNexus label can be corrected.");
        var key = sync.KeyFor(row);
        CardNexusSale sale;
        try
        {
            sale = await api.CorrectTrackingAsync(key, row.OrderNumber, number, request.Reason, details, ct);
        }
        catch (CardNexusApiException ex) when (MayHaveWorked(ex))
        {
            sale = await ReadAfterAsync(key, row, ex, s => string.Equals(s.Shipping?.TrackingNumber, number, StringComparison.OrdinalIgnoreCase), ct);
        }
        await sync.ApplyAsync(sale, row.AccountSiteId, ct);
        Change(row.Id, (ctx, r, o) =>
        {
            if (o is null) return;
            o.TrackingNumber = number;
            Audit(ctx, o, who, $"Tracking number of CardNexus order {r.OrderNumber} changed from {order.TrackingNumber} to {number}.", details ?? request.Reason);
        });
        return true;
    }, ct);

    // ── Cancellations and pre-orders ──

    /// <summary>Accepts the buyer's request. Copies still reserved are free again; ones that left the stock already are taken
    /// back with a return when <paramref name="restock"/>. Returns what is left to do by hand, if anything.</summary>
    public Task<string?> AcceptCancellationAsync(int orderId, bool restock, SiteAccess access, AuditActor who, CancellationToken ct = default) => Locked(async () =>
    {
        var (row, _) = Load(orderId);
        if (row.Status != CardNexusSaleStatus.CancellationRequested)
            throw new CheckoutException(409, "There is no cancellation request on this order.");
        var key = sync.KeyFor(row);
        CardNexusSale sale;
        try
        {
            sale = await api.AcceptCancellationAsync(key, row.OrderNumber, ct);
        }
        catch (CardNexusApiException ex) when (MayHaveWorked(ex) || ex.Code is "INVALID_STATUS" or "NO_CANCELLATION_REQUEST")
        {
            sale = await ReadAfterAsync(key, row, ex, s => CardNexusSaleStatus.IsCancelled(s.Status), ct);
        }
        await sync.ApplyAsync(sale, row.AccountSiteId, ct);
        Change(row.Id, (ctx, r, o) => Audit(ctx, o, who, $"Cancellation of CardNexus order {r.OrderNumber} accepted."));
        return restock ? TakeBack(orderId, row.OrderNumber, access, who) : null;
    }, ct);

    private string? TakeBack(int orderId, string orderNumber, SiteAccess access, AuditActor who)
    {
        using (var ctx = factory.CreateDbContext())
            if (!ctx.OrderLines.Any(l => l.OrderId == orderId && l.StockRecordedAt != null)) return null;
        try
        {
            var returner = new Returner(who.UserId, who.Name, CanRefundCounter: false);
            var back = returns.Preview(orderId, access, returner).Lines.Where(l => l.Returnable > 0).ToList();
            var placed = back.Where(l => l.LocationId is not null).ToList();
            if (placed.Count > 0)
            {
                var refund = placed.Sum(l => l.RefundSteps[^1]);
                returns.Return(orderId, new ReturnRequest
                {
                    Lines = placed.Select(l => new ReturnLineRequest { OrderLineId = l.OrderLineId, Quantity = l.Returnable, LocationId = l.LocationId }).ToList(),
                    Refunds = refund > 0 ? [new CounterPaymentRequest { Tender = nameof(PaymentTender.Other), Amount = refund, Reference = "CardNexus" }] : [],
                    Reason = $"CardNexus order {orderNumber} cancelled",
                }, access, returner);
            }
            return placed.Count == back.Count ? null : "Some copies have no location to go back to. Take them back with Return items.";
        }
        catch (CheckoutException ex)
        {
            return $"The copies couldn't be put back into stock: {ex.Message} Take them back with Return items.";
        }
    }

    public Task<IReadOnlyList<CardNexusPostponeResultDto>> PostponeAsync(IReadOnlyList<int> orderIds, DateOnly shipsOn, string? reason, AuditActor who,
        CancellationToken ct = default) => Locked<IReadOnlyList<CardNexusPostponeResultDto>>(async () =>
    {
        orderIds = orderIds.Distinct().ToList();
        if (orderIds.Count is 0 or > MaxOrders) throw new CheckoutException(400, $"Pick 1 to {MaxOrders} orders.");
        var today = DateOnly.FromDateTime(Now);
        if (shipsOn <= today || shipsOn > today.AddDays(MaxPostponeDays))
            throw new CheckoutException(400, $"Pick a day after today, at most {MaxPostponeDays} days ahead.");
        var rows = orderIds.Select(id => Load(id).Row).ToList();
        var results = new List<CardNexusPostponeResultDto>();
        foreach (var group in rows.GroupBy(r => r.AccountSiteId))
        {
            var answers = await api.PostponeAsync(sync.KeyFor(group.First()), group.Select(r => r.OrderNumber).ToList(), shipsOn, ct);
            foreach (var row in group)
            {
                var answer = answers.FirstOrDefault(a => a.OrderNumber == row.OrderNumber);
                if (answer?.Outcome == "postponed")
                    Change(row.Id, (ctx, r, o) =>
                    {
                        CardNexusOrderImporter.MoveShipDate(r, o, answer.ShipsOn, answer.ShipBy);
                        // CardNexus takes no reason: it is kept here.
                        Audit(ctx, o, who, $"Pre-order {r.OrderNumber} postponed on CardNexus to {shipsOn:yyyy-MM-dd}.", reason);
                    });
                results.Add(new CardNexusPostponeResultDto(row.OrderId!.Value, answer?.Outcome ?? "not_found", answer?.ShipsOn));
            }
        }
        return results;
    }, ct);

    // ── In the background ──

    public async Task RunAsync(CancellationToken ct = default)
    {
        await FollowBatchesAsync(ct);
        await PushShippedAsync(ct);
        await FollowShippedAsync(ct);
        using var ctx = factory.CreateDbContext();
        CardNexusRefundLedger.Settle(ctx, Now);
    }

    private async Task FollowBatchesAsync(CancellationToken ct)
    {
        List<CardNexusOrder> open;
        using (var ctx = factory.CreateDbContext())
            open = ctx.CardNexusOrders.AsNoTracking().Where(r => r.ShipBatchId != null).ToList();
        HasOpenBatches = open.Count > 0;
        foreach (var batch in open.GroupBy(r => r.ShipBatchId!))
            await Locked(async () =>
            {
                try
                {
                    var (state, outcomes) = await api.GetShipBatchAsync(sync.KeyFor(batch.First()), batch.Key, ct);
                    foreach (var row in batch)
                    {
                        var outcome = outcomes.FirstOrDefault(o => o.OrderNumber == row.OrderNumber);
                        if (outcome?.Outcome is "shipped" or "already_shipped")
                        {
                            Change(row.Id, (_, r, o) =>
                            {
                                // The next read of the sale fills in the rest.
                                var (number, carrier) = (r.TrackingNumber, r.Carrier);
                                r.ShipBatchId = r.ShipError = null;
                                r.Status = CardNexusSaleStatus.Shipped;
                                r.ShippedAt ??= Now;
                                r.TrackingNumber = Cut(outcome.TrackingNumber, 100) ?? r.TrackingNumber;
                                r.Carrier = Cut(outcome.Carrier, 100) ?? r.Carrier;
                                if (o is not null) CardNexusOrderImporter.FollowTracking(r, o, number, carrier);
                            });
                            if (row.OrderId is int orderId) await ShipHereAsync(row.Id, orderId);
                        }
                        else if (state.IsFinished || outcome?.Outcome is "failed" or "not_attempted")
                            FailShipping(row, outcome?.Code is { } code ? Explain(code, outcome.Message) : "CardNexus stopped before it got to this order. Try it again.");
                    }
                }
                catch (CardNexusApiException ex) when (ex.Status == HttpStatusCode.NotFound)
                {
                    foreach (var row in batch) FailShipping(row, "CardNexus doesn't know what became of this order's batch. Refresh the order.");
                }
                catch (CardNexusApiException ex)
                {
                    logger.LogWarning("CardNexus ship batch {Batch} can't be read: {Error}", batch.Key, ex.Message);
                }
                catch (CardNexusSettingsException ex)
                {
                    foreach (var row in batch) FailShipping(row, ex.Message);
                }
                return true;
            }, ct);
    }

    /// <summary>Orders shipped in OmniCard (the board, the Ship page) that CardNexus still waits for. Left out: ones with a
    /// CardNexus label (the carrier's scan ships them), with an open cancellation request (someone has to decide), and tracked
    /// ones without a usable number.</summary>
    private async Task PushShippedAsync(CancellationToken ct)
    {
        List<(CardNexusOrder Row, string? Number)> waiting;
        using (var ctx = factory.CreateDbContext())
        {
            var now = Now;
            waiting = (from r in ctx.CardNexusOrders.AsNoTracking()
                       join o in ctx.Orders.AsNoTracking() on r.OrderId equals (int?)o.Id
                       where r.Status == CardNexusSaleStatus.PendingShipment && !r.ShippingManagedByCardNexus && r.ShipBatchId == null && r.MissingSince == null
                             && r.ShipAttempts < CardNexusOrder.MaxShipAttempts && (r.ShipNextAttemptAt == null || r.ShipNextAttemptAt <= now)
                             && (o.Status == OrderStatus.Shipped || o.Status == OrderStatus.Completed)
                       orderby r.Id
                       select new { r, o.TrackingNumber })
                .AsEnumerable()
                .Select(x => (x.r, Number: CleanTracking(x.TrackingNumber) is { } typed && TrackingShape().IsMatch(typed) ? typed : null))
                .Where(x => x.Number is not null || x.r.ShippingService == CardNexusSaleStatus.Untracked).ToList();
        }
        foreach (var (row, number) in waiting)
        {
            await Locked(async () =>
            {
                // Someone may have shipped it by hand while this waited its turn.
                using (var ctx = factory.CreateDbContext())
                    if (!ctx.CardNexusOrders.Any(r => r.Id == row.Id && r.Status == CardNexusSaleStatus.PendingShipment && r.ShipBatchId == null)) return true;
                try
                {
                    await TellShippedAsync(row, new CardNexusShipment(number), ct);
                    Change(row.Id, r => r.ShipHandledAt ??= Now);
                }
                catch (CardNexusApiException ex)
                {
                    var again = MayHaveWorked(ex) || ex.Status is HttpStatusCode.TooManyRequests or HttpStatusCode.Unauthorized;
                    var attempts = again ? row.ShipAttempts + 1 : CardNexusOrder.MaxShipAttempts;
                    if (attempts >= CardNexusOrder.MaxShipAttempts) FailShipping(row, Explain(ex));
                    else
                        Change(row.Id, r =>
                        {
                            r.ShipAttempts = attempts;
                            r.ShipError = Cut(Explain(ex), CardNexusSettings.MaxErrorLength);
                            var wait = TimeSpan.FromMinutes(Math.Pow(4, attempts - 1));
                            r.ShipNextAttemptAt = Now + (ex.RetryAfter > wait ? ex.RetryAfter.Value : wait);
                        });
                }
                catch (CardNexusSettingsException)
                {
                    // Not connected: nothing to tell anyone.
                }
                return true;
            }, ct);
        }
    }

    private void FailShipping(CardNexusOrder row, string error) => Change(row.Id, (ctx, r, o) =>
    {
        r.ShipBatchId = null;
        r.ShipAttempts = CardNexusOrder.MaxShipAttempts;
        r.ShipError = Cut(error, CardNexusSettings.MaxErrorLength);
        if (o is not null)
            Notifier.Add(ctx, NotificationKinds.CardNexusShipFailed, new { orderNumber = r.OrderNumber, error = r.ShipError },
                CardNexusOrderImporter.OrderLink(o.Id), Permissions.SalesOrdersView, o.SiteId, warning: true, at: Now);
    });

    /// <summary>Orders that shipped on CardNexus (the carrier scanned the label, or someone used the website) ship here too.
    /// Looked at once each: staff may move one back. One with unlinked copies is left to them, as those have to be added first.</summary>
    private async Task FollowShippedAsync(CancellationToken ct)
    {
        List<(int RowId, int OrderId, bool Unlinked)> shipped;
        using (var ctx = factory.CreateDbContext())
            shipped = ctx.CardNexusOrders.AsNoTracking()
                .Where(r => r.ShippedAt != null && r.ShipHandledAt == null && r.OrderId != null && !r.Status.StartsWith("cancelled"))
                .OrderBy(r => r.Id).Take(100)
                .Select(r => new { r.Id, r.OrderId, Unlinked = r.Lines.Any(l => l.UnlinkedQuantity > 0) })
                .AsEnumerable().Select(r => (r.Id, r.OrderId!.Value, r.Unlinked)).ToList();
        foreach (var (rowId, orderId, unlinked) in shipped)
            await Locked(async () =>
            {
                if (unlinked) Change(rowId, r => r.ShipHandledAt ??= Now);
                else await ShipHereAsync(rowId, orderId);
                return true;
            }, ct);
    }

    // ── Helpers ──

    private async Task<T> Locked<T>(Func<Task<T>> work, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await work();
        }
        finally
        {
            _gate.Release();
        }
    }

    private (CardNexusOrder Row, Order Order) Load(int orderId)
    {
        using var ctx = factory.CreateDbContext();
        return (ctx.CardNexusOrders.AsNoTracking().FirstOrDefault(r => r.OrderId == orderId) ?? throw new CheckoutException(404, "This isn't a CardNexus order."),
            ctx.Orders.AsNoTracking().FirstOrDefault(o => o.Id == orderId) ?? throw new CheckoutException(404, "This order no longer exists."));
    }

    private static void RequireOpen(Order order)
    {
        if (order.Status is not (OrderStatus.Created or OrderStatus.Packed))
            throw new CheckoutException(409, $"This order is already {order.Status.ToString().ToLowerInvariant()}.");
    }

    private void Change(int rowId, Action<CardNexusOrder> change) => Change(rowId, (_, row, _) => change(row));

    /// <summary>Changes a CardNexus order and its OmniCard order (null when that was deleted) as they are now.</summary>
    private void Change(int rowId, Action<OmniCardDbContext, CardNexusOrder, Order?> change)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var ctx = factory.CreateDbContext();
            if (ctx.CardNexusOrders.FirstOrDefault(r => r.Id == rowId) is not { } row) return;
            change(ctx, row, row.OrderId is int orderId ? ctx.Orders.FirstOrDefault(o => o.Id == orderId) : null);
            try
            {
                ctx.SaveChanges();
                return;
            }
            // The order sync, or someone in the drawer, saved it at the same moment. CardNexus has done its part already.
            catch (DbUpdateConcurrencyException) when (attempt < 5)
            {
            }
        }
    }

    private static void Audit(OmniCardDbContext ctx, Order? order, AuditActor who, string summary, string? reason = null) =>
        AuditLog.Add(ctx, AuditKinds.CardNexus, who, summary, siteId: order?.SiteId, orderId: order?.Id, customerId: order?.CustomerId, reason: reason);

    private static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Length > max ? s[..max] : s;

    /// <summary>A refusal in words staff can act on.</summary>
    public static string Explain(CardNexusApiException ex) => Known(ex.Code) ?? CardNexusSettingsService.Describe(ex);

    private static string Explain(string code, string? message) => Known(code) ?? $"{code}: {message}";

    private static string? Known(string code) => code switch
    {
        "INVALID_STATUS" => "This order's status changed on CardNexus, so this can't be done any more. It has been read again.",
        "SHIPPING_MANAGED_BY_CARDNEXUS" => "CardNexus manages the shipping of this order: make a CardNexus label for it.",
        "SIGNATURE_REQUIRED" => "This order must ship with signature on delivery. Tick that it does and try again.",
        "TRACKING_NUMBER_REQUIRED" => "The buyer paid for tracked shipping: enter the tracking number.",
        "TRACKING_REGISTRATION_FAILED" => "CardNexus doesn't accept this tracking number. Check it and try again.",
        "TRACKING_RATE_LIMITED" => "CardNexus is too busy with tracking numbers right now. Try again in a few minutes.",
        "INVALID_TRACKING_STATUS" => "The carrier has already scanned the parcel, so its tracking number can't change any more.",
        "TRACKING_CHANGE_COOLDOWN" => "The tracking number was changed less than 15 minutes ago. Try again a little later.",
        "TRACKING_CHANGE_LIMIT_REACHED" => "The tracking number of an order can only be corrected twice.",
        "TRACKING_RECENCY_EXCEEDED" => "The order shipped more than 30 days ago, so its tracking number can't change any more.",
        "BATCH_IN_PROGRESS" => "CardNexus is still working on an earlier batch. Try again when it is done.",
        "LABEL_IN_PROGRESS" or "IDEMPOTENCY_IN_PROGRESS" => "CardNexus is still working on this. Refresh the order in a moment.",
        "LABEL_GENERATION_FAILED" => "The carrier couldn't make the label. Try again, or pick another service.",
        "METHOD_NOT_AVAILABLE" => "This service isn't available for the parcel any more. Pick another one.",
        "LABELS_UNAVAILABLE" => "CardNexus has no labels for this order.",
        "NO_COMPLIANT_CARRIER" => "No carrier takes this parcel to where it goes.",
        "ORIGIN_ADDRESS_MISSING" => "Your own address is missing on CardNexus. Add it there first.",
        "DESTINATION_ADDRESS_MISSING" => "The buyer's address is incomplete.",
        "STATE_REQUIRED" => "The address is missing its state or province.",
        "CUSTOMS_SENDER_IDS_MISSING" => "Your customs numbers (such as EORI) are missing on CardNexus. Add them there first.",
        "PACKING_SLIP_UNAVAILABLE" => "CardNexus can't make a packing slip: something it prints, such as the buyer's address, is missing.",
        "DOCUMENT_UNAVAILABLE" => "CardNexus doesn't have this document.",
        _ => null,
    };
}
