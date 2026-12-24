using Microsoft.EntityFrameworkCore;
using OmniCard.CardMatching;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Services.Inventory;
using OmniCard.Shared.Slabs;

namespace OmniCard.Web.Services;

/// <summary>
/// The subset of card-mutation logic the web binder editor needs, reimplemented against a writable
/// <see cref="OmniCardDbContext"/>. The desktop <c>CardService</c> can't be reused here: it pulls in
/// WPF / System.Drawing / scanner / OCR dependencies and runs <c>EnsureCreated</c> in its
/// constructor. These methods mirror the equivalents in <c>OmniCard.Collection/CardService.cs</c> —
/// keep them in sync. Read filtering is shared via <see cref="CollectionQueryBuilder"/>; the
/// find-or-create-Product + identity-copy helpers are duplicated below (they are small, stable, and
/// self-contained) rather than touching CardService's many desktop call sites.
/// </summary>
public sealed class WebBinderCardService
{
    private readonly IDbContextFactory<OmniCardDbContext> _dbFactory;
    private readonly IDataPathService _dataPathService;
    private readonly IReadOnlyDictionary<CardGame, ICardGameService>? _gameServices;

    // Takes the factory interface (not the concrete writable type) so it's unit-testable with an
    // in-memory factory. In production it's constructed explicitly in Program.cs with the writable
    // factory — never via container constructor injection — so it can't accidentally bind to the
    // app's read-only IDbContextFactory<OmniCardDbContext>. The game services (optional) let the
    // Scryfall-syntax filter resolve game-specific fields (element:, might:, …) in binder presets.
    public WebBinderCardService(
        IDbContextFactory<OmniCardDbContext> dbFactory,
        IDataPathService dataPathService,
        IReadOnlyDictionary<CardGame, ICardGameService>? gameServices = null)
    {
        _dbFactory = dbFactory;
        _dataPathService = dataPathService;
        _gameServices = gameServices;
    }

    /// <summary>Cards in the binder that have no page assignment (the "Unplaced pool"), narrowed by
    /// the optional Scryfall-syntax filter. Mirrors <c>CardService.GetUnplacedBinderCards</c>.</summary>
    public List<CollectionCard> GetUnplacedBinderCards(int containerId, FilterPreset? filterPreset)
    {
        using var context = _dbFactory.CreateDbContext();
        return CollectionQueryBuilder.BuildFilteredQuery(context, "", null, containerId, filterPreset, _gameServices)
            .Where(c => c.Page == null)
            .OrderBy(c => c.Name)
            .ToList();
    }

    public List<CollectionCard> GetCollectionCards(IEnumerable<int> cardIds)
    {
        using var context = _dbFactory.CreateDbContext();
        var ids = cardIds.ToList();
        return context.Lots.AsNoTracking()
            .Include(l => l.Product)
            .Where(l => ids.Contains(l.Id) && l.Product.Category == ProductCategory.Single)
            .ToList()
            .Select(l => CollectionCardMapper.ToDto(l, l.Product, 0m))
            .ToList();
    }

    /// <summary>Whether the collection holds no lot of this card yet (by game + card id, regardless of
    /// finish) — i.e. scanning it would add a card you don't already own. Drives the scan page's
    /// "new card" gold-star badge. Each call opens its own context, so it's safe to call concurrently
    /// during a batch match (unlike the game services' shared read context).</summary>
    public bool IsNewCard(CardGame game, string gameCardId)
    {
        if (string.IsNullOrEmpty(gameCardId)) return false;
        using var context = _dbFactory.CreateDbContext();
        return !context.Lots.AsNoTracking()
            .Any(l => l.Product.Game == game && l.Product.GameCardId == gameCardId);
    }

    /// <summary>Of the given catalog ids, the subset the collection already owns at least one lot of
    /// (by game + card id, regardless of finish/condition). Bulk companion to <see cref="IsNewCard"/> —
    /// one query for a whole list rather than a probe per card.</summary>
    public HashSet<string> GetOwnedGameCardIds(CardGame game, IEnumerable<string> gameCardIds)
    {
        var ids = gameCardIds.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        if (ids.Count == 0)
            return [];
        using var context = _dbFactory.CreateDbContext();
        return context.Lots.AsNoTracking()
            .Where(l => l.Product.Game == game && l.Product.GameCardId != null && ids.Contains(l.Product.GameCardId))
            .Select(l => l.Product.GameCardId!)
            .Distinct()
            .ToHashSet();
    }

    /// <summary>Throws <see cref="LocationGameMismatchException"/> when <paramref name="containerId"/> is a deck
    /// box locked to a game other than <paramref name="game"/> — lets a multi-step write check every target
    /// before it changes anything.</summary>
    public void ValidateLocationGame(int containerId, CardGame game)
    {
        using var context = _dbFactory.CreateDbContext();
        LocationGameGuard.ValidateIncoming(context, containerId, [game]);
    }

    /// <summary>Moves lots into <paramref name="containerId"/>. <paramref name="section"/> is the lane (or a deck
    /// box's section) the user chose: in a multi-lane location an unknown lane, or one of another game, is an
    /// error; null picks each copy's lane automatically (see <see cref="LanePlacer"/>).</summary>
    public void MoveCardsToContainer(IEnumerable<int> cardIds, int containerId, string? section = null)
    {
        using var context = _dbFactory.CreateDbContext();
        var ids = cardIds.ToList();
        var lots = context.Lots.Include(l => l.Product)
            .Where(l => ids.Contains(l.Id) && l.Product.Category == ProductCategory.Single).ToList();

        // Hard block: a game-locked location (or lane) rejects cards from other games. Every lane is resolved
        // before anything changes.
        var lanes = new LanePlacer(context);
        lanes.ValidateGames(containerId, lots.Select(l => l.Product.Game));
        var sections = lots.ToDictionary(l => l.Id, l => lanes.SectionFor(containerId, l.Product.Game, section));

        foreach (var lot in lots)
        {
            DeckOrigin.BeforeMove(context, lot, containerId);
            lot.LocationId = containerId;
            lot.Page = null;
            lot.Slot = null;
            lot.Section = sections[lot.Id];

            context.Movements.Add(new InventoryMovement
            {
                ProductId = lot.ProductId,
                LotId = lot.Id,
                Type = MovementType.Move,
                Quantity = 1,
                Note = section,
            });
        }
        context.SaveChanges();
    }

