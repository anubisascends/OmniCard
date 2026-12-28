using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;

namespace OmniCard.Data.Locations;

/// <summary>
/// Runs before every save of the store. From the lots about to be written it:
/// <list type="bullet">
/// <item>refuses copies put into a location whose type doesn't take their department
/// (<see cref="LocationDepartmentException"/>). Services check first, so a multi-step write fails before it starts;
/// this is what makes the rule hold on a path that forgot;</item>
/// <item>works out which copies changed location and adds the <see cref="LocationMovement"/>s to the same save.</item>
/// </list>
/// A whole lot whose location changed moved. Copies split off or merged show up as one lot of a product losing copies
/// in one place while another gains them elsewhere <b>in the same save</b>: those are paired up. A loss with no gain is
/// a sale or removal (not a movement); a gain with no loss is new stock.
/// </summary>
internal static class LocationMoveTracker
{
    /// <summary>What <see cref="BeforeSave"/> added, to finish or take back once the save is done.</summary>
    internal sealed class Pending
    {
        public readonly List<object> Added = [];
        public readonly List<(LocationMoveScope.MoveKey Key, LocationMovement Movement)> New = [];
    }

    private sealed class Change
    {
        public required EntityEntry<InventoryLot> Entry { get; init; }
        public required int ProductId { get; init; }
        public required int? Location { get; init; }
        public int Copies { get; set; }
    }

    public static Pending? BeforeSave(OmniCardDbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries<StorageContainer>())
            if (entry.State == EntityState.Added && entry.Entity.LocationTypeId is null)
                entry.Entity.LocationTypeId = LocationTypes.IdOf(entry.Entity.ContainerType);

        CheckRecategorized(context);

        var moved = new List<(Change To, int? From)>();
        var lost = new List<Change>();
        var gained = new List<Change>();
        var placed = new List<EntityEntry<InventoryLot>>();
        foreach (var entry in context.ChangeTracker.Entries<InventoryLot>())
        {
            var isNew = entry.State == EntityState.Added;
            var isGone = entry.State == EntityState.Deleted;
            if (!isNew && !isGone && entry.State != EntityState.Modified) continue;

            var location = entry.Property(l => l.LocationId);
            var quantity = entry.Property(l => l.Quantity);
            var product = entry.Property(l => l.ProductId);
            if (!isNew && !isGone && location.OriginalValue == location.CurrentValue
                && quantity.OriginalValue == quantity.CurrentValue)
                continue;

            var before = isNew ? 0 : quantity.OriginalValue;
            var after = isGone ? 0 : quantity.CurrentValue;
            var from = isNew ? null : location.OriginalValue;
            var to = isGone ? null : location.CurrentValue;

            if (!isGone && to is not null && (isNew || from != to))
                placed.Add(entry);

            var whole = !isNew && !isGone && from != to ? Math.Min(before, after) : 0;
            if (whole > 0)
                moved.Add((new Change { Entry = entry, ProductId = product.CurrentValue, Location = to, Copies = whole }, from));
            var sameLot = !isNew && !isGone && from == to;
            var loss = sameLot ? before - after : before - whole;
            var gain = sameLot ? after - before : after - whole;
            if (loss > 0)
                lost.Add(new Change { Entry = entry, ProductId = product.OriginalValue, Location = from, Copies = loss });
            if (gain > 0)
                gained.Add(new Change { Entry = entry, ProductId = product.CurrentValue, Location = to, Copies = gain });
        }

        if (placed.Count > 0)
            CheckDepartments(context, placed);

        var scope = LocationMoveScope.Current;
        if (scope?.IsSuppressed == true || (moved.Count == 0 && gained.Count == 0))
            return null;

        Pair(lost, gained, moved);

