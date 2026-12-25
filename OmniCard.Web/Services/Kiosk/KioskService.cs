using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Api.Mapping;

namespace OmniCard.Web.Services.Kiosk;

/// <summary>A kiosk request that can't be honored; the controllers turn it into <see cref="StatusCode"/>
/// with <c>{ error, code }</c> so the kiosk can react to <see cref="Code"/>.</summary>
public sealed class KioskException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
}

/// <summary>Fills art and (optionally) market prices on cards for display; the web implementation is
/// <see cref="KioskCardEnricher"/>.</summary>
public interface IKioskCardEnricher
{
    void Enrich(IReadOnlyList<CollectionCard> cards, bool prices);
}

/// <summary>
/// The customer kiosk: enrolled devices, customer sessions, the copies they hold, and the staff queue that
/// turns a submitted pick list into an order.
///
/// <para><b>Holds.</b> A customer adds a card <i>group</i> — one printing in one condition + language across
/// the kiosk's locations — and the service picks the lots. A lot's available copies are its quantity minus
/// copies held by other open sessions, copies on open (Created/Packed) orders and copies listed on an
/// external channel (TCGplayer/eBay). Every write runs under one process-wide lock, so two kiosks can never
/// hold the same copy (the app runs as a single server process).</para>
///
/// <para><b>Sites.</b> Each device stands in one site (<see cref="KioskDevice.SiteId"/>): its customers browse
/// the kiosk locations of that site, and their lists become orders there. A device with
/// <see cref="KioskDevice.SearchOtherSites"/> may also search other sites' kiosk locations; a card group
/// is then per site (the key carries the site) so a hold never mixes buildings, and the counter's pick
/// list says which site each copy is in.</para>
///
/// <para><b>Expiry.</b> A Browsing session idle past <see cref="KioskSettings.IdleTimeoutMinutes"/> expires:
/// it is closed lazily by the next write or queue read, and its holds stop counting at once (availability
/// ignores idle Browsing sessions even before they're closed). Queued/Picking lists never expire.</para>
/// </summary>
public sealed class KioskService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IKioskSettingsService settingsService,
    IKioskCardEnricher enricher,
    TimeProvider time)
{
    private readonly object _sync = new();

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ── Devices ────────────────────────────────────────────────────────────────────────────────

    public KioskDevice Enroll(string? name, string createdBy, int siteId = Site.DefaultSiteId)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) trimmed = "Kiosk";
        if (trimmed.Length > KioskDevice.MaxNameLength) trimmed = trimmed[..KioskDevice.MaxNameLength];

        using var ctx = dbFactory.CreateDbContext();
        if (!ctx.Sites.Any(s => s.Id == siteId)) siteId = Site.DefaultSiteId;
        var device = new KioskDevice { Name = trimmed, CreatedAt = Now, CreatedBy = createdBy, LastSeenAt = Now, SiteId = siteId };
        ctx.KioskDevices.Add(device);
        ctx.SaveChanges();
        return device;
    }

    /// <summary>The device when it exists and isn't revoked (null otherwise); records it as seen.</summary>
    public KioskDevice? GetActiveDevice(int deviceId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var device = ctx.KioskDevices.FirstOrDefault(d => d.Id == deviceId);
        if (device is null || device.RevokedAt is not null) return null;
        // A kiosk polls; a minute's resolution on "last seen" is plenty and spares a write per request.
        if (device.LastSeenAt is null || Now - device.LastSeenAt.Value > TimeSpan.FromMinutes(1))
        {
            device.LastSeenAt = Now;
            ctx.SaveChanges();
        }
        return device;
    }

    public List<KioskDevice> ListDevices()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.KioskDevices.AsNoTracking().OrderBy(d => d.RevokedAt != null).ThenBy(d => d.Name).ToList();
    }

    /// <summary>Moves a kiosk to another site and sets whether its customers may search other sites. Its
    /// customer still browsing starts over (what they held was picked for the old site). False when unknown.</summary>
    public bool UpdateDevice(int deviceId, int siteId, bool searchOtherSites)
    {
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var device = ctx.KioskDevices.FirstOrDefault(d => d.Id == deviceId);
            if (device is null) return false;
            if (!ctx.Sites.Any(s => s.Id == siteId))
                throw new KioskException(400, "bad-site", "Choose an existing site.");
            if (device.SiteId != siteId || (device.SearchOtherSites && !searchOtherSites))
                foreach (var s in ctx.KioskSessions.Where(s => s.DeviceId == deviceId && s.Status == KioskSessionStatus.Browsing).ToList())
                    Close(ctx, s, KioskSessionStatus.Cancelled);
            device.SiteId = siteId;
            device.SearchOtherSites = searchOtherSites;
            ctx.SaveChanges();
            return true;
        }
    }

    /// <summary>The site a pick list belongs to: its kiosk's (the default site when the kiosk was deleted).
    /// Null when the list doesn't exist.</summary>
    public int? SiteOfSession(int sessionId)
    {
        using var ctx = dbFactory.CreateDbContext();
        return (from s in ctx.KioskSessions.AsNoTracking()
                where s.Id == sessionId
                join d in ctx.KioskDevices.AsNoTracking() on s.DeviceId equals d.Id into dj
                from d in dj.DefaultIfEmpty()
                select (int?)(d == null ? Site.DefaultSiteId : d.SiteId)).FirstOrDefault();
    }

    /// <summary>Locks the device out and releases its customer's browsing session. False when unknown.</summary>
    public bool Revoke(int deviceId)
    {
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var device = ctx.KioskDevices.FirstOrDefault(d => d.Id == deviceId);
            if (device is null) return false;
            device.RevokedAt ??= Now;
            foreach (var s in ctx.KioskSessions.Where(s => s.DeviceId == deviceId && s.Status == KioskSessionStatus.Browsing).ToList())
                Close(ctx, s, KioskSessionStatus.Cancelled);
            ctx.SaveChanges();
            return true;
        }
    }

    /// <summary>Removes a revoked device's row for good (its closed sessions stay as history).</summary>
    public bool Delete(int deviceId)
    {
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var device = ctx.KioskDevices.FirstOrDefault(d => d.Id == deviceId);
            if (device is null) return false;
            if (device.RevokedAt is null)
                throw new KioskException(409, "not-revoked", "Revoke the kiosk before deleting it.");
            ctx.KioskDevices.Remove(device);
            ctx.SaveChanges();
            return true;
        }
    }

    // ── Kiosk (customer side; always scoped to the calling device) ─────────────────────────────

    public KioskStatusDto GetStatus(KioskDevice device)
    {
        var settings = settingsService.Get();
        using var ctx = dbFactory.CreateDbContext();
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        return new KioskStatusDto
        {
            Enrolled = true,
            DeviceName = device.Name,
            SiteName = sites.Count > 1 ? sites.GetValueOrDefault(device.SiteId) : null,
            CanSearchOtherSites = device.SearchOtherSites && sites.Count > 1,
            Enabled = settings.Enabled,
            HasLocations = LocationsFor(ctx, settings, device.Id, otherSites: true).Count > 0,
            ShowPrices = settings.ShowPrices,
            ShowBuyList = settings.ShowBuyList,
            ShowSlabs = settings.ShowSlabs,
            IdleTimeoutMinutes = settings.IdleTimeoutMinutes,
            WelcomeMessage = settings.WelcomeMessage,
            CustomerAccounts = settings.Enabled && settings.CustomerAccounts,
            CustomerSignUp = settings.Enabled && settings.CustomerAccounts && settings.AllowSignUp,
            Session = GetSession(device.Id),
        };
    }

    /// <summary>Which printing a card on show here is, from its <paramref name="key"/>, or null when it isn't on show (any
    /// more). For a customer putting it on their buy list.</summary>
    public KioskCatalogCardDto? CatalogCard(int deviceId, string key)
    {
        var (productId, _, _, _, _) = ParseKey(key);
        var settings = settingsService.Get();
        using var ctx = dbFactory.CreateDbContext();
        var row = ExposedLots(ctx, LocationsFor(ctx, settings, deviceId, otherSites: true), settings.ShowSlabs)
            .FirstOrDefault(r => r.ProductId == productId);
        if (row is null) return null;
        var card = ToCard(row);
        enricher.Enrich([card], prices: false);
        return new KioskCatalogCardDto(DtoMapping.GameId(row.Game), row.GameCardId, row.Name, row.SetCode, row.SetName, row.Number,
            row.Rarity, card.ImageUri);
    }

    /// <summary>The customer browsing on this device, or null (none, or idle past the timeout).</summary>
    public KioskSessionDto? GetSession(int deviceId)
    {
        var settings = settingsService.Get();
        using var ctx = dbFactory.CreateDbContext();
        var session = CurrentSession(ctx, deviceId, settings);
        return session is null ? null : ToSessionDto(ctx, session, settings);
    }

    public KioskSessionDto StartSession(int deviceId, string? name)
    {
        var trimmed = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (trimmed.Length == 0)
            throw new KioskException(400, "name-required", "Please enter a name.");
        if (trimmed.Length > KioskSession.MaxNameLength)
            throw new KioskException(400, "name-too-long", $"Names can be at most {KioskSession.MaxNameLength} characters.");

        var settings = settingsService.Get();
        if (!settings.Enabled)
            throw new KioskException(409, "closed", "The kiosk is closed.");

        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            ExpireIdle(ctx, settings);

            // One customer per device: starting over closes whatever this device had open.
            foreach (var old in ctx.KioskSessions.Where(s => s.DeviceId == deviceId && s.Status == KioskSessionStatus.Browsing).ToList())
                Close(ctx, old, KioskSessionStatus.Cancelled);
            ctx.SaveChanges();

            var key = KioskSession.NameKey(trimmed);
            if (ctx.KioskSessions.Any(s => s.ActiveNameKey == key))
                throw new KioskException(409, "name-taken", $"\"{trimmed}\" is already in use. Please pick another name.");

            var session = new KioskSession
            {
                CustomerName = trimmed,
                ActiveNameKey = key,
                DeviceId = deviceId,
                Status = KioskSessionStatus.Browsing,
                CreatedAt = Now,
                LastActivityAt = Now,
            };
            ctx.KioskSessions.Add(session);
            try
            {
                ctx.SaveChanges();
            }
            catch (DbUpdateException)
            {
                // The unique index is the backstop for a name taken outside this process.
                throw new KioskException(409, "name-taken", $"\"{trimmed}\" is already in use. Please pick another name.");
            }
            return ToSessionDto(ctx, session, settings);
        }
    }

    /// <summary>The customer walked away or pressed "Start over": release everything they held.</summary>
    public void EndSession(int deviceId)
    {
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            foreach (var s in ctx.KioskSessions.Where(s => s.DeviceId == deviceId && s.Status == KioskSessionStatus.Browsing).ToList())
                Close(ctx, s, KioskSessionStatus.Cancelled);
            ctx.SaveChanges();
        }
    }

    /// <summary>Records customer activity so the session doesn't expire while they browse.</summary>
    public KioskSessionDto? Touch(int deviceId)
    {
        var settings = settingsService.Get();
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var session = CurrentSession(ctx, deviceId, settings, tracked: true);
            if (session is null) return null;
            session.LastActivityAt = Now;
            ctx.SaveChanges();
            return ToSessionDto(ctx, session, settings);
        }
    }

    /// <summary>The games that have cards in the kiosk's locations (of the device's site, plus the other
    /// sites' when <paramref name="otherSites"/> is asked for and allowed), with how many copies each.</summary>
    public List<KioskGameDto> GetGames(int? deviceId = null, bool otherSites = false)
    {
        var settings = settingsService.Get();
        if (settings.LocationIds.Count == 0) return [];
        using var ctx = dbFactory.CreateDbContext();
        var locations = LocationsFor(ctx, settings, deviceId, otherSites);
        if (locations.Count == 0) return [];
        return ExposedLots(ctx, locations, settings.ShowSlabs)
            .GroupBy(r => r.Game)
            .Select(g => new { Game = g.Key, Count = g.Sum(r => r.Quantity) })
            .ToList()
            .OrderBy(g => DtoMapping.GameDisplayName(g.Game))
            .Select(g => new KioskGameDto(DtoMapping.GameId(g.Game), DtoMapping.GameDisplayName(g.Game), g.Count))
            .ToList();
    }

    /// <summary>
    /// Browsable cards of one game, grouped by printing + condition + language. <paramref name="q"/> is
    /// plain words, each matching the name, set code or set name (or exactly the collector number).
    /// <paramref name="sort"/> is <c>name</c> (default), <c>price-desc</c> or <c>price-asc</c>. Groups
    /// with nothing left to add are dropped unless this device's customer holds some of them. With
    /// <paramref name="otherSites"/> (when the device allows it) other sites' kiosk locations are searched
    /// too; their groups carry the site's name. <paramref name="filter"/> narrows by set, condition, rarity and
    /// (while prices are shown) price. <paramref name="graded"/> lists the slabs instead of the raw cards (nothing unless
    /// <see cref="KioskSettings.ShowSlabs"/>).
    /// </summary>
    public PagedResult<KioskCardDto> Search(int deviceId, CardGame game, string? q, string? sort, int skip, int take,
        bool otherSites = false, KioskCardFilter? filter = null, bool graded = false)
    {
        take = Math.Clamp(take, 1, 200);
        skip = Math.Max(0, skip);
        var settings = settingsService.Get();
        if (settings.LocationIds.Count == 0) return new PagedResult<KioskCardDto>(0, skip, take, []);

        using var ctx = dbFactory.CreateDbContext();
        var locations = LocationsFor(ctx, settings, deviceId, otherSites);
        if (locations.Count == 0) return new PagedResult<KioskCardDto>(0, skip, take, []);
        var homeSite = DeviceSite(ctx, deviceId).SiteId;
        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var query = ExposedLots(ctx, locations, settings.ShowSlabs).Where(r => r.Game == game && (r.GradingCompany != null) == graded);
        // The public browsing page (PublicBrowseService) matches the same words in memory: MatchesWords below. So do
        // slabs, which can also be searched by grade.
        foreach (var term in graded ? [] : Words(q))
        {
            var pattern = $"%{EscapeLike(term)}%";
            query = query.Where(r => EF.Functions.Like(r.Name, pattern, "\\")
                || EF.Functions.Like(r.SetCode, pattern, "\\")
                || EF.Functions.Like(r.SetName, pattern, "\\")
                || r.Number == term);
        }
        var rows = Load(ctx, query);
        if (graded)
        {
            var words = Words(q);
            rows = rows.Where(r => MatchesWords(ToCard(r), words)).ToList();
        }

        var session = CurrentSession(ctx, deviceId, settings);
        var mine = session is null ? new Dictionary<int, int>() : HeldBySession(ctx, session.Id);
        var used = UnavailableCopies(ctx, settings);

        // Prices the customer can't see can't be searched by either.
        if (!settings.ShowPrices) filter = filter?.WithoutPrices();
        var groups = Group(rows, used, mine).Where(g => filter is null || filter.MatchesCard(g)).ToList();

        var byPrice = sort is "price-desc" or "price-asc" || filter is { HasPrice: true };
        if (byPrice) Enrich(groups, prices: true);
        if (filter is { HasPrice: true }) groups = groups.Where(filter.MatchesPrice).ToList();

        var page = Sorted(groups, sort, homeSite).Skip(skip).Take(take).ToList();
        Enrich(page, prices: !byPrice && settings.ShowPrices, art: true);

        var items = page.Select(g => new KioskCardDto
        {
            Key = g.Key,
            SiteName = g.Lots[0].SiteId != homeSite ? siteNames.GetValueOrDefault(g.Lots[0].SiteId) : null,
            Game = DtoMapping.GameId(g.Card.Game),
            Name = g.Card.Name,
            SetName = g.Card.SetName,
            SetCode = g.Card.SetCode,
            Number = g.Card.Number,
            Rarity = g.Card.Rarity,
            Condition = ConditionOf(g.Card),
            Language = g.Card.Language,
            IsFoil = g.Card.IsFoil,
            FoilType = g.Card.FoilType,
            ImageUri = g.Card.ImageUri,
            Price = settings.ShowPrices && g.Card.MarketPrice > 0 ? g.Card.MarketPrice : null,
            Available = g.Available,
            InMyList = g.InMyList,
        }).ToList();
        return new PagedResult<KioskCardDto>(groups.Count, skip, take, items);
    }

    /// <summary>What a kiosk's customers can filter one game's cards by: the sets, conditions and rarities on show.</summary>
    public BrowseFiltersDto GetFilters(int deviceId, CardGame game, bool otherSites = false, bool graded = false)
    {
        var settings = settingsService.Get();
        using var ctx = dbFactory.CreateDbContext();
        var locations = LocationsFor(ctx, settings, deviceId, otherSites);
        if (locations.Count == 0) return new BrowseFiltersDto([], [], []);
        var shown = ExposedLots(ctx, locations, settings.ShowSlabs).Where(r => r.Game == game && (r.GradingCompany != null) == graded);
        return KioskCardFilter.Options(shown
            .Select(r => new { r.SetName, r.SetCode, r.Condition, r.Rarity, r.GradingCompany, r.Grade })
            .Distinct()
            .AsEnumerable()
            .Select(r => (r.SetName, r.SetCode,
                ConditionOf(new CollectionCard { Condition = r.Condition, GradingCompany = r.GradingCompany, Grade = r.Grade }), r.Rarity)));
    }

    /// <summary>Every card group of one game with a free copy in the kiosk locations of every site, with art and prices:
    /// what the public browsing page searches (<see cref="PublicBrowse.PublicBrowseService"/> keeps it for a moment).
    /// Same locations, same availability as the kiosk.</summary>
    internal List<CardGroup> PublicGroups(CardGame game)
    {
        var settings = settingsService.Get();
        if (settings.LocationIds.Count == 0) return [];
        using var ctx = dbFactory.CreateDbContext();
        var rows = Load(ctx, ExposedLots(ctx, settings.LocationIds, settings.ShowSlabs).Where(r => r.Game == game));
        var groups = Group(rows, UnavailableCopies(ctx, settings), []);
        Enrich(groups, prices: true, art: true);
        return groups;
    }

    /// <summary>Site names by id when there are several sites (empty otherwise: one store needs no label).</summary>
    internal Dictionary<int, string> SiteNames()
    {
        using var ctx = dbFactory.CreateDbContext();
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        return sites.Count > 1 ? sites : [];
    }

    /// <summary>Holds <paramref name="quantity"/> more copies of a card group for this device's customer.</summary>
    public KioskSessionDto AddHold(int deviceId, string key, int quantity)
    {
        if (quantity < 1) throw new KioskException(400, "bad-quantity", "Quantity must be at least 1.");
        var (productId, condition, language, siteId, slabLotId) = ParseKey(key);
        var settings = settingsService.Get();

        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            ExpireIdle(ctx, settings);
            var session = CurrentSession(ctx, deviceId, settings, tracked: true)
                          ?? throw new KioskException(409, "no-session", "Your session has ended. Please start again.");

            // A key from before sites names no site: the kiosk's own site then.
            siteId ??= DeviceSite(ctx, deviceId).SiteId;
            var lots = Load(ctx, ExposedLots(ctx, LocationsFor(ctx, settings, deviceId, otherSites: true), settings.ShowSlabs)
                .Where(r => r.ProductId == productId && r.Condition == condition && r.Language == language && r.SiteId == siteId
                            && (slabLotId == null ? r.GradingCompany == null : r.GradingCompany != null && r.LotId == slabLotId)));
            if (lots.Count == 0)
                throw new KioskException(404, "not-found", "That card is no longer available.");

            var used = UnavailableCopies(ctx, settings);
            var free = lots
                .Select(r => (Row: r, Free: Math.Max(0, r.Quantity - used.GetValueOrDefault(r.LotId))))
                .Where(x => x.Free > 0)
                .OrderByDescending(x => x.Free)
                .ToList();
            var available = free.Sum(x => x.Free);
            if (available < quantity)
                throw new KioskException(409, "unavailable", available == 0
                    ? "Sorry, someone else just took the last copy."
                    : $"Only {available} more available.");

            var priced = new CardGroup(key, lots, available, 0);
            Enrich([priced], prices: true);
            var price = priced.Card.MarketPrice;

            var existing = ctx.KioskHolds.Where(h => h.SessionId == session.Id).ToList();
            var remaining = quantity;
            foreach (var (row, freeCopies) in free)
            {
                if (remaining == 0) break;
                var take = Math.Min(remaining, freeCopies);
                var hold = existing.FirstOrDefault(h => h.LotId == row.LotId);
                if (hold is null)
                    ctx.KioskHolds.Add(new KioskHold { SessionId = session.Id, LotId = row.LotId, Quantity = take, UnitPrice = price, CreatedAt = Now });
                else
                    hold.Quantity += take;
                remaining -= take;
            }

            session.LastActivityAt = Now;
            ctx.SaveChanges();
            return ToSessionDto(ctx, session, settings);
        }
    }

    /// <summary>Releases up to <paramref name="quantity"/> held copies of a card group (newest holds first).</summary>
    public KioskSessionDto RemoveHold(int deviceId, string key, int quantity)
    {
        if (quantity < 1) throw new KioskException(400, "bad-quantity", "Quantity must be at least 1.");
        var (productId, condition, language, siteId, slabLotId) = ParseKey(key);
        var settings = settingsService.Get();

        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var session = CurrentSession(ctx, deviceId, settings, tracked: true)
                          ?? throw new KioskException(409, "no-session", "Your session has ended. Please start again.");

            var holds = (from h in ctx.KioskHolds
                         where h.SessionId == session.Id
                         join l in ctx.Lots on h.LotId equals l.Id
                         join c in ctx.StorageContainers on l.LocationId equals (int?)c.Id into cj
                         from c in cj.DefaultIfEmpty()
                         where l.ProductId == productId && (slabLotId == null ? l.GradingCompany == null : l.Id == slabLotId)
                               && (l.Condition ?? DefaultCondition) == condition
                               && (l.Language ?? CardLanguages.English) == language
                               && (siteId == null || (c == null ? Site.DefaultSiteId : c.SiteId) == siteId)
                         orderby h.CreatedAt descending, h.Id descending
                         select h).ToList();

            var remaining = quantity;
            foreach (var hold in holds)
            {
                if (remaining == 0) break;
                var drop = Math.Min(remaining, hold.Quantity);
                hold.Quantity -= drop;
                if (hold.Quantity == 0) ctx.KioskHolds.Remove(hold);
                remaining -= drop;
            }

            session.LastActivityAt = Now;
            ctx.SaveChanges();
            return ToSessionDto(ctx, session, settings);
        }
    }

    /// <summary>Sends the customer's pick list to the counter. The holds stay until staff finish it.</summary>
    public KioskSubmitResultDto Submit(int deviceId)
    {
        var settings = settingsService.Get();
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var session = CurrentSession(ctx, deviceId, settings, tracked: true)
                          ?? throw new KioskException(409, "no-session", "Your session has ended. Please start again.");
            var count = ctx.KioskHolds.Where(h => h.SessionId == session.Id).Sum(h => (int?)h.Quantity) ?? 0;
            if (count == 0)
                throw new KioskException(400, "empty", "Your pick list is empty.");

            session.Status = KioskSessionStatus.Queued;
            session.SubmittedAt = Now;
            session.LastActivityAt = Now;
            ctx.SaveChanges();
            return new KioskSubmitResultDto(session.Id, session.CustomerName, count);
        }
    }

    // ── Staff queue ────────────────────────────────────────────────────────────────────────────

    /// <summary>Every open pick list: submitted ones first (oldest first), then customers still browsing.
    /// <paramref name="siteIds"/> keeps the lists whose kiosk is in those sites or that hold a copy there
    /// (null = every list).</summary>
    public List<KioskQueueEntryDto> GetQueue(IReadOnlyCollection<int>? siteIds = null)
    {
        var settings = settingsService.Get();
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            ExpireIdle(ctx, settings);
        }

        using var read = dbFactory.CreateDbContext();
        var sessions = read.KioskSessions.AsNoTracking()
            .Where(s => s.Status == KioskSessionStatus.Browsing || s.Status == KioskSessionStatus.Queued || s.Status == KioskSessionStatus.Picking)
            .ToList()
            .OrderBy(s => s.Status == KioskSessionStatus.Browsing)
            .ThenBy(s => s.SubmittedAt ?? s.CreatedAt)
            .ToList();
        if (sessions.Count == 0) return [];

        var sessionIds = sessions.Select(s => s.Id).ToList();
        var devices = read.KioskDevices.AsNoTracking().ToDictionary(d => d.Id);
        var siteNames = read.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var lines = (from h in read.KioskHolds.AsNoTracking()
                     where sessionIds.Contains(h.SessionId)
                     join l in read.Lots.AsNoTracking() on h.LotId equals l.Id
                     join p in read.Products.AsNoTracking() on l.ProductId equals p.Id
                     join sc in read.StorageContainers.AsNoTracking() on l.LocationId equals sc.Id into scj
                     from sc in scj.DefaultIfEmpty()
                     select new
                     {
                         Hold = h, Lot = l, Product = p, LocationName = sc == null ? null : sc.Name,
                         SiteId = sc == null ? Site.DefaultSiteId : sc.SiteId,
                     })
                    .ToList();
        int SiteOf(KioskSession s) => devices.TryGetValue(s.DeviceId, out var d) ? d.SiteId : Site.DefaultSiteId;
        if (siteIds is not null)
        {
            var wanted = siteIds.ToHashSet();
            sessions = sessions
                .Where(s => wanted.Contains(SiteOf(s)) || lines.Any(x => x.Hold.SessionId == s.Id && wanted.Contains(x.SiteId)))
                .ToList();
            if (sessions.Count == 0) return [];
        }

        var cards = lines.Select(x => new CollectionCard
        {
            Id = x.Lot.Id,
            Game = x.Product.RequiredGame(),
            GameCardId = x.Product.GameCardId ?? "",
            Name = x.Product.Name,
            ImageUri = x.Product.ImageUri,
            IsFoil = x.Product.Foil,
        }).ToList();
        enricher.Enrich(cards, prices: false);
        var imageByLot = cards.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First().ImageUri);

        return sessions.Select(s =>
        {
            var mine = lines.Where(x => x.Hold.SessionId == s.Id)
                .OrderBy(x => x.LocationName).ThenBy(x => x.Lot.Page).ThenBy(x => x.Lot.Slot).ThenBy(x => x.Product.Name)
                .Select(x => new KioskQueueLineDto
                {
                    HoldId = x.Hold.Id,
                    LotId = x.Lot.Id,
                    // Staff pull one certain slab: its certificate is on the list.
                    Name = x.Lot.IsSlab() ? $"{x.Product.Name} ({x.Lot.SlabLabel()})" : x.Product.Name,
                    SetName = x.Product.SetName ?? "",
                    SetCode = x.Product.SetCode ?? "",
                    Number = x.Product.CollectorNumber ?? "",
                    Condition = x.Lot.IsSlab() ? x.Lot.GradeLabel() : x.Lot.Condition ?? DefaultCondition,
                    Language = x.Lot.Language ?? CardLanguages.English,
                    IsFoil = x.Product.Foil,
                    ImageUri = imageByLot.GetValueOrDefault(x.Lot.Id),
                    Quantity = x.Hold.Quantity,
                    UnitPrice = x.Hold.UnitPrice,
                    LocationId = x.Lot.LocationId,
                    LocationName = x.LocationName,
                    Page = x.Lot.Page,
                    Slot = x.Lot.Slot,
                    Section = x.Lot.Section,
                    SiteId = x.SiteId,
                    SiteName = siteNames.GetValueOrDefault(x.SiteId),
                })
                .ToList();
            return new KioskQueueEntryDto
            {
                Id = s.Id,
                CustomerName = s.CustomerName,
                Status = s.Status.ToString(),
                DeviceName = devices.GetValueOrDefault(s.DeviceId)?.Name,
                SiteId = SiteOf(s),
                SiteName = siteNames.GetValueOrDefault(SiteOf(s)),
                CreatedAt = s.CreatedAt,
                SubmittedAt = s.SubmittedAt,
                LastActivityAt = s.LastActivityAt,
                ClaimedByName = s.ClaimedByName,
                Lines = mine,
                TotalQuantity = mine.Sum(l => l.Quantity),
                TotalPrice = mine.Sum(l => l.Quantity * l.UnitPrice),
            };
        }).ToList();
    }

    /// <summary>Submitted lists nobody has claimed yet, and customers still browsing (for the nav badge) — of
    /// kiosks in <paramref name="siteIds"/> (null = every kiosk).</summary>
    public KioskQueueCountDto GetQueueCount(IReadOnlyCollection<int>? siteIds = null)
    {
        var cutoff = Now.AddMinutes(-settingsService.Get().IdleTimeoutMinutes);
        using var ctx = dbFactory.CreateDbContext();
        var sites = siteIds?.ToList();
        var open = from s in ctx.KioskSessions.AsNoTracking()
                   join d in ctx.KioskDevices.AsNoTracking() on s.DeviceId equals d.Id into dj
                   from d in dj.DefaultIfEmpty()
                   where sites == null || sites.Contains(d == null ? Site.DefaultSiteId : d.SiteId)
                   select s;
        var queued = open.Count(s => s.Status == KioskSessionStatus.Queued);
        var browsing = open.Count(s => s.Status == KioskSessionStatus.Browsing && s.LastActivityAt >= cutoff);
        return new KioskQueueCountDto(queued, browsing);
    }

    /// <summary>A staff member starts pulling the cards (taking over from anyone who claimed it before).</summary>
    public void Claim(int sessionId, int userId, string userName) => Mutate(sessionId, (_, s) =>
    {
        RequireStatus(s, KioskSessionStatus.Queued, KioskSessionStatus.Picking);
        s.Status = KioskSessionStatus.Picking;
        s.ClaimedByUserId = userId;
        s.ClaimedByName = userName;
    });

    /// <summary>Puts a claimed list back in the queue.</summary>
    public void Unclaim(int sessionId) => Mutate(sessionId, (_, s) =>
    {
        RequireStatus(s, KioskSessionStatus.Queued, KioskSessionStatus.Picking);
        s.Status = KioskSessionStatus.Queued;
        s.ClaimedByUserId = null;
        s.ClaimedByName = null;
    });

    /// <summary>Drops <paramref name="quantity"/> copies (all when null) of one held lot — the customer
    /// changed their mind, or the card couldn't be found.</summary>
    public void RemoveQueueHold(int sessionId, int holdId, int? quantity) => Mutate(sessionId, (ctx, s) =>
    {
        RequireStatus(s, KioskSessionStatus.Queued, KioskSessionStatus.Picking);
        var hold = ctx.KioskHolds.FirstOrDefault(h => h.Id == holdId && h.SessionId == sessionId)
                   ?? throw new KioskException(404, "not-found", "That card isn't on this pick list.");
        var drop = quantity is int q ? Math.Clamp(q, 1, hold.Quantity) : hold.Quantity;
        hold.Quantity -= drop;
        if (hold.Quantity == 0) ctx.KioskHolds.Remove(hold);
    });

    /// <summary>Cancels an open list and releases its holds.</summary>
    public void Cancel(int sessionId) => Mutate(sessionId, (ctx, s) =>
    {
        if (!s.IsOpen) throw new KioskException(409, "closed", "This pick list is already closed.");
        Close(ctx, s, KioskSessionStatus.Cancelled);
    });

    /// <summary>
    /// Turns a submitted pick list into a Manual order (status Created) for an existing customer or a new
    /// one, one line per held lot at the price the customer saw. The order's open lines keep the copies
    /// reserved, so the holds are released and the list is closed as Completed. Fails (nothing written)
    /// when a held lot no longer has the copies — e.g. it was sold elsewhere meanwhile.
    /// </summary>
    public KioskCreateOrderResultDto CreateOrder(int sessionId, int? customerId, string? customerName)
    {
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var session = ctx.KioskSessions.FirstOrDefault(s => s.Id == sessionId)
                          ?? throw new KioskException(404, "not-found", "Pick list not found.");
            RequireStatus(session, KioskSessionStatus.Queued, KioskSessionStatus.Picking);

            var holds = ctx.KioskHolds.Where(h => h.SessionId == sessionId).ToList();
            if (holds.Count == 0)
                throw new KioskException(400, "empty", "This pick list has no cards left.");

            var lotIds = holds.Select(h => h.LotId).ToList();
            var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionary(l => l.Id);
            var productIds = lots.Values.Select(l => l.ProductId).Distinct().ToList();
            var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);
            var committed = StockAvailability.CommittedCopies(ctx);
            var outOfStock = holds
                .Where(h => !lots.TryGetValue(h.LotId, out var lot) || lot.Quantity - committed.GetValueOrDefault(h.LotId) < h.Quantity)
                .Select(h => lots.TryGetValue(h.LotId, out var lot) && products.TryGetValue(lot.ProductId, out var p) ? p.Name : $"lot {h.LotId}")
                .ToList();
            if (outOfStock.Count > 0)
                throw new KioskException(409, "unavailable",
                    $"No longer in stock: {string.Join(", ", outOfStock)}. Remove those cards from the list first.");

            using var tx = ctx.Database.BeginTransaction();

            Customer customer;
            if (customerId is int cid)
            {
                customer = ctx.Customers.FirstOrDefault(c => c.Id == cid)
                           ?? throw new KioskException(404, "customer-not-found", "Customer not found.");
            }
            else
            {
                var name = string.IsNullOrWhiteSpace(customerName) ? session.CustomerName : customerName.Trim();
                customer = new Customer { Name = name, Notes = "Created from the customer kiosk.", CreatedAt = Now };
                ctx.Customers.Add(customer);
                ctx.SaveChanges();
            }

            var order = new Order
            {
                CustomerId = customer.Id,
                // The order is made where the kiosk stands (copies held at other sites are fetched from there).
                SiteId = DeviceSite(ctx, session.DeviceId).SiteId,
                Channel = SalesChannel.Manual,
                Status = OrderStatus.Created,
                StageKey = OrderStatus.Created.ToString().ToLowerInvariant(),
                OrderDate = Now,
                CreatedAt = Now,
                Notes = $"Kiosk pick list #{session.Id} ({session.CustomerName})",
            };
            ctx.Orders.Add(order);
            ctx.SaveChanges();

            foreach (var hold in holds)
            {
                var lot = lots[hold.LotId];
                var product = products.GetValueOrDefault(lot.ProductId);
                ctx.OrderLines.Add(OrderLineFactory.For(order.Id, lot, product, hold.Quantity, hold.UnitPrice));
            }

            Close(ctx, session, KioskSessionStatus.Completed);
            session.OrderId = order.Id;
            ctx.SaveChanges();
            tx.Commit();
            return new KioskCreateOrderResultDto(order.Id, customer.Id);
        }
    }

    // ── Availability (shared with the order editor) ───────────────────────────────────────────

    /// <summary>Copies per lot held by open kiosk sessions (idle Browsing sessions excluded), optionally
    /// leaving out one session. The order editor subtracts these so it can't sell a held card.</summary>
    public Dictionary<int, int> HeldCopies(OmniCardDbContext ctx, int? exceptSessionId = null)
    {
        var cutoff = Now.AddMinutes(-settingsService.Get().IdleTimeoutMinutes);
        return (from h in ctx.KioskHolds.AsNoTracking()
                join s in ctx.KioskSessions.AsNoTracking() on h.SessionId equals s.Id
                where (s.Status == KioskSessionStatus.Queued || s.Status == KioskSessionStatus.Picking
                       || (s.Status == KioskSessionStatus.Browsing && s.LastActivityAt >= cutoff))
                      && (exceptSessionId == null || s.Id != exceptSessionId)
                group h by h.LotId into g
                select new { LotId = g.Key, Quantity = g.Sum(h => h.Quantity) })
            .ToDictionary(x => x.LotId, x => x.Quantity);
    }

    // ── Internals ──────────────────────────────────────────────────────────────────────────────

    private const string DefaultCondition = "NM";

    internal sealed class LotRow
    {
        public int LotId { get; init; }
        public int ProductId { get; init; }
        public CardGame Game { get; init; }
        public string GameCardId { get; init; } = "";
        public string Name { get; init; } = "";
        public string SetName { get; init; } = "";
        public string SetCode { get; init; } = "";
        public string Number { get; init; } = "";
        public string Rarity { get; init; } = "";
        public string? ImageUri { get; init; }
        public string Condition { get; init; } = "";
        public string Language { get; init; } = "";
        public bool IsFoil { get; init; }
        public string? FoilType { get; init; }
        public int Quantity { get; init; }
        public int SiteId { get; init; }
        public GradingCompany? GradingCompany { get; init; }
        public string? Grade { get; init; }
        /// <summary>A slab's in-store listing price (<see cref="Load"/>); the market price is the raw card's.</summary>
        public decimal? ListPrice { get; set; }
    }

    internal sealed record CardGroup(string Key, List<LotRow> Lots, int Available, int InMyList)
    {
        public CollectionCard Card { get; } = ToCard(Lots[0]);
    }

    /// <summary>Lots stacked by printing + condition + language + site (a slab stands alone), without the groups that have nothing left
    /// (unless this customer holds some).</summary>
    private static List<CardGroup> Group(IEnumerable<LotRow> rows, Dictionary<int, int> used, Dictionary<int, int> mine) =>
        rows.GroupBy(r => GroupKey(r.ProductId, r.Condition, r.Language, r.SiteId, r.GradingCompany is null ? null : r.LotId))
            .Select(g => new CardGroup(g.Key, g.ToList(),
                g.Sum(r => Math.Max(0, r.Quantity - used.GetValueOrDefault(r.LotId))),
                g.Sum(r => mine.GetValueOrDefault(r.LotId))))
            .Where(g => g.Available > 0 || g.InMyList > 0)
            .ToList();

    /// <summary><c>price-desc</c>, <c>price-asc</c>, <c>name-desc</c>, else by name. The same card at
    /// <paramref name="homeSite"/> comes before the copies at other sites.</summary>
    internal static IEnumerable<CardGroup> Sorted(IEnumerable<CardGroup> groups, string? sort, int homeSite = Site.DefaultSiteId)
    {
        IOrderedEnumerable<CardGroup> ordered = sort switch
        {
            "price-desc" => groups.OrderByDescending(g => g.Card.MarketPrice).ThenBy(g => g.Card.Name),
            "price-asc" => groups.OrderBy(g => g.Card.MarketPrice).ThenBy(g => g.Card.Name),
            "name-desc" => groups.OrderByDescending(g => g.Card.Name).ThenBy(g => g.Card.SetName).ThenBy(g => g.Card.Number, NaturalNumberComparer.Instance),
            _ => groups.OrderBy(g => g.Card.Name).ThenBy(g => g.Card.SetName).ThenBy(g => g.Card.Number, NaturalNumberComparer.Instance),
        };
        return ordered.ThenBy(g => g.Card.Condition).ThenBy(g => g.Lots[0].SiteId != homeSite);
    }

    internal static string[] Words(string? q) =>
        (q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The kiosk's plain-word search on a loaded card: every word is in the name, set code or set name, or is
    /// the collector number. A slab's grade ("PSA 10") counts too.</summary>
    internal static bool MatchesWords(CollectionCard card, IEnumerable<string> words) =>
        words.All(w => card.Name.Contains(w, StringComparison.OrdinalIgnoreCase)
            || card.SetCode.Contains(w, StringComparison.OrdinalIgnoreCase)
            || card.SetName.Contains(w, StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.Number, w, StringComparison.OrdinalIgnoreCase)
            || (card.IsSlab() && card.GradeLabel().Contains(w, StringComparison.OrdinalIgnoreCase)));

    /// <summary>What customers see and filter by as the condition: a slab's grade.</summary>
    internal static string ConditionOf(CollectionCard card) => card.IsSlab() ? card.GradeLabel() : card.Condition;

    /// <summary>Single-card lots in the kiosk's locations that can be sold (not missing, not traded away), with the
    /// <paramref name="slabs"/> or without. Read them with <see cref="Load"/>.</summary>
    private static IQueryable<LotRow> ExposedLots(OmniCardDbContext ctx, IReadOnlyCollection<int> locationIds, bool slabs)
    {
        var ids = locationIds.ToList();
        return from l in ctx.Lots.AsNoTracking()
               where l.LocationId != null && ids.Contains(l.LocationId.Value) && l.Quantity > 0 && !l.IsMissing && !l.IsTraded
               join p in ctx.Products.AsNoTracking() on l.ProductId equals p.Id
               join c in ctx.StorageContainers.AsNoTracking() on l.LocationId equals (int?)c.Id
               where p.Category == ProductCategory.Single && (slabs || l.GradingCompany == null)
               select new LotRow
               {
                   SiteId = c.SiteId,
                   LotId = l.Id,
                   ProductId = p.Id,
                   Game = p.Game!.Value,
                   GameCardId = p.GameCardId ?? "",
                   Name = p.Name,
                   SetName = p.SetName ?? "",
                   SetCode = p.SetCode ?? "",
                   Number = p.CollectorNumber ?? "",
                   Rarity = p.Rarity ?? "",
                   ImageUri = p.ImageUri,
                   Condition = l.Condition ?? DefaultCondition,
                   Language = l.Language ?? CardLanguages.English,
                   IsFoil = p.Foil,
                   FoilType = p.FoilType,
                   Quantity = l.Quantity,
                   GradingCompany = l.GradingCompany,
                   Grade = l.Grade,
               };
    }

    /// <summary>The rows, slabs with their in-store listing price.</summary>
    private static List<LotRow> Load(OmniCardDbContext ctx, IQueryable<LotRow> query)
    {
        var rows = query.ToList();
        var slabs = rows.Where(r => r.GradingCompany is not null).ToList();
        if (slabs.Count == 0) return rows;
        var ids = slabs.Select(r => r.LotId).ToList();
        var prices = ctx.Listings.AsNoTracking()
            .Where(l => ids.Contains(l.LotId) && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked))
            .OrderBy(l => l.Id)
            .Select(l => new { l.LotId, l.ListedPrice })
            .AsEnumerable()
            .GroupBy(l => l.LotId)
            .ToDictionary(g => g.Key, g => g.Last().ListedPrice);
        foreach (var row in slabs)
            row.ListPrice = prices.TryGetValue(row.LotId, out var price) ? price : null;
        return rows;
    }

    private static CollectionCard ToCard(LotRow r) => new()
    {
        Id = r.LotId,
        Game = r.Game,
        GameCardId = r.GameCardId,
        Name = r.Name,
        SetName = r.SetName,
        SetCode = r.SetCode,
        Number = r.Number,
        Rarity = r.Rarity,
        ImageUri = r.ImageUri,
        Condition = r.Condition,
        Language = r.Language,
        IsFoil = r.IsFoil,
        FoilType = r.FoilType,
        Quantity = r.Quantity,
        GradingCompany = r.GradingCompany,
        Grade = r.Grade,
    };

    private void Enrich(IEnumerable<CardGroup> groups, bool prices, bool art = false)
    {
        var all = groups.ToList();
        var raw = all.Where(g => !g.Card.IsSlab()).Select(g => g.Card).ToList();
        if (raw.Count > 0 && (prices || art)) enricher.Enrich(raw, prices);
        var slabs = all.Where(g => g.Card.IsSlab()).ToList();
        if (slabs.Count > 0 && art) enricher.Enrich(slabs.Select(g => g.Card).ToList(), prices: false);
        if (prices)
            foreach (var slab in slabs) slab.Card.MarketPrice = slab.Lots[0].ListPrice ?? 0m;
    }

    /// <summary>A device's site and whether its customers may search other sites (the default site when the
    /// device is gone).</summary>
    private static (int SiteId, bool SearchOtherSites) DeviceSite(OmniCardDbContext ctx, int deviceId) =>
        ctx.KioskDevices.AsNoTracking().Where(d => d.Id == deviceId)
            .Select(d => new { d.SiteId, d.SearchOtherSites })
            .AsEnumerable()
            .Select(d => (d.SiteId, d.SearchOtherSites))
            .FirstOrDefault((Site.DefaultSiteId, false));

    /// <summary>The kiosk locations a device's customers browse: those in its own site, plus every other
    /// site's when <paramref name="otherSites"/> is asked for and the device allows it. No device = all.</summary>
    private static List<int> LocationsFor(OmniCardDbContext ctx, KioskSettings settings, int? deviceId, bool otherSites)
    {
        if (settings.LocationIds.Count == 0) return [];
        if (deviceId is not int id) return settings.LocationIds.ToList();
        var (site, canSearchOthers) = DeviceSite(ctx, id);
        var ids = settings.LocationIds.ToList();
        return ctx.StorageContainers.AsNoTracking()
            .Where(c => ids.Contains(c.Id) && (c.SiteId == site || (otherSites && canSearchOthers)))
            .Select(c => c.Id)
            .ToList();
    }

    /// <summary>Copies per lot nobody else may take: other customers' holds, open orders, and external listings.</summary>
    private Dictionary<int, int> UnavailableCopies(OmniCardDbContext ctx, KioskSettings settings)
    {
        var result = HeldCopies(ctx);
        StockAvailability.Add(result, StockAvailability.CommittedCopies(ctx));
        StockAvailability.Add(result, StockAvailability.CustomerHeldCopies(ctx));
        return StockAvailability.Add(result, StockAvailability.ExternallyListedCopies(ctx));
    }

    private static Dictionary<int, int> HeldBySession(OmniCardDbContext ctx, int sessionId) =>
        ctx.KioskHolds.AsNoTracking().Where(h => h.SessionId == sessionId)
            .GroupBy(h => h.LotId)
            .Select(g => new { LotId = g.Key, Quantity = g.Sum(h => h.Quantity) })
            .ToDictionary(x => x.LotId, x => x.Quantity);

    /// <summary>This device's Browsing session, unless it has gone idle past the timeout.</summary>
    private KioskSession? CurrentSession(OmniCardDbContext ctx, int deviceId, KioskSettings settings, bool tracked = false)
    {
        var cutoff = Now.AddMinutes(-settings.IdleTimeoutMinutes);
        var sessions = tracked ? ctx.KioskSessions : ctx.KioskSessions.AsNoTracking();
        return sessions
            .Where(s => s.DeviceId == deviceId && s.Status == KioskSessionStatus.Browsing && s.LastActivityAt >= cutoff)
            .OrderByDescending(s => s.Id)
            .FirstOrDefault();
    }

    /// <summary>Closes Browsing sessions idle past the timeout (call under <see cref="_sync"/>).</summary>
    private void ExpireIdle(OmniCardDbContext ctx, KioskSettings settings)
    {
        var cutoff = Now.AddMinutes(-settings.IdleTimeoutMinutes);
        var idle = ctx.KioskSessions.Where(s => s.Status == KioskSessionStatus.Browsing && s.LastActivityAt < cutoff).ToList();
        if (idle.Count == 0) return;
        foreach (var s in idle) Close(ctx, s, KioskSessionStatus.Expired);
        ctx.SaveChanges();
    }

    private void Close(OmniCardDbContext ctx, KioskSession session, KioskSessionStatus status)
    {
        session.Status = status;
        session.ActiveNameKey = null;
        session.ClosedAt = Now;
        ctx.KioskHolds.RemoveRange(ctx.KioskHolds.Where(h => h.SessionId == session.Id));
    }

    private void Mutate(int sessionId, Action<OmniCardDbContext, KioskSession> change)
    {
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var session = ctx.KioskSessions.FirstOrDefault(s => s.Id == sessionId)
                          ?? throw new KioskException(404, "not-found", "Pick list not found.");
            change(ctx, session);
            ctx.SaveChanges();
        }
    }

    private static void RequireStatus(KioskSession session, params KioskSessionStatus[] allowed)
    {
        if (!allowed.Contains(session.Status))
            throw new KioskException(409, "wrong-status", session.Status == KioskSessionStatus.Browsing
                ? "The customer hasn't sent this list to the counter yet."
                : "This pick list is already closed.");
    }

    private KioskSessionDto ToSessionDto(OmniCardDbContext ctx, KioskSession session, KioskSettings settings)
    {
        var rows = (from h in ctx.KioskHolds.AsNoTracking()
                    where h.SessionId == session.Id
                    join l in ctx.Lots.AsNoTracking() on h.LotId equals l.Id
                    join p in ctx.Products.AsNoTracking() on l.ProductId equals p.Id
                    join c in ctx.StorageContainers.AsNoTracking() on l.LocationId equals (int?)c.Id into cj
                    from c in cj.DefaultIfEmpty()
                    select new { Hold = h, Lot = l, Product = p, SiteId = c == null ? Site.DefaultSiteId : c.SiteId })
                   .ToList();
        var homeSite = DeviceSite(ctx, session.DeviceId).SiteId;
        var siteNames = rows.Any(x => x.SiteId != homeSite)
            ? ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name)
            : new Dictionary<int, string>();

        var groups = rows
            .GroupBy(x => GroupKey(x.Product.Id, x.Lot.Condition ?? DefaultCondition, x.Lot.Language ?? CardLanguages.English, x.SiteId,
                x.Lot.IsSlab() ? x.Lot.Id : null))
            .Select(g =>
            {
                var first = g.OrderBy(x => x.Hold.CreatedAt).First();
                var card = new CollectionCard
                {
                    Id = first.Lot.Id,
                    Game = first.Product.RequiredGame(),
                    GameCardId = first.Product.GameCardId ?? "",
                    Name = first.Product.Name,
                    ImageUri = first.Product.ImageUri,
                    IsFoil = first.Product.Foil,
                };
                return (Key: g.Key, First: first, Card: card, Quantity: g.Sum(x => x.Hold.Quantity),
                        Total: g.Sum(x => x.Hold.Quantity * x.Hold.UnitPrice));
            })
            .OrderBy(g => g.First.Hold.CreatedAt)
            .ToList();
        if (groups.Count > 0) enricher.Enrich(groups.Select(g => g.Card).ToList(), prices: false);

        var items = groups.Select(g => new KioskSessionItemDto
        {
            Key = g.Key,
            Name = g.First.Product.Name,
            SetName = g.First.Product.SetName ?? "",
            SetCode = g.First.Product.SetCode ?? "",
            Number = g.First.Product.CollectorNumber ?? "",
            Condition = g.First.Lot.IsSlab() ? g.First.Lot.GradeLabel() : g.First.Lot.Condition ?? DefaultCondition,
            Language = g.First.Lot.Language ?? CardLanguages.English,
            IsFoil = g.First.Product.Foil,
            ImageUri = g.Card.ImageUri,
            Quantity = g.Quantity,
            UnitPrice = settings.ShowPrices && g.First.Hold.UnitPrice > 0 ? g.First.Hold.UnitPrice : null,
            SiteName = g.First.SiteId != homeSite ? siteNames.GetValueOrDefault(g.First.SiteId) : null,
        }).ToList();

        return new KioskSessionDto
        {
            Id = session.Id,
            CustomerName = session.CustomerName,
            Status = session.Status.ToString(),
            Items = items,
            TotalQuantity = groups.Sum(g => g.Quantity),
            TotalPrice = settings.ShowPrices ? groups.Sum(g => g.Total) : null,
        };
    }

    internal static string GroupKey(int productId, string condition, string language, int siteId, int? slabLotId = null) =>
        $"{productId}|{condition}|{language}|{siteId}" + (slabLotId is int lot ? $"|{lot}" : "");

    /// <summary>A card group key; one from before sites has no site part (null = the kiosk's own site), and only a slab's
    /// names its lot.</summary>
    private static (int ProductId, string Condition, string Language, int? SiteId, int? SlabLotId) ParseKey(string? key)
    {
        var parts = (key ?? "").Split('|');
        if (parts.Length is not (3 or 4 or 5) || !int.TryParse(parts[0], out var productId))
            throw new KioskException(400, "bad-key", "Unknown card.");
        int? siteId = null, slabLotId = null;
        if (parts.Length >= 4)
        {
            if (!int.TryParse(parts[3], out var site)) throw new KioskException(400, "bad-key", "Unknown card.");
            siteId = site;
        }
        if (parts.Length == 5)
        {
            if (!int.TryParse(parts[4], out var lot)) throw new KioskException(400, "bad-key", "Unknown card.");
            slabLotId = lot;
        }
        return (productId, parts[1], parts[2], siteId, slabLotId);
    }

    private static string EscapeLike(string term) =>
        term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");

    /// <summary>Orders collector numbers numerically where they are numbers ("2" before "10").</summary>
    private sealed class NaturalNumberComparer : IComparer<string>
    {
        public static readonly NaturalNumberComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            if (int.TryParse(x, out var a) && int.TryParse(y, out var b)) return a.CompareTo(b);
            return string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
        }
    }
}
