using OmniCard.Data.Locations;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Views;
using OmniCard.Web.Api.Mapping;

namespace OmniCard.Web.Services;

/// <summary>
/// Folds boxes / display cases into one location whose lanes they become — for collections that faked a box's
/// lanes with one location per lane. One location survives (its id, and everything pointing at it, stay); every
/// other one's cards, sealed lots, deck copies' origins, listings, intakes, scan batches, saved views and settings
/// move to it, and it is deleted. Each lane of each source names the merged lane it becomes; rows naming the same
/// lane combine (their games must agree, their default sets join). One database transaction; settings files are
/// updated after it commits.
/// </summary>
public sealed class LocationMergeService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ISalesSettingsService salesSettings,
    IKioskSettingsService kioskSettings,
    IIntakeSettingsService intakeSettings,
    IBuyListSettingsService buyListSettings,
    IScanFolderSettingsService scanFolderSettings,
    ILogger<LocationMergeService> logger,
    OmniCard.Shared.CustomerHolds.ICustomerHoldSettingsService? holdSettings = null)
{
    /// <summary>A merge request that can't be carried out (→ 400).</summary>
    public sealed class LocationMergeException(string message) : InvalidOperationException(message);

    private sealed record NewLane(string Name, CardGame? Game, List<string> Sets, string? Rule, List<string> Sources);

    /// <summary>The checked request: who survives, which lane each old lane becomes.</summary>
    private sealed class Plan
    {
        public required StorageContainer Keep { get; init; }
        public required List<StorageContainer> Sources { get; init; }
        public required string Name { get; init; }
        public required List<NewLane> Lanes { get; init; }
        /// <summary>Per location: its lanes (rows, or the virtual lane) and the new lane index of each by lane id.</summary>
        public required Dictionary<int, (IReadOnlyList<StorageLane> Lanes, Dictionary<int, int> NewIndex)> Old { get; init; }

        public bool Multi => Lanes.Count >= 2;
        public IEnumerable<int> AllIds => Sources.Select(s => s.Id).Prepend(Keep.Id);

        /// <summary>The new lane index of a copy of <paramref name="locationId"/> filed under <paramref name="section"/>.</summary>
        public int IndexFor(int locationId, string? section)
        {
            var (lanes, index) = Old[locationId];
            if (lanes.Count < 2) return index[lanes[0].Id];
            var key = StorageLane.NameKey(section);
            var lane = lanes.FirstOrDefault(l => StorageLane.NameKey(l.Name) == key) ?? lanes[0];
            return index[lane.Id];
        }

        public CardGame? DerivedGame => Lanes.Select(l => l.Game).Distinct().ToList() is [var common] ? common : null;
    }

    /// <summary>What <see cref="Apply"/> would do; validates everything and changes nothing.</summary>
    public MergeLocationsPreviewDto Preview(MergeLocationsRequest req)
    {
        using var context = dbFactory.CreateDbContext();
        var plan = BuildPlan(context, req);
        var ids = plan.AllIds.ToList();
        var sourceIds = plan.Sources.Select(s => s.Id).ToList();

        var singles = LoadSingles(context, ids, track: false);
        var counts = new int[plan.Lanes.Count];
        foreach (var lot in singles)
        {
            var idx = plan.IndexFor(lot.LocationId!.Value, lot.Section);
            CheckGame(plan, idx, lot.Product.RequiredGame());
            counts[idx]++;
        }
        CheckNameFree(context, plan);
        CheckDepartments(context, plan);

        var sealedLots = context.Lots.Count(l => l.LocationId != null && sourceIds.Contains(l.LocationId.Value)
            && l.Product.Category != ProductCategory.Single);
        return new MergeLocationsPreviewDto
        {
            Name = plan.Name,
            Game = plan.DerivedGame is { } g ? DtoMapping.GameId(g) : null,
            Lanes = plan.Lanes.Select((l, i) => new MergePreviewLaneDto(l.Name, l.Game is { } lg ? DtoMapping.GameId(lg) : null,
                l.Game is null ? [] : l.Sets, counts[i], l.Sources)).ToList(),
            MovedCards = singles.Count(l => l.LocationId != plan.Keep.Id),
            MovedSealedLots = sealedLots,
            Removed = plan.Sources.Select(s => s.Name).ToList(),
            Repointed = Repoints(context, plan),
        };
    }

    /// <summary>Carries out the merge. Throws <see cref="LocationMergeException"/> for a bad request,
    /// <see cref="LocationRuleException"/> when a card's game doesn't fit its new lane and
    /// <see cref="LocationNameTakenException"/> when the merged name + game is taken in the site.</summary>
    public MergeLocationsPreviewDto Apply(MergeLocationsRequest req)
    {
        var preview = Preview(req);

        using var context = dbFactory.CreateDbContext();
        using var tx = context.Database.BeginTransaction();
        var plan = BuildPlan(context, req);
        var ids = plan.AllIds.ToList();
        var sourceIds = plan.Sources.Select(s => s.Id).ToList();
        var keep = plan.Keep;

        string? SectionAt(int idx) => plan.Multi ? plan.Lanes[idx].Name : null;

        // Cards: into the kept location, each in its new lane.
        foreach (var lot in LoadSingles(context, ids, track: true))
        {
            var idx = plan.IndexFor(lot.LocationId!.Value, lot.Section);
            CheckGame(plan, idx, lot.Product.RequiredGame());
            if (lot.LocationId != keep.Id)
            {
                DeckOrigin.BeforeMove(context, lot, keep.Id);
                lot.LocationId = keep.Id;
            }
            lot.Page = null;
            lot.Slot = null;
            lot.Section = SectionAt(idx);
        }

        // Sealed lots just change location (they don't use lanes).
        foreach (var lot in context.Lots.Where(l => l.LocationId != null && sourceIds.Contains(l.LocationId.Value)
                     && l.Product.Category != ProductCategory.Single))
            lot.LocationId = keep.Id;

        // Deck copies that came from any of these locations go back to the merged one, into the right lane.
        foreach (var lot in context.Lots.Where(l => l.OriginLocationId != null && ids.Contains(l.OriginLocationId.Value)))
        {
            var idx = plan.IndexFor(lot.OriginLocationId!.Value, lot.OriginSection);
            lot.OriginLocationId = keep.Id;
            lot.OriginSection = SectionAt(idx);
        }

        // Sold copies that would be returned to one of these locations go back to the merged one, into the right lane.
        foreach (var line in context.OrderLines.Where(l => l.LocationIdSnapshot != null && ids.Contains(l.LocationIdSnapshot.Value)))
        {
            var idx = plan.IndexFor(line.LocationIdSnapshot!.Value, line.SectionSnapshot);
            line.LocationIdSnapshot = keep.Id;
            line.SectionSnapshot = SectionAt(idx);
            line.PageSnapshot = null; // a merge unplaces binder copies, so the pocket is gone too
            line.SlotSnapshot = null;
        }

        // Everything else that points at a deleted location.
        foreach (var listing in context.Listings.Where(l => l.OriginalLocationId != null && sourceIds.Contains(l.OriginalLocationId.Value)))
            listing.OriginalLocationId = keep.Id;
        foreach (var intake in context.Intakes.Where(i => sourceIds.Contains(i.LocationId)))
            intake.LocationId = keep.Id;
        foreach (var batch in context.ScanBatches.Where(b => b.DefaultContainerId != null && sourceIds.Contains(b.DefaultContainerId.Value)))
            batch.DefaultContainerId = keep.Id;
        foreach (var po in context.PurchaseOrders.Where(p => p.ReceivingLocationId != null && sourceIds.Contains(p.ReceivingLocationId.Value)))
            po.ReceivingLocationId = keep.Id;
        foreach (var receipt in context.PurchaseReceipts.Where(r => r.LocationId != null && sourceIds.Contains(r.LocationId.Value)))
            receipt.LocationId = keep.Id;
        // Opened copies that an undo would put back into one of these locations go back to the merged one.
        foreach (var opening in context.ProductOpenings.Where(o => o.SourceLocationId != null && ids.Contains(o.SourceLocationId.Value)))
        {
            var idx = plan.IndexFor(opening.SourceLocationId!.Value, opening.SourceSection);
            opening.SourceLocationId = keep.Id;
            opening.SourceSection = SectionAt(idx);
        }
        // Written-off copies that a void would put back into one of these locations go back to the merged one (the
        // write-off keeps the name the location had then).
        foreach (var writeOff in context.InventoryWriteOffs.Where(w => w.LocationId != null && ids.Contains(w.LocationId.Value)))
        {
            var idx = plan.IndexFor(writeOff.LocationId!.Value, writeOff.Section);
            writeOff.LocationId = keep.Id;
            writeOff.Section = SectionAt(idx);
        }
        // Stock transfers put copies back into (or receive them into) the merged location.
        foreach (var item in context.StockTransferItems.Where(i => i.FromLocationId != null && ids.Contains(i.FromLocationId.Value)))
        {
            var idx = plan.IndexFor(item.FromLocationId!.Value, item.FromSection);
            item.FromLocationId = keep.Id;
            item.FromSection = SectionAt(idx);
        }
        foreach (var item in context.StockTransferItems.Where(i => i.ToLocationId != null && ids.Contains(i.ToLocationId.Value)))
        {
            var idx = plan.IndexFor(item.ToLocationId!.Value, item.ToSection);
            item.ToLocationId = keep.Id;
            item.ToSection = SectionAt(idx);
        }
        // Pick reports keep naming where their copies came from and went: the merged location now.
        foreach (var line in context.PickReportLines.Where(l => l.SourceLocationId != null && sourceIds.Contains(l.SourceLocationId.Value)))
        {
            line.SourceLocationId = keep.Id;
            line.SourceLocationName = keep.Name;
        }
        foreach (var line in context.PickReportLines.Where(l => l.DestinationLocationId != null && sourceIds.Contains(l.DestinationLocationId.Value)))
        {
            line.DestinationLocationId = keep.Id;
            line.DestinationLocationName = keep.Name;
        }
        // Movement records keep the name the location had then, but can still be corrected at the merged one.
        foreach (var movement in context.LocationMovements.Where(m => m.FromLocationId != null && sourceIds.Contains(m.FromLocationId.Value)))
            movement.FromLocationId = keep.Id;
        foreach (var movement in context.LocationMovements.Where(m => m.ToLocationId != null && sourceIds.Contains(m.ToLocationId.Value)))
            movement.ToLocationId = keep.Id;
        RepointSavedViews(context, keep.Id, sourceIds);
        keep.CoverCardId ??= plan.Sources.Select(s => s.CoverCardId).FirstOrDefault(c => c != null);

        // The merged location's lanes and its own game / sets.
        context.StorageLanes.RemoveRange(context.StorageLanes.Where(l => l.ContainerId == keep.Id));
        if (plan.Multi)
        {
            for (var i = 0; i < plan.Lanes.Count; i++)
            {
                var lane = plan.Lanes[i];
                context.StorageLanes.Add(new StorageLane
                {
                    ContainerId = keep.Id,
                    Position = i,
                    Name = lane.Name,
                    Game = lane.Game,
                    DefaultSets = lane.Game is null ? null : StorageContainer.JoinSetCodes(lane.Sets),
                    RuleQuery = lane.Rule,
                });
            }
            keep.Game = plan.DerivedGame;
            keep.DefaultSets = null;
        }
        else
        {
            var only = plan.Lanes[0];
            keep.Game = only.Game;
            keep.DefaultSets = only.Game is null ? null : StorageContainer.JoinSetCodes(only.Sets);
        }
        keep.Name = plan.Name;

        foreach (var source in plan.Sources)
            context.StorageContainers.Remove(source);
        context.SaveChanges();
        CheckNameFree(context, plan);
        tx.Commit();

        RepointSettings(keep.Id, sourceIds);
        return preview;
    }

    /// <summary>Everything in the locations merged away must be allowed in the kept one's type.</summary>
    private static void CheckDepartments(OmniCardDbContext context, Plan plan)
    {
        var sourceIds = plan.Sources.Select(s => s.Id).ToList();
        var departments = context.Lots.AsNoTracking().Where(l => l.LocationId != null && sourceIds.Contains(l.LocationId.Value))
            .Select(l => new { l.Product.Category, l.Product.RetailCategory }).Distinct().ToList()
            .Select(p => LocationDepartments.Of(p.Category, p.RetailCategory));
        if (LocationTypeRules.Load(context).Refused(context, plan.Keep.Id, departments) is { } refused)
            throw refused;
    }

    // --- planning ---

    private static Plan BuildPlan(OmniCardDbContext context, MergeLocationsRequest req)
    {
        var ids = req.LocationIds.Distinct().ToList();
        if (ids.Count < 2)
            throw new LocationMergeException("Choose at least two locations to merge.");
        if (!ids.Contains(req.KeepId))
            throw new LocationMergeException("The location to keep must be one of those being merged.");

        var containers = context.StorageContainers.Where(c => ids.Contains(c.Id)).ToList();
        if (containers.Count != ids.Count)
            throw new LocationMergeException("One of these locations no longer exists. Reload and try again.");
        foreach (var c in containers)
        {
            if (c.IsSystem || !StorageLane.Supports(c.ContainerType))
                throw new LocationMergeException($"\"{c.Name}\" can't be merged: only boxes and display cases can.");
        }
        if (containers.Select(c => c.SiteId).Distinct().Count() > 1)
            throw new LocationMergeException("Only locations in the same site can be merged.");

        var keep = containers.Single(c => c.Id == req.KeepId);
        var name = string.IsNullOrWhiteSpace(req.Name) ? keep.Name : req.Name.Trim();
        if (name.Length > 200)
            throw new LocationMergeException("The name is too long.");

        var old = new Dictionary<int, (IReadOnlyList<StorageLane>, Dictionary<int, int>)>();
        var laneSets = containers.ToDictionary(c => c.Id, c => StorageLaneService.LanesOf(context, c));

        var newLanes = new List<NewLane>();
        var byKey = new Dictionary<string, int>();
        var seen = new HashSet<(int, int)>();
        foreach (var row in req.Lanes)
        {
            if (!laneSets.TryGetValue(row.LocationId, out var lanes))
                throw new LocationMergeException("A lane belongs to a location that isn't being merged.");
            var lane = lanes.FirstOrDefault(l => l.Id == row.LaneId)
                ?? throw new LocationMergeException("A lane no longer exists. Reload and try again.");
            if (!seen.Add((row.LocationId, row.LaneId)))
                throw new LocationMergeException("A lane is listed twice.");

            var laneName = (row.LaneName ?? "").Trim();
            if (laneName.Length == 0)
                throw new LocationMergeException("Every lane needs a name.");
            if (laneName.Length > StorageLane.MaxNameLength)
                throw new LocationMergeException($"Lane names can be at most {StorageLane.MaxNameLength} characters.");
            if (laneName.Contains('"'))
                throw new LocationMergeException("Lane names can't contain quotation marks.");

            var container = containers.Single(c => c.Id == row.LocationId);
            var label = lanes.Count >= 2 ? $"{container.Name} ▸ {lane.Name}" : container.Name;
            var key = StorageLane.NameKey(laneName);
            if (byKey.TryGetValue(key, out var existing))
            {
                var target = newLanes[existing];
                // Two games can't share a lane; an any-game source joining a fixed one takes its game (its cards
                // are checked against it).
                if (target.Game is { } a && lane.Game is { } b && a != b)
                    throw new LocationMergeException(
                        $"\"{label}\" and \"{target.Sources[0]}\" can't share lane \"{target.Name}\": they hold different games.");
                if (target.Game is null && lane.Game is not null)
                    target = target with { Game = lane.Game };
                foreach (var set in StorageContainer.ParseSetCodes(lane.DefaultSets))
                    if (!target.Sets.Contains(set, StringComparer.OrdinalIgnoreCase)) target.Sets.Add(set);
                target.Sources.Add(label);
                newLanes[existing] = target with { Rule = target.Rule ?? lane.RuleQuery };
            }
            else
            {
                byKey[key] = newLanes.Count;
                newLanes.Add(new NewLane(laneName, lane.Game, [.. StorageContainer.ParseSetCodes(lane.DefaultSets)],
                    lane.RuleQuery, [label]));
            }

            if (!old.TryGetValue(row.LocationId, out var entry))
                old[row.LocationId] = entry = (lanes, new Dictionary<int, int>());
            entry.Item2[lane.Id] = byKey[key];
        }

        foreach (var (id, lanes) in laneSets)
        {
            if (lanes.Any(l => !old.TryGetValue(id, out var e) || !e.Item2.ContainsKey(l.Id)))
                throw new LocationMergeException(
                    $"Every lane of \"{containers.Single(c => c.Id == id).Name}\" needs a lane in the merged location.");
        }
        if (newLanes.Count > StorageLane.MaxLanes)
            throw new LocationMergeException($"A location can have at most {StorageLane.MaxLanes} lanes.");

        return new Plan
        {
            Keep = keep,
            Sources = containers.Where(c => c.Id != keep.Id).OrderBy(c => ids.IndexOf(c.Id)).ToList(),
            Name = name,
            Lanes = newLanes,
            Old = old.ToDictionary(kv => kv.Key, kv => kv.Value),
        };
    }

    private static List<InventoryLot> LoadSingles(OmniCardDbContext context, List<int> ids, bool track)
    {
        var query = context.Lots.Include(l => l.Product)
            .Where(l => l.LocationId != null && ids.Contains(l.LocationId.Value) && l.Product.Category == ProductCategory.Single);
        return (track ? query : query.AsNoTracking()).ToList();
    }

    private static void CheckGame(Plan plan, int idx, CardGame game)
    {
        var lane = plan.Lanes[idx];
        if (lane.Game is { } laneGame && laneGame != game)
            throw new LocationGameMismatchException(plan.Multi ? $"{plan.Name} ▸ {lane.Name}" : plan.Name, laneGame, game);
    }

    /// <summary>The merged name + game must be free in the site among the locations that remain.</summary>
    private static void CheckNameFree(OmniCardDbContext context, Plan plan)
    {
        var ids = plan.AllIds.ToList();
        var key = StorageContainerService.NameKey(plan.Name, plan.DerivedGame, plan.Keep.SiteId);
        var taken = context.StorageContainers.AsNoTracking()
            .Where(c => !ids.Contains(c.Id) && c.SiteId == plan.Keep.SiteId)
            .Select(c => new { c.Name, c.Game, c.SiteId })
            .AsEnumerable()
            .Any(c => StorageContainerService.NameKey(c.Name, c.Game, c.SiteId) == key);
        if (taken)
            throw new LocationNameTakenException(StorageContainerService.NameTakenMessage(plan.Name, plan.DerivedGame,
                context.Sites.AsNoTracking().FirstOrDefault(s => s.Id == plan.Keep.SiteId)?.Name));
    }

    // --- references ---

    private List<MergeRepointDto> Repoints(OmniCardDbContext context, Plan plan)
    {
        var ids = plan.AllIds.ToList();
        var sourceIds = plan.Sources.Select(s => s.Id).ToList();
        bool IsSource(int? id) => id is int i && sourceIds.Contains(i);
        var result = new List<MergeRepointDto>();
        void Add(string kind, int count, string? detail = null)
        {
            if (count > 0) result.Add(new MergeRepointDto(kind, count, detail));
        }

        Add("kiosk", kioskSettings.Get().LocationIds.Any(id => sourceIds.Contains(id)) ? 1 : 0);
        Add("forSale", IsSource(salesSettings.ForSaleLocationId) || (salesSettings.SiteForSaleLocationIds?.Values ?? []).Any(id => IsSource(id)) ? 1 : 0);
        var intakeNow = intakeSettings.Get();
        Add("intakeLocation", IsSource(intakeNow.LocationId) || (intakeNow.SiteLocationIds ?? []).Values.Any(id => IsSource(id)) ? 1 : 0);
        foreach (var (game, id) in buyListSettings.Get().AllSetAsideLocations())
            Add("buyListSetAside", IsSource(id) ? 1 : 0, game.DisplayName());
        foreach (var folder in scanFolderSettings.Get().Folders.Where(f => IsSource(f.DefaultContainerId)))
            Add("scanFolder", 1, folder.Game.DisplayName());
        Add("holdLocation", holdSettings?.Get().SiteHoldLocationIds.Values.Count(id => IsSource(id)) ?? 0);
        Add("savedViews", context.SavedViews.Count(v => v.ContainerId != null && sourceIds.Contains(v.ContainerId.Value)));
        Add("listings", context.Listings.Count(l => l.OriginalLocationId != null && sourceIds.Contains(l.OriginalLocationId.Value)));
        Add("intakes", context.Intakes.Count(i => sourceIds.Contains(i.LocationId)));
        Add("scanBatches", context.ScanBatches.Count(b => b.DefaultContainerId != null && sourceIds.Contains(b.DefaultContainerId.Value)));
        Add("purchaseOrders", context.PurchaseOrders.Count(p => p.ReceivingLocationId != null && sourceIds.Contains(p.ReceivingLocationId.Value)));
        Add("openings", context.ProductOpenings.Count(o => o.SourceLocationId != null && sourceIds.Contains(o.SourceLocationId.Value)));
        Add("writeOffs", context.InventoryWriteOffs.Count(w => w.LocationId != null && sourceIds.Contains(w.LocationId.Value) && w.VoidedAt == null));
        Add("pickReports", context.PickReportLines.Count(l => (l.SourceLocationId != null && sourceIds.Contains(l.SourceLocationId.Value))
                                                             || (l.DestinationLocationId != null && sourceIds.Contains(l.DestinationLocationId.Value))));
        Add("stockTransfers", context.StockTransferItems.Count(i => (i.FromLocationId != null && sourceIds.Contains(i.FromLocationId.Value))
                                                                 || (i.ToLocationId != null && sourceIds.Contains(i.ToLocationId.Value))));
        Add("movements", context.LocationMovements.Count(m => (m.FromLocationId != null && sourceIds.Contains(m.FromLocationId.Value))
                                                             || (m.ToLocationId != null && sourceIds.Contains(m.ToLocationId.Value))));
        Add("deckOrigins", context.Lots.Count(l => l.OriginLocationId != null && ids.Contains(l.OriginLocationId.Value)));
        Add("soldFrom", context.OrderLines.Count(l => l.LocationIdSnapshot != null && ids.Contains(l.LocationIdSnapshot.Value)));
        return result;
    }

    /// <summary>Location views of the deleted locations move to the kept one. A deleted location's default view is
    /// dropped where the kept location already has a default for the same user and game.</summary>
    private static void RepointSavedViews(OmniCardDbContext context, int keepId, List<int> sourceIds)
    {
        foreach (var view in context.SavedViews.Where(v => v.ContainerId != null && sourceIds.Contains(v.ContainerId.Value)))
            view.ContainerId = keepId;

        var keepDefaults = context.SavedViewDefaults
            .Where(d => d.Page == SavedViewPage.Location && d.ContainerId == keepId)
            .Select(d => new { d.UserId, d.GameKey })
            .AsEnumerable()
            .Select(d => (d.UserId, d.GameKey))
            .ToHashSet();
        foreach (var d in context.SavedViewDefaults
                     .Where(d => d.Page == SavedViewPage.Location && d.ContainerId != null && sourceIds.Contains(d.ContainerId.Value))
                     .OrderBy(d => d.Id))
        {
            if (keepDefaults.Add((d.UserId, d.GameKey)))
                d.ContainerId = keepId;
            else
                context.SavedViewDefaults.Remove(d);
        }
    }

    /// <summary>Settings files that name a deleted location now name the kept one (after the database commit).</summary>
    private void RepointSettings(int keepId, List<int> sourceIds)
    {
        bool IsSource(int? id) => id is int i && sourceIds.Contains(i);
        try
        {
            foreach (var source in sourceIds)
                salesSettings.RepointForSaleLocation(source, keepId);

            var kiosk = kioskSettings.Get();
            if (kiosk.LocationIds.Any(id => sourceIds.Contains(id)))
            {
                kiosk.LocationIds = kiosk.LocationIds.Select(id => sourceIds.Contains(id) ? keepId : id).Distinct().ToList();
                kioskSettings.Save(kiosk);
            }

            var intake = intakeSettings.Get();
            var intakeSites = (intake.SiteLocationIds ??= []).Where(e => IsSource(e.Value)).Select(e => e.Key).ToList();
            if (IsSource(intake.LocationId) || intakeSites.Count > 0)
            {
                if (IsSource(intake.LocationId)) intake.LocationId = keepId;
                foreach (var site in intakeSites) intake.SiteLocationIds[site] = keepId;
                intakeSettings.Save(intake);
            }

            var buyList = buyListSettings.Get();
            if (buyList.RepointLocations(sourceIds.ToList(), keepId))
                buyListSettings.Save(buyList);

            if (holdSettings is not null)
            {
                var holds = holdSettings.Get();
                if (holds.RepointLocations(sourceIds, keepId))
                    holdSettings.Save(holds);
            }

            var folders = scanFolderSettings.Get();
            if (folders.Folders.Any(f => IsSource(f.DefaultContainerId)))
            {
                foreach (var folder in folders.Folders.Where(f => IsSource(f.DefaultContainerId)))
                    folder.DefaultContainerId = keepId;
                if (scanFolderSettings.Save(folders) is [var error, ..])
                    logger.LogWarning("Location merge: scan folder settings not updated: {Error}", error);
            }
        }
        catch (Exception ex)
        {
            // The merge itself is done; a settings file that couldn't be written only leaves a stale location id,
            // which every reader already treats as "not set".
            logger.LogWarning(ex, "Location merge: a settings file couldn't be repointed to location {Id}", keepId);
        }
    }
}