    /// <summary>Moves a set of (lot, quantity) picks into <paramref name="containerId"/> in one save —
    /// the decklist check's "move to deck box". A pick taking the whole lot moves the lot; a partial pick
    /// splits the copies off into a new lot at the destination, leaving the remainder in place (the
    /// split rules of <c>CardService.MoveQuantityToContainer</c>). Picks whose lot is already in the
    /// target, or no longer exists, are skipped. The deck-box game guard runs over every pick before any
    /// write, so a mismatch moves nothing. Returns the number of copies moved.</summary>
    public int MoveQuantitiesToContainer(IReadOnlyList<(int LotId, int Quantity)> picks, int containerId)
    {
        using var context = _dbFactory.CreateDbContext();
        var ids = picks.Select(p => p.LotId).Distinct().ToList();
        var lots = context.Lots.Include(l => l.Product)
            .Where(l => ids.Contains(l.Id) && l.Product.Category == ProductCategory.Single)
            .ToDictionary(l => l.Id);

        var lanes = new LanePlacer(context);
        lanes.ValidateGames(containerId, lots.Values.Select(l => l.Product.Game));

        var moved = 0;
        var movements = new List<(InventoryLot Lot, int Quantity)>();
        // Merge duplicate lot ids so a lot can't be over-taken by two picks.
        foreach (var (lotId, quantity) in picks.GroupBy(p => p.LotId).Select(g => (g.Key, g.Sum(p => p.Quantity))))
        {
            if (quantity < 1 || !lots.TryGetValue(lotId, out var lot) || lot.LocationId == containerId)
                continue;

            if (quantity >= lot.Quantity)
            {
                DeckOrigin.BeforeMove(context, lot, containerId);
                lot.LocationId = containerId;
                lot.Page = null;
                lot.Slot = null;
                lot.Section = lanes.SectionFor(containerId, lot.Product.Game, null);
                movements.Add((lot, lot.Quantity));
                moved += lot.Quantity;
                continue;
            }

            lot.Quantity -= quantity;
            var split = new InventoryLot
            {
                ProductId = lot.ProductId,
                Quantity = quantity,
                UnitCost = lot.UnitCost,
                AcquisitionDate = lot.AcquisitionDate,
                Source = lot.Source,
                Condition = lot.Condition,
                Language = lot.Language,
                LocationId = containerId,
                Section = lanes.SectionFor(containerId, lot.Product.Game, null),
            };
            DeckOrigin.ForSplit(context, lot, split, containerId);
            context.Lots.Add(split);
            movements.Add((split, quantity));
            moved += quantity;
        }
        context.SaveChanges();

        // Split lots only get their ids on save, so the movement rows are written afterwards.
        foreach (var (lot, quantity) in movements)
        {
            context.Movements.Add(new InventoryMovement
            {
                ProductId = lot.ProductId,
                LotId = lot.Id,
                Type = MovementType.Move,
                Quantity = quantity,
            });
        }
        context.SaveChanges();
        return moved;
    }

    public void BulkUpdateField(IEnumerable<int> cardIds, Action<CollectionCard> update)
    {
        using var context = _dbFactory.CreateDbContext();
        var ids = cardIds.ToList();
        var lots = context.Lots.Include(l => l.Product)
            .Where(l => ids.Contains(l.Id) && l.Product.Category == ProductCategory.Single)
            .ToList();
        var productCache = new Dictionary<(CardGame Game, string GameCardId, bool Foil, string? FoilType), Product>();

        foreach (var lot in lots)
        {
            var dto = CollectionCardMapper.ToDto(lot, lot.Product, 0m);
            update(dto);
            ApplyIdentityAndCopyAttrs(context, lot, dto, productCache);
        }

        context.SaveChanges();
    }

    public void SetCondition(IEnumerable<int> cardIds, string condition)
        => BulkUpdateField(cardIds, c => c.Condition = condition);

    public void SetFoil(IEnumerable<int> cardIds, bool isFoil)
        => BulkUpdateField(cardIds, c => c.IsFoil = isFoil);

    public void UpdateCollectionCard(CollectionCard card)
    {
        using var context = _dbFactory.CreateDbContext();
        var lot = context.Lots.Include(l => l.Product)
            .FirstOrDefault(l => l.Id == card.Id && l.Product.Category == ProductCategory.Single);
        if (lot is null)
            return;

        ApplyIdentityAndCopyAttrs(context, lot, card);
        context.SaveChanges();
    }

    /// <summary>Imports parsed collection cards as new lots (find-or-create product per card).
    /// Ports <c>CardService.ImportCollectionCards</c> for the web write path. <paramref name="skipDuplicates"/>
    /// skips a card when a lot with the same product identity + condition already exists.</summary>
    public int ImportCollectionCards(IEnumerable<CollectionCard> cards, bool skipDuplicates) =>
        ImportCollectionCardLots(cards, skipDuplicates).Count;

    /// <summary><see cref="ImportCollectionCards"/>, returning the created lot ids (in input order, skipped
    /// duplicates omitted) so the caller can apply tag rules to them.</summary>
    /// <summary>For each unsaved scanned card of <paramref name="game"/>, the lane it would get in
    /// <paramref name="containerId"/> without a choice (lane rules first) — or null for every card when the location
    /// has no lanes, or for a card no lane takes. Lets scan review show (and override) the lane before saving.</summary>
    public IReadOnlyList<string?> SuggestLanes(int containerId, CardGame game, IReadOnlyList<ScanTagRuleItem> items)
    {
        using var context = _dbFactory.CreateDbContext();
        var lanes = new LanePlacer(context);
        if (lanes.Load(containerId) is not { HasLanes: true })
            return items.Select(_ => (string?)null).ToList();
        var games = _gameServices ?? new Dictionary<CardGame, ICardGameService>();
        var cards = TagRules.ScanRuleCards.Build(game, items, games);
        var rules = LaneRules.Prepare(cards, _gameServices);
        return cards.Select((c, i) =>
        {
            try
            {
                return lanes.SectionFor(containerId, c.Game, null, LaneChoice.Lenient, rules[i]);
            }
            catch (LocationRuleException)
            {
                return null;
            }
        }).ToList();
    }

