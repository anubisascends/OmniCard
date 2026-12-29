using OmniCard.Data.Locations;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardMatching.Sealed;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.TagRules;

namespace OmniCard.Web.Services.Inventory;

/// <summary>
/// Inventory ▸ Open product: copies of a sealed product opened into what was inside. The opened copies leave their
/// lot with an Open movement at their cost; the cost is shared among what came out (<see cref="OpeningMath"/>, evenly
/// or by value): each product row becomes a new lot at its share with an Acquire movement carrying the opening's id
/// (a cost moved, not a purchase), placed through the location rules (<see cref="LanePlacer"/>), then tag rules run
/// and waiting pre-orders take their copies; a cards row makes no lot, it only says what each card cost, for the
/// scans. Only free copies open (not on an order, pre-order or kiosk hold, not listed). The rows can be remembered
/// as the product's contents. An opening can be undone while its new lots are untouched. Every write runs under one
/// lock; site access is checked here against the caller's <see cref="SiteAccess"/>.
/// </summary>
public sealed class ProductOpeningService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SellableStockService stock,
    TagRuleService? tagRules = null,
    PreOrderService? preOrders = null,
    TimeProvider? clock = null,
    CustomerHolds.CustomerHoldService? customerHolds = null)
{
    private readonly object _lock = new();
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ── Finding a product ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sealed products with copies in <paramref name="siteIds"/> (null = every site) matching a scanned barcode
    /// (leading zeros don't matter) or every word of a name. Products with copies come first; at most 25.
    /// </summary>
    public IReadOnlyList<ProductDto> Find(string? query, IReadOnlyCollection<int>? siteIds)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0) return [];
        using var ctx = dbFactory.CreateDbContext();
        var products = ctx.Products.AsNoTracking().Where(p => p.Category != ProductCategory.Single);
        List<Product> found;
        var byCode = ProductCodes.Find(ctx, text).Select(m => m.Product).ToList();
        if (byCode.Count > 0 || (text.Length >= 6 && text.All(char.IsAsciiDigit)))
        {
            // A barcode (main or other, leading zeros ignored) or SKU; a number that's no product's code finds nothing.
            found = byCode;
        }
        else
        {
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var pattern = $"%{word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[")}%";
                products = products.Where(p => EF.Functions.Like(p.Name, pattern, "\\")
                    || EF.Functions.Like(p.SetCode ?? "", pattern, "\\") || EF.Functions.Like(p.SetName ?? "", pattern, "\\"));
            }
            found = products.OrderBy(p => p.Name).Take(200).ToList();
        }
        if (found.Count == 0) return [];

        var ids = found.Select(p => p.Id).ToList();
        var quantities = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Where(l => ids.Contains(l.ProductId) && !l.IsMissing && !l.IsTraded)
            .GroupBy(l => l.ProductId)
            .Select(g => new { g.Key, Copies = g.Sum(l => l.Quantity) })
            .ToDictionary(x => x.Key, x => x.Copies);
        return found
            .OrderByDescending(p => quantities.GetValueOrDefault(p.Id) > 0)
            .ThenBy(p => p.Name)
            .Take(25)
            .Select(p => DtoMapping.ToDto(p, quantities.GetValueOrDefault(p.Id)))
            .ToList();
    }

    /// <summary>A product as the Open product page shows it: its lots in <paramref name="siteIds"/> with their free
    /// copies, and its saved contents.</summary>
    public OpenProductDto Product(int productId, IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == productId)
                      ?? throw new InventoryActionException(404, "Product not found.");
        var lots = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Where(l => l.ProductId == productId && l.Quantity > 0 && !l.IsMissing && !l.IsTraded)
            .OrderBy(l => l.AcquisitionDate).ThenBy(l => l.Id)
            .ToList();
        var lotIds = lots.Select(l => l.Id).ToList();
        var reserved = stock.ReservedCopies(ctx);
        var listed = InventoryActions.ListedCopies(ctx, lotIds);
        var locations = InventoryActions.Locations(ctx, lots.Select(l => l.LocationId));
        var sites = InventoryActions.SiteNames(ctx);
        var lotDtos = lots.Select(l =>
        {
            var location = l.LocationId is int id && locations.TryGetValue(id, out var loc) ? loc : ((int SiteId, string Name)?)null;
            var siteId = location?.SiteId ?? Site.DefaultSiteId;
            var r = reserved.GetValueOrDefault(l.Id);
            var li = listed.GetValueOrDefault(l.Id);
            return new OpenableLotDto(l.Id, l.Quantity, InventoryActions.Free(l.Quantity, r, li), l.UnitCost, l.LocationId,
                location?.Name, l.Section, siteId, sites.GetValueOrDefault(siteId), li, r);
        }).ToList();
        var total = lots.Sum(l => l.Quantity);
        return new OpenProductDto(DtoMapping.ToDto(product, total), lotDtos, Contents(ctx, productId));
    }

    /// <summary>A product's saved contents (rows whose child product was deleted drop out).</summary>
    private static List<ProductContentsRowDto> Contents(OmniCardDbContext ctx, int productId)
    {
        var rows = ctx.ProductContents.AsNoTracking().Where(c => c.ProductId == productId)
            .OrderBy(c => c.Position).ThenBy(c => c.Id).ToList();
        var childIds = rows.Where(r => r.ChildProductId != null).Select(r => r.ChildProductId!.Value).Distinct().ToList();
        var children = ctx.Products.AsNoTracking().Where(p => childIds.Contains(p.Id)).ToDictionary(p => p.Id);
        var result = new List<ProductContentsRowDto>();
        foreach (var row in rows)
        {
            if (row.Kind == OpeningOutputKind.Cards)
            {
                result.Add(new ProductContentsRowDto(nameof(OpeningOutputKind.Cards), null, null, null, null, null, row.Quantity));
                continue;
            }
            if (row.ChildProductId is not int childId || !children.TryGetValue(childId, out var child)) continue;
            result.Add(new ProductContentsRowDto(nameof(OpeningOutputKind.Product), child.Id, child.Name, child.SetCode,
                child.Category.ToString(), child.LastMarketPrice, row.Quantity, DtoMapping.GameId(child.Game)));
        }
        return result;
    }

    // ── Opening ──────────────────────────────────────────────────────────────────────────────────────

    private sealed record PlannedRow(OpeningOutputKind Kind, Product? Product, int Quantity, int? LocationId, string? Section,
        string? LocationName, decimal Value);

    /// <summary>
    /// Opens copies of a lot into the rows: see the class summary.
    /// </summary>
    /// <exception cref="InventoryActionException">404 unknown lot / product / location; 403 a site the caller can't
    /// change; 400 a bad quantity, cost or row; 409 too few free copies, or a location that can't take a product.</exception>
    public OpeningDto Open(OpenProductRequest request, SiteAccess access, InventoryActor who)
    {
        if (request.Quantity is < 1 or > InventoryActions.MaxQuantity)
            throw new InventoryActionException(400, "Open at least one copy.");
        if (request.Rows is not { Count: > 0 })
            throw new InventoryActionException(400, "Say what was inside.");
        var split = ParseSplit(request.Split);

        int openingId;
        int siteId;
        int productId;
        bool contentsSaved;
        List<int> newLots = [];
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var lot = ctx.Lots.FirstOrDefault(l => l.Id == request.LotId) ?? throw new InventoryActionException(404, "Those copies are gone.");
            var product = ctx.Products.AsNoTracking().First(p => p.Id == lot.ProductId);
            siteId = InventoryActions.SiteOf(ctx, lot.LocationId);
            InventoryActions.CheckWrite(access, siteId, "Those copies were");
            if (product.Category == ProductCategory.Single)
                throw new InventoryActionException(400, "Single cards can't be opened.");
            if (lot.IsMissing || lot.IsTraded)
                throw new InventoryActionException(409, "These copies are marked missing or traded away.");

            var reserved = stock.ReservedCopies(ctx).GetValueOrDefault(lot.Id);
            var listed = InventoryActions.ListedCopies(ctx, [lot.Id]).GetValueOrDefault(lot.Id);
            var free = InventoryActions.Free(lot.Quantity, reserved, listed);
            if (request.Quantity > free)
                throw new InventoryActionException(409, FreeMessage(lot.Quantity, free, reserved, listed));

            var unitCost = lot.UnitCost ?? request.UnitCost
                           ?? throw new InventoryActionException(400, "These copies have no cost. Enter what one cost (0 if it was free).");
            if (unitCost is < 0 or > InventoryActions.MaxMoney)
                throw new InventoryActionException(400, "Enter a cost of 0 or more.");
            unitCost = OpeningMath.Round(unitCost);

            var planned = Plan(ctx, request.Rows, product, split, access);
            var totalCost = OpeningMath.Round(unitCost * request.Quantity);
            var shares = planned.Select(r => new OpeningShareRow(r.Quantity, r.Value)).ToList();
            var unitCosts = OpeningMath.UnitCosts(totalCost, split, shares);

            var now = Now;
            var opening = new ProductOpening
            {
                ProductId = product.Id, ProductName = product.Name, SourceLotId = lot.Id, SourceLocationId = lot.LocationId,
                SourceSection = lot.Section, Quantity = request.Quantity, UnitCost = unitCost, TotalCost = totalCost, Split = split,
                SiteId = siteId, OpenedAt = now, OpenedByUserId = who.UserId, OpenedByName = who.Name,
                Note = InventoryActions.Text(request.Note, ProductOpening.MaxNoteLength),
            };
            ctx.ProductOpenings.Add(opening);
            ctx.SaveChanges();

            // The opened copies leave at their cost.
            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = product.Id, LotId = lot.Id, Type = MovementType.Open, Quantity = request.Quantity, UnitValue = unitCost,
                Timestamp = now, OpeningId = opening.Id, Note = $"Opened (opening #{opening.Id})",
            });
            lot.Quantity -= request.Quantity;
            if (lot.Quantity <= 0) ctx.Lots.Remove(lot);

            // What came out takes its share.
            for (var i = 0; i < planned.Count; i++)
            {
                var row = planned[i];
                var output = new ProductOpeningOutput
                {
                    Position = i, Kind = row.Kind, ProductId = row.Product?.Id,
                    Name = row.Product?.Name ?? "Cards", Quantity = row.Quantity, UnitCost = unitCosts[i],
                };
                opening.Outputs.Add(output);
                if (row.Product is null) continue;
                var newLot = new InventoryLot
                {
                    ProductId = row.Product.Id, Quantity = row.Quantity, UnitCost = unitCosts[i], LocationId = row.LocationId,
                    Section = row.Section, AcquisitionDate = now, Source = $"Opened from {product.Name}",
                };
                ctx.Lots.Add(newLot);
                ctx.SaveChanges();
                output.LotId = newLot.Id;
                newLots.Add(newLot.Id);
                ctx.Movements.Add(new InventoryMovement
                {
                    ProductId = row.Product.Id, LotId = newLot.Id, Type = MovementType.Acquire, Quantity = row.Quantity,
                    UnitValue = unitCosts[i], Timestamp = now, OpeningId = opening.Id, Note = $"Opened from {product.Name} (opening #{opening.Id})",
                });
            }

            contentsSaved = request.RememberContents && SaveContents(ctx, product.Id, planned, request.Quantity);
            ctx.SaveChanges();
            tx.Commit();
            (openingId, productId) = (opening.Id, product.Id);
        }

        if (newLots.Count > 0) tagRules?.ApplyToNewLots(newLots);
        if (newLots.Count > 0) customerHolds?.MatchNewLots(newLots);
        // Customers who pre-ordered what came out get their copies first, as when a delivery arrives.
        if (preOrders is not null)
        {
            using var ctx = dbFactory.CreateDbContext();
            foreach (var lot in ctx.Lots.AsNoTracking().Where(l => newLots.Contains(l.Id)).Select(l => new { l.Id, l.ProductId, l.LocationId }).ToList())
                preOrders.AllocateReceived(lot.ProductId, InventoryActions.SiteOf(ctx, lot.LocationId), lot.Id);
        }
        return Get(openingId, access) with { ContentsSaved = contentsSaved };
    }

    /// <summary>Checks the rows and works out where each product row's lot goes.</summary>
    private static List<PlannedRow> Plan(OmniCardDbContext ctx, IReadOnlyList<OpenProductRowRequest> rows, Product source,
        OpeningSplit split, SiteAccess access)
    {
        var productIds = rows.Where(r => r.ProductId != null).Select(r => r.ProductId!.Value).Distinct().ToList();
        var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);
        var locations = InventoryActions.Locations(ctx, rows.Select(r => r.LocationId));
        var placer = new LanePlacer(ctx);
        var planned = new List<PlannedRow>();
        foreach (var row in rows)
        {
            if (row.Quantity is < 1 or > InventoryActions.MaxQuantity)
                throw new InventoryActionException(400, "Every row needs a quantity of at least 1.");
            decimal value = 0m;
            if (split == OpeningSplit.ByValue)
            {
                if (row.ValueEach is not > 0m || row.ValueEach > InventoryActions.MaxMoney)
                    throw new InventoryActionException(400, "To split by value, give every row a value above 0.");
                value = row.ValueEach.Value;
            }

            if (!Enum.TryParse<OpeningOutputKind>(row.Kind, true, out var kind))
                throw new InventoryActionException(400, $"Unknown row kind '{row.Kind}'.");
            if (kind == OpeningOutputKind.Cards)
            {
                planned.Add(new PlannedRow(kind, null, row.Quantity, null, null, null, value));
                continue;
            }

            if (row.ProductId is not int pid || !products.TryGetValue(pid, out var child))
                throw new InventoryActionException(404, "A product in the list no longer exists.");
            if (child.Id == source.Id)
                throw new InventoryActionException(400, $"{source.Name} can't hold itself.");
            if (child.Category == ProductCategory.Single)
                throw new InventoryActionException(400, "Single cards come out as cards to scan, not as a product.");

            string? locationName = null;
            if (row.LocationId is int locationId)
            {
                if (!locations.TryGetValue(locationId, out var location))
                    throw new InventoryActionException(404, "A location in the list no longer exists.");
                if (!access.CanWrite(location.SiteId))
                    throw new InventoryActionException(403, $"You can't put stock into {location.Name}.");
                locationName = location.Name;
            }
            string? section;
            try
            {
                section = placer.SectionFor(row.LocationId, child.Game, row.Lane, department: LocationDepartments.Of(child));
            }
            catch (LocationRuleException ex)
            {
                throw new InventoryActionException(409, ex.Message);
            }
            planned.Add(new PlannedRow(kind, child, row.Quantity, row.LocationId, section, locationName, value));
        }
        return planned;
    }

    /// <summary>Saves the rows, per opened copy, as the product's contents; false when a row doesn't divide evenly by
    /// the copies opened (then the saved contents stay as they were).</summary>
    private static bool SaveContents(OmniCardDbContext ctx, int productId, List<PlannedRow> rows, int opened)
    {
        if (rows.Any(r => r.Quantity % opened != 0)) return false;
        ctx.ProductContents.RemoveRange(ctx.ProductContents.Where(c => c.ProductId == productId));
        for (var i = 0; i < rows.Count; i++)
            ctx.ProductContents.Add(new ProductContentsItem
            {
                ProductId = productId, Position = i, Kind = rows[i].Kind, ChildProductId = rows[i].Product?.Id,
                Quantity = rows[i].Quantity / opened,
            });
        return true;
    }

    private static OpeningSplit ParseSplit(string? split) =>
        string.IsNullOrWhiteSpace(split) ? OpeningSplit.Even
        : Enum.TryParse<OpeningSplit>(split, true, out var parsed) ? parsed
        : throw new InventoryActionException(400, $"Unknown split '{split}'.");

    internal static string FreeMessage(int quantity, int free, int reserved, int listed)
    {
        var why = new List<string>();
        if (reserved > 0) why.Add($"{reserved} on orders or holds");
        if (listed > 0) why.Add($"{listed} listed for sale (end the listing first)");
        return free == 0
            ? $"None of these {quantity} copies is free" + (why.Count > 0 ? $": {string.Join(", ", why)}." : ".")
            : $"Only {free} of these {quantity} copies {(free == 1 ? "is" : "are")} free" + (why.Count > 0 ? $": {string.Join(", ", why)}." : ".");
    }

    // ── History + undo ───────────────────────────────────────────────────────────────────────────────

    /// <summary>Openings in <paramref name="siteIds"/> (null = every site), newest first.</summary>
    public IReadOnlyList<OpeningDto> History(IReadOnlyCollection<int>? siteIds, int take = 50)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.ProductOpenings.AsNoTracking().Include(o => o.Outputs).AsQueryable();
        if (siteIds is not null) query = query.Where(o => siteIds.Contains(o.SiteId));
        var openings = query.OrderByDescending(o => o.OpenedAt).ThenByDescending(o => o.Id).Take(Math.Clamp(take, 1, 500)).ToList();
        return ToDtos(ctx, openings);
    }

    /// <summary>One opening (404 when it's at a site the caller can't read).</summary>
    public OpeningDto Get(int id, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        var opening = ctx.ProductOpenings.AsNoTracking().Include(o => o.Outputs).FirstOrDefault(o => o.Id == id);
        if (opening is null || !access.CanRead(opening.SiteId)) throw new InventoryActionException(404, "Opening not found.");
        return ToDtos(ctx, [opening])[0];
    }

    private List<OpeningDto> ToDtos(OmniCardDbContext ctx, List<ProductOpening> openings)
    {
        var sites = InventoryActions.SiteNames(ctx);
        var lotIds = openings.SelectMany(o => o.Outputs).Where(o => o.LotId != null).Select(o => o.LotId!.Value).Distinct().ToList();
        var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id))
            .Select(l => new { l.Id, l.LocationId, l.Section }).ToDictionary(l => l.Id);
        var locations = InventoryActions.Locations(ctx, lots.Values.Select(l => l.LocationId));
        var blocked = Blockers(ctx, openings.Where(o => o.UndoneAt == null).ToList());
        return openings.Select(o =>
        {
            var outputs = o.Outputs.OrderBy(x => x.Position).Select(x =>
            {
                var lot = x.LotId is int lid ? lots.GetValueOrDefault(lid) : null;
                var location = lot?.LocationId is int loc && locations.TryGetValue(loc, out var l) ? l.Name : null;
                return new OpeningOutputDto(x.Kind.ToString(), x.ProductId, x.Name, x.Quantity, x.UnitCost, x.LotId, location, lot?.Section);
            }).ToList();
            var cards = o.Outputs.Where(x => x.Kind == OpeningOutputKind.Cards).ToList();
            var cardCount = cards.Sum(x => x.Quantity);
            return new OpeningDto(o.Id, o.ProductId, o.ProductName, o.Quantity, o.UnitCost, o.TotalCost, o.Split.ToString(), o.SiteId,
                sites.GetValueOrDefault(o.SiteId), DateTime.SpecifyKind(o.OpenedAt, DateTimeKind.Utc), o.OpenedByName, o.Note,
                o.UndoneAt is { } undone ? DateTime.SpecifyKind(undone, DateTimeKind.Utc) : null, o.UndoneByName, outputs, cardCount,
                cardCount > 0 ? cards[0].UnitCost : null, o.UndoneAt == null && !blocked.Contains(o.Id));
        }).ToList();
    }

    /// <summary>The openings that can no longer be undone: a lot they made is gone, holds fewer or more copies, is
    /// missing or traded, listed, reserved, or has movements of its own (sold, moved on, removed).</summary>
    private HashSet<int> Blockers(OmniCardDbContext ctx, List<ProductOpening> openings)
    {
        var blocked = new HashSet<int>();
        var outputs = openings.SelectMany(o => o.Outputs.Where(x => x.LotId != null).Select(x => (Opening: o.Id, Output: x))).ToList();
        if (outputs.Count == 0) return blocked;
        var lotIds = outputs.Select(x => x.Output.LotId!.Value).Distinct().ToList();
        var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionary(l => l.Id);
        var listed = InventoryActions.ListedCopies(ctx, lotIds);
        var reserved = stock.ReservedCopies(ctx);
        var moved = ctx.Movements.AsNoTracking()
            .Where(m => m.LotId != null && lotIds.Contains(m.LotId.Value))
            .Select(m => new { LotId = m.LotId!.Value, m.OpeningId, m.Type }).ToList()
            .Where(m => !(m.Type == MovementType.Acquire && m.OpeningId != null))
            .Select(m => m.LotId).ToHashSet();
        foreach (var (openingId, output) in outputs)
        {
            var id = output.LotId!.Value;
            if (!lots.TryGetValue(id, out var lot) || lot.Quantity != output.Quantity || lot.IsMissing || lot.IsTraded
                || listed.GetValueOrDefault(id) > 0 || reserved.GetValueOrDefault(id) > 0 || moved.Contains(id))
                blocked.Add(openingId);
        }
        return blocked;
    }

    /// <summary>
    /// Undoes an opening: its new lots go, and the opened copies come back (into their lot when it's still there, else
    /// a new one where they were, at their cost). Cards already scanned from it stay.
    /// </summary>
    /// <exception cref="InventoryActionException">404 unknown; 403 a site the caller can't change; 409 already undone
    /// or a new lot has changed.</exception>
    public OpeningDto Undo(int id, SiteAccess access, InventoryActor who)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var opening = ctx.ProductOpenings.Include(o => o.Outputs).FirstOrDefault(o => o.Id == id)
                          ?? throw new InventoryActionException(404, "Opening not found.");
            InventoryActions.CheckWrite(access, opening.SiteId, "Opening");
            if (opening.UndoneAt != null) throw new InventoryActionException(409, "This opening has already been undone.");
            if (Blockers(ctx, [opening]).Count > 0)
                throw new InventoryActionException(409,
                    "Something that came out of this opening has changed since (sold, listed, moved on, counted or removed), so it can't be undone.");
            if (!ctx.Products.Any(p => p.Id == opening.ProductId))
                throw new InventoryActionException(409, $"{opening.ProductName} has been deleted from Inventory.");

            var lotIds = opening.Outputs.Where(o => o.LotId != null).Select(o => o.LotId!.Value).ToList();
            foreach (var lotId in lotIds)
                if (!access.CanWrite(InventoryActions.SiteOf(ctx, ctx.Lots.Where(l => l.Id == lotId).Select(l => l.LocationId).First())))
                    throw new InventoryActionException(403, "Some of what came out is at a site you can't change.");

            ctx.Movements.RemoveRange(ctx.Movements.Where(m => m.OpeningId == id));
            ctx.Lots.RemoveRange(ctx.Lots.Where(l => lotIds.Contains(l.Id)));

            var now = Now;
            var source = opening.SourceLotId is int sourceId
                ? ctx.Lots.FirstOrDefault(l => l.Id == sourceId && l.ProductId == opening.ProductId && !l.IsMissing && !l.IsTraded)
                : null;
            if (source is not null)
            {
                source.Quantity += opening.Quantity;
            }
            else
            {
                // The lot was emptied: the copies come back where they were (unplaced when that location is gone, or
                // its type no longer takes them).
                var locationId = opening.SourceLocationId is int loc && ctx.StorageContainers.Any(c => c.Id == loc)
                    && LocationTypeRules.Load(ctx).Refused(ctx, loc, [LocationDepartments.Of(ctx.Products.First(p => p.Id == opening.ProductId))]) is null
                        ? loc : (int?)null;
                source = new InventoryLot
                {
                    ProductId = opening.ProductId, Quantity = opening.Quantity, UnitCost = opening.UnitCost, LocationId = locationId,
                    Section = locationId is null ? null : opening.SourceSection, AcquisitionDate = now,
                    Source = $"Opening #{opening.Id} undone",
                };
                ctx.Lots.Add(source);
                ctx.SaveChanges();
                ctx.Movements.Add(new InventoryMovement
                {
                    ProductId = opening.ProductId, LotId = source.Id, Type = MovementType.Acquire, Quantity = opening.Quantity,
                    UnitValue = opening.UnitCost, Timestamp = now, OpeningId = opening.Id, Note = $"Opening #{opening.Id} undone",
                });
            }

            opening.UndoneAt = now;
            opening.UndoneByName = who.Name;
            ctx.SaveChanges();
            tx.Commit();
        }
        return Get(id, access);
    }
}
