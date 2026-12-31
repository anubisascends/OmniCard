using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Accounting;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;

namespace OmniCard.Web.Services;

/// <summary>
/// Create/rename/delete <see cref="Site"/>s and manage who may see them. Every mutating call here is
/// admin-only at the API layer (<c>SitesController</c>); this service only enforces the data rules:
/// unique names, the default site can't be deleted or re-permissioned (everyone always sees it), and
/// a deleted site's locations are moved to another site rather than orphaned.
/// </summary>
public sealed class SiteService(IDbContextFactory<OmniCardDbContext> factory, SiteAccessService access,
    OmniCard.Shared.BuyList.IBuyListSettingsService? buyListSettings = null,
    OmniCard.Shared.Sales.ISalesSettingsService? salesSettings = null,
    OmniCard.Shared.Intake.IIntakeSettingsService? intakeSettings = null,
    OmniCard.Web.Services.Sales.CounterSettingsService? counterSettings = null,
    OmniCard.Web.Services.Pricing.PricingSettingsService? pricingSettings = null,
    OmniCard.Shared.CustomerHolds.ICustomerHoldSettingsService? holdSettings = null)
{
    /// <summary>All sites, default first, then by sort order and name.</summary>
    public List<Site> GetAll()
    {
        using var db = factory.CreateDbContext();
        return Ordered(db.Sites.AsNoTracking()).ToList();
    }

    public Site? Get(int id)
    {
        using var db = factory.CreateDbContext();
        return db.Sites.AsNoTracking().FirstOrDefault(s => s.Id == id);
    }

    /// <summary>Location count per site id (sites with no locations are absent).</summary>
    public Dictionary<int, int> LocationCounts()
    {
        using var db = factory.CreateDbContext();
        return db.StorageContainers.AsNoTracking()
            .GroupBy(c => c.SiteId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionary(x => x.Key, x => x.Count);
    }

    public Site Create(string name, string? description)
    {
        var trimmed = RequireName(name);
        using var db = factory.CreateDbContext();
        EnsureNameFree(db, trimmed, excludeId: null);
        var maxSort = db.Sites.Any() ? db.Sites.Max(s => s.SortOrder) : 0;
        var site = new Site
        {
            Name = trimmed,
            Description = Clean(description),
            SortOrder = maxSort + 1,
        };
        db.Sites.Add(site);
        db.SaveChanges();
        return site;
    }

    /// <summary>Rename / re-describe a site (the default site included). Null when not found.</summary>
    public Site? Update(int id, string name, string? description)
    {
        var trimmed = RequireName(name);
        using var db = factory.CreateDbContext();
        var site = db.Sites.FirstOrDefault(s => s.Id == id);
        if (site is null) return null;
        EnsureNameFree(db, trimmed, excludeId: id);
        site.Name = trimmed;
        site.Description = Clean(description);
        db.SaveChanges();
        return site;
    }

    /// <summary>Deletes a non-default site, first moving its locations (with their cards) to
    /// <paramref name="moveToSiteId"/> (default: the default site), with its orders, kiosks and want list.
    /// Its grants go with it.
    /// Returns false when not found; throws for the default site or an invalid target.</summary>
    public bool Delete(int id, int? moveToSiteId)
    {
        using var db = factory.CreateDbContext();
        var site = db.Sites.FirstOrDefault(s => s.Id == id);
        if (site is null) return false;
        if (site.IsDefault)
            throw new InvalidOperationException("The default site can't be deleted.");

        var targetId = moveToSiteId ?? Site.DefaultSiteId;
        if (targetId == id || !db.Sites.Any(s => s.Id == targetId))
            throw new InvalidOperationException("Choose another existing site to move this site's locations to.");

        // Its register must be closed (counted) first: the target site may have its own open shift.
        if (db.RegisterShifts.Any(r => r.SiteId == id && r.ClosedAt == null))
            throw new InvalidOperationException("This site's register is open. Close it at the counter first.");

        // Stock on its way to or from it has nowhere to arrive (or go back to) once it's gone.
        var openTransfers = db.StockTransfers.Where(t => (t.FromSiteId == id || t.ToSiteId == id)
            && (t.Status == StockTransferStatus.Draft || t.Status == StockTransferStatus.Requested || t.Status == StockTransferStatus.InTransit))
            .OrderBy(t => t.Id).Select(t => t.TransferNumber).ToList();
        if (openTransfers.Count > 0)
            throw new InvalidOperationException(
                $"This site has open stock transfers ({string.Join(", ", openTransfers.Take(5))}{(openTransfers.Count > 5 ? "…" : "")}). Receive or cancel them first.");

        var moving = db.StorageContainers.Where(c => c.SiteId == id).ToList();
        foreach (var container in moving)
            container.SiteId = targetId;
        // A location's name is unique per game + site, so the target may already use some of these names.
        var clashes = StorageContainerService.FindNameClashes(db, moving);
        if (clashes.Count > 0)
            throw new LocationNameTakenException(
                $"This site's locations can't move: {string.Join(" ", clashes.Select(c => c.Error))} " +
                "Rename them first, or move them to another site.");
        db.SiteAccessGrants.RemoveRange(db.SiteAccessGrants.Where(g => g.SiteId == id));
        // The site's own want list joins the target site's.
        foreach (var entry in db.BuyListEntries.Where(e => e.SiteId == id))
            entry.SiteId = targetId;
        // Customers' requests waiting for its stock now wait for the target site's.
        foreach (var item in db.CustomerBuyListItems.Where(i => i.SiteId == id))
            item.SiteId = targetId;
        // Its orders and kiosks now belong to the target site.
        foreach (var order in db.Orders.Where(o => o.SiteId == id))
            order.SiteId = targetId;
        foreach (var device in db.KioskDevices.Where(d => d.SiteId == id))
            device.SiteId = targetId;
        // Its registers stand in the target site now.
        foreach (var register in db.RegisterDevices.Where(d => d.SiteId == id))
            register.SiteId = targetId;
        foreach (var intake in db.Intakes.Where(i => i.SiteId == id))
            intake.SiteId = targetId;
        // Its pricing rules now price the target site's copies (after the target's own, by position).
        foreach (var rule in db.PricingRules.Where(r => r.SiteId == id))
            rule.SiteId = targetId;
        // Its events now take place at the target site.
        foreach (var storeEvent in db.StoreEvents.Where(e => e.SiteId == id))
            storeEvent.SiteId = targetId;
        // Its closed register shifts are kept for the record, under the target site.
        foreach (var shift in db.RegisterShifts.Where(r => r.SiteId == id))
            shift.SiteId = targetId;
        // Its purchase orders now buy for the target site; a reorder point the target already has for the product wins.
        foreach (var po in db.PurchaseOrders.Where(p => p.SiteId == id))
            po.SiteId = targetId;
        var targetReorder = db.ReorderPoints.Where(r => r.SiteId == targetId).Select(r => r.ProductId).ToHashSet();
        foreach (var point in db.ReorderPoints.Where(r => r.SiteId == id))
        {
            if (targetReorder.Add(point.ProductId)) point.SiteId = targetId;
            else db.ReorderPoints.Remove(point);
        }
        // Its CardNexus account becomes the target site's, unless one is used there already (its own or the store's).
        if (db.CardNexusSettings.FirstOrDefault(c => c.SiteId == id) is { } cardNexus)
        {
            if (db.CardNexusSettings.Any(c => c.SiteId == targetId || c.SiteId == null))
            {
                OmniCard.CardNexus.CardNexusListingState.AccountRemoved(db, cardNexus.Id);
                db.CardNexusSettings.Remove(cardNexus);
            }
            else cardNexus.SiteId = targetId;
        }
        db.Sites.Remove(site);
        db.SaveChanges();
        access.InvalidateAll();
        // Its audit log lines are kept, under the target site (no foreign key: moved once the site is gone).
        db.AuditEvents.Where(a => a.SiteId == id).ExecuteUpdate(u => u.SetProperty(a => a.SiteId, (int?)targetId));
        // So are its in-app notifications (an eBay order at the site is now the target's).
        db.Notifications.Where(n => n.SiteId == id).ExecuteUpdate(u => u.SetProperty(n => n.SiteId, (int?)targetId));
        // Orders that came through its CardNexus account are asked about through the one used at the target now.
        int? cardNexusSite = db.CardNexusSettings.Any(c => c.SiteId == targetId) ? targetId : null;
        db.CardNexusOrders.Where(o => o.AccountSiteId == id).ExecuteUpdate(u => u.SetProperty(o => o.AccountSiteId, cardNexusSite));
        // Its openings and write-offs are kept for the record (and the P&L), under the target site.
        db.ProductOpenings.Where(o => o.SiteId == id).ExecuteUpdate(u => u.SetProperty(o => o.SiteId, targetId));
        db.InventoryWriteOffs.Where(w => w.SiteId == id).ExecuteUpdate(u => u.SetProperty(w => w.SiteId, targetId));
        // Its finished stock transfers too (one between it and the target then reads as from and to the same site).
        db.StockTransfers.Where(t => t.FromSiteId == id).ExecuteUpdate(u => u.SetProperty(t => t.FromSiteId, targetId));
        db.StockTransfers.Where(t => t.ToSiteId == id).ExecuteUpdate(u => u.SetProperty(t => t.ToSiteId, targetId));
        // Its pick reports are kept under the target site (who may read one goes by its lines' sites).
        db.PickReports.Where(r => r.SiteId == id).ExecuteUpdate(u => u.SetProperty(r => r.SiteId, (int?)targetId));
        // Journals exported for it now count for the target site, whose sales include its own.
        foreach (var batch in db.AccountingExportBatches.Where(b => b.SiteIds != null).ToList())
            if (batch.Sites() is { } sites && sites.Contains(id))
                batch.SiteIds = AccountingExportBatch.SiteKey(sites.Select(s => s == id ? targetId : s).ToList());
        db.SaveChanges();
        db.PickReportLines.Where(l => l.SourceSiteId == id).ExecuteUpdate(u => u.SetProperty(l => l.SourceSiteId, targetId));

        // Its set-aside locations moved with the locations: the target keeps its own where it has one.
        if (buyListSettings is not null)
        {
            var settings = buyListSettings.Get();
            if (settings.SiteSetAsideLocationIds.Remove(id, out var moved))
            {
                if (!settings.SiteSetAsideLocationIds.TryGetValue(targetId, out var target))
                    settings.SiteSetAsideLocationIds[targetId] = target = [];
                foreach (var (game, locationId) in moved)
                    target.TryAdd(game, locationId);
                buyListSettings.Save(settings);
            }
        }
        // Its for-sale location moved with the locations; the target keeps its own where it has one.
        salesSettings?.MoveSiteForSaleLocation(id, targetId);
        // Likewise its intake location.
        if (intakeSettings is not null)
        {
            var intakeSettingsValue = intakeSettings.Get();
            if (intakeSettingsValue.SiteLocationIds.Remove(id, out var intakeLocation))
            {
                intakeSettingsValue.SiteLocationIds.TryAdd(targetId, intakeLocation);
                intakeSettings.Save(intakeSettingsValue);
            }
        }
        // And its counter tax settings.
        counterSettings?.MoveSiteTax(id, targetId);
        // And its automatic reprice.
        pricingSettings?.MoveSite(id, targetId);
        // And its hold location (moved with the locations); the target keeps its own where it has one.
        if (holdSettings is not null)
        {
            var holds = holdSettings.Get();
            if (holds.SiteHoldLocationIds.Remove(id, out var holdLocation))
            {
                holds.SiteHoldLocationIds.TryAdd(targetId, holdLocation);
                holdSettings.Save(holds);
            }
        }
        return true;
    }

    public List<SiteAccessGrant> GetGrants(int siteId)
    {
        using var db = factory.CreateDbContext();
        return db.SiteAccessGrants.AsNoTracking()
            .Where(g => g.SiteId == siteId)
            .OrderBy(g => g.PrincipalType).ThenBy(g => g.PrincipalId)
            .ToList();
    }

    /// <summary>Replaces every grant on a site. <see cref="SiteAccessLevel.None"/> entries are dropped
    /// (no grant = hidden); duplicates for one principal keep the highest level. Throws for the default
    /// site, which is always visible to everyone and takes no grants.</summary>
    public void SetGrants(int siteId, IEnumerable<(SitePrincipalType Type, int PrincipalId, SiteAccessLevel Level)> grants)
    {
        using var db = factory.CreateDbContext();
        var site = db.Sites.FirstOrDefault(s => s.Id == siteId)
            ?? throw new KeyNotFoundException($"Site {siteId} not found.");
        if (site.IsDefault)
            throw new InvalidOperationException("The default site is always visible to every user; it has no access list.");

        var wanted = grants
            .Where(g => g.Level > SiteAccessLevel.None)
            .GroupBy(g => (g.Type, g.PrincipalId))
            .Select(g => new SiteAccessGrant
            {
                SiteId = siteId,
                PrincipalType = g.Key.Type,
                PrincipalId = g.Key.PrincipalId,
                Level = g.Max(x => x.Level),
            })
            .ToList();

        db.SiteAccessGrants.RemoveRange(db.SiteAccessGrants.Where(g => g.SiteId == siteId));
        db.SaveChanges();
        db.SiteAccessGrants.AddRange(wanted);
        db.SaveChanges();
        access.InvalidateAll();
    }

    /// <summary>Removes every grant held by a user or role — call when that user/role is deleted so a
    /// later account reusing the id can't inherit access.</summary>
    public void RemovePrincipal(SitePrincipalType type, int principalId)
    {
        using var db = factory.CreateDbContext();
        db.SiteAccessGrants.RemoveRange(db.SiteAccessGrants
            .Where(g => g.PrincipalType == type && g.PrincipalId == principalId));
        db.SaveChanges();
        access.InvalidateAll();
    }

    internal static IQueryable<Site> Ordered(IQueryable<Site> sites) =>
        sites.OrderByDescending(s => s.IsDefault).ThenBy(s => s.SortOrder).ThenBy(s => s.Name);

    private static string RequireName(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
            throw new InvalidOperationException("A site name is required.");
        if (trimmed.Length > 200)
            throw new InvalidOperationException("Site names are limited to 200 characters.");
        return trimmed;
    }

    private static string? Clean(string? description)
    {
        var d = description?.Trim();
        return string.IsNullOrEmpty(d) ? null : d.Length > 1000 ? d[..1000] : d;
    }

    private static void EnsureNameFree(OmniCardDbContext db, string name, int? excludeId)
    {
        var taken = db.Sites.AsNoTracking()
            .Where(s => excludeId == null || s.Id != excludeId)
            .Select(s => s.Name)
            .AsEnumerable()
            .Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (taken)
            throw new InvalidOperationException($"A site named \"{name}\" already exists.");
    }
}