    public IReadOnlyList<int> ImportCollectionCardLots(IEnumerable<CollectionCard> cards, bool skipDuplicates)
    {
        using var context = _dbFactory.CreateDbContext();
        var cardList = cards as ICollection<CollectionCard> ?? cards.ToList();

        // Hard block: reject an import that would place a card into a game-locked deck box of another
        // game. Imported cards can target different locations, so validate each target's games.
        var lanes = new LanePlacer(context);
        foreach (var group in cardList.Where(c => c.ContainerId != null).GroupBy(c => c.ContainerId))
            lanes.ValidateGames(group.Key, group.Select(c => c.Game));

        var productCache = new Dictionary<(CardGame Game, string GameCardId, bool Foil, string? FoilType), Product>();
        var lots = new List<InventoryLot>(cardList.Count);
        var ordered = cardList as IReadOnlyList<CollectionCard> ?? cardList.ToList();
        var rules = LaneRules.Prepare(ordered, _gameServices);
        var certs = new HashSet<(GradingCompany?, string)>();

        for (var i = 0; i < ordered.Count; i++)
        {
            var card = ordered[i];
            var cardFoilType = card.IsFoil ? card.FoilType : null;
            if (card.IsSlab())
            {
                // One certificate is one slab: a second is always a duplicate, also within the file.
                if (card.CertNumber is not null
                    && (!certs.Add((card.GradingCompany, card.CertNumber)) || Slabs.SlabService.CertHeld(context, card)))
                    continue;
            }
            else if (skipDuplicates)
            {
                var cardLanguage = CardLanguages.ToStored(card.Language);
                var exists = context.Lots.Any(l => l.GradingCompany == null
                    && l.Product.Game == card.Game
                    && l.Product.GameCardId == card.GameCardId
                    && l.Product.Foil == card.IsFoil
                    && l.Product.FoilType == cardFoilType
                    && l.Condition == card.Condition
                    && l.Language == cardLanguage);
                if (exists)
                    continue;
            }

            var product = FindOrCreateProduct(context, productCache, card.Game, card.GameCardId, card.IsFoil,
                cardFoilType, card.Name, card.SetCode, card.SetName, card.Number, card.Rarity, card.ImageUri,
                card.Color, card.CardType);

            var lot = new InventoryLot
            {
                Product = product,
                Condition = card.Condition,
                Language = CardLanguages.ToStored(card.Language),
                Note = card.Note,
                Quantity = card.IsSlab() ? 1 : Math.Max(1, card.Quantity),
                UnitCost = card.PurchasePrice,
                AcquisitionDate = card.DateAdded,
                LocationId = card.ContainerId,
                Page = card.Page,
                Slot = card.Slot,
                // A file's section that names a lane of the target files the copy there; anything else in a
                // multi-lane location gets its lane automatically (lane rules first).
                Section = lanes.SectionFor(card.ContainerId, card.Game, card.Section, LaneChoice.Lenient, rules[i]),
            };
            lot.CopySlabFrom(card);
            context.Lots.Add(lot);
            lots.Add(lot);
        }

        context.SaveChanges();
        return lots.Select(l => l.Id).ToList();
    }

    /// <summary>Imports confirmed scans as new lots and returns the created lot id per input card
    /// (parallel to <paramref name="cards"/>). Unlike <see cref="ImportCollectionCards"/> this never
    /// skips duplicates (a scanned card is a real physical copy) and surfaces the ids so the caller
    /// can attach per-copy tags after the lots exist.</summary>
    public IReadOnlyList<int> AddScannedLots(IReadOnlyList<CollectionCard> cards)
    {
        using var context = _dbFactory.CreateDbContext();

        // Hard block: scanning into a game-locked deck box rejects cards from other games. All scanned
        // cards target the same location, so validate the batch's games up front.
        var lanes = new LanePlacer(context);
        lanes.ValidateGames(cards.Select(c => c.ContainerId).FirstOrDefault(id => id != null),
            cards.Select(c => c.Game));
        // Each card's lane: the one chosen for it (a scan's section is a deliberate choice), else automatic —
        // the first lane whose rule matches the card.
        var rules = LaneRules.Prepare(cards, _gameServices);
        var sections = cards.Select((c, i) => lanes.SectionFor(c.ContainerId, c.Game, c.Section, ruleMatches: rules[i])).ToList();

        var productCache = new Dictionary<(CardGame Game, string GameCardId, bool Foil, string? FoilType), Product>();
        var lots = new List<InventoryLot>(cards.Count);

        for (var i = 0; i < cards.Count; i++)
        {
            var lot = BuildLot(context, productCache, cards[i]);
            lot.Section = sections[i];
            context.Lots.Add(lot);
            lots.Add(lot);
        }

        context.SaveChanges();
        return lots.Select(l => l.Id).ToList();
    }

    /// <summary>Constructs a new (untracked) <see cref="InventoryLot"/> for a scanned card, resolving
    /// or creating its <see cref="Product"/>. Shared by the scan-commit and audit-commit paths.</summary>
    private static InventoryLot BuildLot(
        OmniCardDbContext context,
        Dictionary<(CardGame Game, string GameCardId, bool Foil, string? FoilType), Product> productCache,
        CollectionCard card)
    {
        var product = FindOrCreateProduct(context, productCache, card.Game, card.GameCardId, card.IsFoil,
            card.IsFoil ? card.FoilType : null, card.Name, card.SetCode, card.SetName, card.Number, card.Rarity,
            card.ImageUri, card.Color, card.CardType);

        var lot = new InventoryLot
        {
            Product = product,
            Condition = card.Condition,
            Language = CardLanguages.ToStored(card.Language),
            Note = card.Note,
            Quantity = Math.Max(1, card.Quantity),
            UnitCost = card.PurchasePrice,
            AcquisitionDate = card.DateAdded,
            LocationId = card.ContainerId,
        };
        if (card.IsSlab())
        {
            lot.CopySlabFrom(card);
            lot.SlabMetadataJson = card.SlabMetadataJson;
            lot.Quantity = 1;
        }
        return lot;
    }

    /// <summary>Identity key for audit matching: a card's game id (foil-agnostic — foil and non-foil
    /// printings of the same card share a <c>GameCardId</c> and should reconcile together), falling
    /// back to set code + collector number when no game id is present. Shared with the controller so
    /// scanned items and stored lots key identically.</summary>
    public static string AuditIdentityKey(string? gameCardId, string? setCode, string? collectorNumber)
    {
        var id = gameCardId?.Trim();
        if (!string.IsNullOrEmpty(id)) return "id:" + id.ToLowerInvariant();
        return "sc:" + (setCode ?? "").Trim().ToLowerInvariant() + "|" + (collectorNumber ?? "").Trim().ToLowerInvariant();
    }

