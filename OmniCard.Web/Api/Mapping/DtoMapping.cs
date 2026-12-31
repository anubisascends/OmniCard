using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Sets;
using OmniCard.Shared.Storage;
using OmniCard.CardMatching.Search;
using OmniCard.Collection.Lists;

namespace OmniCard.Web.Api.Mapping;

/// <summary>Maps internal domain models to the client-facing API DTOs, so MVVM/EF types never
/// leak into JSON responses.</summary>
public static class DtoMapping
{
    public static string GameId(CardGame game) => game.ToString();

    /// <summary>The game id of a product's game; null for a general retail product (no game).</summary>
    public static string? GameId(CardGame? game) => game?.ToString();

    public static string GameDisplayName(CardGame game) => game.DisplayName();

    public static GameDto ToDto(CardGame game) => new(GameId(game), GameDisplayName(game));

    public static SearchSchemaDto ToDto(SearchSchema schema, string game) =>
        new(game, schema.Fields.Select(ToDto).ToList());

    public static SearchFieldDto ToDto(SearchFieldDefinition f) => new(
        f.Canonical,
        f.Aliases.ToList(),
        f.ValueAliases.Select(kv => $"{kv.Key}={kv.Value}").ToList(),
        f.Description,
        f.Example,
        f.Kind switch
        {
            SearchFieldKind.Core => "core",
            SearchFieldKind.GameSpecific => "game",
            _ => "special",
        })
    {
        Ops = f.SupportedOps.Select(Services.Search.SearchContexts.OpToken).ToList(),
        ValueKind = char.ToLowerInvariant(f.EffectiveValueKind.ToString()[0]) + f.EffectiveValueKind.ToString()[1..],
        Choices = f.EffectiveChoices,
    };

    public static string ContainerTypeDisplay(ContainerType type) => type switch
    {
        ContainerType.Bulk => "Bulk",
        ContainerType.Binder => "Binder",
        ContainerType.Box => "Box",
        ContainerType.DeckBox => "Deck Box",
        ContainerType.DisplayCase => "Display Case",
        _ => type.ToString(),
    };

    public static CardDto ToDto(CollectionCard c) => new()
    {
        Id = c.Id,
        Game = GameId(c.Game),
        GameCardId = c.GameCardId,
        Name = c.Name,
        SetName = c.SetName,
        SetCode = c.SetCode,
        Number = c.Number,
        Rarity = c.Rarity,
        ImageUri = c.ImageUri,
        ScanImagePath = c.ScanImagePath,
        Condition = c.Condition,
        Language = c.Language,
        IsFoil = c.IsFoil,
        FoilType = c.FoilType,
        Quantity = c.Quantity,
        StackedIds = c.StackedIds ?? [],
        Tags = c.Tags.ToList(),
        PurchasePrice = c.PurchasePrice,
        Note = c.Note,
        MarketPrice = c.MarketPrice,
        IsBulk = c.IsBulk,
        BulkUnitValue = c.IsBulk ? c.BulkUnitValue : null,
        ContainerId = c.ContainerId,
        ContainerName = c.Container?.Name,
        SiteName = c.SiteName,
        Page = c.Page,
        Slot = c.Slot,
        Section = c.Section,
        Color = c.Color,
        CardType = c.CardType,
        IsMissing = c.IsMissing,
        IsTraded = c.IsTraded,
        ListingStatus = c.ListingStatus?.ToString(),
        CardNexusStatus = c.CardNexusStatus,
        HeldCopies = c.HeldCopies,
        HeldFor = c.HeldFor,
        Slab = ToSlabDto(c),
    };

    public static SlabDto? ToSlabDto(ISlabbed s, SlabVerificationResult? cert = null) => s.GradingCompany is not { } company ? null : new()
    {
        Company = company.ToString(),
        CertNumber = s.CertNumber,
        Grade = s.Grade,
        GradeDescription = s.GradeDescription,
        AutographGrade = s.AutographGrade,
        TotalPopulation = s.TotalPopulation,
        PopulationHigher = s.PopulationHigher,
        VerifiedAt = Utc(s.SlabVerifiedAt),
        Cert = cert is null ? null : ToDto(cert),
    };

    private static DateTime? Utc(DateTime? at) => at is { } t ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : null;

