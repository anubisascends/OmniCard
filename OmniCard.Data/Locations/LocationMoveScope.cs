using Microsoft.EntityFrameworkCore;
using OmniCard.Shared.Inventory;

namespace OmniCard.Data.Locations;

/// <summary>
/// Who is moving stock, and by doing what, for the <see cref="LocationMovement"/>s <see cref="OmniCardDbContext"/>
/// writes. Ambient (it flows with async calls) because contexts are made all over by a factory: the web app opens one
/// per API request. Without one, moves are recorded as the server's own ("System") and new stock isn't recorded
/// (one-time migrations and copies).
/// </summary>
public sealed class LocationMoveScope : IDisposable
{
    public const string SystemUser = "System";

    private static readonly AsyncLocal<LocationMoveScope?> Ambient = new();

    private readonly LocationMoveScope? _outer;
    private readonly object _lock = new();
    private readonly Dictionary<MoveKey, Written> _written = [];

    private LocationMoveScope(int? userId, string userName, LocationMoveSource source, string? notes, bool suppressed)
    {
        (UserId, UserName, Source, Notes, IsSuppressed) = (userId, userName, source, notes, suppressed);
        _outer = Ambient.Value;
        Ambient.Value = this;
    }

    public static LocationMoveScope? Current => Ambient.Value;

    public int? UserId { get; }
    public string UserName { get; }
    public LocationMoveSource Source { get; }
    public string? Notes { get; }

    /// <summary>Moves made now are being recorded some other way (an admin editing a movement).</summary>
    public bool IsSuppressed { get; }

    public static LocationMoveScope Begin(int? userId, string? userName, LocationMoveSource source, string? notes = null) =>
        new(userId, string.IsNullOrWhiteSpace(userName) ? SystemUser : userName, source, notes, suppressed: false);

    /// <summary>Moves aren't recorded until disposed.</summary>
    public static LocationMoveScope Suppress() =>
        new(Ambient.Value?.UserId, Ambient.Value?.UserName ?? SystemUser, LocationMoveSource.Other, null, suppressed: true);

    public void Dispose() => Ambient.Value = _outer;

    internal readonly record struct MoveKey(int? From, int? To, bool IsNewStock);

    /// <summary>A movement this operation already saved. One written inside a transaction can only take more items
    /// from that transaction: it may yet be rolled back.</summary>
    private sealed record Written(int MovementId, Guid? Transaction);

    /// <summary>The movement this operation already saved for the same trip, so an action that saves card by card is
    /// still one movement.</summary>
    internal int? Existing(OmniCardDbContext context, MoveKey key)
    {
        lock (_lock)
            return _written.TryGetValue(key, out var written)
                && (written.Transaction is null || written.Transaction == context.Database.CurrentTransaction?.TransactionId)
                    ? written.MovementId
                    : null;
    }

    internal void Remember(OmniCardDbContext context, MoveKey key, int movementId)
    {
        lock (_lock)
            _written[key] = new Written(movementId, context.Database.CurrentTransaction?.TransactionId);
    }
}