    /// <summary>One card line in an audit outcome bucket.</summary>
    public sealed record AuditLine(string Name, string SetCode, string CollectorNumber, string? Condition, bool IsFoil, int Quantity);

    /// <summary>Result of reconciling a location against a confirmed scan. <see cref="AddedLots"/>
    /// pairs each newly-created lot's id with its identity key so the caller can attach tags.</summary>
    public sealed record AuditReconcileResult(
        IReadOnlyList<AuditLine> Matched,
        IReadOnlyList<AuditLine> NotFound,
        IReadOnlyList<AuditLine> Added,
        int UpdatedCount,
        IReadOnlyList<(string IdentityKey, int LotId)> AddedLots,
        int ShrinkageRecords = 0,
        decimal ShrinkageCost = 0m);

    /// <summary>Records the copies an audit didn't find as shrinkage (<see cref="WriteOffReasons.Shrinkage"/>: one
    /// write-off per lot, happening now, at the location's site) instead of only removing them. Missing copies go
    /// whether or not they were free: the audit is the source of truth, and they aren't there to sell.
    /// <see cref="Market"/> gives a lot's market price then (read before it is removed).</summary>
    public sealed record AuditMissingAs(WriteOffReason Reason, string? Note, InventoryActor Who, Func<InventoryLot, decimal?>? Market = null);

    /// <summary>Makes the confirmed scan the source of truth for a location: cards present in both are
    /// <b>matched</b> (their stored lots are kept, but condition/foil is overwritten from the scan);
    /// cards scanned but not previously present are <b>added</b> as new lots; cards expected at the
    /// location but not scanned are <b>not found</b> and their lots are deleted. Quantities are
    /// reconciled per identity. Only single-card lots participate (sealed product is untouched). With
    /// <paramref name="missingAs"/> the copies not found are recorded as shrinkage, not just removed.</summary>
    public AuditReconcileResult ReconcileLocationAudit(int containerId, IReadOnlyList<CollectionCard> scanned,
        string? lane = null, AuditMissingAs? missingAs = null)
    {
        if (missingAs is not null && !WriteOffReasons.IsShrinkage(missingAs.Reason))
            throw new ArgumentException("Missing copies can only be recorded as stolen, lost or damaged.", nameof(missingAs));
        using var context = _dbFactory.CreateDbContext();
        var now = DateTime.UtcNow;
        var shrinkageSite = missingAs is null ? Site.DefaultSiteId : InventoryActions.SiteOf(context, containerId);
        var writeOffs = new List<InventoryWriteOff>();
        // Records the copies of a lot the audit didn't find, before the lot changes (its condition may be overwritten).
        void Missing(InventoryLot lot, int quantity)
        {
            if (missingAs is null || quantity <= 0) return;
            writeOffs.Add(InventoryWriteOffService.NewRecord(context, lot, quantity, missingAs.Reason, missingAs.Market?.Invoke(lot),
                null, null, missingAs.Note, shrinkageSite, now, now, missingAs.Who));
        }

        // Same hard block as scanning: a game-locked location (or lane) rejects cards from other games.
        var lanes = new LanePlacer(context);
        lanes.ValidateGames(containerId, scanned.Select(c => c.Game));

        var expectedLots = context.Lots
            .Include(l => l.Product)
            .Where(l => l.LocationId == containerId && l.Product.Category == ProductCategory.Single
                // Scanning raw cards says nothing about slabs (a holder is checked by its certificate): leave them be.
                && l.GradingCompany == null)
            .ToList();

        // A per-lane audit only reconciles that lane's copies (a copy without a valid lane counts as the first
        // lane's), and the copies it finds go into it.
        StorageLane? auditLane = null;
        if (!string.IsNullOrWhiteSpace(lane) && lanes.Load(containerId) is { HasLanes: true } target)
        {
            auditLane = target.FindLane(lane)
                ?? throw new LaneNotFoundException($"\"{target.Name}\" has no lane named \"{lane.Trim()}\".");
            foreach (var game in scanned.Select(c => c.Game).Distinct())
                if (!auditLane.Accepts(game))
                    throw new LocationGameMismatchException(LanePlacer.LaneLabel(target, auditLane), auditLane.Game!.Value, game);
            expectedLots = expectedLots.Where(l => (target.FindLane(l.Section) ?? target.Lanes[0]).Id == auditLane.Id).ToList();
        }

        var expectedByKey = new Dictionary<string, List<InventoryLot>>();
        foreach (var lot in expectedLots)
        {
            var key = AuditIdentityKey(lot.Product.GameCardId, lot.Product.SetCode, lot.Product.CollectorNumber);
            if (!expectedByKey.TryGetValue(key, out var list)) expectedByKey[key] = list = new List<InventoryLot>();
            list.Add(lot);
        }

        // Keep the individual scanned items per identity (not just a total): added copies are
        // materialized as separate lots — one per scanned item, preserving its own condition/foil/
        // price/note — exactly like the normal scan commit (AddScannedLots). Collapsing them into a
        // single quantity>1 lot would undercount the location, since a lot counts as one card
        // regardless of quantity (StorageContainerService.GetCardCount).
        var scannedByKey = new Dictionary<string, List<CollectionCard>>();
        foreach (var card in scanned)
        {
            var key = AuditIdentityKey(card.GameCardId, card.SetCode, card.Number);
            if (!scannedByKey.TryGetValue(key, out var list)) scannedByKey[key] = list = new List<CollectionCard>();
            list.Add(card);
        }

        var cache = new Dictionary<(CardGame Game, string GameCardId, bool Foil, string? FoilType), Product>();
        var matched = new List<AuditLine>();
        var added = new List<AuditLine>();
        var notFound = new List<AuditLine>();
        var addedLots = new List<(string Key, InventoryLot Lot)>();
        var updated = 0;

        foreach (var (key, items) in scannedByKey)
        {
            expectedByKey.TryGetValue(key, out var expLots);
            expLots ??= new List<InventoryLot>();

            var rep = items[0];
            var expectedCount = expLots.Sum(l => Math.Max(1, l.Quantity));
            var scannedCount = items.Sum(c => Math.Max(1, c.Quantity));
            var matchedCount = Math.Min(expectedCount, scannedCount);

            // Delete/trim the expected copies beyond what was scanned ("not found").
            var toRemove = expectedCount - matchedCount;
            foreach (var lot in expLots.OrderBy(l => Math.Max(1, l.Quantity)))
            {
                if (toRemove <= 0) break;
                var q = Math.Max(1, lot.Quantity);
                Missing(lot, Math.Min(q, toRemove));
                if (q <= toRemove) { context.Lots.Remove(lot); lot.Quantity = 0; toRemove -= q; }
                else { lot.Quantity = q - toRemove; toRemove = 0; }
            }

            // Overwrite condition/foil on the surviving (matched) lots from the scan.
            foreach (var lot in expLots.Where(l => l.Quantity > 0))
                if (OverwriteFromScan(context, cache, lot, rep)) updated++;

            if (matchedCount > 0) matched.Add(Line(rep, matchedCount));
            var notFoundCount = expectedCount - matchedCount;
            if (notFoundCount > 0) notFound.Add(LineFromLot(expLots[0], notFoundCount));

            // The first `expectedCount` scanned copies are considered matched to the kept lots; the
            // remainder are genuinely new. Walk the scanned items copy-by-copy, adding one lot per
            // item (splitting an item only if the matched/added boundary falls inside it).
            var surplus = scannedCount - expectedCount;
            if (surplus > 0)
            {
                var skip = expectedCount; // copies already represented by the kept expected lots
                var addedForKey = 0;
                foreach (var item in items)
                {
                    var q = Math.Max(1, item.Quantity);
                    if (skip >= q) { skip -= q; continue; } // this whole item matched an existing copy
                    var addQ = q - skip;
                    skip = 0;
                    var lot = BuildLot(context, cache, item);
                    lot.Quantity = addQ;
                    lot.Section = lanes.SectionFor(containerId, item.Game, item.Section ?? auditLane?.Name);
                    context.Lots.Add(lot);
                    addedLots.Add((key, lot));
                    addedForKey += addQ;
                }
                if (addedForKey > 0) added.Add(Line(rep, addedForKey));
            }
        }

        // Expected identities the scan never saw → delete every copy ("not found").
        foreach (var (key, expLots) in expectedByKey)
        {
            if (scannedByKey.ContainsKey(key)) continue;
            var cnt = expLots.Sum(l => Math.Max(1, l.Quantity));
            foreach (var lot in expLots)
            {
                Missing(lot, Math.Max(1, lot.Quantity));
                context.Lots.Remove(lot);
            }
            notFound.Add(LineFromLot(expLots[0], cnt));
        }

        using (var tx = writeOffs.Count > 0 ? context.Database.BeginTransaction() : null)
        {
            context.InventoryWriteOffs.AddRange(writeOffs);
            context.SaveChanges();
            if (tx is not null)
            {
                foreach (var writeOff in writeOffs) InventoryWriteOffService.Log(context, writeOff, missingAs!.Who, now);
                context.SaveChanges();
                tx.Commit();
            }
        }

        return new AuditReconcileResult(matched, notFound, added, updated,
            addedLots.Select(a => (a.Key, a.Lot.Id)).ToList(),
            writeOffs.Count, writeOffs.Sum(w => ShrinkageMath.Loss(w.Quantity, w.UnitCost)));

        static AuditLine Line(CollectionCard c, int qty) =>
            new(c.Name, c.SetCode ?? "", c.Number ?? "", c.Condition, c.IsFoil, qty);
        static AuditLine LineFromLot(InventoryLot l, int qty) =>
            new(l.Product.Name, l.Product.SetCode ?? "", l.Product.CollectorNumber ?? "", l.Condition, l.Product.Foil, qty);
    }

