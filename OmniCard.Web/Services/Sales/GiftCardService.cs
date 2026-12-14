using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Sales;

namespace OmniCard.Web.Services.Sales;

/// <summary>
/// Store gift cards (<see cref="GiftCard"/>): the balance is the sum of a card's entries, which are only ever added.
/// Writes run under one lock (<see cref="Locked{T}"/>) so two spends can't both pass the balance check; counter
/// checkout takes it while it pays.
/// </summary>
public sealed class GiftCardService(IDbContextFactory<OmniCardDbContext> dbFactory)
{
    /// <summary>The most one sale can load onto a card.</summary>
    public const decimal MaxLoad = 10_000m;

    private readonly object _writeLock = new();

    public T Locked<T>(Func<T> write)
    {
        lock (_writeLock)
            return write();
    }

    public GiftCard? Find(string? code)
    {
        if (GiftCards.Normalize(code) is not string normalized) return null;
        using var db = dbFactory.CreateDbContext();
        return db.GiftCards.AsNoTracking().FirstOrDefault(g => g.Code == normalized);
    }

    public decimal Balance(int giftCardId)
    {
        using var db = dbFactory.CreateDbContext();
        return Balance(db, giftCardId);
    }

    /// <summary>A card's ledger, newest first.</summary>
    public IReadOnlyList<GiftCardEntry> Entries(int giftCardId)
    {
        using var db = dbFactory.CreateDbContext();
        return db.GiftCardEntries.AsNoTracking()
            .Where(e => e.GiftCardId == giftCardId)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .ToList();
    }

    /// <summary>A manual correction (positive or negative) with a reason; returns the new balance.</summary>
    public decimal Adjust(int giftCardId, decimal amount, string? reason, int? userId, string userName)
    {
        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount == 0)
            throw new CheckoutException(400, "Enter an amount other than zero.");
        var trimmed = reason?.Trim() ?? "";
        if (trimmed.Length == 0)
            throw new CheckoutException(400, "A reason is required.");
        if (trimmed.Length > GiftCardEntry.MaxReasonLength)
            trimmed = trimmed[..GiftCardEntry.MaxReasonLength];
        lock (_writeLock)
        {
            using var db = dbFactory.CreateDbContext();
            if (!db.GiftCards.Any(g => g.Id == giftCardId))
                throw new CheckoutException(404, "Gift card not found.");
            var balance = Balance(db, giftCardId);
            if (balance + amount < 0)
                throw new CheckoutException(409, $"The card only has {balance:0.00} on it.");
            db.GiftCardEntries.Add(NewEntry(giftCardId, amount, trimmed, userId, userName, orderId: null));
            db.SaveChanges();
            return balance + amount;
        }
    }

    public void SetDisabled(int giftCardId, bool disabled)
    {
        using var db = dbFactory.CreateDbContext();
        var card = db.GiftCards.FirstOrDefault(g => g.Id == giftCardId)
                   ?? throw new CheckoutException(404, "Gift card not found.");
        card.Disabled = disabled;
        db.SaveChanges();
    }

    public static GiftCardEntry NewEntry(int giftCardId, decimal amount, string reason, int? userId, string userName, int? orderId) => new()
    {
        GiftCardId = giftCardId,
        Amount = amount,
        Reason = reason,
        CreatedAt = DateTime.UtcNow,
        CreatedByUserId = userId,
        CreatedByName = userName,
        OrderId = orderId,
    };

    internal static decimal Balance(OmniCardDbContext db, int giftCardId) =>
        db.GiftCardEntries.Where(e => e.GiftCardId == giftCardId).Select(e => e.Amount).AsEnumerable().Sum();
}