    public static SlabCertDto ToDto(SlabVerificationResult r) => new()
    {
        Company = r.Company.ToString(),
        CertNumber = r.CertNumber,
        SpecId = r.SpecId,
        Grade = r.Grade,
        GradeDescription = r.GradeDescription,
        CardName = r.CardName,
        SetName = r.SetName,
        Category = r.Category,
        Year = r.Year,
        CardNumber = r.CardNumber,
        Variety = r.Variety,
        LabelType = r.LabelType,
        IsPsaDna = r.IsPsaDna,
        IsDualCert = r.IsDualCert,
        AutographGrade = r.AutographGrade,
        TotalPopulation = r.TotalPopulation,
        PopulationHigher = r.PopulationHigher,
        ItemStatus = r.ItemStatus,
        StatusWarning = r.HasStatusWarning,
        VerifiedAt = DateTime.SpecifyKind(r.VerifiedAt, DateTimeKind.Utc),
        ImageUrls = r.ImageUrls,
    };

    public static LocationSummaryDto ToDto(LocationTileSummary s) => new()
    {
        Id = s.Container.Id,
        Name = s.Container.Name,
        Type = ContainerTypeDisplay(s.Container.ContainerType),
        TypeId = s.Container.LocationTypeId ?? LocationTypes.IdOf(s.Container.ContainerType),
        TypeName = s.LocationTypeName ?? ContainerTypeDisplay(s.Container.ContainerType),
        DisallowedDepartments = s.RefusedDepartments.Select(d => d.ToString()).ToList(),
        IsSystem = s.Container.IsSystem,
        IsAlwaysAvailable = s.Container.IsSystem || s.Container.AlwaysAvailable,
        CardCount = s.CardCount,
        UniquePrintCount = s.UniquePrintCount,
        ProductCount = s.ProductCounts.Values.Sum(),
        ProductDepartments = s.ProductCounts.OrderBy(d => d.Key)
            .Select(d => new DepartmentQuantityDto(d.Key.ToString(), d.Value)).ToList(),
        TotalMarketValue = s.TotalMarketValue,
        BulkCards = s.BulkCards,
        BulkValue = s.BulkValue,
        TotalPurchaseCost = s.TotalPurchaseCost,
        PriceDelta = s.PriceDelta,
        PriceDeltaPercent = s.PriceDeltaPercent,
        CoverImageUri = s.CoverImageUri,
        // Game is surfaced as the enum id ("Mtg"), consistent with the rest of the API — the client
        // maps it to a display name.
        Game = s.Container.Game is { } g ? GameId(g) : null,
        DefaultSets = s.Container.Game is null ? [] : s.Container.DefaultSetCodes,
        DeckTypeId = s.Container.DeckTypeId,
        DeckTypeName = s.DeckTypeName,
        IgnoredForLists = s.Container.ExcludeFromDeckCheck,
        SourceUrl = s.Container.SourceUrl,
        SourceName = s.Container.SourceUrl is { } url ? DecklistService.ParseUrl(url).Source : null,
        SourceSyncedAt = s.Container.SourceSyncedAt,
        DeckLinkSupported = s.Container.ContainerType == ContainerType.DeckBox
            && s.Container.Game is { } game && DecklistService.AnySourceServesGame(game),
        Lanes = s.Lanes.Select(l => ToDto(l, s.LaneCardCounts.GetValueOrDefault(StorageLane.NameKey(l.Name)))).ToList(),
    };

    public static LocationLaneDto ToDto(StorageLane lane, int cardCount) => new()
    {
        Id = lane.Id,
        Name = lane.Name,
        Game = lane.Game is { } g ? GameId(g) : null,
        DefaultSets = lane.Game is null ? [] : lane.DefaultSetCodes,
        RuleQuery = lane.RuleQuery,
        CardCount = cardCount,
    };

    public static DeckTypeDto ToDto(DeckType d) => new()
    {
        Id = d.Id,
        Game = GameId(d.Game),
        Name = d.Name,
        IsBuiltIn = d.IsBuiltIn,
        DeckSizeMin = d.DeckSizeMin,
        DeckSizeMax = d.DeckSizeMax,
        MaxCopiesPerCard = d.MaxCopiesPerCard,
        Singleton = d.Singleton,
        BasicLandsExempt = d.BasicLandsExempt,
        CopiesCountByCollectorNumber = d.CopiesCountByCollectorNumber,
        CommanderSlots = d.CommanderSlots,
    };