    /// <summary>Overwrites a matched lot's condition, language and foil from the scanned copy (the audit is the
    /// source of truth for those fields). Reassigns the lot to the correct foil-variant product when
    /// the foil state changed, preserving the product's identity fields. Returns whether anything
    /// changed. Purchase price, notes, tags and binder position on matched lots are left intact.</summary>
    private static bool OverwriteFromScan(
        OmniCardDbContext context,
        Dictionary<(CardGame Game, string GameCardId, bool Foil, string? FoilType), Product> cache,
        InventoryLot lot, CollectionCard scanned)
    {
        var changed = false;
        if ((lot.Condition ?? "") != (scanned.Condition ?? "")) { lot.Condition = scanned.Condition; changed = true; }
        var scannedLanguage = CardLanguages.ToStored(scanned.Language);
        if (lot.Language != scannedLanguage) { lot.Language = scannedLanguage; changed = true; }

        var foilType = scanned.IsFoil ? scanned.FoilType : null;
        var product = lot.Product;
        if (product.Foil != scanned.IsFoil || product.FoilType != foilType)
        {
            lot.Product = FindOrCreateProduct(context, cache, product.RequiredGame(), product.GameCardId ?? "", scanned.IsFoil, foilType,
                product.Name, product.SetCode, product.SetName, product.CollectorNumber, product.Rarity,
                product.ImageUri, product.Color, product.CardType);
            changed = true;
        }
        return changed;
    }

    /// <summary>Sets the owned copy count on a lot. Kept separate from
    /// <see cref="UpdateCollectionCard"/> (which mirrors the binder editor's identity/attribute copy
    /// and does not touch quantity, since binder pockets hold single copies).</summary>
    public void SetQuantity(int lotId, int quantity)
    {
        using var context = _dbFactory.CreateDbContext();
        var lot = context.Lots.FirstOrDefault(l => l.Id == lotId && l.Product.Category == ProductCategory.Single);
        if (lot is null)
            return;
        lot.Quantity = lot.IsSlab() ? 1 : Math.Max(1, quantity);
        context.SaveChanges();
    }

    /// <summary>Bulk form of <see cref="SetQuantity(int,int)"/>: sets the copy count on every listed
    /// lot in one pass. Quantity isn't part of <see cref="BulkUpdateField"/> (that path copies
    /// identity/attributes, not quantity), so bulk edits route quantity through here. A slab stays one copy.</summary>
    public void SetQuantity(IEnumerable<int> cardIds, int quantity)
    {
        using var context = _dbFactory.CreateDbContext();
        var ids = cardIds.ToList();
        var lots = context.Lots
            .Where(l => ids.Contains(l.Id) && l.Product.Category == ProductCategory.Single)
            .ToList();
        foreach (var lot in lots)
            lot.Quantity = lot.IsSlab() ? 1 : Math.Max(1, quantity);
        context.SaveChanges();
    }

