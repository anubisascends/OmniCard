using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Data.Locations;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Security;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Tags;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.Locations;

/// <summary>What to list: everything null = every movement. Dates are UTC instants, <see cref="To"/> exclusive.</summary>
public sealed record LocationMovementQuery
{
    public int? UserId { get; init; }
    public int? FromLocationId { get; init; }
    public int? ToLocationId { get; init; }
    public LocationDepartment? Department { get; init; }
    public string? Item { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; } = 50;
}

/// <summary>
/// Reads the <see cref="LocationMovement"/>s the store records, and lets an admin correct one: the copies are really
/// moved so stock matches the corrected list, in one transaction with the edit's history row. Copies a correction takes
/// must still be where the movement put them (or, for more copies, where they came from) and not be listed for sale or
/// reserved; otherwise nothing changes and the message says which item. The correction itself isn't recorded as another
/// movement: the edited one is the record, and its <see cref="LocationMovement.Edits"/> say what it was before.
/// </summary>
public sealed class LocationMovementService(IDbContextFactory<OmniCardDbContext> dbFactory, SellableStockService stock)
{
    private const int MaxPageSize = 200;
    private const int MaxCandidates = 50;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly object _lock = new();

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    public LocationMovementPageDto List(LocationMovementQuery query, bool canEdit)
    {
        using var ctx = dbFactory.CreateDbContext();
        var rows = ctx.LocationMovements.AsNoTracking();
        if (query.UserId is int user) rows = user == 0 ? rows.Where(m => m.MovedByUserId == null) : rows.Where(m => m.MovedByUserId == user);
        if (query.FromLocationId is int from) rows = rows.Where(m => m.FromLocationId == from);
        if (query.ToLocationId is int to) rows = rows.Where(m => m.ToLocationId == to);
        if (query.From is DateTime start) rows = rows.Where(m => m.MovedAt >= start);
        if (query.To is DateTime end) rows = rows.Where(m => m.MovedAt < end);
        // One item has to match both, so "Singles" + "sleeves" finds nothing rather than a mixed movement.
        var item = query.Item?.Trim();
        if (query.Department is { } department)
            rows = string.IsNullOrEmpty(item)
                ? rows.Where(m => m.Items.Any(i => i.Department == department))
                : rows.Where(m => m.Items.Any(i => i.Department == department && i.ItemNameSnapshot.Contains(item)));
        else if (!string.IsNullOrEmpty(item))
            rows = rows.Where(m => m.Items.Any(i => i.ItemNameSnapshot.Contains(item)));

        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var page = Math.Max(0, query.Page);
        var total = rows.Count();
        var movements = rows.OrderByDescending(m => m.MovedAt).ThenByDescending(m => m.Id).Skip(page * size).Take(size).ToList();
        var ids = movements.Select(m => m.Id).ToList();
        var totals = ctx.LocationMovementItems.AsNoTracking().Where(i => ids.Contains(i.LocationMovementId) && !i.IsRemoved)
            .GroupBy(i => i.LocationMovementId)
            .Select(g => new { g.Key, Count = g.Count(), Copies = g.Sum(i => i.Quantity) }).ToDictionary(g => g.Key);
        var departments = ctx.LocationMovementItems.AsNoTracking().Where(i => ids.Contains(i.LocationMovementId) && !i.IsRemoved)
            .Select(i => new { i.LocationMovementId, i.Department }).Distinct().ToList().ToLookup(i => i.LocationMovementId, i => i.Department);
        var previews = ctx.LocationMovements.AsNoTracking().Where(m => ids.Contains(m.Id))
            .Select(m => new { m.Id, Names = m.Items.Where(i => !i.IsRemoved).OrderBy(i => i.Id).Take(3).Select(i => i.ItemNameSnapshot).ToList() })
            .ToDictionary(m => m.Id, m => m.Names);
        var revisions = ctx.LocationMovementEdits.AsNoTracking().Where(e => ids.Contains(e.LocationMovementId))
            .GroupBy(e => e.LocationMovementId).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(g => g.Key, g => g.Count);
        var existing = ExistingLocations(ctx, movements);
        return new LocationMovementPageDto(movements.Select(m => ToDto(m, existing, canEdit) with
        {
            Revision = revisions.GetValueOrDefault(m.Id),
            ItemCount = totals.GetValueOrDefault(m.Id)?.Count ?? 0,
            TotalQuantity = totals.GetValueOrDefault(m.Id)?.Copies ?? 0,
            Departments = departments[m.Id].OrderBy(d => d).Select(d => d.ToString()).ToList(),
            Preview = previews.GetValueOrDefault(m.Id) ?? [],
        }).ToList(), total, page, size);
    }

