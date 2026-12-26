using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Sales;

namespace OmniCard.Web.Services.Intake;

/// <summary>A store-credit change that can't be made (unknown customer, no reason, or a debit beyond the
/// balance). <see cref="StatusCode"/> is the HTTP status the API answers with.</summary>
public sealed class StoreCreditException(string message, int statusCode = 400) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// Customers' store-credit ledgers (<see cref="StoreCreditEntry"/>). Entries are only ever added, all through
/// <see cref="Post"/>, which keeps <see cref="Customer.StoreCreditBalance"/> in step. Writes run under one lock so two
/// debits can't both pass the balance check; the balance is a concurrency token as well, so a write that didn't take the
/// lock fails (409) instead of spending the same credit twice.
/// </summary>
public sealed class StoreCreditService(IDbContextFactory<OmniCardDbContext> dbFactory, Sales.CounterSettingsService? counterSettings = null)
{
    private readonly object _writeLock = new();

    public decimal Balance(int customerId)
    {
        using var db = dbFactory.CreateDbContext();
        return Balance(db, customerId);
    }

    /// <summary>A customer's ledger, newest first.</summary>
    public IReadOnlyList<StoreCreditEntry> Entries(int customerId)
    {
        using var db = dbFactory.CreateDbContext();
        return db.StoreCreditEntries.AsNoTracking()
            .Where(e => e.CustomerId == customerId)
            .OrderByDescending(e => e.Id)
            .ToList();
    }

    /// <summary>A page of a customer's ledger, newest first, narrowed to a type and to entries whose reason or staff
    /// member contains <paramref name="search"/> (or whose order or intake has that number).</summary>
    public (IReadOnlyList<StoreCreditEntry> Items, int Total) Page(int customerId, int page, int pageSize, string? search, StoreCreditType? type)
    {
        using var db = dbFactory.CreateDbContext();
        var query = db.StoreCreditEntries.AsNoTracking().Where(e => e.CustomerId == customerId);
        if (type is { } only) query = query.Where(e => e.Type == only);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            query = int.TryParse(text.TrimStart('#'), out var number)
                ? query.Where(e => e.Reason.Contains(text) || e.CreatedByName.Contains(text) || e.OrderId == number || e.IntakeId == number)
                : query.Where(e => e.Reason.Contains(text) || e.CreatedByName.Contains(text));
        }
        pageSize = Math.Clamp(pageSize, 1, 200);
        return (query.OrderByDescending(e => e.Id).Skip(Math.Max(0, page) * pageSize).Take(pageSize).ToList(), query.Count());
    }

    /// <summary>A manual credit (positive) or debit (negative) with a reason; returns the new balance.</summary>
    /// <param name="type">What it's for: an adjustment, or credit given for a trade-in or a return.</param>
    /// <exception cref="StoreCreditException">Unknown customer (404), zero amount, no reason, a type staff can't pick or
    /// the walk-in customer (400), or a debit larger than the balance (409).</exception>
    public decimal Adjust(int customerId, decimal amount, string? reason, int? userId, string userName,
        StoreCreditType type = StoreCreditType.ManualAdjustment)
    {
        if (type is not (StoreCreditType.ManualAdjustment or StoreCreditType.TradeInBuylist or StoreCreditType.ReturnRefund))
            throw new StoreCreditException("Pick what the store credit is for.");
        amount = Math.Round(amount, 2);
        if (amount == 0)
            throw new StoreCreditException("Enter an amount other than zero.");
        var trimmed = reason?.Trim() ?? "";
        if (trimmed.Length == 0)
            throw new StoreCreditException("A reason is required.");
        if (amount < 0 && type != StoreCreditType.ManualAdjustment)
            throw new StoreCreditException("Only an adjustment can take store credit off.");

        lock (_writeLock)
        {
            using var db = dbFactory.CreateDbContext();
            if (!db.Customers.Any(c => c.Id == customerId))
                throw new StoreCreditException("Customer not found.", 404);
            if (counterSettings?.WalkInCustomerId(db) == customerId)
                throw new StoreCreditException("Store credit belongs to a named customer, not the walk-in customer.");
            var balance = Balance(db, customerId);
            Post(db, customerId, amount, type, trimmed, userId, userName);
            var name = db.Customers.Where(c => c.Id == customerId).Select(c => c.Name).First();
            Staff.AuditLog.Add(db, OmniCard.Shared.Security.AuditKinds.StoreCreditAdjust, Staff.AuditActor.Of(userId, userName),
                $"Store credit for {name}: {(amount > 0 ? "+" : "")}{amount:0.00} (balance {balance + amount:0.00}).",
                customerId: customerId, amount: amount, reason: trimmed, details: new { before = balance, after = balance + amount });
            db.SaveChanges();
            return balance + amount;
        }
    }

    /// <summary>Runs <paramref name="write"/> under the ledger's write lock (for callers that add entries in
    /// their own unit of work, like an intake).</summary>
    public T Locked<T>(Func<T> write)
    {
        lock (_writeLock)
            return write();
    }

    /// <summary>
    /// Adds an entry and moves the customer's balance with it (nothing is saved): the only way to write to the ledger.
    /// Call inside <see cref="Locked"/>. Returns the balance after it.
    /// </summary>
    /// <exception cref="StoreCreditException">No such customer (404), or it would leave less than nothing (409).</exception>
    public static decimal Post(OmniCardDbContext ctx, int customerId, decimal amount, StoreCreditType type, string reason,
        int? userId, string userName, int? orderId = null, int? intakeId = null)
    {
        var customer = ctx.Customers.Find(customerId) ?? throw new StoreCreditException("Customer not found.", 404);
        var after = customer.StoreCreditBalance + amount;
        if (after < 0)
            throw new StoreCreditException($"The customer only has {customer.StoreCreditBalance:0.00} in store credit.", 409);
        customer.StoreCreditBalance = after;
        ctx.StoreCreditEntries.Add(new StoreCreditEntry
        {
            CustomerId = customerId,
            Type = type,
            Amount = amount,
            BalanceAfter = after,
            Reason = reason.Length > StoreCreditEntry.MaxReasonLength ? reason[..StoreCreditEntry.MaxReasonLength] : reason,
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = userId,
            CreatedByName = userName,
            OrderId = orderId,
            IntakeId = intakeId,
        });
        return after;
    }

    /// <summary>What's saved: entries posted but not saved yet don't count.</summary>
    internal static decimal Balance(OmniCardDbContext db, int customerId) =>
        db.Customers.Where(c => c.Id == customerId).Select(c => c.StoreCreditBalance).FirstOrDefault();
}