    public void DeleteCollectionCard(int id)
    {
        using var context = _dbFactory.CreateDbContext();
        var lot = context.Lots.FirstOrDefault(l => l.Id == id && l.Product.Category == ProductCategory.Single);
        if (lot is null)
            return;

        context.EbayListings.RemoveRange(context.EbayListings.Where(l => l.LotId == id));
        context.FlagResolutions.RemoveRange(context.FlagResolutions.Where(f => f.LotId == id));
        context.Lots.Remove(lot);
        context.SaveChanges();

        if (lot.ScanImagePath is not null)
        {
            var fullPath = Path.Combine(_dataPathService.DataDirectory, lot.ScanImagePath);
            if (File.Exists(fullPath))
                File.Delete(fullPath);
        }
    }

    /// <summary>Places a card chosen from the catalog straight into a binder slot, swapping out any
    /// existing occupant (displaced to the Unplaced pool). Mirrors
    /// <c>CardService.AddMissingCardToSlot</c>. <paramref name="language"/> is the copy's printed language
    /// (null/unknown ⇒ English). Returns the new lot's id.</summary>
    public int AddMissingCardToSlot(CardMatch match, CardGame game, string condition, bool isFoil, string? foilType, decimal? purchasePrice, int containerId, int page, int slot,
        string? language = null)
    {
        using var context = _dbFactory.CreateDbContext();

        var product = FindOrCreateProduct(context, game, match.GameSpecificId, isFoil, foilType,
            match.Name, match.SetCode, match.SetName, match.CollectorNumber, match.Rarity, match.ImageUri,
            CardAttributeExtractor.ExtractColor(match, game), CardAttributeExtractor.ExtractCardType(match, game));

        var occupant = context.Lots.FirstOrDefault(l =>
            l.LocationId == containerId && l.Page == page && l.Slot == slot);
        if (occupant is not null)
        {
            occupant.Page = null;
            occupant.Slot = null;
        }

        var lot = new InventoryLot
        {
            Product = product,
            Condition = condition,
            Language = CardLanguages.ToStored(language),
            UnitCost = purchasePrice,
            LocationId = containerId,
            Page = page,
            Slot = slot,
        };
        context.Lots.Add(lot);
        context.SaveChanges();

        context.Movements.Add(new InventoryMovement
        {
            ProductId = lot.ProductId,
            LotId = lot.Id,
            Type = MovementType.Acquire,
            Quantity = 1,
            UnitValue = purchasePrice,
        });
        context.SaveChanges();
        return lot.Id;
    }

    /// <summary>Adds a new single copy of <paramref name="sourceLotId"/>'s card — the same printing and
    /// finish (its Product), condition, language and cost — to the binder pocket at
    /// (<paramref name="containerId"/>, <paramref name="page"/>, <paramref name="slot"/>), displacing any
    /// occupant to the Unplaced pool like <see cref="AddMissingCardToSlot"/>. Drives the binder editor's
    /// copy/paste (Ctrl+C on a pocket, Ctrl+V on another). Returns the new lot's id.</summary>
    public int PasteCopyToSlot(int sourceLotId, int containerId, int page, int slot)
    {
        using var context = _dbFactory.CreateDbContext();
        var source = context.Lots.AsNoTracking().Include(l => l.Product)
            .FirstOrDefault(l => l.Id == sourceLotId && l.Product.Category == ProductCategory.Single)
            ?? throw new InvalidOperationException("The copied card is no longer in your collection.");

        LocationGameGuard.ValidateIncoming(context, containerId, [source.Product.Game]);

        var occupant = context.Lots.FirstOrDefault(l =>
            l.LocationId == containerId && l.Page == page && l.Slot == slot);
        if (occupant is not null)
        {
            occupant.Page = null;
            occupant.Slot = null;
        }

        var lot = new InventoryLot
        {
            ProductId = source.ProductId,
            Quantity = 1,
            Condition = source.Condition,
            Language = source.Language,
            UnitCost = source.UnitCost,
            LocationId = containerId,
            Page = page,
            Slot = slot,
        };
        context.Lots.Add(lot);
        context.SaveChanges();

        context.Movements.Add(new InventoryMovement
        {
            ProductId = lot.ProductId,
            LotId = lot.Id,
            Type = MovementType.Acquire,
            Quantity = 1,
            UnitValue = lot.UnitCost,
        });
        context.SaveChanges();
        return lot.Id;
    }

    /// <summary>The pocket of the binder's furthest-placed card (highest page, then highest slot), or
    /// null when no card is placed — the binder editor's "Last" button turns to it.</summary>
    public (int Page, int Slot)? LastPlacedPocket(int containerId)
    {
        using var context = _dbFactory.CreateDbContext();
        var last = context.Lots.AsNoTracking()
            .Where(l => l.LocationId == containerId && l.Page != null && l.Slot != null
                && l.Product.Category == ProductCategory.Single)
            .OrderByDescending(l => l.Page).ThenByDescending(l => l.Slot)
            .Select(l => new { Page = l.Page!.Value, Slot = l.Slot!.Value })
            .FirstOrDefault();
        return last is null ? null : (last.Page, last.Slot);
    }