    public LocationMovementDto Get(int id, bool canEdit)
    {
        using var ctx = dbFactory.CreateDbContext();
        var m = ctx.LocationMovements.AsNoTracking().AsSplitQuery().Include(x => x.Items).Include(x => x.Edits).FirstOrDefault(x => x.Id == id)
                ?? throw new LocationAdminException(404, "That movement no longer exists.");
        var active = m.Items.Where(i => !i.IsRemoved).ToList();
        return ToDto(m, ExistingLocations(ctx, [m]), canEdit) with
        {
            Revision = m.Edits.Count,
            ItemCount = active.Count,
            TotalQuantity = active.Sum(i => i.Quantity),
            Departments = active.Select(i => i.Department).Distinct().OrderBy(d => d).Select(d => d.ToString()).ToList(),
            Preview = active.OrderBy(i => i.Id).Take(3).Select(i => i.ItemNameSnapshot).ToList(),
            Items = m.Items.OrderBy(i => i.Id).Select(i => new LocationMovementItemDto(i.Id, ItemType(i.Department), i.LotId, i.ProductId,
                i.ItemNameSnapshot, i.DetailSnapshot, i.Department.ToString(), i.Quantity, i.IsRemoved)).ToList(),
            Edits = m.Edits.OrderByDescending(e => e.Id).Select(e => new LocationMovementEditDto(e.Id, Utc(e.EditedAt), e.EditedByUserName, e.Reason,
                (JsonSerializer.Deserialize<List<LocationMovementChange>>(e.ChangesJson, Json) ?? [])
                    .Select(c => new LocationMovementChangeDto(c.Kind, c.Item, c.Before, c.After, c.From, c.To)).ToList())).ToList(),
        };
    }

