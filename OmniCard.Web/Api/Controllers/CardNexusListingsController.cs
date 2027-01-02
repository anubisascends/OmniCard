using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardNexus;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CardNexus;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Api.Controllers;

/// <summary>What the store sells on CardNexus. Changes are only noted here; <see cref="CardNexusStockSync"/> sends them.</summary>
[Route("api/cardnexus/listings")]
[ServerEditionOnly]
public sealed class CardNexusListingsController(
    CardNexusStockSync sync, CardNexusStockSignal signal, CardNexusSettingsService settings, SellableStockService stock,
    CounterSettingsService counter, CardNexusExchange exchange, IDbContextFactory<OmniCardDbContext> factory, RequestSiteAccess siteAccess,
    TimeProvider clock) : ApiControllerBase
{
    private const int MaxLots = 5000;
    private const decimal MaxPrice = 1_000_000m;

    [HttpGet]
    [RequirePermission(Permissions.SalesListingsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public ActionResult<CardNexusListingPageDto> List([FromQuery] int? siteId = null, [FromQuery] string? q = null,
        [FromQuery] string? status = null, [FromQuery] int skip = 0, [FromQuery] int take = 50)
    {
        take = Math.Clamp(take, 1, 200);
        skip = Math.Max(0, skip);
        using var ctx = factory.CreateDbContext();
        var scope = siteAccess.Current.ScopeTo(siteId);
        var lots = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, scope);
        var rows = (from row in ctx.CardNexusListings.AsNoTracking()
                    join lot in lots on row.LotId equals lot.Id
                    join product in ctx.Products.AsNoTracking() on lot.ProductId equals product.Id
                    select new Row { Listing = row, Lot = lot, Product = product });
        foreach (var word in (q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(10))
            rows = rows.Where(r => r.Product!.Name.Contains(word) || (r.Product.SetCode ?? "").Contains(word) || r.Product.CollectorNumber == word);
        var all = rows.OrderBy(r => r.Product!.Name).ThenBy(r => r.Listing.Id).AsEnumerable().ToList();
        // Copies that are gone belong to no site: only somebody who sees every site is shown their lines.
        if (scope is null && string.IsNullOrWhiteSpace(q))
            all.AddRange(ctx.CardNexusListings.AsNoTracking().Where(l => !ctx.Lots.Any(x => x.Id == l.LotId)).Select(l => new Row { Listing = l }).ToList());

        var counts = all.GroupBy(r => CardNexusListingStatus.Of(r.Listing)).ToDictionary(g => g.Key, g => g.Count());
        if (!string.IsNullOrEmpty(status)) all = all.Where(r => CardNexusListingStatus.Of(r.Listing) == status).ToList();
        var page = all.Skip(skip).Take(take).ToList();

        var reserved = stock.ReservedCopies(ctx);
        var places = ctx.StorageContainers.AsNoTracking().Where(c => page.Select(p => p.Lot!.LocationId).Contains(c.Id)).ToDictionary(c => c.Id);
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var active = settings.Active();
        return new CardNexusListingPageDto(all.Count, skip, take, page.Select(r =>
        {
            var place = r.Lot?.LocationId is int id ? places.GetValueOrDefault(id) : null;
            var single = r.Product?.Category == ProductCategory.Single;
            return new CardNexusListingDto
            {
                LotId = r.Listing.LotId,
                Name = r.Product?.Name,
                SetCode = r.Product?.SetCode,
                CollectorNumber = r.Product?.CollectorNumber,
                Condition = single ? r.Lot!.Condition : null,
                IsFoil = single && r.Product!.Foil,
                Language = single ? r.Lot!.Language : null,
                Slab = r.Lot?.SlabLabel(),
                ImageUri = r.Product?.ImageUri,
                IsSingle = single,
                LocationName = place?.Name,
                SiteName = r.Lot is null ? null : sites.GetValueOrDefault(place?.SiteId ?? Site.DefaultSiteId),
                CustomId = r.Listing.CustomId,
                Status = CardNexusListingStatus.Of(r.Listing),
                Free = r.Lot is { IsMissing: false, IsTraded: false } lot ? Math.Max(0, lot.Quantity - reserved.GetValueOrDefault(lot.Id)) : 0,
                OnCardNexus = Math.Max(0, r.Listing.LastSyncedQuantity),
                Price = r.Listing.Price,
                TargetPrice = r.Listing.TargetPrice,
                ListedPrice = r.Listing.ListedPrice,
                Currency = r.Listing.ListedCurrency ?? active.FirstOrDefault(a => a.Id == r.Listing.SettingsId)?.SellerCurrency,
                ErrorCode = r.Listing.ErrorCode,
                Error = r.Listing.Error,
                SettleUntil = r.Listing.SettleUntil > clock.GetUtcNow().UtcDateTime ? Utc(r.Listing.SettleUntil) : null,
                LastSyncedAt = Utc(r.Listing.LastSyncedAt),
            };
        }).ToList(), counts, AccountDtos(active, siteId, sites));
    }

    /// <summary>The accounts copies of the site (of every readable site, without one) are sold through.</summary>
    [HttpGet("accounts")]
    [RequirePermission(Permissions.SalesListingsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public ActionResult<IReadOnlyList<CardNexusListingAccountDto>> AccountsOf([FromQuery] int? siteId = null)
    {
        using var ctx = factory.CreateDbContext();
        return AccountDtos(settings.Active(), siteId, ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name));
    }

    private List<CardNexusListingAccountDto> AccountDtos(IReadOnlyList<CardNexusSettings> active, int? siteId, Dictionary<int, string> sites) =>
        Accounts(active, siteId, siteAccess.Current.CanRead).Select(a => new CardNexusListingAccountDto(a.Id, a.SiteId,
            a.SiteId is int own ? sites.GetValueOrDefault(own) : null, a.SellerUsername, a.SellerCurrency, Utc(a.LastStockSyncAt), a.LastStockSyncError,
            a.NightlyReconcile)).ToList();

    private sealed class Row
    {
        public required CardNexusListing Listing { get; init; }
        public InventoryLot? Lot { get; init; }
        public Product? Product { get; init; }
    }

    /// <summary>What the copies would be offered at (the List on CardNexus dialog).</summary>
    [HttpPost("preview")]
    [RequirePermission(Permissions.SalesListingsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Lots = "LotIds")]
    public async Task<ActionResult<IReadOnlyList<CardNexusPreviewItemDto>>> Preview([FromBody] CardNexusLotsRequest request, CancellationToken ct)
    {
        if (TooMany(request.LotIds.Count) is { } refusal) return refusal;
        var active = settings.Active();
        var rates = new Dictionary<string, decimal?>();
        foreach (var currency in active.Select(a => a.SellerCurrency).OfType<string>().Distinct()) rates[currency] = await exchange.TodayAsync(currency, ct);
        var percent = counter.Get();
        var found = request.LotIds.Distinct().Chunk(500).SelectMany(ids => stock.FindMany(ids, percent.ConditionPercent)).ToDictionary();
        using var ctx = factory.CreateDbContext();
        var listed = request.LotIds.Distinct().Chunk(1000)
            .SelectMany(ids => ctx.CardNexusListings.AsNoTracking().Where(l => ids.Contains(l.LotId)).ToList()).ToDictionary(l => l.LotId);
        return request.LotIds.Distinct().Where(found.ContainsKey).Select(id =>
        {
            var copy = found[id];
            var row = listed.GetValueOrDefault(id);
            var account = CardNexusStockSync.AccountOf(active, copy.SiteId);
            decimal? price = copy.Price > 0m ? copy.Price : null;
            var rate = account?.SellerCurrency is { } currency ? rates[currency] : 1m;
            return new CardNexusPreviewItemDto(id, copy.Name, copy.SetCode, copy.CollectorNumber, copy.Condition, copy.IsFoil, copy.Language)
            {
                Free = copy.Available,
                StorePrice = price,
                OmniCardPrice = price is decimal p && rate is decimal r ? CardNexusExchange.FromStore(p, r) : null,
                Price = row?.Price,
                IsListed = row is { IsListed: true },
                Connected = account is not null,
                Currency = account?.SellerCurrency,
            };
        }).ToList();
    }

    /// <summary>Lists copies, or changes the price of ones listed already.</summary>
    [HttpPost]
    [RequirePermission(Permissions.SalesListingsCreate)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotIds")]
    public IActionResult Upsert([FromBody] ListOnCardNexusRequest request)
    {
        if (TooMany(request.Items.Count) is { } refusal) return refusal;
        if (request.Items.Any(i => !IsPrice(i.Price))) return BadPrice();
        if (settings.Active().Count == 0)
            return Conflict(new { error = "CardNexus isn't connected, or is turned off (Administration ▸ CardNexus).", reason = "notConnected" });
        var actor = Actor();
        var now = clock.GetUtcNow().UtcDateTime;
        using var ctx = factory.CreateDbContext();
        foreach (var chunk in request.Items.DistinctBy(i => i.LotId).Chunk(500))
        {
            var ids = chunk.Select(i => i.LotId).ToList();
            var rows = ctx.CardNexusListings.Where(l => ids.Contains(l.LotId)).ToDictionary(l => l.LotId);
            var lots = (from lot in ctx.Lots.AsNoTracking()
                        where ids.Contains(lot.Id)
                        join product in ctx.Products.AsNoTracking() on lot.ProductId equals product.Id
                        select new { lot.Id, product.Name, Single = product.Category == ProductCategory.Single }).ToDictionary(l => l.Id);
            foreach (var item in chunk)
            {
                if (!lots.TryGetValue(item.LotId, out var lot)) continue;
                if (!rows.TryGetValue(item.LotId, out var row))
                    ctx.CardNexusListings.Add(row = new CardNexusListing
                    {
                        LotId = lot.Id, CustomId = CardNexusCustomId.For(lot.Id, lot.Single), CreatedAt = now,
                    });
                row.IsListed = true;
                SetPrice(ctx, row, item.Price, lot.Name, actor);
            }
        }
        return Save(ctx);
    }

    public sealed record PriceRequest(decimal? Price);

    [HttpPut("{lotId:int}")]
    [RequirePermission(Permissions.SalesListingsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "lotId")]
    public IActionResult Reprice(int lotId, [FromBody] PriceRequest request)
    {
        if (!IsPrice(request.Price)) return BadPrice();
        var actor = Actor();
        using var ctx = factory.CreateDbContext();
        if (ctx.CardNexusListings.FirstOrDefault(l => l.LotId == lotId) is not { } row) return NotFound(new { error = "Not listed on CardNexus." });
        var name = (from lot in ctx.Lots where lot.Id == lotId join p in ctx.Products on lot.ProductId equals p.Id select p.Name).FirstOrDefault();
        SetPrice(ctx, row, request.Price, name ?? row.CustomId, actor);
        return Save(ctx);
    }

    /// <summary>Takes copies off CardNexus.</summary>
    [HttpPost("delist")]
    [RequirePermission(Permissions.SalesListingsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotIds")]
    public IActionResult Delist([FromBody] CardNexusLotsRequest request)
    {
        if (TooMany(request.LotIds.Count) is { } refusal) return refusal;
        using var ctx = factory.CreateDbContext();
        foreach (var ids in request.LotIds.Distinct().Chunk(1000))
            ctx.CardNexusListings.Where(l => ids.Contains(l.LotId)).ExecuteUpdate(s => s
                .SetProperty(l => l.IsListed, false).SetProperty(l => l.NextAttemptAt, (DateTime?)null));
        signal.Wake();
        return NoContent();
    }

    /// <summary>Sends what is waiting now, also what was put off after a refusal (just <paramref name="request"/>'s lots, or
    /// everything).</summary>
    [HttpPost("sync")]
    [RequirePermission(Permissions.SalesListingsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotIds")]
    public IActionResult Sync([FromBody] CardNexusLotsRequest request)
    {
        // Without lots nothing that waits for a reason is hurried.
        if (request.LotIds.Count > 0) sync.RetryNow(request.LotIds);
        signal.Wake();
        return NoContent();
    }

    /// <summary>Takes over lines already for sale on CardNexus that carry OmniCard's ids.</summary>
    [HttpPost("link")]
    [RequirePermission(Permissions.SalesListingsCreate)]
    public async Task<ActionResult<CardNexusLinkResultDto>> Link([FromBody] CardNexusReconcileRequest request, CancellationToken ct)
    {
        if (Account(request.SettingsId) is not { } account) return NotFound(new { error = "Not found." });
        try
        {
            var (linked, unknown) = await sync.LinkAsync(account, ct);
            return new CardNexusLinkResultDto(linked, unknown);
        }
        catch (CardNexusSettingsException ex)
        {
            return Conflict(new { error = ex.Message, reason = "notConnected" });
        }
        catch (CardNexusApiException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = CardNexusSettingsService.Describe(ex), reason = "cardNexusRefused" });
        }
    }

    /// <summary>Replaces the account's whole CardNexus stock by OmniCard's, in the background.</summary>
    [HttpPost("reconcile")]
    [RequirePermission(Permissions.SalesListingsEdit)]
    public ActionResult<CardNexusJobDto> Reconcile([FromBody] CardNexusReconcileRequest request)
    {
        if (Account(request.SettingsId) is not { } account) return NotFound(new { error = "Not found." });
        var actor = Actor();
        var job = sync.RequestReconcile(account, actor.Name);
        AuditLog.Write(factory, AuditKinds.CardNexus, actor, "CardNexus reconciliation started: the account's whole stock is replaced by OmniCard's.",
            siteId: account.SiteId, details: new { jobId = job.Id });
        return ToDto(job, null);
    }

    [HttpGet("jobs")]
    [RequirePermission(Permissions.SalesListingsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public ActionResult<IReadOnlyList<CardNexusJobDto>> Jobs([FromQuery] int? siteId = null)
    {
        using var ctx = factory.CreateDbContext();
        var accounts = Accounts(settings.Active(), siteId, siteAccess.Current.CanRead).ToDictionary(a => a.Id, a => a.SiteId);
        var ids = accounts.Keys.ToList();
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        return ctx.CardNexusBulkJobs.AsNoTracking().Where(j => ids.Contains(j.SettingsId)).OrderByDescending(j => j.Id).Take(20).ToList()
            .Select(j => ToDto(j, accounts[j.SettingsId] is int site ? sites.GetValueOrDefault(site) : null)).ToList();
    }

    /// <summary>The lines CardNexus refused in a reconciliation.</summary>
    [HttpGet("jobs/{id:int}/errors")]
    [RequirePermission(Permissions.SalesListingsView)]
    public ActionResult<IReadOnlyList<CardNexusJobErrorDto>> JobErrors(int id)
    {
        using var ctx = factory.CreateDbContext();
        var job = ctx.CardNexusBulkJobs.AsNoTracking().FirstOrDefault(j => j.Id == id);
        var accounts = Accounts(settings.Active(), null, siteAccess.Current.CanRead);
        if (job is null || accounts.All(a => a.Id != job.SettingsId)) return NotFound(new { error = "Not found." });
        var errors = job.ErrorsJson is null ? [] : JsonSerializer.Deserialize<List<CardNexusJobRowError>>(job.ErrorsJson)!.Take(1000).ToList();
        var lotIds = errors.Where(e => e.LotId is not null).Select(e => e.LotId!.Value).Distinct().ToList();
        // A copy in a site the user can't see keeps its error, without its name.
        var names = (from lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteAccess.Current.ScopeTo(null))
                     where lotIds.Contains(lot.Id)
                     join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                     select new { lot.Id, p.Name }).ToDictionary(x => x.Id, x => x.Name);
        return errors.Select(e => new CardNexusJobErrorDto(e.LotId, e.LotId is int lot ? names.GetValueOrDefault(lot) : null, e.Code, e.Message)).ToList();
    }

    // ── Helpers ──

    /// <summary>The accounts used at a site, or without one the store's and those of the sites the user may use.</summary>
    private static IEnumerable<CardNexusSettings> Accounts(IReadOnlyList<CardNexusSettings> active, int? siteId, Func<int, bool> may) =>
        siteId is int site ? CardNexusStockSync.AccountOf(active, site) is { } used ? [used] : []
        : active.Where(a => a.SiteId is not int own || may(own));

    private CardNexusSettings? Account(int id) => Accounts(settings.Active(), null, siteAccess.Current.CanWrite).FirstOrDefault(a => a.Id == id);

    private static void SetPrice(OmniCardDbContext ctx, CardNexusListing row, decimal? price, string name, AuditActor actor)
    {
        if (row.Price != price)
            AuditLog.Add(ctx, AuditKinds.CardNexus, actor,
                price is null ? $"CardNexus price of {name} follows OmniCard again." : $"CardNexus price of {name} set to {price:0.00}.",
                amount: price, details: new { lotId = row.LotId, before = row.Price, after = price });
        row.Price = price;
        row.TargetPrice = price;
        // Whatever was refused may be right now.
        row.NextAttemptAt = null;
    }

    private IActionResult Save(OmniCardDbContext ctx)
    {
        try
        {
            ctx.SaveChanges();
        }
        catch (DbUpdateException)
        {
            return Conflict(new { error = "Someone else changed these listings at the same moment. Try again." });
        }
        signal.Wake();
        return NoContent();
    }

    private static bool IsPrice(decimal? price) => price is null || (price > 0m && price <= MaxPrice && decimal.Round(price.Value, 2) == price);

    private BadRequestObjectResult BadPrice() => BadRequest(new { error = "A price is more than 0, with two decimals at most." });

    private BadRequestObjectResult? TooMany(int count) =>
        count is 0 or > MaxLots ? BadRequest(new { error = $"Pick between 1 and {MaxLots} copies." }) : null;

    private AuditActor Actor() => AuditActor.Of(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");

    private static CardNexusJobDto ToDto(CardNexusBulkJob j, string? siteName) => new()
    {
        Id = j.Id, SettingsId = j.SettingsId, SiteName = siteName, Status = JsonNamingPolicy.CamelCase.ConvertName(j.Status.ToString()),
        IsNightly = j.IsNightly, StartedBy = j.StartedBy, StartedAt = Utc(j.StartedAt)!.Value, CompletedAt = Utc(j.CompletedAt),
        Total = j.Total, Succeeded = j.Succeeded, Failed = j.Failed, Error = j.Error, HasRowErrors = j.ErrorsJson is not null,
    };

    private static DateTime? Utc(DateTime? d) => d is DateTime v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;
}