    /// <summary>Moves one owned copy of <paramref name="lotId"/> into the binder pocket at
    /// (<paramref name="containerId"/>, <paramref name="page"/>, <paramref name="slot"/>). A single copy
    /// is split off a multi-copy lot so the remainder stays where it was; any card already in that pocket
    /// is displaced back to the Unplaced pool. Drives the binder editor's "Add card ▸ from your
    /// collection" flow (relocating a card from another location straight into a pocket). Mirrors the
    /// displace-then-place rules of <see cref="AddMissingCardToSlot"/> and the split rules of
    /// <c>CardService.MoveQuantityToContainer</c>.</summary>
    public void PlaceOwnedCardInSlot(int lotId, int containerId, int page, int slot)
    {
        using var context = _dbFactory.CreateDbContext();
        var lot = context.Lots.Include(l => l.Product)
            .FirstOrDefault(l => l.Id == lotId && l.Product.Category == ProductCategory.Single)
            ?? throw new InvalidOperationException($"Card {lotId} was not found in your collection.");

        // Hard block: a game-locked deck box rejects cards from other games (shared with the desktop path).
        LocationGameGuard.ValidateIncoming(context, containerId, [lot.Product.Game]);

        // Displace any current occupant of the target pocket back to the Unplaced pool.
        var occupant = context.Lots.FirstOrDefault(l =>
            l.LocationId == containerId && l.Page == page && l.Slot == slot && l.Id != lotId);
        if (occupant is not null)
        {
            occupant.Page = null;
            occupant.Slot = null;
        }

        if (lot.Quantity <= 1)
        {
            // Whole-lot move into the pocket.
            DeckOrigin.BeforeMove(context, lot, containerId);
            lot.LocationId = containerId;
            lot.Page = page;
            lot.Slot = slot;
            lot.Section = null;
            context.SaveChanges();
            context.Movements.Add(new InventoryMovement
            {
                ProductId = lot.ProductId,
                LotId = lot.Id,
                Type = MovementType.Move,
                Quantity = 1,
            });
            context.SaveChanges();
            return;
        }

        // Split one copy off the stack into a new single-copy lot placed in the pocket.
        lot.Quantity -= 1;
        var placed = new InventoryLot
        {
            ProductId = lot.ProductId,
            Quantity = 1,
            UnitCost = lot.UnitCost,
            AcquisitionDate = lot.AcquisitionDate,
            Source = lot.Source,
            Condition = lot.Condition,
            Language = lot.Language,
            LocationId = containerId,
            Page = page,
            Slot = slot,
        };
        DeckOrigin.ForSplit(context, lot, placed, containerId);
        context.Lots.Add(placed);
        context.SaveChanges();

        context.Movements.Add(new InventoryMovement
        {
            ProductId = placed.ProductId,
            LotId = placed.Id,
            Type = MovementType.Move,
            Quantity = 1,
        });
        context.SaveChanges();
    }

    /// <summary>Splits <paramref name="quantity"/> copies off a stacked lot (Quantity &gt; 1) into a new
    /// loose sibling lot in the same container (no page/slot — it lands in the binder's Unplaced pool, so
    /// the user can then place each copy in its own pocket). Returns the new lot id, or 0 if the lot
    /// wasn't found. Throws if the lot is currently listed for sale (unlist first, since a listing's
    /// quantity is tied to the lot) or the split quantity isn't between 1 and Quantity-1.</summary>
    public int SplitStack(int lotId, int quantity)
    {
        if (quantity < 1)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Split quantity must be at least 1.");

        using var context = _dbFactory.CreateDbContext();
        if (LoadSplittableLot(context, lotId) is not { } lot)
            return 0;
        if (quantity >= lot.Quantity)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Split quantity must be fewer than the stack's total.");

        lot.Quantity -= quantity;
        var split = NewSplitLot(lot, quantity);
        context.Lots.Add(split);
        context.SaveChanges();

        context.Movements.Add(SplitMovement(split));
        context.SaveChanges();
        return split.Id;
    }

    /// <summary>Splits a stacked lot into single copies: the original keeps one copy and each other copy
    /// becomes its own loose lot (Quantity 1) in the same container — a stack of 4 becomes the original
    /// plus 3 new lots. Returns the new lot ids (empty if the lot already holds a single copy), or null if
    /// the lot wasn't found. Throws <see cref="InvalidOperationException"/> if the lot is listed for sale.</summary>
    public IReadOnlyList<int>? SplitStackIntoSingles(int lotId)
    {
        using var context = _dbFactory.CreateDbContext();
        if (LoadSplittableLot(context, lotId) is not { } lot)
            return null;
        if (lot.Quantity <= 1)
            return [];

        var singles = Enumerable.Range(0, lot.Quantity - 1).Select(_ => NewSplitLot(lot, 1)).ToList();
        lot.Quantity = 1;
        context.Lots.AddRange(singles);
        context.SaveChanges();

        context.Movements.AddRange(singles.Select(SplitMovement));
        context.SaveChanges();
        return singles.Select(l => l.Id).ToList();
    }