    /// <summary>Everyone who has moved something, for the filter (id null = the server itself).</summary>
    public IReadOnlyList<LocationMovementUserDto> Users()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.LocationMovements.AsNoTracking().Select(m => new { m.MovedByUserId, m.MovedByUserName }).Distinct().ToList()
            .GroupBy(u => u.MovedByUserId).Select(g => new LocationMovementUserDto(g.Key, g.First().MovedByUserName))
            .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>What is where the movement came from and could be added to it.</summary>
    public IReadOnlyList<LocationMovementCandidateDto> Candidates(int id, string? search)
    {
        using var ctx = dbFactory.CreateDbContext();
        var m = ctx.LocationMovements.AsNoTracking().FirstOrDefault(x => x.Id == id)
                ?? throw new LocationAdminException(404, "That movement no longer exists.");
        if (m.IsNewStock) return [];
        var lots = ctx.Lots.AsNoTracking().Include(l => l.Product)
            .Where(l => l.LocationId == m.FromLocationId && !l.IsTraded && !l.IsMissing && l.Quantity > 0);
        foreach (var word in (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            lots = lots.Where(l => l.Product.Name.Contains(word) || (l.Product.SetCode != null && l.Product.SetCode.Contains(word))
                || (l.Product.CollectorNumber != null && l.Product.CollectorNumber.Contains(word)));
        var found = lots.OrderBy(l => l.Product.Name).ThenBy(l => l.Id).Take(MaxCandidates).ToList();
        var free = FreeCopies(ctx, found);
        return found.Where(l => free[l.Id] > 0).Select(l =>
        {
            var department = LocationDepartments.Of(l.Product);
            return new LocationMovementCandidateDto(l.Id, ItemType(department), l.Product.Name, LocationMoveDetails.Of(l.Product, l),
                department.ToString(), free[l.Id]);
        }).ToList();
    }

    // ── Correcting ───────────────────────────────────────────────────────────────────────────────────

    public LocationMovementDto Edit(int id, EditLocationMovementRequest request, InventoryActor who)
    {
        var reason = (request.Reason ?? "").Trim();
        if (reason.Length == 0) throw new LocationAdminException(400, "Say why you're changing this movement.");
        if (reason.Length > LocationMovement.MaxReasonLength)
            throw new LocationAdminException(400, $"The reason is at most {LocationMovement.MaxReasonLength} characters.");
        var quantities = new Dictionary<int, int>();
        foreach (var line in request.Items ?? [])
        {
            if (line.Quantity is < 0 or > InventoryActions.MaxQuantity) throw new LocationAdminException(400, "Enter a quantity of 0 or more.");
            if (!quantities.TryAdd(line.ItemId, line.Quantity)) throw new LocationAdminException(400, "An item is listed twice.");
        }
        var adds = (request.Add ?? []).ToList();
        if (adds.Any(a => a.Quantity is < 1 or > InventoryActions.MaxQuantity)) throw new LocationAdminException(400, "Add at least one copy.");
        if (adds.Select(a => a.LotId).Distinct().Count() != adds.Count) throw new LocationAdminException(400, "An item is listed twice.");

        lock (_lock)
        {
            using var suppressed = LocationMoveScope.Suppress();
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var m = ctx.LocationMovements.AsSplitQuery().Include(x => x.Items).Include(x => x.Edits).FirstOrDefault(x => x.Id == id)
                    ?? throw new LocationAdminException(404, "That movement no longer exists.");
            if (m.IsNewStock)
                throw new LocationAdminException(409, "These copies were new, not moved from anywhere, so there's nowhere to take them back to. Change them in the location itself.");
            if (m.SourceAction == LocationMoveSource.SiteTransfer)
                throw new LocationAdminException(409, "These copies came with a stock transfer from another site. Send them back with a new transfer instead.");
            if (request.Revision != m.Edits.Count)
                throw new LocationAdminException(409, "Someone else has edited this movement. Reload and try again.");

            var from = new Place(m.FromLocationId, m.FromLocationName ?? "no location");
            var oldTo = new Place(m.ToLocationId, m.ToLocationName ?? "no location");
            CheckExists(ctx, from);
            CheckExists(ctx, oldTo);
            var to = oldTo;
            if (request.ToLocationId is int newId && newId != oldTo.Id)
            {
                if (newId == from.Id) throw new LocationAdminException(400, "That's where the items came from. Remove them from the movement instead.");
                var name = ctx.StorageContainers.AsNoTracking().Where(c => c.Id == newId).Select(c => c.Name).FirstOrDefault()
                           ?? throw new LocationAdminException(400, "That location no longer exists.");
                to = new Place(newId, name);
            }

            var mover = new Mover(ctx, stock, $"Movement #{m.Id} corrected");
            var changes = new List<LocationMovementChange>();
            foreach (var (itemId, quantity) in quantities)
            {
                var item = m.Items.FirstOrDefault(i => i.Id == itemId && !i.IsRemoved)
                           ?? throw new LocationAdminException(409, "An item is no longer on this movement. Reload and try again.");
                var delta = quantity - item.Quantity;
                if (delta == 0) continue;
                // Copies split off the item's own lot go back first, so the item keeps pointing at a lot that's there.
                if (delta < 0)
                    mover.Move([.. Enumerable.Reverse(mover.At(item, oldTo))], -delta, oldTo, from, item.ItemNameSnapshot);
                else
                {
                    var landed = mover.Move(mover.LikeItem(item, from), delta, from, oldTo, item.ItemNameSnapshot);
                    if (item.LotId is null) item.Lot = landed;
                }
                changes.Add(new LocationMovementChange(quantity == 0 ? "removed" : "quantity", Label(item), item.Quantity, quantity));
                if (quantity == 0) item.IsRemoved = true; // keeps its last quantity, for the record
                else item.Quantity = quantity;
            }
            // The rest of the list goes to the corrected destination; added items go straight there.
            if (to != oldTo)
            {
                foreach (var item in m.Items.Where(i => !i.IsRemoved))
                    item.Lot = mover.Move(mover.At(item, oldTo), item.Quantity, oldTo, to, item.ItemNameSnapshot);
                changes.Add(new LocationMovementChange("destination", null, null, null, oldTo.Name, to.Name));
                m.ToLocationId = to.Id;
                m.ToLocationName = to.Name;
            }
            foreach (var add in adds)
            {
                var lot = ctx.Lots.Include(l => l.Product).FirstOrDefault(l => l.Id == add.LotId && !l.IsTraded && !l.IsMissing);
                if (lot is null || lot.LocationId != from.Id)
                    throw new LocationAdminException(409, $"{lot?.Product.Name ?? "An item"} is no longer in {from.Name}.");
                var detail = LocationMoveDetails.Of(lot.Product, lot);
                var landed = mover.Move([lot], add.Quantity, from, to, lot.Product.Name);
                var item = new LocationMovementItem
                {
                    Lot = landed, ProductId = lot.ProductId, ItemNameSnapshot = InventoryActions.Text(lot.Product.Name, LocationMovementItem.MaxNameLength) ?? "",
                    DetailSnapshot = detail, Department = LocationDepartments.Of(lot.Product), Quantity = add.Quantity,
                };
                m.Items.Add(item);
                changes.Add(new LocationMovementChange("added", Label(item), 0, add.Quantity));
            }
            if (changes.Count == 0) throw new LocationAdminException(400, "Nothing has changed.");

            var now = DateTime.UtcNow;
            m.LastEditedAt = now;
            m.LastEditedByUserId = who.UserId;
            m.LastEditedByUserName = who.Name;
            m.LastEditReason = reason;
            m.Edits.Add(new LocationMovementEdit
            {
                EditedAt = now, EditedByUserId = who.UserId, EditedByUserName = who.Name, Reason = reason,
                ChangesJson = JsonSerializer.Serialize(changes, Json),
            });
            AuditLog.Add(ctx, AuditKinds.LocationMovementEdit, AuditActor.Of(who.UserId, who.Name),
                $"Movement #{m.Id} ({from.Name} → {to.Name}) corrected.", reason: reason, details: changes);
            ctx.SaveChanges();
            mover.WriteLedger();
            ctx.SaveChanges();
            tx.Commit();
        }
        return Get(id, canEdit: true);
    }

    /// <summary>One end of a movement (id null = not in any location).</summary>
    private sealed record Place(int? Id, string Name);

    /// <summary>Moves copies between two places for one edit, all through the location rules, never taking listed or
    /// reserved copies.</summary>
    private sealed class Mover(OmniCardDbContext ctx, SellableStockService stock, string note)
    {
        private readonly LanePlacer _placer = new(ctx);
        private readonly List<(InventoryLot Lot, int Quantity)> _moved = [];
        private Dictionary<int, int>? _reserved;

        /// <summary>The lots holding an item's copies where the movement put them: its own lot, then copies split off
        /// it that are just like it. Nothing when its own lot has left: like copies there are someone else's.</summary>
        public List<InventoryLot> At(LocationMovementItem item, Place place)
        {
            var own = item.Lot ?? (item.LotId is int id ? ctx.Lots.Include(l => l.Product).FirstOrDefault(l => l.Id == id) : null);
            if (own is null || own.LocationId != place.Id || own.IsTraded || own.IsMissing) return [];
            if (ctx.Entry(own).Reference(l => l.Product) is { IsLoaded: false } product) product.Load();
            if (own.IsSlab()) return [own];
            return [own, .. Like(own.ProductId, LocationMoveDetails.Of(own.Product, own), place).Where(l => l != own)];
        }

        /// <summary>Copies in <paramref name="place"/> just like the item's, to move more of them.</summary>
        public List<InventoryLot> LikeItem(LocationMovementItem item, Place place) =>
            item.ProductId is int productId ? Like(productId, item.DetailSnapshot, place) : [];

        private List<InventoryLot> Like(int productId, string? detail, Place place)
        {
            // Splits made by this edit aren't in the database yet.
            var saved = ctx.Lots.Include(l => l.Product).Where(l => l.ProductId == productId && l.LocationId == place.Id).ToList();
            var tracked = ctx.ChangeTracker.Entries<InventoryLot>().Where(e => e.State != EntityState.Deleted).Select(e => e.Entity)
                .Where(l => l.ProductId == productId && l.LocationId == place.Id);
            return saved.Union(tracked)
                .Where(l => l.LocationId == place.Id && !l.IsTraded && !l.IsMissing && l.Quantity > 0
                    && LocationMoveDetails.Of(l.Product, l) == detail)
                .OrderBy(l => l.Page is null ? 0 : 1).ThenBy(l => l.Id == 0 ? int.MaxValue : l.Id).ToList();
        }

        /// <summary>Moves <paramref name="quantity"/> copies out of <paramref name="lots"/>, in order; returns the lot
        /// (the first) they're in now. Throws, naming the item, when there aren't enough.</summary>
        public InventoryLot Move(List<InventoryLot> lots, int quantity, Place from, Place to, string itemName)
        {
            var free = FreeOf(lots);
            var available = lots.Sum(l => free[l]);
            if (available < quantity)
            {
                var present = lots.Sum(l => l.Quantity);
                throw new LocationAdminException(409, present >= quantity
                    ? $"{itemName}: only {available} of the {quantity} copies in {from.Name} can move. The rest are listed for sale or reserved."
                    : $"{itemName}: {quantity} {(quantity == 1 ? "copy" : "copies")} needed from {from.Name}, but only {available} {(available == 1 ? "is" : "are")} there. "
                      + "The others have been sold or moved since.");
            }
            InventoryLot? first = null;
            foreach (var lot in lots)
            {
                if (quantity == 0) break;
                var copies = Math.Min(quantity, free[lot]);
                if (copies == 0) continue;
                quantity -= copies;
                var landed = MoveCopies(lot, copies, to);
                first ??= landed;
            }
            return first!;
        }

        private InventoryLot MoveCopies(InventoryLot lot, int copies, Place to)
        {
            var section = to.Id is null ? null
                : _placer.SectionFor(to.Id, lot.Product.Game, null, LaneChoice.Lenient, department: LocationDepartments.Of(lot.Product));
            if (copies >= lot.Quantity)
            {
                DeckOrigin.BeforeMove(ctx, lot, to.Id);
                (lot.LocationId, lot.Page, lot.Slot, lot.Section) = (to.Id, null, null, section);
                _moved.Add((lot, copies));
                return lot;
            }
            lot.Quantity -= copies;
            var split = new InventoryLot
            {
                ProductId = lot.ProductId, Product = lot.Product, Quantity = copies, UnitCost = lot.UnitCost, AcquisitionDate = lot.AcquisitionDate,
                Source = lot.Source, Condition = lot.Condition, Language = lot.Language, Note = lot.Note, LocationId = to.Id, Section = section,
            };
            DeckOrigin.ForSplit(ctx, lot, split, to.Id);
            ctx.Lots.Add(split);
            _moved.Add((split, copies));
            _splits.Add((lot, split));
            return split;
        }

        private readonly List<(InventoryLot Parent, InventoryLot Split)> _splits = [];

        /// <summary>After the save that gave split lots their ids: their tags and the stock ledger's Move rows.</summary>
        public void WriteLedger()
        {
            var parentIds = _splits.Select(s => s.Parent.Id).Distinct().ToList();
            var tags = ctx.LotTags.AsNoTracking().Where(t => parentIds.Contains(t.LotId)).ToList().ToLookup(t => t.LotId, t => t.TagId);
            foreach (var (parent, split) in _splits)
                foreach (var tag in tags[parent.Id])
                    ctx.LotTags.Add(new LotTag { LotId = split.Id, TagId = tag });
            foreach (var (lot, quantity) in _moved)
                ctx.Movements.Add(new InventoryMovement { ProductId = lot.ProductId, LotId = lot.Id, Type = MovementType.Move, Quantity = quantity, Note = note });
        }

        private Dictionary<InventoryLot, int> FreeOf(List<InventoryLot> lots)
        {
            _reserved ??= stock.ReservedCopies(ctx);
            var listed = InventoryActions.ListedCopies(ctx, lots.Where(l => l.Id != 0).Select(l => l.Id).ToList());
            return lots.ToDictionary(l => l, l => InventoryActions.Free(l.Quantity, _reserved.GetValueOrDefault(l.Id), listed.GetValueOrDefault(l.Id)));
        }
    }

    private Dictionary<int, int> FreeCopies(OmniCardDbContext ctx, List<InventoryLot> lots)
    {
        var listed = InventoryActions.ListedCopies(ctx, lots.Select(l => l.Id).ToList());
        var reserved = stock.ReservedCopies(ctx);
        return lots.ToDictionary(l => l.Id, l => InventoryActions.Free(l.Quantity, reserved.GetValueOrDefault(l.Id), listed.GetValueOrDefault(l.Id)));
    }

    private static void CheckExists(OmniCardDbContext ctx, Place place)
    {
        if (place.Id is int id && !ctx.StorageContainers.Any(c => c.Id == id))
            throw new LocationAdminException(409, $"{place.Name} no longer exists, so this movement can't be changed.");
    }

    private static HashSet<int> ExistingLocations(OmniCardDbContext ctx, IReadOnlyList<LocationMovement> movements)
    {
        var ids = movements.SelectMany(m => new[] { m.FromLocationId, m.ToLocationId }).OfType<int>().Distinct().ToList();
        return ctx.StorageContainers.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToHashSet();
    }

    private static LocationMovementDto ToDto(LocationMovement m, HashSet<int> existing, bool canEdit)
    {
        var noEdit = !canEdit ? "edition"
            : m.IsNewStock ? "newStock"
            : m.SourceAction == LocationMoveSource.SiteTransfer ? "siteTransfer"
            : m.FromLocationId is int f && !existing.Contains(f) ? "fromGone"
            : m.ToLocationId is int t && !existing.Contains(t) ? "toGone"
            : null;
        return new LocationMovementDto
        {
            Id = m.Id, FromLocationId = m.FromLocationId, FromLocationName = m.FromLocationName, ToLocationId = m.ToLocationId,
            ToLocationName = m.ToLocationName, IsNewStock = m.IsNewStock, MovedByUserId = m.MovedByUserId, MovedByUserName = m.MovedByUserName,
            MovedAt = Utc(m.MovedAt), SourceAction = m.SourceAction.ToString(), Notes = m.Notes, LastEditedByUserName = m.LastEditedByUserName,
            LastEditedAt = m.LastEditedAt is DateTime at ? Utc(at) : null, LastEditReason = m.LastEditReason,
            CanEdit = noEdit is null, NoEditReason = noEdit,
        };
    }

    private static string Label(LocationMovementItem item) =>
        item.DetailSnapshot is null ? item.ItemNameSnapshot : $"{item.ItemNameSnapshot} ({item.DetailSnapshot})";

    private static string ItemType(LocationDepartment department) => department == LocationDepartment.Singles ? "Card" : "InventoryProduct";

    private static DateTime Utc(DateTime at) => DateTime.SpecifyKind(at, DateTimeKind.Utc);
}
