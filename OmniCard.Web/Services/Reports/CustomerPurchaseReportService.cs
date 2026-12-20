using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Services.Reports;

/// <summary>
/// Reports ▸ Customer purchases: who bought what, one row per order line, searched by customer and/or product and
/// filtered, sorted and paged in SQL. Open counter carts aren't purchases yet and never show; cancelled orders show
/// only when asked for, and a voided sale (a whole same-day return) is marked. An imported order with no lines is
/// one row of its own (<c>Imported</c>), so a customer's history keeps it; it has no product to match.
/// </summary>
public sealed class CustomerPurchaseReportService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SalesReportService reports,
    CounterSettingsService? counterSettings = null)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;
    public static readonly string[] Statuses = ["active", "sold", "open", "cancelled", "all"];
    public static readonly string[] Sorts = ["date", "customer", "product", "quantity", "price", "total", "order"];

    /// <summary>One order line (or line-less imported order) with what the search and the table need.</summary>
    internal sealed class Flat
    {
        public int OrderId { get; init; }
        public string? OrderNumber { get; init; }
        public DateTime OrderDate { get; init; }
        public OrderStatus Status { get; init; }
        public bool IsPreOrder { get; init; }
        public SalesChannel Channel { get; init; }
        public int SiteId { get; init; }
        public DateTime? CompletedAt { get; init; }
        public int CustomerId { get; init; }
        public string? CustomerName { get; init; }
        public string? CustomerEmail { get; init; }
        public string? CustomerPhone { get; init; }
        public string? CustomerUsername { get; init; }
        public int? LineId { get; init; }
        public string? Name { get; init; }
        public string? Set { get; init; }
        public string? Condition { get; init; }
        public bool Foil { get; init; }
        public string? FoilType { get; init; }
        public string? Language { get; init; }
        public bool IsAdHoc { get; init; }
        public bool IsGiftCard { get; init; }
        public ProductCategory? Category { get; init; }
        public string? Upc { get; init; }
        public int Quantity { get; init; }
        public decimal UnitPrice { get; init; }
        public decimal Total { get; init; }
    }

    public CustomerPurchaseReportDto Search(CustomerPurchaseRequest request, IReadOnlyCollection<int>? siteIds)
    {
        var status = string.IsNullOrWhiteSpace(request.Status) ? "active" : request.Status.Trim().ToLowerInvariant();
        if (!Statuses.Contains(status)) throw new ReportRequestException($"Unknown status '{request.Status}'.");
        var sort = string.IsNullOrWhiteSpace(request.Sort) ? "date" : request.Sort.Trim().ToLowerInvariant();
        if (!Sorts.Contains(sort)) throw new ReportRequestException($"Unknown sort '{request.Sort}'.");
        var descending = string.IsNullOrWhiteSpace(request.Dir)
            ? sort is "date" or "quantity" or "price" or "total" or "order"
            : request.Dir.Trim().ToLowerInvariant() switch
            {
                "asc" => false,
                "desc" => true,
                _ => throw new ReportRequestException($"Unknown sort direction '{request.Dir}'."),
            };
        if (request.From is DateOnly f && request.To is DateOnly t && t < f)
            throw new ReportRequestException("The end date is before the start date.");
        var page = Math.Max(0, request.Page);
        var pageSize = request.PageSize <= 0 ? DefaultPageSize : Math.Min(request.PageSize, MaxPageSize);

        using var ctx = dbFactory.CreateDbContext();
        var query = Filtered(ctx, request, status, siteIds);

        var summary = query
            .GroupBy(_ => 1)
            .Select(g => new { Lines = g.Count(), Quantity = g.Sum(x => x.Quantity), Total = g.Sum(x => x.Total) })
            .FirstOrDefault();
        var orders = query.Select(x => x.OrderId).Distinct().Count();
        var customers = query.Select(x => x.CustomerId).Distinct().Count();

        var pageRows = Sorted(query, sort, descending).Skip(page * pageSize).Take(pageSize).ToList();

        var lineIds = pageRows.Where(r => r.LineId is not null).Select(r => r.LineId!.Value).ToList();
        var returnedOf = ctx.OrderReturnLines.AsNoTracking()
            .Where(r => lineIds.Contains(r.OrderLineId))
            .GroupBy(r => r.OrderLineId)
            .Select(g => new { LineId = g.Key, Quantity = g.Sum(r => r.Quantity) })
            .ToDictionary(x => x.LineId, x => x.Quantity);
        var orderIds = pageRows.Select(r => r.OrderId).Distinct().ToList();
        var voided = ctx.OrderReturns.AsNoTracking()
            .Where(r => r.IsVoid && orderIds.Contains(r.OrderId))
            .Select(r => r.OrderId).Distinct().ToHashSet();
        // Returned copies over the whole result, not only this page.
        var matchedLineIds = query.Where(x => x.LineId != null).Select(x => x.LineId!.Value);
        var returned = ctx.OrderReturnLines.AsNoTracking()
            .Where(r => matchedLineIds.Contains(r.OrderLineId))
            .Sum(r => (int?)r.Quantity) ?? 0;

        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var walkIn = counterSettings?.WalkInCustomerId(ctx);
        string? customerName = request.CustomerId is int id
            ? ctx.Customers.AsNoTracking().Where(c => c.Id == id).Select(c => c.Name).FirstOrDefault()
            : null;

        var rows = pageRows.Select(r => new CustomerPurchaseRowDto(
            r.LineId, r.OrderId, r.OrderNumber, AsUtc(r.OrderDate), r.Status.ToString(), r.IsPreOrder, voided.Contains(r.OrderId),
            r.Channel.ToString(), r.CustomerId, r.CustomerName, r.CustomerEmail, walkIn == r.CustomerId,
            r.Name, r.Set, r.Condition, r.Foil, r.FoilType, r.Language, KindOf(r), r.Quantity,
            r.LineId is int lineId ? returnedOf.GetValueOrDefault(lineId) : 0, r.UnitPrice, r.Total,
            r.SiteId, siteNames.GetValueOrDefault(r.SiteId))).ToList();

        return new CustomerPurchaseReportDto(rows, page, pageSize,
            new CustomerPurchaseSummaryDto(summary?.Lines ?? 0, orders, customers, summary?.Quantity ?? 0, returned, summary?.Total ?? 0m),
            customerName);
    }

    /// <summary>The rows <paramref name="request"/> matches (unsorted, unpaged): built in SQL from start to end.</summary>
    internal IQueryable<Flat> Filtered(OmniCardDbContext ctx, CustomerPurchaseRequest request, string status, IReadOnlyCollection<int>? siteIds)
    {
        var query = Lines(ctx);

        if (siteIds is not null)
        {
            var sites = siteIds.ToList();
            query = query.Where(x => sites.Contains(x.SiteId));
        }
        query = status switch
        {
            "sold" => query.Where(x => x.Status == OrderStatus.Shipped || x.Status == OrderStatus.Completed),
            "open" => query.Where(x => x.Status == OrderStatus.Created || x.Status == OrderStatus.Packed),
            "cancelled" => query.Where(x => x.Status == OrderStatus.Cancelled),
            "all" => query,
            _ => query.Where(x => x.Status != OrderStatus.Cancelled),
        };
        if (request.From is DateOnly from)
        {
            var fromUtc = reports.Range(from, from).FromUtc;
            query = query.Where(x => x.OrderDate >= fromUtc);
        }
        if (request.To is DateOnly to)
        {
            var toUtc = reports.Range(to, to).ToUtc;
            query = query.Where(x => x.OrderDate < toUtc);
        }
        if (request.CustomerId is int customerId)
            query = query.Where(x => x.CustomerId == customerId);
        foreach (var word in Words(request.Customer))
            query = query.Where(x => (x.CustomerName != null && x.CustomerName.Contains(word))
                                     || (x.CustomerEmail != null && x.CustomerEmail.Contains(word))
                                     || (x.CustomerPhone != null && x.CustomerPhone.Contains(word))
                                     || (x.CustomerUsername != null && x.CustomerUsername.Contains(word)));
        var product = request.Product?.Trim();
        if (!string.IsNullOrEmpty(product))
        {
            // A scanned UPC (one word of digits) finds its product even though the name doesn't hold it.
            var upc = product.Length >= 6 && product.All(char.IsDigit) ? product : null;
            foreach (var word in Words(product))
                query = query.Where(x => (x.Name != null && x.Name.Contains(word)) || (x.Set != null && x.Set.Contains(word))
                                         || (upc != null && x.Upc == upc));
        }
        return query;
    }

    /// <summary>Every order line with its order, customer and product (the line's, else its lot's), plus one row per
    /// imported order without lines. Open counter carts are left out: nothing is bought until the sale completes.</summary>
    private static IQueryable<Flat> Lines(OmniCardDbContext ctx) =>
        from o in ctx.Orders.AsNoTracking()
        where !(o.Channel == SalesChannel.Counter && o.Status == OrderStatus.Created && o.CompletedAt == null && !o.IsPreOrder)
        join c in ctx.Customers.AsNoTracking() on o.CustomerId equals c.Id into customers
        from c in customers.DefaultIfEmpty()
        join l in ctx.OrderLines.AsNoTracking() on o.Id equals l.OrderId into lines
        from l in lines.DefaultIfEmpty()
        where l != null || o.ImportedProductValue != null
        join p in ctx.Products.AsNoTracking() on l.ProductId equals (int?)p.Id into products
        from p in products.DefaultIfEmpty()
        join lot in ctx.Lots.AsNoTracking() on l.LotId equals (int?)lot.Id into lots
        from lot in lots.DefaultIfEmpty()
        join lp in ctx.Products.AsNoTracking() on (int?)lot.ProductId equals (int?)lp.Id into lotProducts
        from lp in lotProducts.DefaultIfEmpty()
        select new Flat
        {
            OrderId = o.Id,
            OrderNumber = o.OrderNumber,
            OrderDate = o.OrderDate,
            Status = o.Status,
            IsPreOrder = o.IsPreOrder,
            Channel = o.Channel,
            SiteId = o.SiteId,
            CompletedAt = o.CompletedAt,
            CustomerId = o.CustomerId,
            CustomerName = c.Name,
            CustomerEmail = c.Email,
            CustomerPhone = c.Phone,
            CustomerUsername = c.TcgPlayerUsername,
            LineId = l != null ? (int?)l.Id : null,
            Name = l != null ? l.NameSnapshot : null,
            Set = l != null ? l.SetSnapshot : null,
            Condition = l != null ? l.ConditionSnapshot : null,
            Foil = l != null && l.IsFoilSnapshot,
            FoilType = l != null ? l.FoilTypeSnapshot : null,
            Language = l != null ? l.LanguageSnapshot : null,
            IsAdHoc = l != null && l.IsAdHoc,
            IsGiftCard = l != null && l.GiftCardId != null,
            Category = p != null ? (ProductCategory?)p.Category : lp != null ? (ProductCategory?)lp.Category : null,
            Upc = p != null ? p.Upc : lp != null ? lp.Upc : null,
            Quantity = l != null ? l.Quantity : o.ImportedItemCount ?? 0,
            UnitPrice = l != null ? l.UnitSalePrice : 0m,
            Total = l != null ? l.Quantity * l.UnitSalePrice - l.DiscountAmount - l.CartDiscountShare : o.ImportedProductValue ?? 0m,
        };

    internal static IQueryable<Flat> Sorted(IQueryable<Flat> query, string sort, bool descending)
    {
        IOrderedQueryable<Flat> ordered = sort switch
        {
            "customer" => descending ? query.OrderByDescending(x => x.CustomerName) : query.OrderBy(x => x.CustomerName),
            "product" => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name),
            "quantity" => descending ? query.OrderByDescending(x => x.Quantity) : query.OrderBy(x => x.Quantity),
            "price" => descending ? query.OrderByDescending(x => x.UnitPrice) : query.OrderBy(x => x.UnitPrice),
            "total" => descending ? query.OrderByDescending(x => x.Total) : query.OrderBy(x => x.Total),
            "order" => descending ? query.OrderByDescending(x => x.OrderId) : query.OrderBy(x => x.OrderId),
            _ => descending ? query.OrderByDescending(x => x.OrderDate) : query.OrderBy(x => x.OrderDate),
        };
        // Newest orders first within a tie, their lines in the order they were added: a stable page order.
        return ordered.ThenByDescending(x => x.OrderDate).ThenByDescending(x => x.OrderId).ThenBy(x => x.LineId);
    }

    private static string KindOf(Flat r) =>
        r.LineId is null ? "Imported"
        : r.IsGiftCard ? "GiftCard"
        : r.IsAdHoc ? "AdHoc"
        : r.Category is ProductCategory.Single ? "Single"
        : r.Category is not null ? "Sealed"
        : "Other";

    private static IEnumerable<string> Words(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