    public static DeckBoxNeedsGameDto ToDto(DeckBoxNeedsGame d) => new()
    {
        Id = d.Id,
        Name = d.Name,
        InferredGame = d.InferredGame is { } g ? GameId(g) : null,
        CardGames = d.CardGames.Select(GameId).ToList(),
    };

    public static DeckLegalityDto ToDto(DeckLegality l) => new()
    {
        Ok = l.Ok,
        DeckTypeName = l.DeckTypeName,
        MainDeckCount = l.MainDeckCount,
        CommanderCount = l.CommanderCount,
        TotalDeckCount = l.TotalDeckCount,
        Warnings = l.Warnings.Select(w => new DeckLegalityWarningDto(w.Code, w.Message)).ToList(),
    };

    public static ValuationLineDto ToDto(ValuationLine v) => new(v.Key, v.Units, v.Cost, v.Market);

    public static SetInfoDto ToDto(SetInfo s) => new(s.SetCode, s.SetName);

    public static SetChecklistDto ToDto(SetChecklist c) => new()
    {
        Game = GameId(c.Game),
        SetCode = c.SetCode,
        SetName = c.SetName,
        OwnedCount = c.OwnedCount,
        TotalCount = c.TotalCount,
        OwnedPhysicalCount = c.OwnedPhysicalCount,
        CompletionPercent = c.CompletionPercent,
        Cards = c.Cards.Select(ToDto).ToList(),
    };

    public static SetChecklistCardDto ToDto(SetChecklistCard c) => new()
    {
        GameCardId = c.GameCardId,
        CollectorNumber = c.CollectorNumber,
        Name = c.Name,
        Rarity = c.Rarity,
        ImageUri = c.Card.ImageUri,
        OwnedQuantity = c.OwnedQuantity,
        NormalPrice = c.NormalPrice,
        FoilPrice = c.FoilPrice,
        HasFoil = c.HasFoil,
    };

    public static WorkflowLaneDto ToDto(WorkflowLane l) => new(l.Key, l.Name, l.Color, l.Behavior.ToString());

    public static OrderDto ToDto(Order o) => new()
    {
        Id = o.Id,
        CustomerId = o.CustomerId,
        CustomerName = o.CustomerNameDisplay,
        Channel = o.Channel.ToString(),
        OrderNumber = o.OrderNumber,
        OrderDate = o.OrderDate.ToString("o"),
        Status = o.Status.ToString(),
        StageKey = o.StageKey,
        LineItemCount = o.LineItemCount,
        LineTotal = o.LineTotal,
        ShippingChargedToBuyer = o.ShippingChargedToBuyer,
        ShippingCost = o.ShippingCost,
        MarketplaceFees = o.MarketplaceFees,
        TrackingNumber = o.TrackingNumber,
        Carrier = o.Carrier,
        ShippedAt = o.ShippedAt?.ToString("o"),
        Notes = o.Notes,
        SiteId = o.SiteId,
        SiteName = o.SiteNameDisplay,
        DiscountTotal = o.DiscountTotal,
        TaxTotal = o.TaxTotal,
        TaxLabel = o.TaxLabel,
        PricesIncludeTax = o.PricesIncludeTax,
        CashierName = o.CashierName,
        CompletedAt = o.CompletedAt is { } done ? DateTime.SpecifyKind(done, DateTimeKind.Utc).ToString("o") : null,
    };

    public static ActiveListingDto ToDto(ActiveListing l) =>
        new(l.LotId, l.Name, l.SetName, l.SetCode, l.Condition, l.IsFoil, l.ListedPrice, l.Status.ToString());

    public static ListingDetailDto ToDto(ListingDetail l, string? ebayWebBaseUrl = null) =>
        new(l.Id, l.LotId, l.Name, l.SetName, l.SetCode, l.Condition, l.IsFoil,
            l.Channel.ToString(), l.Status.ToString(), l.ListedPrice, l.Quantity, l.Note,
            l.EbayItemId, l.EbayStatus,
            string.IsNullOrEmpty(l.EbayItemId) || string.IsNullOrEmpty(ebayWebBaseUrl)
                ? null
                : $"{ebayWebBaseUrl}/itm/{l.EbayItemId}");