        var lines = moved.Select(m => (Key: new LocationMoveScope.MoveKey(m.From, m.To.Location, false), m.To)).ToList();
        // New stock is only worth a record when someone put it there (not a one-time import or migration).
        if (scope is not null)
            lines.AddRange(gained.Where(g => g is { Copies: > 0, Location: not null } && g.Entry.State == EntityState.Added)
                .Select(g => (Key: new LocationMoveScope.MoveKey(null, g.Location, true), To: g)));
        return lines.Count == 0 ? null : Record(context, scope, lines);
    }

    /// <summary>The save went through: later saves of this operation can add to its movements.</summary>
    public static void Saved(OmniCardDbContext context, Pending pending)
    {
        if (LocationMoveScope.Current is not { } scope) return;
        foreach (var (key, movement) in pending.New)
            scope.Remember(context, key, movement.Id);
    }

    /// <summary>The save failed: take the rows back out, so a retry on the same context doesn't record twice.</summary>
    public static void Failed(OmniCardDbContext context, Pending pending)
    {
        foreach (var row in pending.Added)
            context.Entry(row).State = EntityState.Detached;
    }

    /// <summary>Pairs copies lost in one place with copies of the same product gained in another. Copies that only
    /// changed lots within one location cancel out first.</summary>
    private static void Pair(List<Change> lost, List<Change> gained, List<(Change To, int? From)> moved)
    {
        if (lost.Count == 0 || gained.Count == 0) return;
        var losses = lost.ToLookup(l => l.ProductId);
        foreach (var stayed in new[] { true, false })
            foreach (var gain in gained)
                foreach (var loss in losses[gain.ProductId])
                {
                    if (gain.Copies == 0) break;
                    if (loss.Copies == 0 || loss.Location == gain.Location != stayed) continue;
                    var copies = Math.Min(gain.Copies, loss.Copies);
                    gain.Copies -= copies;
                    loss.Copies -= copies;
                    if (!stayed)
                        moved.Add((new Change { Entry = gain.Entry, ProductId = gain.ProductId, Location = gain.Location, Copies = copies }, loss.Location));
                }
    }

    private static Pending Record(OmniCardDbContext context, LocationMoveScope? scope, List<(LocationMoveScope.MoveKey Key, Change To)> lines)
    {
        var products = ProductsOf(context, lines.Select(l => l.To.Entry));
        var locationIds = lines.SelectMany(l => new[] { l.Key.From, l.Key.To }).OfType<int>().Distinct().ToList();
        var names = NamesOf(context, locationIds);
        var pending = new Pending();
        var now = DateTime.UtcNow;
        foreach (var trip in lines.GroupBy(l => l.Key))
        {
            var key = trip.Key;
            var existing = scope?.Existing(context, key);
            LocationMovement? movement = null;
            if (existing is null)
            {
                movement = new LocationMovement
                {
                    FromLocationId = key.From,
                    FromLocationName = key.From is int f ? names.GetValueOrDefault(f) : null,
                    ToLocationId = key.To,
                    ToLocationName = key.To is int to ? names.GetValueOrDefault(to) : null,
                    IsNewStock = key.IsNewStock,
                    MovedByUserId = scope?.UserId,
                    MovedByUserName = Clip(scope?.UserName ?? LocationMoveScope.SystemUser, LocationMovement.MaxNameLength),
                    MovedAt = now,
                    SourceAction = scope?.Source ?? LocationMoveSource.Other,
                    Notes = scope?.Notes,
                };
                pending.New.Add((key, movement));
            }

            foreach (var lot in trip.GroupBy(l => l.To.Entry.Entity))
            {
                var product = products.GetValueOrDefault(lot.Key);
                var productId = lot.First().To.ProductId;
                var item = new LocationMovementItem
                {
                    Lot = lot.Key,
                    // A product made in this same save has no id yet.
                    ProductId = productId > 0 ? productId : null,
                    ItemNameSnapshot = Clip(product?.Name ?? "", LocationMovementItem.MaxNameLength),
                    DetailSnapshot = LocationMoveDetails.Of(product, lot.Key),
                    Department = product is null ? LocationDepartment.Other : LocationDepartments.Of(product),
                    Quantity = lot.Sum(l => l.To.Copies),
                };
                if (movement is not null)
                    movement.Items.Add(item);
                else
                {
                    item.LocationMovementId = existing!.Value;
                    context.LocationMovementItems.Add(item);
                }
                pending.Added.Add(item);
            }
            if (movement is not null)
            {
                context.LocationMovements.Add(movement);
                pending.Added.Add(movement);
            }
        }
        return pending;
    }

    // ── Department rules ─────────────────────────────────────────────────────────────────────────────

    private static void CheckDepartments(OmniCardDbContext context, List<EntityEntry<InventoryLot>> placed)
    {
        var rules = LocationTypeRules.Load(context);
        if (rules.IsEmpty) return;
        var products = ProductsOf(context, placed);
        foreach (var group in placed.GroupBy(e => e.Property(l => l.LocationId).CurrentValue!.Value))
        {
            var refused = rules.Refused(context, group.Key,
                group.Select(e => products.GetValueOrDefault(e.Entity)).OfType<Product>().Select(LocationDepartments.Of));
            if (refused is not null) throw refused;
        }
    }

    /// <summary>A product given another retail category takes its copies into another department: refused while some
    /// are in a location that doesn't take it.</summary>
    private static void CheckRecategorized(OmniCardDbContext context)
    {
        var changed = context.ChangeTracker.Entries<Product>()
            .Where(e => e.State == EntityState.Modified
                && LocationDepartments.Of(e.Property(p => p.Category).OriginalValue, e.Property(p => p.RetailCategory).OriginalValue)
                    != LocationDepartments.Of(e.Entity))
            .Select(e => e.Entity).ToList();
        if (changed.Count == 0) return;
        var rules = LocationTypeRules.Load(context);
        if (rules.IsEmpty) return;
        foreach (var product in changed)
        {
            var places = context.Lots.AsNoTracking().Where(l => l.ProductId == product.Id && l.LocationId != null)
                .Select(l => l.LocationId!.Value).Distinct().ToList();
            foreach (var place in places)
                if (rules.Refused(context, place, [LocationDepartments.Of(product)]) is { } refused)
                    throw refused;
        }
    }

    // ── Look-ups ─────────────────────────────────────────────────────────────────────────────────────

    private static Dictionary<InventoryLot, Product> ProductsOf(OmniCardDbContext context, IEnumerable<EntityEntry<InventoryLot>> entries)
    {
        var result = new Dictionary<InventoryLot, Product>();
        var missing = new List<(InventoryLot Lot, int ProductId)>();
        foreach (var entry in entries)
        {
            var lot = entry.Entity;
            if (lot.Product is { } loaded) result[lot] = loaded;
            else missing.Add((lot, entry.Property(l => l.ProductId).CurrentValue));
        }
        if (missing.Count == 0) return result;
        var ids = missing.Select(m => m.ProductId).Distinct().ToList();
        var products = context.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionary(p => p.Id);
        foreach (var (lot, productId) in missing)
            if (products.TryGetValue(productId, out var product)) result[lot] = product;
        return result;
    }

    private static Dictionary<int, string> NamesOf(OmniCardDbContext context, IReadOnlyCollection<int> ids)
    {
        // A location being deleted or renamed in this save still has the name the copies left.
        var names = context.StorageContainers.AsNoTracking().Where(c => ids.Contains(c.Id))
            .Select(c => new { c.Id, c.Name }).ToDictionary(c => c.Id, c => c.Name);
        return names;
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