    /// <summary>Loads a single-card lot for splitting; null if it doesn't exist. A listed lot's quantity
    /// is tied to its listing (and possibly an eBay multi-quantity listing), so splitting it would desync
    /// those — throws <see cref="InvalidOperationException"/> to require it be unlisted first.</summary>
    private static InventoryLot? LoadSplittableLot(OmniCardDbContext context, int lotId)
    {
        var lot = context.Lots.Include(l => l.Product)
            .FirstOrDefault(l => l.Id == lotId && l.Product.Category == ProductCategory.Single);
        if (lot is not null && context.Listings.Any(l => l.LotId == lotId
                && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked)))
            throw new InvalidOperationException("Unlist this card before splitting the stack.");
        return lot;
    }

    private static InventoryLot NewSplitLot(InventoryLot lot, int quantity) => new()
    {
        // Same location, so the new copies keep the stack's deck origin.
        OriginLocationId = lot.OriginLocationId,
        OriginPage = lot.OriginPage,
        OriginSlot = lot.OriginSlot,
        OriginSection = lot.OriginSection,
        ProductId = lot.ProductId,
        Quantity = quantity,
        UnitCost = lot.UnitCost,
        AcquisitionDate = lot.AcquisitionDate,
        Source = lot.Source,
        Condition = lot.Condition,
        Language = lot.Language,
        LocationId = lot.LocationId,
        Section = lot.Section,
        // Page/Slot left null → the new copies land loose in the same container (Unplaced pool).
    };

    private static InventoryMovement SplitMovement(InventoryLot split) => new()
    {
        ProductId = split.ProductId,
        LotId = split.Id,
        Type = MovementType.Move,
        Quantity = split.Quantity,
        Note = "Split from stack",
    };

    /// <summary>Relocates up to <paramref name="quantity"/> owned copies of <paramref name="lotId"/> into a
    /// location (no page/slot), splitting a larger stack so the remainder stays where it was. Returns the
    /// number of copies actually moved (0 if the lot no longer exists). Drives list-commit's "cards already
    /// in the collection are just moved to the chosen location" path — no new lot is created for these.</summary>
    public int MoveOwnedCopiesToContainer(int lotId, int quantity, int containerId)
    {
        using var context = _dbFactory.CreateDbContext();
        var lot = context.Lots.Include(l => l.Product)
            .FirstOrDefault(l => l.Id == lotId && l.Product.Category == ProductCategory.Single);
        if (lot is null)
            return 0;

        // Hard block: a game-locked location (or lane) rejects cards from other games.
        var section = new LanePlacer(context).SectionFor(containerId, lot.Product.Game, null);

        var move = Math.Clamp(quantity, 1, lot.Quantity);

        if (move >= lot.Quantity)
        {
            // Whole-lot relocation.
            DeckOrigin.BeforeMove(context, lot, containerId);
            lot.LocationId = containerId;
            lot.Page = null;
            lot.Slot = null;
            lot.Section = section;
            context.SaveChanges();
            context.Movements.Add(new InventoryMovement
            {
                ProductId = lot.ProductId,
                LotId = lot.Id,
                Type = MovementType.Move,
                Quantity = move,
            });
            context.SaveChanges();
            return move;
        }

        // Split the moved copies off the stack into a new lot at the destination; the remainder stays put.
        lot.Quantity -= move;
        var moved = new InventoryLot
        {
            ProductId = lot.ProductId,
            Quantity = move,
            UnitCost = lot.UnitCost,
            AcquisitionDate = lot.AcquisitionDate,
            Source = lot.Source,
            Condition = lot.Condition,
            Language = lot.Language,
            LocationId = containerId,
            Section = section,
        };
        DeckOrigin.ForSplit(context, lot, moved, containerId);
        context.Lots.Add(moved);
        context.SaveChanges();

        context.Movements.Add(new InventoryMovement
        {
            ProductId = moved.ProductId,
            LotId = moved.Id,
            Type = MovementType.Move,
            Quantity = move,
        });
        context.SaveChanges();
        return move;
    }

    // --- Ported find-or-create-Product + identity/copy helpers (canonical copy: CardService.cs) ---

    private static Product FindOrCreateProduct(
        OmniCardDbContext context,
        Dictionary<(CardGame Game, string GameCardId, bool Foil, string? FoilType), Product> cache,
        CardGame game, string gameCardId, bool foil, string? foilType,
        string name, string? setCode, string? setName, string? number, string? rarity,
        string? imageUri, string? color, string? cardType)
    {
        if (!foil) foilType = null;

        var key = (game, gameCardId, foil, foilType);
        if (cache.TryGetValue(key, out var cached))
            return cached;

        var product = context.Products.Local.FirstOrDefault(p =>
                p.Category == ProductCategory.Single && p.Game == game && p.GameCardId == gameCardId && p.Foil == foil && p.FoilType == foilType)
            ?? context.Products.FirstOrDefault(p =>
                p.Category == ProductCategory.Single && p.Game == game && p.GameCardId == gameCardId && p.Foil == foil && p.FoilType == foilType);

        if (product is null)
        {
            product = new Product
            {
                Game = game,
                Category = ProductCategory.Single,
                GameCardId = gameCardId,
                Foil = foil,
                FoilType = foilType,
                Name = name,
                SetCode = setCode,
                SetName = setName,
                CollectorNumber = number,
                Rarity = rarity,
                ImageUri = imageUri,
                Color = color,
                CardType = cardType,
            };
            context.Products.Add(product);
        }
        else
        {
            if (string.IsNullOrEmpty(product.Color) && !string.IsNullOrEmpty(color)) product.Color = color;
            if (string.IsNullOrEmpty(product.CardType) && !string.IsNullOrEmpty(cardType)) product.CardType = cardType;
            if (string.IsNullOrEmpty(product.ImageUri) && !string.IsNullOrEmpty(imageUri)) product.ImageUri = imageUri;
            if (string.IsNullOrEmpty(product.SetName) && !string.IsNullOrEmpty(setName)) product.SetName = setName;
            if (string.IsNullOrEmpty(product.Rarity) && !string.IsNullOrEmpty(rarity)) product.Rarity = rarity;
        }

        cache[key] = product;
        return product;
    }

    private static Product FindOrCreateProduct(
        OmniCardDbContext context,
        CardGame game, string gameCardId, bool foil, string? foilType,
        string name, string? setCode, string? setName, string? number, string? rarity,
        string? imageUri, string? color, string? cardType)
        => FindOrCreateProduct(context, [], game, gameCardId, foil, foilType, name, setCode, setName, number, rarity, imageUri, color, cardType);

    private static void ApplyIdentityAndCopyAttrs(OmniCardDbContext context, InventoryLot lot, CollectionCard card,
        Dictionary<(CardGame Game, string GameCardId, bool Foil, string? FoilType), Product>? productCache = null)
    {
        var product = lot.Product;
        var cardFoilType = card.IsFoil ? card.FoilType : null;
        var identityChanged =
            product.Game != card.Game ||
            (product.GameCardId ?? "") != card.GameCardId ||
            product.Foil != card.IsFoil ||
            product.FoilType != cardFoilType ||
            product.Name != card.Name ||
            (product.SetCode ?? "") != card.SetCode ||
            (product.SetName ?? "") != card.SetName ||
            (product.CollectorNumber ?? "") != card.Number ||
            (product.Rarity ?? "") != card.Rarity;

        if (identityChanged)
        {
            var target = FindOrCreateProduct(context, productCache ?? [], card.Game, card.GameCardId, card.IsFoil, cardFoilType,
                card.Name, card.SetCode, card.SetName, card.Number, card.Rarity, card.ImageUri, card.Color, card.CardType);
            lot.Product = target;
        }

        lot.Condition = card.Condition;

        lot.Language = CardLanguages.ToStored(card.Language);
        lot.Note = card.Note;
        lot.UnitCost = card.PurchasePrice;
        // A changed location or section goes through the lane rule (the copy keeps its lane when the target
        // has one of that name, else gets one automatically); an unchanged one is left as it is.
        var section = lot.LocationId == card.ContainerId && lot.Section == card.Section
            ? card.Section
            : new LanePlacer(context).SectionFor(card.ContainerId, lot.Product.Game, card.Section, LaneChoice.Lenient);
        DeckOrigin.BeforeMove(context, lot, card.ContainerId);
        lot.LocationId = card.ContainerId;
        lot.Page = card.Page;
        lot.Slot = card.Slot;
        lot.Section = section;
        lot.ScanImagePath = card.ScanImagePath;
        lot.IsMissing = card.IsMissing;
        lot.FlagReason = card.FlagReason;
    }
}