    public static CustomerDto ToDto(Customer c) => new()
    {
        Id = c.Id,
        Name = c.Name,
        Email = c.Email,
        Phone = c.Phone,
        AddressLine1 = c.AddressLine1,
        AddressLine2 = c.AddressLine2,
        City = c.City,
        State = c.State,
        PostalCode = c.PostalCode,
        Country = c.Country,
        TaxExempt = c.TaxExempt,
        StoreCredit = c.StoreCreditBalance,
        Points = c.PointsBalance,
        EbayUsername = c.EbayUsername,
        CardNexusUsername = c.CardNexusBuyerUsername,
    };

    /// <summary>A product as the Inventory page shows it; <paramref name="alternateBarcodes"/> = its other barcodes
    /// (<c>ProductCodes.AlternatesOf</c>), left empty where a page doesn't show them.</summary>
    public static ProductDto ToDto(Product p, int totalQuantity, IReadOnlyList<string>? alternateBarcodes = null) => new()
    {
        Id = p.Id,
        Game = GameId(p.Game),
        Category = p.Category.ToString(),
        RetailCategory = p.RetailCategory.ToString(),
        Name = p.Name,
        SetName = p.SetName,
        SetCode = p.SetCode,
        Upc = p.Upc,
        AlternateBarcodes = alternateBarcodes ?? [],
        Sku = p.Sku,
        Brand = p.Brand,
        IsTaxable = p.IsTaxable,
        LastMarketPrice = p.LastMarketPrice,
        TotalQuantity = totalQuantity,
        TcgplayerProductId = p.TcgplayerProductId,
        SellPrice = p.SellPrice,
        SellPriceLocked = p.SellPriceLocked,
        ImageUri = p.ImageUri,
        PriceUpdatedAt = p.PriceUpdatedAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToString("o") : null,
        DepartmentId = p.DepartmentId,
    };

    public static SealedCatalogProductDto ToDto(SealedCatalogProduct p) => new()
    {
        ProductId = p.ProductId,
        Game = GameId(p.Game),
        SetCode = p.SetCode,
        SetName = p.SetName,
        Name = p.Name,
        Category = p.Category.ToString(),
        Upc = p.Upc,
        ImageUrl = p.ImageUrl,
        Url = p.Url,
        ReleasedOn = p.ReleasedOn?.ToString("yyyy-MM-dd"),
        MarketPrice = p.MarketPrice,
        LowPrice = p.LowPrice,
        PriceUpdatedAt = p.PriceUpdatedAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToString("o") : null,
    };

    public static InventoryLotDto ToDto(InventoryLot l) => new()
    {
        Id = l.Id,
        ProductId = l.ProductId,
        Quantity = l.Quantity,
        UnitCost = l.UnitCost,
        LocationId = l.LocationId,
        Source = l.Source,
        AcquisitionDate = l.AcquisitionDate.ToString("o"),
        Note = l.Note,
    };

    public static InventoryValuationDto ToDto(InventoryValuation v) =>
        new(v.TotalUnits, v.TotalCost, v.TotalMarket, v.InTransitUnits);

    public static DashboardDto ToDto(HoldingsValuation h, RealizedSummary r) => new()
    {
        TotalUnits = h.TotalUnits,
        TotalCost = h.TotalCost,
        TotalMarket = h.TotalMarket,
        UnrealizedDelta = h.TotalMarket - h.TotalCost,
        BulkUnits = h.BulkUnits,
        BulkValue = h.BulkValue,
        UnpricedBulkUnits = h.UnpricedBulkUnits,
        ByGame = h.ByGame.Select(ToDto).ToList(),
        ByCategory = h.ByCategory.Select(ToDto).ToList(),
        ByLocation = h.ByLocation.Select(ToDto).ToList(),
        Realized = new RealizedDto
        {
            TotalSold = r.TotalSold,
            TotalProceeds = r.TotalProceeds,
            TotalCost = r.TotalCost,
            TotalFees = r.TotalFees,
            Profit = r.TotalProceeds - r.TotalCost - r.TotalFees,
        },
    };
}
