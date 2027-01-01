namespace OmniCard.Api.Contracts;

/// <summary>A page of results plus the total count for the query (before paging).</summary>
public sealed record PagedResult<T>(int Total, int Skip, int Take, IReadOnlyList<T> Items);

/// <summary>A supported card game as exposed to the client. <see cref="Id"/> is the stable enum
/// name (e.g. "Mtg", "OnePiece"); <see cref="DisplayName"/> is the human label.</summary>
public sealed record GameDto(string Id, string DisplayName);

/// <summary>One third-party (or first-party) software component OmniCard ships or runs on, for the
/// Administration ▸ Components license inventory. <see cref="HomepageUrl"/> / <see cref="LicenseUrl"/>
/// may be null when no canonical link exists.</summary>
public sealed record ComponentDto(
    string Category,
    string Name,
    string Version,
    string License,
    string? HomepageUrl,
    string? LicenseUrl);

/// <summary>The searchable fields for a game, driving the search box's dynamic placeholder and syntax
/// help popover. <see cref="Game"/> is the enum name, or "all" for the game-agnostic core schema.</summary>
public sealed record SearchSchemaDto(string Game, IReadOnlyList<SearchFieldDto> Fields)
{
    /// <summary>The search bar this schema was cut for (collection, listings, tagRule, laneRule,
    /// scanValidation, catalog) — fields a bar can't use are left out.</summary>
    public string Context { get; init; } = "collection";

    /// <summary>The bar rejects unknown fields (rules) instead of treating them as a name search.</summary>
    public bool Strict { get; init; }
}

/// <summary>One searchable field: its canonical token, accepted aliases, value shorthands
/// (e.g. "f=Fire"), a human description, an example query, and its kind (core/game/special).
/// The query builder also reads <see cref="Ops"/> (operator tokens it accepts), <see cref="ValueKind"/>
/// (text, number, money, date, choice, flag, boolean, set, rarity, color, condition, language, location,
/// tag) and <see cref="Choices"/>.</summary>
public sealed record SearchFieldDto(
    string Canonical,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<string> ValueAliases,
    string Description,
    string Example,
    string Kind)
{
    public IReadOnlyList<string> Ops { get; init; } = [":", "=", "!="];
    public string ValueKind { get; init; } = "text";
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>Only understood outside any group (Sales ▸ Listings' channel:/status:).</summary>
    public bool TopLevelOnly { get; init; }
}

/// <summary>One node of a parsed search: <c>field</c> (field/op/value/negated), <c>and</c>/<c>or</c>
/// (children), or <c>not</c> (one child).</summary>
public sealed record SearchNodeDto(
    string Kind,
    string? Field = null,
    string? Op = null,
    string? Value = null,
    bool Negated = false,
    IReadOnlyList<SearchNodeDto>? Children = null);

/// <summary>A named search kept for the query builder. <see cref="Game"/> is a game id or "all".</summary>
public sealed record SavedSearchDto(
    int Id, string Name, string Query, string Context, string Game, bool Shared, bool CanEdit, DateTime UpdatedAt);

/// <summary>One of the user's recent query-builder searches.</summary>
public sealed record RecentSearchDto(int Id, string Query, DateTime UsedAt);

/// <summary>The searches offered for one search box kind + game: named ones (the user's, then shared)
/// and the user's recent ones, newest first.</summary>
public sealed record SavedSearchListDto(IReadOnlyList<SavedSearchDto> Saved, IReadOnlyList<RecentSearchDto> Recent);

/// <summary>Save a search by name. Saving over a name the owner already uses (same box kind + game)
/// replaces that search. <see cref="Shared"/> (administrators only) saves it for everyone.</summary>
public sealed record SaveSearchRequest(string? Name, string? Query, string? Context, string? Game, bool Shared = false);

/// <summary>Rename a saved search and/or change its query (null = keep).</summary>
public sealed record UpdateSavedSearchRequest(string? Name, string? Query);

/// <summary>Remember a search the user just applied.</summary>
public sealed record RecentSearchRequest(string? Query, string? Context, string? Game);

/// <summary>Query-builder parse request.</summary>
public sealed record SearchParseRequest(string? Game, string? Context, string? Query);

/// <summary>A search parsed into a tree (null when empty), plus the bar's own complaints about it
/// (rule bars only; server text, shown as-is).</summary>
public sealed record SearchParseResultDto(SearchNodeDto? Tree, IReadOnlyList<string> Issues);

/// <summary>A single collection card (one owned lot of a single printing) for list/detail views.</summary>
public sealed record CardDto
{
    public int Id { get; init; }
    public string Game { get; init; } = "";
    public string GameCardId { get; init; } = "";
    public string Name { get; init; } = "";
    public string SetName { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string Number { get; init; } = "";
    public string Rarity { get; init; } = "";
    public string? ImageUri { get; init; }
    public string? ScanImagePath { get; init; }
    public string Condition { get; init; } = "NM";
    /// <summary>Printed language code of this copy ("en", "ja", …).</summary>
    public string Language { get; init; } = "en";
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public int Quantity { get; init; } = 1;
    /// <summary>When the row is a stack (grouped duplicates), the underlying lot ids it represents;
    /// empty for a single-lot row. Used by the client for bulk move/delete on a stack.</summary>
    public IReadOnlyList<int> StackedIds { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public decimal? PurchasePrice { get; init; }
    public string? Note { get; init; }
    public decimal MarketPrice { get; init; }
    /// <summary>The copy counts as bulk (Settings ▸ Pricing ▸ Bulk pricing): value totals count it at
    /// <see cref="BulkUnitValue"/> a copy instead of <see cref="MarketPrice"/>.</summary>
    public bool IsBulk { get; init; }
    public decimal? BulkUnitValue { get; init; }
    public int? ContainerId { get; init; }
    public string? ContainerName { get; init; }
    /// <summary>The copy's site name — only filled where the Site column can show (the Collection page).</summary>
    public string? SiteName { get; init; }
    public int? Page { get; init; }
    public int? Slot { get; init; }
    public string? Section { get; init; }
    public string? Color { get; init; }
    public string? CardType { get; init; }
    public bool IsMissing { get; init; }
    public bool IsTraded { get; init; }
    /// <summary>Active for-sale status of this lot — "Listed" or "Picked" — or null when it isn't on the
    /// market. For a stacked row it's only set when every underlying lot is listed, so partially-listed
    /// stacks stay listable. The client uses it to disable "List for sale" on cards already on the market.</summary>
    public string? ListingStatus { get; init; }
    /// <summary>How the lot's CardNexus listing is doing ("listed", "pending", "soldOut", "error", "removing",
    /// "notConnected"); null when there is none. A stacked row shows it when any of its lots is on CardNexus.</summary>
    public string? CardNexusStatus { get; init; }
    /// <summary>Copies held for customers (their buy lists), and the customers' names; 0 / null when none.</summary>
    public int HeldCopies { get; init; }
    public string? HeldFor { get; init; }
    /// <summary>TCGplayer product (or search) link — only filled for the single-card read.</summary>
    public string? TcgPlayerUrl { get; init; }
    /// <summary>The grading details when the copy is a slab; null for a raw card.</summary>
    public SlabDto? Slab { get; init; }
}

/// <summary>A slab's grading details. <see cref="Company"/> is a grading company id (<c>Psa</c>, <c>Bgs</c>, …).</summary>
public sealed record SlabDto
{
    public string Company { get; init; } = "";
    public string? CertNumber { get; init; }
    public string? Grade { get; init; }
    public string? GradeDescription { get; init; }
    public string? AutographGrade { get; init; }
    public int? TotalPopulation { get; init; }
    public int? PopulationHigher { get; init; }
    /// <summary>When the grading company last confirmed the certificate; null = typed in by hand.</summary>
    public DateTime? VerifiedAt { get; init; }
    /// <summary>The verified certificate in full — only filled for the single-card read.</summary>
    public SlabCertDto? Cert { get; init; }
}

/// <summary>A certificate as the grading company describes it.</summary>
public sealed record SlabCertDto
{
    public string Company { get; init; } = "";
    public string CertNumber { get; init; } = "";
    public int? SpecId { get; init; }
    public string? Grade { get; init; }
    public string? GradeDescription { get; init; }
    public string? CardName { get; init; }
    public string? SetName { get; init; }
    public string? Category { get; init; }
    public string? Year { get; init; }
    public string? CardNumber { get; init; }
    public string? Variety { get; init; }
    public string? LabelType { get; init; }
    public bool IsPsaDna { get; init; }
    public bool IsDualCert { get; init; }
    public string? AutographGrade { get; init; }
    public int? TotalPopulation { get; init; }
    public int? PopulationHigher { get; init; }
    public string? ItemStatus { get; init; }
    /// <summary>The status isn't that of a certificate in good standing.</summary>
    public bool StatusWarning { get; init; }
    public DateTime VerifiedAt { get; init; }
    /// <summary>Pictures of the slab, front first; null = not asked for yet, empty = the company has none.</summary>
    public IReadOnlyList<string>? ImageUrls { get; init; }
}

/// <summary>Whether certificates can be checked with PSA. The token itself is never sent, only its last characters.</summary>
public sealed record SlabSettingsDto(bool Configured, string? MaskedToken, int CacheDays);

public sealed record SlabSettingsRequest(int CacheDays);

public sealed record SlabTokenRequest(string? Token);

/// <summary>The answer to a test call. <see cref="Status"/>: <c>ok</c>, <c>notConfigured</c>, <c>unauthorized</c>,
/// <c>blocked</c>, <c>rateLimited</c> or <c>unavailable</c>. <see cref="Detail"/>: what the company answered, if it did.</summary>
public sealed record SlabTestResultDto(string Status, string? Message = null, string? Detail = null);

/// <summary>Look a certificate up. <see cref="Code"/> is a scanned barcode, a QR link or a typed number.</summary>
public sealed record VerifySlabRequest
{
    public string Company { get; init; } = "Psa";
    public string Code { get; init; } = "";
    /// <summary>Ask the company again even when a recent answer is kept.</summary>
    public bool Refresh { get; init; }
}

public sealed record VerifySlabResultDto
{
    public string CertNumber { get; init; } = "";
    /// <summary>False when the company knows no such certificate (or deactivated it).</summary>
    public bool Found { get; init; }
    public SlabCertDto? Cert { get; init; }
    /// <summary>The answer was one kept from an earlier look-up.</summary>
    public bool FromCache { get; init; }
    /// <summary>The game the card seems to be of; null when it can't be told (or isn't one OmniCard knows).</summary>
    public string? Game { get; init; }
    /// <summary>Likely catalog cards, best first.</summary>
    public IReadOnlyList<ScanSearchResultDto> Candidates { get; init; } = [];
    /// <summary>The first candidate is a clear match, so it can be picked for the user.</summary>
    public bool Confident { get; init; }
    /// <summary>The printed language read from the label ("ja"), null = English or unknown.</summary>
    public string? Language { get; init; }
    /// <summary>A copy already in the collection with this certificate (only one the user may see).</summary>
    public int? ExistingLotId { get; init; }
    public string? ExistingName { get; init; }
}

/// <summary>A slab's details as typed by hand. When the company verified <see cref="CertNumber"/>, what it said wins.</summary>
public record SlabInputDto
{
    public string Company { get; init; } = "Psa";
    public string? CertNumber { get; init; }
    public string? Grade { get; init; }
}

public sealed record SetSlabRequest : SlabInputDto;

/// <summary>Add a slab to the collection: the card, where it goes and its grading details. With no
/// <see cref="GameCardId"/> it is saved without a catalog card, from the names given.</summary>
public sealed record AddSlabRequest : SlabInputDto
{
    public int ContainerId { get; init; }
    public string? Lane { get; init; }
    public string Game { get; init; } = "";
    public string? GameCardId { get; init; }
    public string Name { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? CollectorNumber { get; init; }
    public string? Rarity { get; init; }
    public string? ImageUri { get; init; }
    public string? Language { get; init; }
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public decimal? PurchasePrice { get; init; }
    public string? Note { get; init; }
    /// <summary>Scanned in on purpose (the Scan page): if a Buy List entry takes slabs it counts down, and the slab goes to
    /// the set-aside location.</summary>
    public bool ApplyBuyList { get; init; }
}

public sealed record AddSlabResultDto(int LotId, BuyListCommitResultDto? BuyList = null, IReadOnlyList<CustomerHoldDto>? CustomerHolds = null);

/// <summary>A storage location tile for the collection/overview screens.</summary>
public sealed record LocationSummaryDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>How it behaves: Bulk, Binder, Box, "Deck Box" or "Display Case" (never the user's name for the type).</summary>
    public string Type { get; init; } = "";
    /// <summary>The location type (see <c>LocationTypeDto</c>) and what the user calls it: what to show.</summary>
    public int TypeId { get; init; }
    public string TypeName { get; init; } = "";
    /// <summary>Departments the location's type doesn't take ("Singles", "SealedTcg"…).</summary>
    public IReadOnlyList<string> DisallowedDepartments { get; init; } = [];
    public bool IsSystem { get; init; }
    public bool IsAlwaysAvailable { get; init; }
    public int CardCount { get; init; }
    public int UniquePrintCount { get; init; }
    /// <summary>Units of store products (sealed, supplies…) in the location, and how many of each department (only
    /// those it holds). Not part of <see cref="CardCount"/> or the values, which are about single cards.</summary>
    public int ProductCount { get; init; }
    public IReadOnlyList<DepartmentQuantityDto> ProductDepartments { get; init; } = [];
    public decimal TotalMarketValue { get; init; }
    /// <summary>Cards valued as bulk and their part of <see cref="TotalMarketValue"/>.</summary>
    public int BulkCards { get; init; }
    public decimal BulkValue { get; init; }
    public decimal TotalPurchaseCost { get; init; }
    public decimal PriceDelta { get; init; }
    public double PriceDeltaPercent { get; init; }
    public string? CoverImageUri { get; init; }

    /// <summary>The game this location is fixed to (enum id, e.g. "Mtg"), or null for any game. Cards of
    /// other games can't be added. Always set on deck boxes (except legacy ones); optional elsewhere.</summary>
    public string? Game { get; init; }
    /// <summary>Set codes the location's card searches start on (binder Sets filter, Add card); empty for
    /// none. Only a default — never enforced. Only present with <see cref="Game"/>.</summary>
    public IReadOnlyList<string> DefaultSets { get; init; } = [];
    /// <summary>Assigned deck type (format) id, or null. Only ever set for deck boxes.</summary>
    public int? DeckTypeId { get; init; }
    /// <summary>Assigned deck type display name, or null.</summary>
    public string? DeckTypeName { get; init; }

    /// <summary>The site (major physical location — a home, a shop) this location sits in.</summary>
    public int SiteId { get; init; }
    /// <summary>Display name of <see cref="SiteId"/>.</summary>
    public string? SiteName { get; init; }
    /// <summary>True when the current user may change this location and its cards (write access to
    /// its site). Read-only locations still list, but edit/move targets should skip them.</summary>
    public bool CanWrite { get; init; } = true;

    /// <summary>True when lists ("find in collection", owned counts, putting a list away) and decklist checks
    /// ignore this location's cards: a sales binder, a deck in use… (the stored
    /// <c>StorageContainer.ExcludeFromDeckCheck</c> flag).</summary>
    public bool IgnoredForLists { get; init; }

    /// <summary>The online decklist URL a deck box is linked to (Moxfield / Archidekt), or null.</summary>
    public string? SourceUrl { get; init; }
    /// <summary>Site name of <see cref="SourceUrl"/> ("Moxfield", "Archidekt"), or null.</summary>
    public string? SourceName { get; init; }
    /// <summary>When the deck box was last synced from <see cref="SourceUrl"/> (UTC), or null.</summary>
    public DateTime? SourceSyncedAt { get; init; }
    /// <summary>True when a supported deck site serves this deck box's game, so it can be linked.</summary>
    public bool DeckLinkSupported { get; init; }

    /// <summary>The lanes of a box / display case split into 2+ lanes, in order; empty for a location without
    /// lanes. A copy's lane is its <see cref="CardDto.Section"/>. With lanes, <see cref="Game"/> is the lanes'
    /// common game (null when mixed) and <see cref="DefaultSets"/> is empty — each lane has its own.</summary>
    public IReadOnlyList<LocationLaneDto> Lanes { get; init; } = [];
}

/// <summary>Units of one department ("SealedTcg", "Supplies"… see <c>LocationTypeDto</c>).</summary>
public sealed record DepartmentQuantityDto(string Department, int Quantity);

/// <summary>A store product in a location: one row per product and lane. <see cref="TotalCost"/> counts the units whose
/// cost is known (null = none is); <see cref="MarketPrice"/> and <see cref="SellPrice"/> are for one unit.</summary>
public sealed record LocationProductDto(
    int ProductId, string Name, string Department, string? Game, string? SetName, string? Brand, string? Lane,
    int Quantity, decimal? TotalCost, decimal? MarketPrice, decimal? SellPrice);

/// <summary>One lane of a box or display case. <see cref="Id"/> 0 is the single virtual lane of a location
/// without lanes (only returned by the lane editor's GET).</summary>
public sealed record LocationLaneDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>Game enum id the lane is fixed to, or null for any game.</summary>
    public string? Game { get; init; }
    /// <summary>Set codes the lane's card searches start on (only with <see cref="Game"/>).</summary>
    public IReadOnlyList<string> DefaultSets { get; init; } = [];
    /// <summary>Optional collection search that sends matching new cards to this lane automatically.</summary>
    public string? RuleQuery { get; init; }
    /// <summary>Copies in the lane (duplicates included), like <see cref="LocationSummaryDto.CardCount"/>.</summary>
    public int CardCount { get; init; }
}

/// <summary>A location's lanes for the lane editor. <see cref="LegacySections"/> lists the free-text sections
/// the cards of a location without lanes already carry, so the editor can offer to make lanes of them.</summary>
public sealed record LocationLanesDto
{
    public IReadOnlyList<LocationLaneDto> Lanes { get; init; } = [];
    public IReadOnlyList<LegacySectionDto> LegacySections { get; init; } = [];
}

public sealed record LegacySectionDto(string Name, int CardCount);

/// <summary>One lane as the lane editor saves it. <see cref="Id"/>: an existing lane's id (0 = the virtual lane of
/// a location without lanes), or null for a new lane.</summary>
public sealed record LaneSpecDto
{
    public int? Id { get; init; }
    public string Name { get; init; } = "";
    public string? Game { get; init; }
    public IReadOnlyList<string>? DefaultSets { get; init; }
    public string? RuleQuery { get; init; }
}

/// <summary>Replace a location's lanes (in order). <see cref="Moves"/> says where the cards of each removed lane
/// go (index into <see cref="Lanes"/>); needed only for a removed lane that holds cards.</summary>
public sealed record SetLocationLanesRequest
{
    public IReadOnlyList<LaneSpecDto> Lanes { get; init; } = [];
    public IReadOnlyList<LaneMoveDto>? Moves { get; init; }
}

public sealed record LaneMoveDto(int FromLaneId, int ToIndex);

/// <summary>Move a lane out to its own location; <see cref="Name"/> null = "Box Lane".</summary>
public sealed record SplitLaneRequest(string? Name);

/// <summary>One lane (or whole location without lanes, <see cref="LaneId"/> 0) of a location being merged, and the
/// lane of the merged location it becomes. Rows naming the same lane combine.</summary>
public sealed record MergeLaneSourceDto
{
    public int LocationId { get; init; }
    public int LaneId { get; init; }
    public string LaneName { get; init; } = "";
}

/// <summary>Fold several boxes / display cases into one: <see cref="KeepId"/> survives (keeping its id, so everything
/// pointing at it still does) and the others are deleted after their cards, deck origins and settings move to it.
/// <see cref="Lanes"/> lists every lane of every location once, in the merged location's lane order.</summary>
public sealed record MergeLocationsRequest
{
    /// <summary>Every location being merged, <see cref="KeepId"/> included.</summary>
    public IReadOnlyList<int> LocationIds { get; init; } = [];
    public int KeepId { get; init; }
    /// <summary>A new name for the kept location (null = keep its name).</summary>
    public string? Name { get; init; }
    public IReadOnlyList<MergeLaneSourceDto> Lanes { get; init; } = [];
}

/// <summary>What a merge would do (nothing has changed yet).</summary>
public sealed record MergeLocationsPreviewDto
{
    public string Name { get; init; } = "";
    /// <summary>The merged location's game (the lanes' common game), or null.</summary>
    public string? Game { get; init; }
    public IReadOnlyList<MergePreviewLaneDto> Lanes { get; init; } = [];
    /// <summary>Card rows (singles) and sealed lots that move into the kept location.</summary>
    public int MovedCards { get; init; }
    public int MovedSealedLots { get; init; }
    /// <summary>Names of the locations deleted by the merge.</summary>
    public IReadOnlyList<string> Removed { get; init; } = [];
    /// <summary>What else now points at the kept location (settings, listings, deck copies' origins…).</summary>
    public IReadOnlyList<MergeRepointDto> Repointed { get; init; } = [];
}

public sealed record MergePreviewLaneDto(string Name, string? Game, IReadOnlyList<string> DefaultSets, int CardCount,
    IReadOnlyList<string> Sources);

/// <summary>One kind of reference the merge moves to the kept location: <see cref="Kind"/> is a stable key the SPA
/// translates (kiosk, forSale, intakeLocation, buyListSetAside, scanFolder, savedViews, listings, intakes,
/// scanBatches, deckOrigins), with a count and an optional detail (a game or folder name).</summary>
public sealed record MergeRepointDto(string Kind, int Count, string? Detail = null);

/// <summary>How many owned cards in one location match a collection search — backs the Locations page
/// search, which keeps only locations holding at least one match. <see cref="MatchCount"/> counts card
/// rows (lots), like <see cref="LocationSummaryDto.CardCount"/>.</summary>
public sealed record LocationSearchMatchDto(int LocationId, int MatchCount);

/// <summary>One row of a valuation breakdown (by game / category / location).</summary>
public sealed record ValuationLineDto(string Key, int Units, decimal Cost, decimal Market);

/// <summary>Dashboard holdings + realized P&amp;L summary.</summary>
public sealed record DashboardDto
{
    public int TotalUnits { get; init; }
    public decimal TotalCost { get; init; }
    public decimal TotalMarket { get; init; }
    public decimal UnrealizedDelta { get; init; }
    /// <summary>Copies valued as bulk (part of <see cref="TotalMarket"/>), what they're worth together, and how many
    /// of them had no market price.</summary>
    public int BulkUnits { get; init; }
    public decimal BulkValue { get; init; }
    public int UnpricedBulkUnits { get; init; }
    public IReadOnlyList<ValuationLineDto> ByGame { get; init; } = [];
    public IReadOnlyList<ValuationLineDto> ByCategory { get; init; } = [];
    public IReadOnlyList<ValuationLineDto> ByLocation { get; init; } = [];
    public RealizedDto Realized { get; init; } = new();
}

/// <summary>Realized profit summary from completed sales.</summary>
public sealed record RealizedDto
{
    public int TotalSold { get; init; }
    public decimal TotalProceeds { get; init; }
    public decimal TotalCost { get; init; }
    public decimal TotalFees { get; init; }
    public decimal Profit { get; init; }
}

// --- Sets ---

/// <summary>A set/expansion available for a game.</summary>
public sealed record SetInfoDto(string SetCode, string SetName);

/// <summary>A set-completion checklist: every printing with owned quantity + prices.</summary>
public sealed record SetChecklistDto
{
    public string Game { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string SetName { get; init; } = "";
    public int OwnedCount { get; init; }
    public int TotalCount { get; init; }
    public int OwnedPhysicalCount { get; init; }
    public double CompletionPercent { get; init; }
    public IReadOnlyList<SetChecklistCardDto> Cards { get; init; } = [];
}

public sealed record SetChecklistCardDto
{
    public string GameCardId { get; init; } = "";
    public string CollectorNumber { get; init; } = "";
    public string Name { get; init; } = "";
    public string Rarity { get; init; } = "";
    public string? ImageUri { get; init; }
    public int OwnedQuantity { get; init; }
    public decimal? NormalPrice { get; init; }
    public decimal? FoilPrice { get; init; }
    public bool HasFoil { get; init; }
}

// --- Tags ---

public sealed record TagDto(int Id, string Name, int UsageCount);

// --- Write requests ---

public sealed record CreateLocationRequest
{
    public string Name { get; init; } = "";
    /// <summary>ContainerType name: Binder, Box, DeckBox, DisplayCase (Bulk not allowed).</summary>
    public string Type { get; init; } = "Box";
    /// <summary>The location type to give it; wins over <see cref="Type"/>. Null = the built-in one of that kind.</summary>
    public int? TypeId { get; init; }
    public int SlotsPerPage { get; init; } = 9;
    /// <summary>The game the location is fixed to (enum id, e.g. "Mtg"). Required when <see cref="Type"/>
    /// is DeckBox; optional (null = any game) for the other types.</summary>
    public string? Game { get; init; }
    /// <summary>Optional deck type (format) id for a DeckBox.</summary>
    public int? DeckTypeId { get; init; }
    /// <summary>Set codes the location's card searches start on; ignored without <see cref="Game"/>.</summary>
    public IReadOnlyList<string>? DefaultSets { get; init; }
    /// <summary>The site to create the location in (null = the default site). The user needs write
    /// access to it.</summary>
    public int? SiteId { get; init; }
}

/// <summary>Assign/reassign a deck box's game system and deck type.</summary>
public sealed record SetDeckBoxRequest
{
    /// <summary>Game system enum id, e.g. "Mtg".</summary>
    public string Game { get; init; } = "";
    public int? DeckTypeId { get; init; }
}

/// <summary>Fix a location to one game (or any game) and choose the sets its card searches start on.</summary>
public sealed record SetLocationCardFilterRequest
{
    /// <summary>Game enum id (e.g. "Mtg"), or null/blank for any game. A deck box needs one.</summary>
    public string? Game { get; init; }
    /// <summary>Set codes of <see cref="Game"/>; ignored without a game.</summary>
    public IReadOnlyList<string>? DefaultSets { get; init; }
}

// --- Deck types ---

/// <summary>A deck format for a game, with its (advisory) construction rules.</summary>
public sealed record DeckTypeDto
{
    public int Id { get; init; }
    public string Game { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsBuiltIn { get; init; }
    public int? DeckSizeMin { get; init; }
    public int? DeckSizeMax { get; init; }
    public int? MaxCopiesPerCard { get; init; }
    public bool Singleton { get; init; }
    public bool BasicLandsExempt { get; init; }
    /// <summary>Count copies by printed card number (set code) instead of name — every art of a number
    /// counts together toward the copy limit (One Piece TCG rule).</summary>
    public bool CopiesCountByCollectorNumber { get; init; }
    public int CommanderSlots { get; init; }
}

/// <summary>Create/update a custom deck type. Game is required on create and ignored on update.</summary>
public sealed record DeckTypeUpsertRequest
{
    public string Game { get; init; } = "";
    public string Name { get; init; } = "";
    public int? DeckSizeMin { get; init; }
    public int? DeckSizeMax { get; init; }
    public int? MaxCopiesPerCard { get; init; }
    public bool Singleton { get; init; }
    public bool BasicLandsExempt { get; init; }
    /// <summary>Count copies by printed card number (set code) instead of name (One Piece TCG rule).</summary>
    public bool CopiesCountByCollectorNumber { get; init; }
    public int CommanderSlots { get; init; }
}

/// <summary>A legacy deck box with no game assigned, plus the game inferred from its cards.</summary>
public sealed record DeckBoxNeedsGameDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>Inferred game (enum id) when the box's cards are all one game; null if empty/mixed.</summary>
    public string? InferredGame { get; init; }
    /// <summary>Distinct game enum ids present among the box's cards.</summary>
    public IReadOnlyList<string> CardGames { get; init; } = [];
}

/// <summary>Advisory deck-legality result for a deck box.</summary>
public sealed record DeckLegalityDto
{
    public bool Ok { get; init; } = true;
    public string? DeckTypeName { get; init; }
    public int MainDeckCount { get; init; }
    public int CommanderCount { get; init; }
    public int TotalDeckCount { get; init; }
    public IReadOnlyList<DeckLegalityWarningDto> Warnings { get; init; } = [];
}

public sealed record DeckLegalityWarningDto(string Code, string Message);

// --- Deck box link + sync ---

/// <summary>Body of <c>PUT /api/locations/{id}/deck-link</c>: the deck URL to link, or null/blank to unlink.</summary>
public sealed record SetDeckLinkRequest(string? Url);

/// <summary>An owned copy that could go into the deck box. <see cref="Suggested"/> is the pre-filled amount
/// (shared across rows so two cards aren't both offered the same copies). <see cref="IgnoredReason"/>:
/// <c>"Location"</c> = its location is ignored for lists (usable, but never suggested); <c>"Listed"</c> =
/// listed for sale (not usable).</summary>
public sealed record DeckSyncSourceDto(
    int LotId, string CardName, string? SetCode, string? CollectorNumber, bool IsFoil, string? Language,
    string? Condition, int LocationId, string LocationName, string? Section, int? Page, int? Slot,
    int Available, int Suggested, bool IsExactPrinting, string? IgnoredReason, string? ImageUri);

/// <summary>A card the deck wants more copies of than the box holds. <see cref="Sources"/> are owned copies
/// of the same card name elsewhere in the collection; empty means none were found.
/// <see cref="MarkedNotInCollection"/> is true when the previous sync marked it "not in collection".</summary>
public sealed record DeckSyncAddDto(
    string CardName, string? SetCode, string? CollectorNumber, bool IsFoil, int Needed, string? ImageUri,
    bool MarkedNotInCollection, IReadOnlyList<DeckSyncSourceDto> Sources);

/// <summary>A deck-box lot (or part of one) the deck no longer wants. <see cref="IsSideboard"/>: already
/// tagged sideboard, so it's kept by default.</summary>
public sealed record DeckSyncCutDto(
    int LotId, string CardName, string? SetCode, string? CollectorNumber, bool IsFoil, int Quantity,
    bool IsSideboard, string? ImageUri)
{
    /// <summary>The location the copy came from before it went into a deck box, when known — the
    /// <c>"Return"</c> action sends it back there.</summary>
    public string? OriginName { get; init; }
}

/// <summary>The reconciliation between a deck box and its linked deck. <see cref="KeepCount"/> copies are
/// already in the box; <see cref="Adds"/> are short; <see cref="Cuts"/> are surplus.</summary>
public sealed record DeckSyncPreviewDto(
    int DeckBoxId, string DeckBoxName, string SourceUrl, string DeckName, int DeckCardCount, int KeepCount,
    IReadOnlyList<DeckSyncAddDto> Adds, IReadOnlyList<DeckSyncCutDto> Cuts);

/// <summary>Copies of an owned lot to move into the deck box.</summary>
public sealed record DeckSyncPickDto(int LotId, int Quantity);

/// <summary>What to do with a cut lot: <c>"Move"</c> (to <see cref="DestinationId"/>), <c>"Return"</c> (back to
/// where it came from; <see cref="DestinationId"/> is where copies with no known origin go, null = Bulk),
/// <c>"Sideboard"</c> (tag it, leave it in the box) or <c>"Keep"</c> (leave it alone).</summary>
public sealed record DeckSyncCutDecisionDto(int LotId, int Quantity, string Action, int? DestinationId);

/// <summary>A card short in the deck box that the user doesn't own.</summary>
public sealed record DeckBoxMissingCardDto(string CardName, string? SetCode, string? CollectorNumber, int Quantity);

/// <summary>Body of <c>POST /api/locations/{id}/deck-sync/apply</c>. <see cref="NotInCollection"/> replaces the
/// box's "not in collection" list.</summary>
public sealed record DeckSyncApplyRequest
{
    public IReadOnlyList<DeckSyncPickDto> Picks { get; init; } = [];
    public IReadOnlyList<DeckSyncCutDecisionDto> Cuts { get; init; } = [];
    public IReadOnlyList<DeckBoxMissingCardDto> NotInCollection { get; init; } = [];
}

public sealed record DeckSyncResultDto(int Added, int Removed, int Sideboarded, int NotInCollection)
{
    /// <summary>The put-back report written when some removed cards were returned to where they came from
    /// (the <c>"Return"</c> cut action), or null.</summary>
    public int? ReturnReportId { get; init; }
}

// --- deck deconstruct / return to origin ---

/// <summary>Body of <c>POST /api/locations/{id}/deck-return/preview</c> and <c>…/apply</c>.
/// <see cref="Lots"/>: the copies to return (lot + quantity) and/or <see cref="LotIds"/>: whole lots to return;
/// both empty returns every card in the deck box (deconstruct). <see cref="FallbackLocationId"/>: where copies with no known origin go (null = Bulk).
/// <see cref="SaveAsListName"/>: when set on a whole-deck apply, the deck's cards are saved as a card list of
/// that name first, so the deck can be rebuilt with the list's Fulfill.</summary>
public sealed record DeckReturnRequest
{
    public IReadOnlyList<DeckSyncPickDto>? Lots { get; init; }
    public IReadOnlyList<int>? LotIds { get; init; }
    public int? FallbackLocationId { get; init; }
    public string? SaveAsListName { get; init; }
}

/// <summary>One put-back line: copies of a card and where they go. <see cref="Issue"/> is <c>"None"</c> when
/// they go back where they came from, else why not (<c>NoOrigin</c>, <c>LocationGone</c>, <c>NoAccess</c>,
/// <c>WrongGame</c>, <c>SlotTaken</c>); then <see cref="OriginName"/> and the <c>Origin*</c> position say
/// where they would have gone and <see cref="SlotTakenBy"/> names the card now in that pocket.</summary>
public sealed record DeckReturnLineDto(
    int LotId, string CardName, string? SetCode, string? CollectorNumber, bool IsFoil, string? Condition,
    string? Language, int Quantity,
    int DestinationId, string DestinationName, string? DestinationType, string? SiteName,
    int? Page, int? Slot, string? Section, bool RejoinedStack,
    string Issue, string? OriginName, int? OriginPage, int? OriginSlot, string? OriginSection, string? SlotTakenBy);

/// <summary>What a return would do (nothing is changed yet).</summary>
public sealed record DeckReturnPreviewDto(
    int DeckBoxId, string DeckBoxName, bool WholeDeck, int FallbackLocationId, string FallbackLocationName,
    int CardCount, IReadOnlyList<DeckReturnLineDto> Lines);

/// <summary>What a return did: the saved report (<see cref="ReportId"/>, printable at
/// <c>…/deck-return/reports/{reportId}.pdf</c>) and the card list saved for rebuilding, if any.</summary>
public sealed record DeckReturnResultDto(
    int ReportId, int CardCount, int? ListId, IReadOnlyList<DeckReturnLineDto> Lines);

/// <summary>A saved put-back report of a deck box, newest first in listings.</summary>
public sealed record DeckReturnReportSummaryDto(
    int Id, DateTime CreatedUtc, string? CreatedBy, bool WholeDeck, int CardCount);

public sealed record RenameRequest
{
    public string Name { get; init; } = "";
}

public sealed record BoolValueRequest
{
    public bool Value { get; init; }
}

/// <summary>Sets one on/off flag on several locations at once.</summary>
public sealed record LocationsBoolRequest
{
    public List<int> Ids { get; init; } = [];
    public bool Value { get; init; }
}

// --- Bulk location edits (Locations page ▸ Select) ---

/// <summary>Changes the game and/or default sets of several locations at once. All or nothing: if any
/// location can't take the change, nothing is saved and the 422 body lists each one
/// (<see cref="LocationBulkFailureDto"/>).</summary>
public sealed record BulkLocationCardFilterRequest
{
    public List<int> Ids { get; init; } = [];
    /// <summary>"keep" (each location keeps its game), "any" (no game) or "set" (<see cref="Game"/>).</summary>
    public string GameMode { get; init; } = "keep";
    /// <summary>Game enum id (e.g. "Mtg") when <see cref="GameMode"/> is "set".</summary>
    public string? Game { get; init; }
    /// <summary>"keep", "replace", "add", "remove" or "clear". A location whose game changes starts from no
    /// sets. "replace"/"add" need every location to end up on the same game (the sets are that game's codes).</summary>
    public string SetsMode { get; init; } = "keep";
    public IReadOnlyList<string>? Sets { get; init; }
}

/// <summary>Moves several locations — with all their cards — to one site.</summary>
public sealed record BulkLocationSiteRequest
{
    public List<int> Ids { get; init; } = [];
    public int SiteId { get; init; }
}

/// <summary>One location a bulk edit couldn't apply to, and why.</summary>
public sealed record LocationBulkFailureDto(int Id, string Name, string Error);

/// <summary>How many locations a bulk edit changed (the rest already had the value).</summary>
public sealed record LocationBulkResultDto(int Changed, int Unchanged);

/// <summary>What deleting several locations would do — changes nothing.</summary>
public sealed record BulkLocationDeletePreviewRequest
{
    public List<int> Ids { get; init; } = [];
    /// <summary>True keeps the cards (moved to Bulk); false deletes them with the locations.</summary>
    public bool MoveCardsToBulk { get; init; } = true;
}

/// <summary>Deletes several locations. Every check is repeated on the server: <see cref="Token"/> must match
/// a fresh preview (else 409 — something changed since it was reviewed), <see cref="ConfirmLocationCount"/>
/// must equal the number of locations and, when the cards are deleted too, <see cref="ConfirmCopies"/> must
/// equal the number of copies.</summary>
public sealed record BulkLocationDeleteRequest
{
    public List<int> Ids { get; init; } = [];
    public bool MoveCardsToBulk { get; init; } = true;
    public string Token { get; init; } = "";
    public int ConfirmLocationCount { get; init; }
    public int? ConfirmCopies { get; init; }
}

/// <summary>A location a bulk delete would remove, with everything that hangs off it — every game's cards,
/// not just the selected game's.</summary>
public sealed record BulkDeleteLocationDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Type { get; init; } = "";
    public string? SiteName { get; init; }
    public string? Game { get; init; }
    /// <summary>Card stacks (single-card lots) and the copies in them.</summary>
    public int Lots { get; init; }
    public int Copies { get; init; }
    /// <summary>Last known market value of those copies.</summary>
    public decimal MarketValue { get; init; }
    /// <summary>Sealed-product lots stored here; they're kept but lose their location.</summary>
    public int SealedLots { get; init; }
    /// <summary>Copies listed for sale (TCGplayer / eBay / in-store, listed or picked) or live on eBay.</summary>
    public int ListedCopies { get; init; }
    /// <summary>Copies on an open (Created / Packed) order.</summary>
    public int OpenOrderCopies { get; init; }
    /// <summary>Copies held by a customer at the kiosk.</summary>
    public int HeldCopies { get; init; }
    /// <summary>List lines that point at copies here.</summary>
    public int ListReferences { get; init; }
    public bool DeckLinked { get; init; }
    public int Dividers { get; init; }
    public int PutBackReports { get; init; }
}

public sealed record BulkLocationDeletePreviewDto
{
    public bool MoveCardsToBulk { get; init; }
    public IReadOnlyList<BulkDeleteLocationDto> Locations { get; init; } = [];
    public int TotalLots { get; init; }
    public int TotalCopies { get; init; }
    public decimal TotalMarketValue { get; init; }
    public int TotalSealedLots { get; init; }
    public int TotalListedCopies { get; init; }
    public int TotalOpenOrderCopies { get; init; }
    public int TotalHeldCopies { get; init; }
    public int TotalListReferences { get; init; }
    /// <summary>Fingerprint of exactly what this preview showed; the delete must send it back.</summary>
    public string Token { get; init; } = "";
}

public sealed record BulkLocationDeleteResultDto(int LocationsDeleted, int CopiesMovedToBulk, int CopiesDeleted);

public sealed record NameAvailableDto(bool Available);

/// <summary>
/// A grouped collection search (POST /api/collection/grouped): the same filters as the flat search plus
/// <see cref="GroupBy"/>, the column keys to nest by, outermost first (setCode, rarity, condition,
/// language, isFoil, game, containerName, listingStatus). Groups open per <see cref="CollapsedByDefault"/>;
/// <see cref="Toggled"/> lists the <see cref="CardGroupDto.Id"/>s the user flipped from that default.
/// </summary>
public sealed record GroupedCollectionRequest
{
    public string? Game { get; init; }
    public string? Q { get; init; }
    public int? ContainerId { get; init; }
    public int? SiteId { get; init; }
    public int Skip { get; init; }
    public int Take { get; init; } = 100;
    public bool Stacked { get; init; }
    public string? Sort { get; init; }
    public string? Dir { get; init; }
    public IReadOnlyList<string> GroupBy { get; init; } = [];
    public bool CollapsedByDefault { get; init; }
    public IReadOnlyList<string> Toggled { get; init; } = [];
}

/// <summary>
/// Every row of one group in a grouped collection search (POST /api/collection/grouped/cards): the same
/// filters, <see cref="GroupBy"/> and <see cref="Stacked"/> as the <see cref="GroupedCollectionRequest"/>
/// that produced the header, plus that header's <see cref="CardGroupDto.Id"/> as <see cref="GroupId"/>.
/// </summary>
public sealed record GroupCardsRequest
{
    public string? Game { get; init; }
    public string? Q { get; init; }
    public int? ContainerId { get; init; }
    public int? SiteId { get; init; }
    public bool Stacked { get; init; }
    public IReadOnlyList<string> GroupBy { get; init; } = [];
    public string GroupId { get; init; } = "";
}

/// <summary>
/// A group header in a grouped card list. <see cref="Id"/> identifies the group's path (stable while the
/// grouping columns stay the same). <see cref="Key"/> is the raw value (e.g. "MH3", "true", "Listed", ""
/// for none); <see cref="Label"/> is the server's display text for data values (set / location / game
/// names) and equals <see cref="Key"/> otherwise. <see cref="Rows"/> counts the grid rows the group holds
/// (stacks when stacking), <see cref="Quantity"/> the copies, <see cref="Value"/> their market value.
/// <see cref="Continued"/> marks a header repeated at the top of a page that starts mid-group.
/// </summary>
public sealed record CardGroupDto
{
    public string Id { get; init; } = "";
    public int Level { get; init; }
    public string Field { get; init; } = "";
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public int Rows { get; init; }
    public int Quantity { get; init; }
    public decimal Value { get; init; }
    public bool Collapsed { get; init; }
    public bool Continued { get; init; }
}

/// <summary>One row of a grouped card list page: exactly one of <see cref="Group"/> / <see cref="Card"/>.</summary>
public sealed record GroupedCardRowDto(CardGroupDto? Group, CardDto? Card);

public sealed record UpdateCardRequest
{
    public string Condition { get; init; } = "NM";
    /// <summary>Printed language code (e.g. "ja"); null ⇒ leave the copy's language unchanged.</summary>
    public string? Language { get; init; }
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public int Quantity { get; init; } = 1;
    public decimal? PurchasePrice { get; init; }
    public string? Note { get; init; }
}

public sealed record MoveCardsRequest
{
    public IReadOnlyList<int> CardIds { get; init; } = [];
    public int ContainerId { get; init; }
    public string? Section { get; init; }
}

/// <summary>Split <see cref="Quantity"/> copies off a stacked lot into a new loose sibling lot in the
/// same location (so each copy can be placed in its own binder slot).</summary>
public sealed record SplitStackRequest
{
    public int Quantity { get; init; } = 1;
}

/// <summary>Bulk-edit selected cards (lots). Each <c>SetX</c> flag opts that field into the change —
/// only ticked fields are applied, so unticked fields keep their per-card values. Tags apply either
/// additively (union) or as a full replacement, per <see cref="TagsMode"/>.</summary>
public sealed record BulkUpdateCardsRequest
{
    public IReadOnlyList<int> CardIds { get; init; } = [];

    public bool SetCondition { get; init; }
    public string? Condition { get; init; }

    public bool SetLanguage { get; init; }
    /// <summary>Printed language code (e.g. "ja"); unknown/blank ⇒ English.</summary>
    public string? Language { get; init; }

    public bool SetFoil { get; init; }
    public bool IsFoil { get; init; }

    public bool SetQuantity { get; init; }
    public int Quantity { get; init; } = 1;

    public bool SetPurchasePrice { get; init; }
    public decimal? PurchasePrice { get; init; }

    public bool SetNote { get; init; }
    public string? Note { get; init; }

    public bool SetTags { get; init; }
    /// <summary>"add" (union onto each card) or "replace" (set the exact tag list on each card).</summary>
    public string TagsMode { get; init; } = "add";
    public IReadOnlyList<string> Tags { get; init; } = [];
}

public sealed record SetTagsRequest
{
    public IReadOnlyList<string> Tags { get; init; } = [];
}

// --- Sales & inventory ---

public sealed record WorkflowLaneDto(string Key, string Name, string Color, string Behavior);

public sealed record OrderDto
{
    public int Id { get; init; }
    public int CustomerId { get; init; }
    public string? CustomerName { get; init; }
    public string Channel { get; init; } = "";
    public string? OrderNumber { get; init; }
    public string OrderDate { get; init; } = "";
    public string Status { get; init; } = "";
    public string? StageKey { get; init; }
    public int LineItemCount { get; init; }
    public decimal LineTotal { get; init; }
    public decimal ShippingChargedToBuyer { get; init; }
    public decimal ShippingCost { get; init; }
    public decimal MarketplaceFees { get; init; }
    public string? TrackingNumber { get; init; }
    public string? Carrier { get; init; }
    public string? ShippedAt { get; init; }
    public string? Notes { get; init; }
    /// <summary>The site the order is sold and fulfilled at, and its name.</summary>
    public int SiteId { get; init; }
    public string? SiteName { get; init; }
    /// <summary>Every discount on the order (counter sales; 0 elsewhere).</summary>
    public decimal DiscountTotal { get; init; }
    /// <summary>Sales tax (counter sales; 0 elsewhere), already in the prices when <see cref="PricesIncludeTax"/>.</summary>
    public decimal TaxTotal { get; init; }
    public string? TaxLabel { get; init; }
    public bool PricesIncludeTax { get; init; }
    public string? CashierName { get; init; }
    public string? CompletedAt { get; init; }
    /// <summary>On the board, for an order from CardNexus.</summary>
    public CardNexusOrderSummaryDto? CardNexus { get; init; }
}

public sealed record SetOrderStatusRequest
{
    public string Status { get; init; } = "";
    public string? StageKey { get; init; }
}

public sealed record OrderLineDto(
    int Id, int? LotId, string Name, string? Set, string? Condition, bool IsFoil,
    int Quantity, decimal UnitSalePrice)
{
    /// <summary>The line's copies have already left inventory (the order shipped before): it can't be removed.</summary>
    public bool StockOut { get; init; }
    /// <summary>The line's discount plus its share of a cart discount (counter sales).</summary>
    public decimal Discount { get; init; }
    public bool Taxable { get; init; } = true;
    /// <summary>Copies of this line that came back.</summary>
    public int Returned { get; init; }
}

/// <summary>An order's header (<see cref="Order"/>) plus its line items, for the detail/edit view.</summary>
public sealed record OrderDetailDto(OrderDto Order, IReadOnlyList<OrderLineDto> Lines)
{
    /// <summary>How the order was paid (counter sales), oldest first.</summary>
    public IReadOnlyList<OrderPaymentDto> Payments { get; init; } = [];
    /// <summary>Copies that came back, oldest first.</summary>
    public IReadOnlyList<OrderReturnDto> Returns { get; init; } = [];
}

public sealed record CreateOrderRequest
{
    public int CustomerId { get; init; }
    public string Channel { get; init; } = "Manual";
    public string? OrderNumber { get; init; }
    /// <summary>The site to make it at (null = the default site). It moves to the site of the first copy added.</summary>
    public int? SiteId { get; init; }
}

/// <summary>Editable header fields for a pre-ship order.</summary>
public sealed record UpdateOrderRequest
{
    public string Channel { get; init; } = "Manual";
    public string? OrderNumber { get; init; }
    public string? TrackingNumber { get; init; }
    public string? Carrier { get; init; }
    public decimal ShippingChargedToBuyer { get; init; }
    public decimal ShippingCost { get; init; }
    public decimal MarketplaceFees { get; init; }
    public string? Notes { get; init; }
    /// <summary>Moves the order to another site (null = leave it).</summary>
    public int? SiteId { get; init; }
}

/// <summary>A scanned shipping-label barcode. With <see cref="Ship"/> set, a single open (Created/Packed)
/// match is shipped right away; otherwise the scan is only looked up.</summary>
public sealed record ShipScanRequest
{
    public string Code { get; init; } = "";
    public bool Ship { get; init; }
}

/// <summary>Result of a label scan. <see cref="Outcome"/>: <c>shipped</c> (this call shipped it),
/// <c>ready</c> (one open match, not shipped yet), <c>alreadyShipped</c> (only shipped/completed matches),
/// <c>ambiguous</c> (several open matches — pick one), <c>notFound</c>. <see cref="Tracking"/> is the
/// tracking number read from the barcode (routing prefixes stripped).</summary>
public sealed record ShipScanResultDto(string Outcome, string Tracking, IReadOnlyList<OrderDto> Orders);

public sealed record AddOrderLineRequest
{
    public int LotId { get; init; }
    public decimal UnitSalePrice { get; init; }
    /// <summary>Copies of the lot on the line (a stack of singles, sealed units).</summary>
    public int Quantity { get; init; } = 1;
}

/// <summary>A copy the order editor can add as a line (a single or sealed product): <see cref="Available"/> is
/// the lot's copies not already on an open (Created/Packed) order or held at the kiosk. <see cref="SiteName"/>
/// is set only when the copy is kept at a site other than the order's. <see cref="ListedPrice"/> /
/// <see cref="Status"/> are the listing's (for an unlisted copy: the suggested price and "").</summary>
public sealed record SellableListingDto(
    int LotId, string Name, string SetName, string SetCode, string? CollectorNumber,
    string? Condition, bool IsFoil, decimal ListedPrice, string Status, int Available)
{
    public int SiteId { get; init; } = 1;
    public string? SiteName { get; init; }
    /// <summary>"Single", or the sealed product's category; sealed rows have no condition or finish.</summary>
    public string Category { get; init; } = "Single";
    public bool IsListed { get; init; } = true;
    /// <summary>The listing's channel (Manual, TcgPlayer, Ebay) when listed.</summary>
    public string? Channel { get; init; }
    /// <summary>Suggested unit price: the listed price, else a sealed product's shelf price, else market.</summary>
    public decimal Price { get; init; }
    public decimal? MarketPrice { get; init; }
}

// --- Order CSV import ---

/// <summary>A reusable column-mapping template for importing orders from a CSV.
/// <see cref="ColumnMappings"/> maps a logical field name (see the field list from
/// <c>GET /api/orders/import/fields</c>) to a CSV header name.</summary>
public sealed record OrderImportTemplateDto
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsBuiltIn { get; init; }
    public string Channel { get; init; } = "Manual";
    public Dictionary<string, string> ColumnMappings { get; init; } = new();
}

/// <summary>Create (blank/absent <see cref="Id"/>) or update (existing custom id) a mapping template.</summary>
public sealed record SaveOrderImportTemplateRequest
{
    public string? Id { get; init; }
    public string Name { get; init; } = "";
    public string Channel { get; init; } = "Manual";
    public Dictionary<string, string> ColumnMappings { get; init; } = new();
}

/// <summary>One parsed CSV row plus how it maps onto existing data (mirrors the domain import row).</summary>
public sealed record OrderImportRowDto
{
    public string OrderNumber { get; init; } = "";
    public string CustomerName { get; init; } = "";
    public string? AddressLine1 { get; init; }
    public string? AddressLine2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? Country { get; init; }
    public DateTime OrderDate { get; init; }
    public decimal ShippingFeePaid { get; init; }
    public int ItemCount { get; init; }
    public decimal ValueOfProducts { get; init; }
    public string? TrackingNumber { get; init; }
    public string? Carrier { get; init; }
    public int? MatchedCustomerId { get; init; }
    public bool IsNewCustomer { get; init; }
    public bool IsDuplicateOrder { get; init; }
    public bool Include { get; init; }
    public bool CanInclude { get; init; }
    public string StatusText { get; init; } = "";
}

public sealed record OrderImportPreviewDto(
    IReadOnlyList<OrderImportRowDto> Rows, IReadOnlyList<string> Warnings);

/// <summary>Commit the (possibly re-selected) preview rows as orders under <see cref="Channel"/>.</summary>
public sealed record CommitOrderImportRequest
{
    public string Channel { get; init; } = "Manual";
    /// <summary>The site the new orders are made at (null = the default site).</summary>
    public int? SiteId { get; init; }
    public List<OrderImportRowDto> Rows { get; init; } = [];
}

public sealed record ActiveListingDto(
    int LotId, string Name, string SetName, string SetCode,
    string? Condition, bool IsFoil, decimal ListedPrice, string Status);

/// <summary>Full detail of a Listed/Picked listing for the Manage Listings screen, including the
/// listing <see cref="Id"/> and every editable sale property.</summary>
public sealed record ListingDetailDto(
    int Id, int LotId, string Name, string SetName, string SetCode,
    string? Condition, bool IsFoil, string Channel, string Status,
    decimal ListedPrice, int Quantity, string? Note,
    string? EbayItemId = null, string? EbayStatus = null, string? EbayViewUrl = null);

/// <summary>One active listing in the Listings grid: the listing, the card it sells and that card's
/// current per-copy market price (0 when the catalog has none). <see cref="ContainerName"/> is null when
/// the copy sits in a site the user can't read.</summary>
public sealed record ListingRowDto
{
    public int Id { get; init; }
    public int LotId { get; init; }
    public string Game { get; init; } = "";
    /// <summary>The catalog card id (View on TCGplayer resolves the printing from it).</summary>
    public string GameCardId { get; init; } = "";
    public string Name { get; init; } = "";
    public string SetName { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string Number { get; init; } = "";
    public string Rarity { get; init; } = "";
    /// <summary>"Single", or the sealed product's category (Box, Pack, …); sealed rows have no condition,
    /// language or finish.</summary>
    public string Category { get; init; } = "Single";
    public string Condition { get; init; } = "";
    public string Language { get; init; } = "";
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public string? ImageUri { get; init; }
    public string? ContainerName { get; init; }
    /// <summary>The site the listed copy is in.</summary>
    public string? SiteName { get; init; }
    public string Channel { get; init; } = "";
    public string Status { get; init; } = "";
    public decimal ListedPrice { get; init; }
    /// <summary>The price was set by hand: a reprice leaves it alone.</summary>
    public bool PriceLocked { get; init; }
    public int Quantity { get; init; }
    public decimal MarketPrice { get; init; }
    public string? Note { get; init; }
    public DateTime ListedAt { get; init; }
    public DateTime? PickedAt { get; init; }
    public string? EbayItemId { get; init; }
    public string? EbayStatus { get; init; }
    public string? EbayViewUrl { get; init; }
    /// <summary>eBay watchers (null until the engagement sync has read it). eBay never says who they are.</summary>
    public int? WatchCount { get; init; }
    /// <summary>Views, impressions and sales conversion (a fraction) over eBay's traffic window.</summary>
    public int? ViewCount { get; init; }
    public int? ImpressionCount { get; init; }
    public decimal? ConversionRate { get; init; }
    /// <summary>Where views came from: <c>search</c>, <c>direct</c>, <c>store</c>, <c>offEbay</c>, <c>otherEbay</c>.</summary>
    public Dictionary<string, int>? ViewSources { get; init; }
    /// <summary>eBay lets an offer go to this listing's interested buyers now.</summary>
    public bool OfferEligible { get; init; }
    public DateTime? OfferSentAt { get; init; }
    public DateTime? EngagementSyncedAt { get; init; }
    /// <summary>Listed price's distance from market as a fraction (+0.25 = 25 % above); null without a market price.</summary>
    public decimal? MarketDrift { get; init; }
}

/// <summary>One row of a Listings grid page: exactly one of <see cref="Group"/> / <see cref="Listing"/>.
/// A group's <see cref="CardGroupDto.Value"/> is the market value of its listed copies.</summary>
public sealed record ListingGridRowDto(CardGroupDto? Group, ListingRowDto? Listing);

/// <summary>Search the active listings like the Collection grid: <see cref="Q"/> takes the collection
/// search syntax plus <c>channel:</c> / <c>status:</c> (negate with <c>-</c>); sorting, grouping and
/// paging run over the whole filtered set. POST because <see cref="Toggled"/> can outgrow a query string.</summary>
public sealed record ListingSearchRequest
{
    public string? Game { get; init; }
    public string? Q { get; init; }
    public int Skip { get; init; }
    public int Take { get; init; } = 100;
    public string? Sort { get; init; }
    public string? Dir { get; init; }
    public List<string> GroupBy { get; init; } = [];
    public bool CollapsedByDefault { get; init; }
    public List<string> Toggled { get; init; } = [];
    /// <summary>Only listings of copies in this site (null = every site the user can read).</summary>
    public int? SiteId { get; init; }
}

/// <summary>A page of the Listings grid plus totals over every listing the search matched:
/// <see cref="ListedValue"/> / <see cref="MarketValue"/> are per-copy prices × listed quantity, and
/// <see cref="ListedLotIds"/> are the matched listings still waiting to be picked.</summary>
public sealed record ListingSearchResultDto(
    int Total, int Skip, int Take, IReadOnlyList<ListingGridRowDto> Items,
    int Listings, int Copies, decimal ListedValue, decimal MarketValue, IReadOnlyList<int> ListedLotIds);

/// <summary>Editable sale properties of an active listing.</summary>
public sealed record UpdateListingRequest
{
    public decimal ListedPrice { get; init; }
    public string Channel { get; init; } = "Manual";
    public int Quantity { get; init; } = 1;
    public string? Note { get; init; }
    /// <summary>Lock or unlock the price against reprices; null = lock it when the price changes.</summary>
    public bool? PriceLocked { get; init; }
}

/// <summary>List a single lot for sale. When <see cref="Quantity"/> is less than the lot's quantity the
/// lot is split so only the listed copies move when picked.</summary>
public sealed record CreateListingRequest
{
    public int LotId { get; init; }
    public int Quantity { get; init; } = 1;
    public decimal Price { get; init; }
    public string Channel { get; init; } = "Manual";
    public string? Note { get; init; }
}

/// <summary>A draft eBay listing for a lot: server-suggested title/description, the lot's current
/// condition/foil, and eBay category candidates from the eBay catalog search — used to prefill the
/// eBay section of the List for Sale dialog when the eBay channel is chosen.</summary>
public sealed record EbayListingDraftDto(
    string SuggestedTitle,
    string SuggestedDescription,
    string Condition,
    bool IsFoil,
    string Game,
    IReadOnlyList<EbayCategoryOptionDto> Categories);

/// <summary>One eBay catalog category candidate for a listing (from a catalog search match).</summary>
public sealed record EbayCategoryOptionDto(string CategoryId, string Title, decimal? Price);

/// <summary>List a lot for sale and push it to eBay as a published offer. Splits the lot like
/// <see cref="CreateListingRequest"/>, lists the copies locally (channel eBay), then publishes an
/// eBay offer for them. The local listing is kept even if the eBay push fails.</summary>
public sealed record CreateEbayListingRequest
{
    public int LotId { get; init; }
    public int Quantity { get; init; } = 1;
    public decimal Price { get; init; }
    public string? Note { get; init; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Condition { get; init; } = "NM";
    /// <summary>"FixedPrice" or "Auction".</summary>
    public string ListingType { get; init; } = "FixedPrice";
    public int? AuctionDuration { get; init; }
    public string? CategoryId { get; init; }
}

/// <summary>Result of an eBay list-for-sale. The lot is always listed locally; <see cref="Success"/>
/// reports whether the eBay push itself succeeded (false carries an <see cref="Error"/>).</summary>
public sealed record EbayListingResultDto(int LotId, bool Success, string? EbayItemId, string? Error);

/// <summary>Update (revise) an already-published eBay listing for a lot: re-pushes the offer with the
/// edited price/details and keeps the local listing's price in sync.</summary>
public sealed record ReviseEbayListingRequest
{
    public int ListingId { get; init; }
    public int LotId { get; init; }
    public decimal Price { get; init; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Condition { get; init; } = "NM";
    /// <summary>"FixedPrice" or "Auction".</summary>
    public string ListingType { get; init; } = "FixedPrice";
    public int? AuctionDuration { get; init; }
    public string? CategoryId { get; init; }
}

/// <summary>List several whole lots for sale at once, each at its own price.</summary>
public sealed record BulkListingItem(int LotId, decimal Price);

public sealed record BulkListingRequest
{
    public IReadOnlyList<BulkListingItem> Items { get; init; } = [];
    public string Channel { get; init; } = "Manual";
    public string? Note { get; init; }
}

/// <summary>Lot ids to act on (e.g. mark picked).</summary>
public sealed record LotIdsRequest
{
    public IReadOnlyList<int> LotIds { get; init; } = [];
}

/// <summary>App/sales settings surfaced to the SPA.</summary>
public sealed record SalesSettingsDto(int? ForSaleLocationId, bool MovePickedToForSaleLocation, bool OrderSearchAllGames);

public sealed record UpdateSalesSettingsRequest
{
    /// <summary>The for-sale location of its own site; null clears the one of <see cref="SiteId"/>.</summary>
    public int? ForSaleLocationId { get; init; }
    /// <summary>Whose for-sale location a null <see cref="ForSaleLocationId"/> clears (null = the default site).</summary>
    public int? SiteId { get; init; }
    public bool MovePickedToForSaleLocation { get; init; } = true;
    /// <summary>Null leaves the stored value unchanged.</summary>
    public bool? OrderSearchAllGames { get; init; }
}

/// <summary>Value-tier badge configuration for the scan page: the ISO currency code the thresholds are
/// denominated in, and the ascending price ceilings that split cards into value tiers. Four thresholds
/// define five tiers — a card priced at or below <c>Thresholds[0]</c> shows one currency sign, above
/// the last threshold shows five.</summary>
public sealed record ScanBadgeSettingsDto(string CurrencyCode, IReadOnlyList<decimal> Thresholds);

public sealed record UpdateScanBadgeSettingsRequest
{
    public string CurrencyCode { get; init; } = "USD";
    public IReadOnlyList<decimal> Thresholds { get; init; } = [];
}

/// <summary>The store/company identity printed on sales receipts. <see cref="LogoPath"/> is the stored
/// relative path (managed via the logo upload/delete endpoints, not writable through the config PUT);
/// <see cref="LogoUrl"/> is a ready-to-render URL (with a cache-busting version) or null when no logo is set.</summary>
public sealed record CompanyProfileDto
{
    public string? Name { get; init; }
    public string? AddressLine1 { get; init; }
    public string? AddressLine2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? Country { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? LogoPath { get; init; }
    public string? LogoUrl { get; init; }
}

/// <summary>Physical layout of a printed receipt for a thermal/roll printer. <see cref="WidthMm"/> is the
/// paper (roll) width — the receipt PDF is generated at exactly this width so it prints without scaling.</summary>
public sealed record ReceiptLayoutDto
{
    public double WidthMm { get; init; } = 80;
    public double MarginMm { get; init; } = 4;
    public double FontPointSize { get; init; } = 9;
    public bool ShowPrices { get; init; } = true;
    public string? FooterText { get; init; }
}

/// <summary>Everything the admin can configure for receipt printing: the company identity + logo and the
/// printer layout.</summary>
public sealed record ReceiptConfigDto(CompanyProfileDto Company, ReceiptLayoutDto Receipt);

public sealed record UpdateReceiptConfigRequest
{
    public CompanyProfileDto Company { get; init; } = new();
    public ReceiptLayoutDto Receipt { get; init; } = new();
}

/// <summary>Result of a logo upload: the refreshed company profile (carrying the new <c>LogoUrl</c>).</summary>
public sealed record LogoUploadResultDto(CompanyProfileDto Company);

public sealed record CustomerDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? AddressLine1 { get; init; }
    public string? AddressLine2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? Country { get; init; }
    /// <summary>Store credit balance (sum of the customer's ledger).</summary>
    public decimal StoreCredit { get; init; }
    /// <summary>Buys without sales tax (counter sales charge none).</summary>
    public bool TaxExempt { get; init; }
    /// <summary>The customer's reward level, if any, and reward points.</summary>
    public RewardLevelRefDto? RewardLevel { get; init; }
    public int Points { get; init; }
    /// <summary>Cards on the customer's buy list still wanted, and copies held for them now (list reads only).</summary>
    public int BuyListOpen { get; init; }
    public int HoldsActive { get; init; }
    /// <summary>The customer has a kiosk PIN; the PIN itself is never given out.</summary>
    public bool KioskPinSet { get; init; }
    /// <summary>The buyer's eBay user name (set by the eBay order sync; the customer's key there).</summary>
    public string? EbayUsername { get; init; }
    /// <summary>eBay orders not cancelled and what was paid for them less refunds (list reads only).</summary>
    public int EbayOrders { get; init; }
    public decimal EbaySpend { get; init; }
    /// <summary>The buyer's CardNexus user name.</summary>
    public string? CardNexusUsername { get; init; }
    /// <summary>CardNexus orders not cancelled, and what the buyer paid for them less refunds.</summary>
    public int CardNexusOrders { get; init; }
    public decimal CardNexusSpend { get; init; }
}

public sealed record ProductDto
{
    public int Id { get; init; }
    /// <summary>The game id; null for a general retail product (no game).</summary>
    public string? Game { get; init; }
    /// <summary>A sealed product's packaging type (Box, Pack…; Other for general retail).</summary>
    public string Category { get; init; } = "";
    /// <summary>What kind of store product it is (<c>RetailCategory</c>: SealedTcg, Supplies, BoardGames…).</summary>
    public string RetailCategory { get; init; } = "SealedTcg";
    public string Name { get; init; } = "";
    public string? SetName { get; init; }
    public string? SetCode { get; init; }
    public string? Upc { get; init; }
    /// <summary>Other barcodes the product is found by (new packaging, case codes).</summary>
    public IReadOnlyList<string> AlternateBarcodes { get; init; } = [];
    public string? Sku { get; init; }
    public string? Brand { get; init; }
    /// <summary>False = its sale lines start untaxed.</summary>
    public bool IsTaxable { get; init; } = true;
    public decimal? LastMarketPrice { get; init; }
    public int TotalQuantity { get; init; }
    /// <summary>The sealed catalog product this product is linked to; its market price then comes from
    /// the catalog (read-only in the editor).</summary>
    public int? TcgplayerProductId { get; init; }
    /// <summary>The store's shelf price for one unit; null = the market price.</summary>
    public decimal? SellPrice { get; init; }
    /// <summary>The shelf price was set by hand: a reprice leaves it alone.</summary>
    public bool SellPriceLocked { get; init; }
    public string? ImageUri { get; init; }
    /// <summary>When the market price was last updated (ISO-8601 UTC).</summary>
    public string? PriceUpdatedAt { get; init; }
    /// <summary>The product's own department; null = its category's (singles: TCG Singles, sealed: TCG Sealed).</summary>
    public int? DepartmentId { get; init; }
}

// --- Departments ---

/// <summary>A store department. <see cref="TaxRatePercent"/> null = the site's tax rate, 0 = tax-exempt.
/// <see cref="Products"/> counts products in it (those without a department count in their category's);
/// <see cref="HasSales"/> = past sales were recorded under it.</summary>
public sealed record DepartmentDto(
    int Id, string? SystemKey, string Name, string? Description, decimal? TaxRatePercent, bool IsActive, int SortOrder,
    int Products, bool HasSales, bool CanArchive, bool CanDelete);

/// <summary>Create or edit a department (every field is replaced).</summary>
public sealed record DepartmentSaveRequest
{
    public string Name { get; init; } = "";
    public string? Description { get; init; }
    /// <summary>Its own tax rate in percent; null = follow the site's rate; 0 = tax-exempt.</summary>
    public decimal? TaxRatePercent { get; init; }
}

public sealed record DepartmentReorderRequest(IReadOnlyList<int> Ids);

/// <summary>A sealed product in the TCGplayer sealed catalog. <see cref="Category"/> is a guess from the name.</summary>
public sealed record SealedCatalogProductDto
{
    public int ProductId { get; init; }
    public string Game { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string SetName { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; init; } = "";
    public string? Upc { get; init; }
    public string? ImageUrl { get; init; }
    public string? Url { get; init; }
    public string? ReleasedOn { get; init; }
    public decimal? MarketPrice { get; init; }
    public decimal? LowPrice { get; init; }
    public string? PriceUpdatedAt { get; init; }
}

/// <summary>A barcode looked up for a new product: the catalog products carrying it, else the product
/// title a barcode database knows (<see cref="Title"/>) and catalog products whose name matches it.</summary>
public sealed record UpcLookupDto(
    string Upc,
    IReadOnlyList<SealedCatalogProductDto> Exact,
    string? Title,
    IReadOnlyList<SealedCatalogProductDto> Similar)
{
    /// <summary>The maker, from the barcode database (with <see cref="Title"/>).</summary>
    public string? Brand { get; init; }
    /// <summary>A product picture from the barcode database.</summary>
    public string? ImageUrl { get; init; }
}

/// <summary>What a code scanned or typed at Inventory ▸ Receive names: the normalized code, and the store product
/// carrying it (with its quantity in readable sites) or null when none does, so the page opens Add lot or New
/// product. <see cref="MatchedBy"/> = Barcode, AlternateBarcode or Sku. <see cref="Others"/> = more products
/// sharing the code (should be none: codes are unique).</summary>
public sealed record InventoryCodeLookupDto(
    string Code,
    bool IsBarcode,
    ProductDto? Product,
    string? MatchedBy,
    IReadOnlyList<ProductDto> Others);

/// <summary>Link a product to a sealed catalog product (null unlinks).</summary>
public sealed record LinkProductRequest(int? TcgplayerProductId);

/// <summary>A suggested catalog product for one of the store's unlinked products.</summary>
public sealed record SealedLinkSuggestionDto(
    int ProductId, string ProductName, string? ProductSetCode, SealedCatalogProductDto Candidate, double Score, bool ByUpc);

public sealed record BulkLinkItem(int ProductId, int TcgplayerProductId);

public sealed record BulkLinkRequest(IReadOnlyList<BulkLinkItem> Links);

public sealed record BulkLinkResult(int Linked);

public sealed record InventoryLotDto
{
    public int Id { get; init; }
    public int ProductId { get; init; }
    public int Quantity { get; init; }
    public decimal? UnitCost { get; init; }
    public int? LocationId { get; init; }
    /// <summary>Name of the lot's location (null when it has none). Filled by the Inventory lots read.</summary>
    public string? LocationName { get; init; }
    /// <summary>Name of the lot's site (no location = the default site). Filled by the Inventory lots read.</summary>
    public string? SiteName { get; init; }
    public string? Source { get; init; }
    public string? AcquisitionDate { get; init; }
    public string? Note { get; init; }
    /// <summary>Pre-orders the new copies were set aside for. Filled only by Add lot.</summary>
    public IReadOnlyList<PreOrderAllocationDto>? PreOrders { get; init; }
    /// <summary>The lot's active listing (channel, status, price, copies), else null. Filled by the Inventory
    /// lots read.</summary>
    public string? ListingChannel { get; init; }
    public string? ListingStatus { get; init; }
    /// <summary>As on a card: how the lot's CardNexus listing is doing. Filled by the Inventory lots read.</summary>
    public string? CardNexusStatus { get; init; }
    public decimal? ListedPrice { get; init; }
    public int? ListedQuantity { get; init; }
}

public sealed record InventoryValuationDto(int TotalUnits, decimal TotalCost, decimal TotalMarket, int InTransitUnits = 0);

// --- Customer / inventory writes ---

/// <summary>Create or edit a customer. On edit, only these fields are patched; address/notes not
/// exposed here are left untouched.</summary>
public sealed record CustomerUpsertRequest
{
    public string Name { get; init; } = "";
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? AddressLine1 { get; init; }
    public string? AddressLine2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? Country { get; init; }
    /// <summary>Null = leave as it is (older clients don't send it).</summary>
    public bool? TaxExempt { get; init; }
}

/// <summary>Create or edit a sealed-product catalog entry.</summary>
public sealed record ProductUpsertRequest
{
    /// <summary>The game id; blank/null = no game (allowed for every retail category but SealedTcg).</summary>
    public string? Game { get; init; } = "";
    public string Category { get; init; } = "Box";
    /// <summary>SealedTcg (the default), Supplies, BoardGames, MiniaturesAndRpg, SnacksAndBeverages,
    /// ApparelAndMerch or Other.</summary>
    public string? RetailCategory { get; init; }
    public string Name { get; init; } = "";
    public string? SetName { get; init; }
    public string? SetCode { get; init; }
    public string? Upc { get; init; }
    /// <summary>Other barcodes; null = leave them as they are (an edit), else the full list.</summary>
    public IReadOnlyList<string>? AlternateBarcodes { get; init; }
    public string? Sku { get; init; }
    public string? Brand { get; init; }
    /// <summary>Null = taxable (a new product) or unchanged (an edit).</summary>
    public bool? IsTaxable { get; init; }
    /// <summary>Ignored while the product is linked to the catalog (the catalog's price wins).</summary>
    public decimal? LastMarketPrice { get; init; }
    /// <summary>The sealed catalog product to link to; null = not linked (unlinks an edited product).</summary>
    public int? TcgplayerProductId { get; init; }
    public decimal? SellPrice { get; init; }
    /// <summary>Lock or unlock the shelf price against reprices; null = lock it when the shelf price changes.</summary>
    public bool? SellPriceLocked { get; init; }
    /// <summary>The product's department; null = its category's.</summary>
    public int? DepartmentId { get; init; }
}

/// <summary>Add or edit an inventory lot (owned quantity of a product at a location).</summary>
public sealed record LotUpsertRequest
{
    public int Quantity { get; init; } = 1;
    public decimal? UnitCost { get; init; }
    public int? LocationId { get; init; }
    /// <summary>Who it came from (supplier, distributor, customer).</summary>
    public string? Source { get; init; }
    /// <summary>When it was received (ISO date or date-time); null = now (a new lot) or unchanged (an edit).</summary>
    public string? AcquisitionDate { get; init; }
    /// <summary>A note on the lot; null = none (a new lot) or unchanged (an edit).</summary>
    public string? Note { get; init; }
}

// --- Trades ---

/// <summary>One outgoing card within a trade.</summary>
public sealed record TradeCardDto(
    string Game, string CardName, string? SetCode, string? SetName,
    string? CollectorNumber, bool Foil, bool IsOffDatabase, decimal? EstimatedValue);

/// <summary>A recorded trade session (cards traded away for a received note/photo/value), newest
/// first, with how many replacement lots have since been linked to it.</summary>
public sealed record TradeSummaryDto(
    int Id, string Label, string Note, string CreatedAt, decimal OutgoingValue,
    decimal? ReceivedValue, decimal? ValueDelta, int ReplacementCount, bool HasPhoto,
    IReadOnlyList<TradeCardDto> OutgoingCards);

// --- Card lists ---

/// <summary>A saved list. <see cref="Language"/> is its forced card language (null = any);
/// <see cref="SourceUrl"/> is the deck URL it was imported from (what "update from URL" re-fetches).</summary>
public sealed record CardListDto(int Id, string Name, string Game, string? Notes, int ItemCount,
    string? Language = null, string? SourceUrl = null);

/// <summary>A card on a saved list. <see cref="OwnedQuantity"/> is how many of <see cref="Quantity"/> the
/// collection already covers with the exact printing (see <c>ListFulfillmentPlanner</c>);
/// <see cref="InCollection"/> is true when that's at least one. <see cref="AwaitingPurchase"/> marks an item
/// whose owned copies were already moved, leaving only copies to buy. <see cref="IsSubstitute"/> marks an
/// owned copy of another printing approved to stand in for a missing card. <see cref="IgnoredQuantity"/> counts
/// copies of the printing that don't count because they're in a location ignored for lists or listed for
/// sale. <see cref="ImageUri"/> is the
/// best display art (local cache when downloaded, else catalog CDN) for hover previews. <see cref="Language"/> is
/// the printing's catalog language, set only when the list forces a language and the game's catalog serves other
/// languages (so the page can flag a printing that isn't in the list's language).</summary>
public sealed record CardListItemDto(
    int Id, string GameCardId, string CardName, string? SetCode, string? CollectorNumber,
    bool IsFoil, string? FoilType, int Quantity, decimal? MarketPrice, bool IsUnpriced,
    bool InCollection, string? ImageUri, int OwnedQuantity = 0, bool AwaitingPurchase = false,
    bool IsSubstitute = false, int IgnoredQuantity = 0, string? Language = null);

public sealed record CreateListRequest
{
    public string Name { get; init; } = "";
    public string Game { get; init; } = "Mtg";
}

/// <summary>Fulfil a list in one step: owned copies move to <see cref="MoveToContainerId"/> and copies not in
/// the collection are created as new lots (in <see cref="Condition"/>) at <see cref="AddToContainerId"/>.
/// Either may be omitted to do only the other half; at least one is required.</summary>
public sealed record FulfillListRequest
{
    public int? MoveToContainerId { get; init; }
    public int? AddToContainerId { get; init; }
    public string Condition { get; init; } = "NM";
}

/// <summary>Copies moved and created, how many copies are still on the list, and whether the list was
/// emptied (and so deleted).</summary>
public sealed record FulfillListResultDto(int Moved, int Added, int Remaining, bool ListDeleted, int RuleTagged = 0);

public sealed record SetQuantityRequest
{
    public int Quantity { get; init; } = 1;
}

/// <summary>Add a single catalog card ("a wholly new card") to a list. This only records a frozen
/// printing reference on the list — it never creates a lot or touches the collection.</summary>
public sealed record AddListItemRequest
{
    public string GameCardId { get; init; } = "";
    public string Name { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? CollectorNumber { get; init; }
    public string? Rarity { get; init; }
    public string? ImageUri { get; init; }
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public int Quantity { get; init; } = 1;
}

/// <summary>Add a card the user already owns to a list by referencing an existing inventory lot. Adding
/// does not move or mutate the lot; on commit the referenced copies are relocated to the target location
/// (rather than duplicated).</summary>
public sealed record AddListItemFromCollectionRequest
{
    public int LotId { get; init; }
    public int Quantity { get; init; } = 1;
}

/// <summary>Import a decklist from a Moxfield/Archidekt URL into a card list. When <see cref="ListId"/> is
/// null a new list is created (named after the fetched deck); otherwise the deck's cards are appended to the
/// existing list. <see cref="Game"/> is only used when creating a new list.</summary>
public sealed record ImportListUrlRequest
{
    public string Url { get; init; } = "";
    public int? ListId { get; init; }
    public string Game { get; init; } = "Mtg";
    /// <summary>Forced card language for a newly created list (null/blank = any). Ignored when appending.</summary>
    public string? Language { get; init; }
}

public sealed record SetListLanguageRequest
{
    /// <summary>A card language code, or null/blank for any language.</summary>
    public string? Language { get; init; }
}

/// <summary>Re-fetch a list's deck. <see cref="Url"/> overrides (and, on apply, replaces) the stored source URL.</summary>
public sealed record ListUpdatePreviewRequest
{
    public string? Url { get; init; }
}

/// <summary>One reviewed difference: <see cref="Kind"/> is <c>Add</c>, <c>Remove</c> or <c>Change</c>.
/// Applying it sets the printing's quantity on the list to <see cref="NewQuantity"/>.</summary>
public sealed record ListUpdateRowDto(
    string Kind, string GameCardId, string CardName, string? SetCode, string? SetName, string? CollectorNumber,
    string? Rarity, string? ImageUri, bool IsFoil, int OldQuantity, int NewQuantity, decimal? Price,
    bool HandAdded, int OwnedQuantity);

public sealed record ListUpdatePreviewDto(
    string DeckName, string Url, IReadOnlyList<ListUpdateRowDto> Rows, int UnchangedCount,
    IReadOnlyList<string> UnresolvedNames);

/// <summary>The rows the user approved (as returned by the preview), applied as-is.</summary>
public sealed record ListUpdateApplyRequest
{
    public string? Url { get; init; }
    public List<ListUpdateRowDto> Rows { get; init; } = [];
}

/// <summary>An owned copy that could stand in for a missing list card. <see cref="IgnoredReason"/>
/// (<c>Location</c> / <c>Listed</c>) marks a copy shown for information only: it can't be used.</summary>
public sealed record ListSubstituteCandidateDto(
    int LotId, string GameCardId, string CardName, string? SetCode, string? CollectorNumber, bool IsFoil,
    string Language, string Condition, string LocationName, int? Page, int? Slot, string? Section,
    int Available, int Suggested, string? ImageUri, string? IgnoredReason = null);

/// <summary>A list card the exact-printing match left short by <see cref="Missing"/> copies, and the stand-ins found.</summary>
public sealed record ListItemSubstitutesDto(
    int ItemId, string CardName, string? SetCode, string? CollectorNumber, bool IsFoil, int Missing,
    IReadOnlyList<ListSubstituteCandidateDto> Candidates);

public sealed record ListSubstitutionDto(int ItemId, int LotId, int Quantity);

public sealed record ListSubstitutionsApplyRequest
{
    public List<ListSubstitutionDto> Substitutions { get; init; } = [];
}

/// <summary>Outcome of a URL import. <see cref="ListId"/>/<see cref="ListName"/> identify the target list
/// (created or existing); <see cref="UnresolvedNames"/> are deck cards that couldn't be matched to a printing.</summary>
public sealed record ImportListResultDto(
    int ListId, string ListName, bool ListCreated, int AddedCount, IReadOnlyList<string> UnresolvedNames);

// --- Catalog refresh ---

/// <summary>One catalog-refresh job (running or recent). <see cref="State"/> is running|succeeded|failed;
/// <see cref="Operation"/> is prices|bulk|hashes|images. <see cref="Scheduled"/> marks jobs started by the
/// automatic update schedule.</summary>
public sealed record CatalogJobDto(
    string Game, string Operation, string State, string Message, string StartedAt, string? FinishedAt,
    bool Scheduled = false);

/// <summary>The automatic catalog update schedule. <see cref="Times"/> are "HH:mm" in the server's
/// local time; <see cref="Days"/> are day names (Sunday…Saturday); <see cref="Games"/> are game ids.</summary>
public sealed record CatalogScheduleDto
{
    public bool Enabled { get; init; }
    public IReadOnlyList<string> Times { get; init; } = [];
    public IReadOnlyList<string> Days { get; init; } = [];
    public IReadOnlyList<string> Games { get; init; } = [];
    public bool UpdateCards { get; init; } = true;
    public bool UpdatePrices { get; init; } = true;
    public bool UpdateSealed { get; init; } = true;
}

/// <summary>The schedule plus its status: the next run (ISO-8601 UTC; null when off), the last run's
/// outcome, whether a run is in progress, the server's time zone (times are in it) and whether the
/// caller may edit it (admins only).</summary>
public sealed record CatalogScheduleResponse(
    CatalogScheduleDto Schedule,
    string? NextRunAt,
    string? LastRunStartedAt,
    string? LastRunFinishedAt,
    int LastRunJobCount,
    int LastRunFailedCount,
    IReadOnlyList<string> LastRunFailures,
    bool IsRunning,
    string TimeZone,
    bool CanEdit);

/// <summary>One game's catalog: <see cref="SetCount"/> 0 = no card data downloaded yet.</summary>
public sealed record CatalogGameSummaryDto(string Game, string DisplayName, int SetCount, int SealedProductCount = 0);

public sealed record CatalogStatusDto(CatalogJobDto? Running, IReadOnlyList<CatalogJobDto> Recent);

public sealed record CatalogRefreshRequest
{
    public string Game { get; init; } = "";
    /// <summary>prices | bulk | hashes.</summary>
    public string Operation { get; init; } = "prices";
}

/// <summary>A game's language options. <see cref="Downloadable"/> are the languages its catalog source
/// can download (English first); <see cref="Selected"/> is the saved download selection (always includes
/// "en"); <see cref="CardLanguages"/> are every language an owned copy can be tagged with.</summary>
public sealed record CatalogLanguagesDto(
    string Game, IReadOnlyList<string> Downloadable, IReadOnlyList<string> Selected, IReadOnlyList<string> CardLanguages);

public sealed record SetCatalogLanguagesRequest
{
    public string Game { get; init; } = "";
    public IReadOnlyList<string> Languages { get; init; } = [];
}

/// <summary>One catalog set's code (Settings ▸ Catalog data ▸ Set codes). <see cref="UpstreamCode"/> is
/// TCGplayer's; <see cref="SetCode"/> is the one OmniCard uses. <see cref="Source"/>: <c>Upstream</c>,
/// <c>Override</c> (an admin correction) or <c>Automatic</c> (the game's built-in fix).
/// <see cref="OverrideStatus"/> (when an override exists): <c>Active</c>, <c>FixedUpstream</c> (TCGplayer now
/// agrees, so it does nothing) or <c>UpstreamChanged</c> (TCGplayer changed to another code, which is used).
/// <see cref="SharedWith"/> names the other sets with the same code.</summary>
public sealed record CatalogSetCodeDto(
    int GroupId,
    string SetName,
    string Lang,
    string UpstreamCode,
    string SetCode,
    string Source,
    string? OverrideStatus,
    string? OverrideCode,
    string? OverrideNote,
    string? OverrideBy,
    string? OverrideAt,
    string? AutomaticCode,
    int CardCount,
    IReadOnlyList<string> SharedWith);

/// <summary>A game's catalog sets and their codes. <see cref="Supported"/> is false for games whose set
/// codes can't be corrected (their catalog isn't from TCGplayer).</summary>
public sealed record CatalogSetCodesDto(string Game, bool Supported, IReadOnlyList<CatalogSetCodeDto> Sets);

/// <summary>Saves a set-code override. A code equal to TCGplayer's removes the override.</summary>
public sealed record SaveSetCodeOverrideRequest
{
    public string SetCode { get; init; } = "";
    public string? Note { get; init; }
}

// --- eBay ---

/// <summary>eBay connection state for the settings screen. <see cref="Connected"/> = valid OAuth
/// tokens on file; <see cref="Configured"/> = the app credentials needed to attempt a connection are
/// all present (<see cref="MissingConfig"/> lists any that aren't). <see cref="UsesBroker"/> = token
/// calls and the sign-in redirect go through the eBay token broker, so connecting returns to this
/// server automatically.</summary>
public sealed record EbayStatusDto(bool Connected, bool Configured, IReadOnlyList<string> MissingConfig, bool UsesBroker);

public sealed record EbaySetupResultDto(bool Success, string? Message);

/// <summary>Finishes the eBay connection without a callback: <see cref="Input"/> is the address eBay
/// showed after consent (or the bare authorization code), as pasted by the user.</summary>
public sealed record EbayConnectCodeRequest(string? Input);

/// <summary>Editable eBay seller settings (address for the inventory location + shipping/return policy
/// inputs) surfaced in Settings ▸ eBay, plus read-only setup results (policy ids / provisioning state)
/// for display. <see cref="ReturnShippingPaidBy"/> is "Buyer" or "Seller".</summary>
public sealed record EbaySellingSettingsDto
{
    // Inventory location (editable)
    public string? LocationName { get; init; }
    public string? AddressLine1 { get; init; }
    public string? AddressLine2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? Country { get; init; } // ISO 3166-1 alpha-2, e.g. "US"
    public string? Phone { get; init; }

    // Shipping policy (editable)
    public bool FreeShipping { get; init; } = true;
    public decimal ShippingCost { get; init; }
    public int HandlingTimeDays { get; init; } = 1;
    public string ShippingServiceCode { get; init; } = "USPSPriority";

    // Return policy (editable)
    public bool ReturnsAccepted { get; init; } = true;
    public int ReturnWindowDays { get; init; } = 30;
    public string ReturnShippingPaidBy { get; init; } = "Buyer";

    // Setup results (read-only; written by "Run seller setup")
    public bool LocationProvisioned { get; init; }
    public string? FulfillmentPolicyId { get; init; }
    public string? PaymentPolicyId { get; init; }
    public string? ReturnPolicyId { get; init; }
    public DateTime? SetupCompletedAt { get; init; }
}

// --- Decklist check ---

public sealed record DecklistCheckRequest
{
    public string? Url { get; init; }
    public string? Text { get; init; }
    public string Game { get; init; } = "Mtg";
}

/// <summary>An owned copy allocated to a decklist entry — which lot to pull, how many copies, and where it is.</summary>
public sealed record DecklistPickDto(
    int LotId,
    int? LocationId,
    string LocationName,
    string? LocationType,
    int? Page,
    int? Slot,
    string? Section,
    string SetCode,
    string CollectorNumber,
    bool IsFoil,
    string Condition,
    int Quantity,
    bool IsListed);

public sealed record DecklistEntryDto(
    string CardName,
    int QuantityNeeded,
    string? SetCode,
    decimal? MarketPrice,
    string? ImageUri,
    string? CollectorNumber = null,
    IReadOnlyList<DecklistPickDto>? Picks = null);

/// <summary>A single (lot, copies) pair to move — taken from a decklist check's picks.</summary>
public sealed record DecklistMovePick(int LotId, int Quantity);

public sealed record DecklistMoveRequest
{
    public int ContainerId { get; init; }
    public IReadOnlyList<DecklistMovePick> Picks { get; init; } = [];
}

public sealed record DecklistMoveResultDto(int Moved);

public sealed record DecklistCheckDto
{
    public string DeckName { get; init; } = "";
    public string Game { get; init; } = "";
    public int TotalOwned { get; init; }
    public int TotalMissing { get; init; }
    public int TotalCards { get; init; }
    public decimal EstimatedCost { get; init; }
    public IReadOnlyList<DecklistEntryDto> Owned { get; init; } = [];
    public IReadOnlyList<DecklistEntryDto> Missing { get; init; } = [];
}

// --- Import result ---

public sealed record CsvImportResultDto(int Imported, int TotalRows, string DetectedFormat, IReadOnlyList<string> Warnings);

/// <summary>Import a Moxfield/Archidekt deck URL straight into a location as owned lots.</summary>
public sealed record ImportUrlRequest
{
    public string Url { get; init; } = "";
    public string Game { get; init; } = "Mtg";
    public int ContainerId { get; init; }
    public string? Condition { get; init; }
    /// <summary>Skip a card when a lot of the same printing + finish + condition already exists.</summary>
    public bool SkipDuplicates { get; init; }
}

/// <summary><see cref="Imported"/> counts copies (sum of quantities) written as new lots;
/// <see cref="Skipped"/> copies skipped as duplicates; <see cref="UnresolvedNames"/> are deck lines
/// with no matching printing in the catalog; <see cref="SubstitutedNames"/> are lines whose exact set +
/// collector number wasn't in the catalog, so the cheapest printing of the name was used instead.</summary>
public sealed record ImportUrlResultDto(
    string DeckName, int Imported, int Skipped, int TotalCards,
    IReadOnlyList<string> UnresolvedNames, IReadOnlyList<string> SubstitutedNames, int RuleTagged = 0,
    bool LinkedDeckBox = false, IReadOnlyList<CustomerHoldDto>? CustomerHolds = null);

/// <summary>Body of <c>POST /api/import/location/{id}/url</c>: a Moxfield/Archidekt deck imported
/// all-or-nothing into the location in the route.</summary>
public sealed record LocationUrlImportRequest
{
    public string Url { get; init; } = "";
    public string? Condition { get; init; }
    /// <summary>The lane of a multi-lane location the cards go into (null = automatic).</summary>
    public string? Lane { get; init; }
}

/// <summary>One problem (or note) about an import line. <see cref="Row"/> is the CSV spreadsheet row
/// (header = row 1); null for deck-URL imports and whole-file problems.</summary>
public sealed record LocationImportIssueDto(int? Row, string? Card, string Message);

/// <summary>A successful all-or-nothing location import: every line was written. <see cref="Source"/>
/// is the deck name or file name; <see cref="Format"/> the detected CSV format (null for URLs).
/// <see cref="Substitutions"/> lists lines whose exact printing wasn't in the catalog and were
/// imported as another printing of the same card.</summary>
public sealed record LocationImportResultDto(
    string Source, string? Format, int Lines, int Copies, IReadOnlyList<LocationImportIssueDto> Substitutions,
    int RuleTagged = 0, bool LinkedDeckBox = false, IReadOnlyList<CustomerHoldDto>? CustomerHolds = null);

/// <summary>A rejected location import (HTTP 422): nothing was written. <see cref="Error"/> is the
/// summary; <see cref="Errors"/> every problem found, so the user can fix them all in one pass.</summary>
public sealed record LocationImportFailureDto(string Error, IReadOnlyList<LocationImportIssueDto> Errors);

// --- Scan (server-side image matching) ---

/// <summary>The result of matching one uploaded card image against a game's catalog. When
/// <see cref="Matched"/> is false the identity fields are null and the client falls through to the
/// correction search. <see cref="ScanHash"/> is the scan's 64-bit pHash as a decimal string so it
/// round-trips through JSON/JS without the 53-bit precision loss a JS number would incur.</summary>
public sealed record ScanMatchDto
{
    public bool Matched { get; init; }
    public string Game { get; init; } = "";
    public string? GameCardId { get; init; }
    public string? Name { get; init; }
    public string? SetName { get; init; }
    public string? SetCode { get; init; }
    public string? CollectorNumber { get; init; }
    public string? Rarity { get; init; }
    public string? ImageUri { get; init; }
    public double? Confidence { get; init; }
    /// <summary>The card's current market price (from the game catalog), when matched; null if unknown.
    /// Drives the scan tile's value-tier "currency sign" badge. Denominated in the catalog's currency
    /// (USD); display formatting/localization happens client-side.</summary>
    public decimal? MarketPrice { get; init; }
    /// <summary>The finish <see cref="MarketPrice"/> is for (true = foil): the scan's foil setting, or the finish
    /// read off the card. A reviewer who changes the copy's finish needs the other finish's price
    /// (<c>POST /api/scan/prices</c>). Null on matches stored before it was recorded.</summary>
    public bool? MarketPriceFoil { get; init; }
    /// <summary>True when no lot of this card (by game + card id, any finish) yet exists in the
    /// collection — i.e. this scan is a card you don't already own. Drives the "new card" gold-star
    /// badge. False when unmatched.</summary>
    public bool IsNew { get; init; }
    public string ScanHash { get; init; } = "";
    /// <summary>A browser-renderable (JPEG data-URI) preview of the uploaded scan, populated by the
    /// server only when the upload's own format can't be shown in an <c>&lt;img&gt;</c> (e.g. TIFF).
    /// Null for JPEG/PNG, where the client previews its local copy directly.</summary>
    public string? ScanPreviewDataUri { get; init; }
    /// <summary>Set when matching could not run at all (e.g. game catalog unavailable); distinct
    /// from a clean "no match" (<see cref="Matched"/> false, no error).</summary>
    public string? Error { get; init; }
    /// <summary>The scanner profile the scan was read as, and a better fit when its framing says it came
    /// from another scanner. Null for webcam / photo captures.</summary>
    public ScanScannerDto? Scanner { get; init; }
    /// <summary>The card's printed edition read from the scan (Yu-Gi-Oh! only): "1st Edition" or
    /// "Limited Edition" when that text is present, else null (Unlimited — no edition text printed,
    /// or edition not applicable to this game). Informational at review time.</summary>
    public string? Edition { get; init; }
    /// <summary>True when the MTG Planeswalker glyph was detected in the bottom-left, marking this as a
    /// The List (plst) reprint. List cards print the original set's code/collector but are a distinct,
    /// cheaper printing; when detected the match is remapped to the plst printing so identity + price are
    /// correct. Drives a "The List" badge at review time. MTG only.</summary>
    public bool IsListReprint { get; init; }
    /// <summary>True when the List glyph was detected but the plst printing could not be found in the
    /// catalog (e.g. a very new List card), so the match fell back to the original-set printing. Signals
    /// that the identity/price may be the more expensive original and should be checked manually.</summary>
    public bool ListReprintUnresolved { get; init; }
    /// <summary>The copy's printed language (CardLanguages code): read from the print (MTG "• JP",
    /// Yu-Gi-Oh! "-DE001"), else the scan session's chosen language, else the matched catalog row's
    /// language. Null when unmatched.</summary>
    public string? Language { get; init; }
    /// <summary>True when <see cref="Language"/> was read off the card itself rather than assumed.</summary>
    public bool LanguageDetected { get; init; }
    /// <summary>The finish read off the card (MTG M15+: a star between set code and language marks a foil,
    /// a bullet a non-foil; Final Fantasy TCG: a Premium foil's sparkle against the catalog art). Null when not read — the scan's own foil setting stands. When set, matching
    /// and <see cref="MarketPrice"/> already used it in place of the requested finish.</summary>
    public bool? FoilDetected { get; init; }
    /// <summary>True when <see cref="FoilDetected"/> comes from the matched printing rather than a mark read off
    /// the card: the printing is only made in foil (a Star Wars: Unlimited "(Foil)" product).</summary>
    public bool FoilFromPrinting { get; init; }
    /// <summary>The finish a detected foil takes (the game's basic finish, Final Fantasy TCG "Premium") when the
    /// scan said nothing more specific; null otherwise.</summary>
    public string? FoilType { get; init; }
    /// <summary>Other printings that matched about as well as this one, for the reviewer to choose between (Sorcery:
    /// Contested Realm's Alpha and Beta printings share their art, and the cards print no set code). Null when the
    /// match was clear; the match's <see cref="Confidence"/> is then capped so the card shows as one to check.</summary>
    public IReadOnlyList<ScanSearchResultDto>? Alternatives { get; init; }
}

/// <summary>One catalog card returned by the correction search (<c>GET /api/scan/search</c>).</summary>
/// <remarks><c>Foil</c>: the printing comes in one finish only — true = foil only, false = non-foil only,
/// null = both or unknown; <c>FoilType</c> names that finish when it is specific (e.g. MTG "Etched").
/// Picking the result as a correction sets the copy's foil flag to match.</remarks>
public sealed record ScanSearchResultDto(
    string GameCardId, string Name, string SetCode, string SetName,
    string CollectorNumber, string Rarity, string? ImageUri, string? Language = null,
    bool? Foil = null, string? FoilType = null);

/// <summary>Market prices for scanned cards whose card or finish changed in review (<c>POST /api/scan/prices</c>).</summary>
public sealed record ScanPriceRequest(string Game, IReadOnlyList<ScanPriceKey> Cards);

/// <summary>One card + finish to price.</summary>
public sealed record ScanPriceKey(string GameCardId, bool Foil);

/// <summary>A card's current market price in one finish from the game's catalog; null when the catalog has none.</summary>
public sealed record ScanPriceDto(string GameCardId, bool Foil, decimal? MarketPrice);

/// <summary>One card the user confirmed from a scan, to be written to inventory as an owned lot.</summary>
public sealed record ScanCommitItem
{
    public string Game { get; init; } = "";
    public string GameCardId { get; init; } = "";
    public string Name { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string SetName { get; init; } = "";
    public string CollectorNumber { get; init; } = "";
    public string Rarity { get; init; } = "";
    public string? ImageUri { get; init; }
    public string Condition { get; init; } = "NM";
    /// <summary>Printed language code of this copy (e.g. "ja"); null/unknown ⇒ English.</summary>
    public string? Language { get; init; }
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public int Quantity { get; init; } = 1;
    public decimal? PurchasePrice { get; init; }
    public string? Note { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    /// <summary>The scan's 64-bit perceptual hash (decimal string, from <see cref="ScanMatchDto.ScanHash"/>),
    /// or null when the item wasn't produced by a scan. Present ⇒ the commit records a scan-hash → this-card
    /// mapping so future scans of the same card auto-match (restores the desktop's correction learning; the
    /// web flow had dropped it). A confirmed identity is user-endorsed ground truth whether it was the
    /// auto-match or a manual correction.</summary>
    public string? ScanHash { get; init; }
    /// <summary>The lane of a multi-lane target this copy goes into (overrides the request's lane); null = the
    /// request's lane, else automatic. An unknown lane, or one of another game, refuses the commit (409).</summary>
    public string? Lane { get; init; }
}

/// <summary>Commit a batch of confirmed scans into a storage location.</summary>
public sealed record ScanCommitRequest
{
    public int ContainerId { get; init; }
    /// <summary>The lane of a multi-lane <see cref="ContainerId"/> the cards go into (null = each card's own
    /// <see cref="ScanCommitItem.Lane"/>, else automatic).</summary>
    public string? Lane { get; init; }
    public IReadOnlyList<ScanCommitItem> Items { get; init; } = [];
    /// <summary>Apply the enabled tag rules to the new cards on the server. The Scan page leaves this off
    /// (its review already shows the rule tags, and the user may have removed some); one-step adds such
    /// as the location "Add card" dialog turn it on.</summary>
    public bool ApplyTagRules { get; init; }
    /// <summary>Count these cards against the Buy List and send wanted copies to its set-aside location.
    /// The Scan page turns this on; one-step adds such as the location "Add card" dialog leave it off, so
    /// a card added to a location by hand stays there.</summary>
    public bool ApplyBuyList { get; init; }
}

/// <summary>Outcome of a scan commit. <paramref name="LotIds"/> are the created lots, in input order unless
/// the Buy List moved some (lets the Add card dialog undo an add, which never uses the Buy List).</summary>
public sealed record ScanCommitResultDto(
    int Imported, int RuleTagged = 0, IReadOnlyList<int>? LotIds = null, BuyListCommitResultDto? BuyList = null,
    IReadOnlyList<CustomerHoldDto>? CustomerHolds = null);

/// <summary>Export staged (not-yet-committed) scans as files without writing anything to the
/// collection. One format ⇒ that file; several ⇒ a zip with one file per format.
/// <see cref="FileName"/> is the base name (no extension) the client wants, e.g.
/// "scan-2026-10-06-1432"; it is sanitized server-side.</summary>
public sealed record ScanExportRequest
{
    public IReadOnlyList<string> Formats { get; init; } = [];
    public IReadOnlyList<ScanCommitItem> Items { get; init; } = [];
    public string? FileName { get; init; }
}

/// <summary>Commit a location audit: the confirmed scans become the source of truth for the
/// location. Reuses <see cref="ScanCommitItem"/> — each item is one confirmed physical copy.</summary>
public sealed record AuditCommitRequest
{
    public int ContainerId { get; init; }
    /// <summary>Audit only this lane of a box split into lanes (null = the whole location).</summary>
    public string? Lane { get; init; }
    public IReadOnlyList<ScanCommitItem> Items { get; init; } = [];
    /// <summary>Record the copies not found as shrinkage: <c>Stolen</c>, <c>Lost</c> or <c>Damaged</c> (needs
    /// <c>inventory.writeoff</c>). Null = only remove them, as before.</summary>
    public string? MissingReason { get; init; }
    /// <summary>A note on each shrinkage record (with <see cref="MissingReason"/>).</summary>
    public string? MissingNote { get; init; }
}

/// <summary>One card line in an audit summary (matched / not-found / added bucket).</summary>
public sealed record AuditLineDto(
    string Name, string SetCode, string CollectorNumber, string? Condition, bool IsFoil, int Quantity);

/// <summary>Outcome of an audit commit. <paramref name="NotFound"/> lots were deleted (expected at
/// the location but not scanned); <paramref name="Added"/> lots were created (scanned but not
/// previously present); <paramref name="UpdatedCount"/> counts matched copies whose condition/foil
/// was overwritten from the scan. <paramref name="ShrinkageRecords"/> write-offs (cost
/// <paramref name="ShrinkageCost"/>) were recorded for the copies not found when the audit asked for it.</summary>
public sealed record AuditCommitResultDto(
    IReadOnlyList<AuditLineDto> Matched,
    IReadOnlyList<AuditLineDto> NotFound,
    IReadOnlyList<AuditLineDto> Added,
    int UpdatedCount,
    int ShrinkageRecords = 0,
    decimal ShrinkageCost = 0m);

// --- Scan batches (watched scan folders, matched in the background) ---

/// <summary>One background scan batch as listed on the Scan page and counted by the nav badge.
/// <see cref="Status"/> is Collecting / Matching / Ready / Committed / Discarded. Counts cover the
/// items still open for review except <see cref="Committed"/>.</summary>
public sealed record ScanBatchSummaryDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Game { get; init; } = "";
    public string Status { get; init; } = "";
    public int Total { get; init; }
    public int Pending { get; init; }
    public int Matched { get; init; }
    public int Errors { get; init; }
    public int Committed { get; init; }
    /// <summary>Images set aside at pickup as exact copies of ones already scanned (not in <see cref="Total"/>).</summary>
    public int Duplicates { get; init; }
    /// <summary>Collecting with auto-processing off: the batch waits for someone to press Run.</summary>
    public bool AwaitingRun { get; init; }
    /// <summary>While Collecting: image files still sitting untouched in the watched folder.</summary>
    public int WaitingFiles { get; init; }
    /// <summary>While Collecting with auto-processing on: when the batch starts on its own if its files
    /// don't change again.</summary>
    public DateTime? StartsUtc { get; init; }
    /// <summary>Whether committing/discarding also deletes the originals in <c>_processed</c>.</summary>
    public bool DeletesOriginalsOnClose { get; init; }
    public string? ClaimedBy { get; init; }
    public bool ClaimedByMe { get; init; }
    public DateTime CreatedUtc { get; init; }
    public DateTime LastFileUtc { get; init; }
    public DateTime? ReadyUtc { get; init; }
    public DateTime? ClosedUtc { get; init; }
    public int? DefaultContainerId { get; init; }
}

/// <summary>One open item in a scan batch: the stored scan, its background match, and the reviewer's
/// per-copy properties. <see cref="Status"/> is Pending / Matched / Error.</summary>
public sealed record ScanBatchItemDto
{
    public int Id { get; init; }
    public int Sequence { get; init; }
    public string FileName { get; init; } = "";
    public string ImageUrl { get; init; } = "";
    public string Status { get; init; } = "";
    public ScanMatchDto? Match { get; init; }
    public ScanSearchResultDto? Override { get; init; }
    public string? Error { get; init; }
    public bool Include { get; init; }
    public bool Verified { get; init; }
    public string Condition { get; init; } = "NM";
    public string? Language { get; init; }
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public int Quantity { get; init; } = 1;
    public decimal? PurchasePrice { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public string? Note { get; init; }
}

/// <summary>A scan batch with its open items and the match settings it was created with.</summary>
public sealed record ScanBatchDto
{
    public ScanBatchSummaryDto Summary { get; init; } = new();
    public bool IsFoil { get; init; }
    public string? Condition { get; init; }
    public string? Language { get; init; }
    public IReadOnlyList<string> SetCodes { get; init; } = [];
    public IReadOnlyList<ScanBatchItemDto> Items { get; init; } = [];
    /// <summary>The exact duplicates set aside at pickup, folded into runs.</summary>
    public IReadOnlyList<ScanBatchDuplicateRunDto> DuplicateRuns { get; init; } = [];
}

/// <summary>Consecutive images that byte-for-byte repeat consecutive earlier images — e.g. capture
/// software that saved 0001–1000 a second time. <see cref="OriginalBatchName"/> is null when the
/// originals are in the same batch.</summary>
public sealed record ScanBatchDuplicateRunDto(
    string FirstFile,
    string LastFile,
    int Count,
    string OriginalFirstFile,
    string OriginalLastFile,
    string? OriginalBatchName);

/// <summary>Start matching waiting batches: the listed ones, or all of them when empty.</summary>
public sealed record ScanBatchRunRequest
{
    public IReadOnlyList<int> BatchIds { get; init; } = [];
}

public sealed record ScanBatchRunResultDto(int Started);

/// <summary>How many committed/discarded batches Clear completed took off the list.</summary>
public sealed record ScanBatchClearResultDto(int Cleared);

/// <summary>Match a whole batch again. <see cref="All"/> false: only the cards nobody has confirmed or
/// corrected; true: every card, dropping confirmations and corrections.</summary>
public sealed record ScanBatchRematchRequest
{
    public bool All { get; init; }
}

public sealed record ScanBatchRematchResultDto(int Queued);

/// <summary>What to put in a scan batch's diagnostics file. <see cref="ProblemsOnly"/> keeps only the cards
/// that were corrected, edited, unmatched or failed; <see cref="IncludeTrace"/> matches each image again
/// and records the matcher's log for it (slow: about as long as matching the batch).</summary>
public sealed record ScanBatchDiagnosticsRequest
{
    public bool ProblemsOnly { get; init; }
    public bool IncludeTrace { get; init; }
}

/// <summary>A scan batch diagnostics file being prepared (or ready). <see cref="Status"/> is Running, Done
/// or Failed; <see cref="Done"/> of <see cref="Total"/> cards are written so far.</summary>
public sealed record ScanBatchDiagnosticsJobDto
{
    public string Id { get; init; } = "";
    public int BatchId { get; init; }
    public string Status { get; init; } = "";
    public int Done { get; init; }
    public int Total { get; init; }
    public string FileName { get; init; } = "";
    public long? SizeBytes { get; init; }
    public string? Error { get; init; }
}

/// <summary>The reviewer's edits to one batch item. Match results are never written from here.</summary>
public sealed record ScanBatchItemEdit
{
    public int Id { get; init; }
    public bool Include { get; init; }
    public bool Verified { get; init; }
    public ScanSearchResultDto? Override { get; init; }
    public string Condition { get; init; } = "NM";
    public string? Language { get; init; }
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public int Quantity { get; init; } = 1;
    public decimal? PurchasePrice { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public string? Note { get; init; }
}

public sealed record ScanBatchItemIdsRequest
{
    public IReadOnlyList<int> ItemIds { get; init; } = [];
    /// <summary>Rematch only: read the images as scans from this scanner profile from now on (null = keep
    /// the scanner each was read with).</summary>
    public string? Scanner { get; init; }
}

/// <summary>Commit the listed batch items (from the server's saved copy) into a storage location.</summary>
public sealed record ScanBatchCommitRequest
{
    public int ContainerId { get; init; }
    /// <summary>The lane of a multi-lane <see cref="ContainerId"/> (null = automatic).</summary>
    public string? Lane { get; init; }
    public IReadOnlyList<int> ItemIds { get; init; } = [];
}

/// <summary>Result of a batch commit; <see cref="BatchClosed"/> is true once no open items remain.</summary>
public sealed record ScanBatchCommitResultDto(int Imported, bool BatchClosed, BuyListCommitResultDto? BuyList = null,
    IReadOnlyList<CustomerHoldDto>? CustomerHolds = null)
{
    /// <summary>The lots made (for the controller to match to customer buy lists).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<int> LotIds { get; init; } = [];
}

public sealed record ScanBatchCountDto(int Unclaimed);

/// <summary>Start saving the Scan page's scans as a batch: its game and the scan session's settings
/// (kept as the batch's settings; <see cref="DefaultContainerId"/> is pre-selected at review). A blank
/// <see cref="Name"/> becomes the user's name and the time.</summary>
public sealed record ScanBatchUploadStartRequest
{
    public string? Name { get; init; }
    public string Game { get; init; } = "";
    public bool IsFoil { get; init; }
    public string? Condition { get; init; }
    /// <summary>The session's card language; blank = auto.</summary>
    public string? Language { get; init; }
    public IReadOnlyList<string> SetCodes { get; init; } = [];
    public int? DefaultContainerId { get; init; }
}

public sealed record ScanBatchUploadStartedDto(int Id, string Name);

/// <summary>One scan sent with its image to a batch being saved: its place in the list, the browser's
/// match (null = not matched yet; the server matches it) and the per-copy properties (<c>Id</c> unused).</summary>
public sealed record ScanBatchUploadItem
{
    public int Sequence { get; init; }
    public ScanMatchDto? Match { get; init; }
    public ScanBatchItemEdit Props { get; init; } = new();
    /// <summary>The scanner profile the image came from (<c>reference</c> for webcam / photo captures);
    /// null = the default. Used when the image still has to be matched.</summary>
    public string? Scanner { get; init; }
}

/// <summary>Whether an uploaded scan was set aside as an exact copy of one already in a batch.</summary>
public sealed record ScanBatchUploadItemResultDto(bool Duplicate);

/// <summary>A saved batch, now released for review: <see cref="Items"/> scans, <see cref="Duplicates"/>
/// exact copies set aside.</summary>
public sealed record ScanBatchUploadFinishedDto(int Id, string Name, int Items, int Duplicates);

/// <summary>Start uploading a zip of scan images (Scan ▸ Upload zip). The zip arrives in pieces
/// (<see cref="ScanZipUploadDto.ChunkSize"/> bytes each); once it's all there the server unpacks it into
/// one batch per top-level folder and matches them in the background.</summary>
public sealed record ScanZipUploadStartRequest
{
    public string Game { get; init; } = "";
    /// <summary>Batch name; blank = the zip's name without its extension.</summary>
    public string? Name { get; init; }
    public string FileName { get; init; } = "";
    /// <summary>The zip's size in bytes.</summary>
    public long Size { get; init; }
    public bool IsFoil { get; init; }
    public string? Condition { get; init; }
    /// <summary>The cards' language; blank = auto.</summary>
    public string? Language { get; init; }
    public IReadOnlyList<string> SetCodes { get; init; } = [];
    public int? DefaultContainerId { get; init; }
    /// <summary>The scanner the images came from; blank = the default of the location's site.</summary>
    public string? ScannerProfileId { get; init; }
}

/// <summary>A zip upload: how much has arrived and, once it's unpacked, what came of it.
/// <c>State</c>: Receiving, Unpacking, Done or Failed.</summary>
public sealed record ScanZipUploadDto
{
    public string Id { get; init; } = "";
    public string Game { get; init; } = "";
    public string Name { get; init; } = "";
    public string FileName { get; init; } = "";
    public long Size { get; init; }
    public long Received { get; init; }
    public int ChunkSize { get; init; }
    public string State { get; init; } = "";
    public string? Error { get; init; }
    public DateTime CreatedUtc { get; init; }
    /// <summary>Batches made from it, so far.</summary>
    public int Batches { get; init; }
    /// <summary>Images taken in (duplicates included), so far.</summary>
    public int Images { get; init; }
    /// <summary>Exact copies of images already in a batch, set aside.</summary>
    public int Duplicates { get; init; }
    /// <summary>Files that weren't taken: not an image, or an image over the size limit.</summary>
    public int Skipped { get; init; }
    /// <summary>Up to 20 of the skipped files' paths in the zip.</summary>
    public IReadOnlyList<string> SkippedFiles { get; init; } = [];
}

/// <summary>The zip upload limits, so the dialog can warn before it starts.</summary>
public sealed record ScanZipUploadLimitsDto(long MaxZipBytes, int ChunkSize, long MaxImageBytes);

/// <summary>Watched scan folder configuration (Settings ▸ Scan, admin only).</summary>
public sealed record ScanFolderSettingsDto
{
    public bool Enabled { get; init; }
    /// <summary>Start batches on their own after the quiet period; off = wait for Run on the Scan page.</summary>
    public bool AutoProcess { get; init; } = true;
    public int QuietPeriodSeconds { get; init; }
    public int RetentionDays { get; init; }
    /// <summary>Delete a batch's originals from <c>_processed</c> when it's committed or discarded.</summary>
    public bool DeleteOriginalsOnClose { get; init; }
    /// <summary>Batch images matched at once in the background (1 – the server's logical processors).</summary>
    public int MatchWorkers { get; init; } = 2;
    public IReadOnlyList<ScanFolderConfigDto> Folders { get; init; } = [];
}

public sealed record ScanFolderConfigDto
{
    public string Game { get; init; } = "";
    public string Path { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public bool IsFoil { get; init; }
    public string Condition { get; init; } = "NM";
    public string? Language { get; init; }
    public IReadOnlyList<string> SetCodes { get; init; } = [];
    public int? DefaultContainerId { get; init; }
    /// <summary>The scanner saving into this folder (a scanner profile id); null = the default.</summary>
    public string? ScannerProfileId { get; init; }
}

/// <summary>Live state of one game's watched folder: whether it exists, whether the app can move files
/// out of it, and the last error the watcher hit there (null when fine).</summary>
public sealed record ScanFolderStatusDto(string Game, bool Exists, bool Writable, string? LastError);

/// <summary>The settings, each folder's status, and the server's logical processor count with the matching
/// worker count suggested for it.</summary>
public sealed record ScanFolderSettingsResponse(
    ScanFolderSettingsDto Settings, IReadOnlyList<ScanFolderStatusDto> Status, int ProcessorCount, int SuggestedMatchWorkers);

/// <summary>One line of a scanner profile's scanner-software settings ("Resolution" → "300 dpi"). The
/// labels are the scanner software's own (English) wording.</summary>
public sealed record ScannerSettingLineDto(string Setting, string Value);

/// <summary>Which scanner profile a scan was read as. <see cref="Detected"/>: chosen from the scan's framing
/// ("detect from the image"). <see cref="SuggestedProfileId"/>: the scan's framing fits that profile and not
/// the one used, so it was probably read as the wrong scanner (and may have matched badly).</summary>
public sealed record ScanScannerDto(
    string ProfileId,
    string ProfileName,
    bool Detected,
    string? SuggestedProfileId,
    string? SuggestedProfileName);

/// <summary>A scanner profile (Settings ▸ Scan): how a scanner frames a card, so its scans can be brought into
/// the layout the OCR is calibrated on. <see cref="IsReference"/>: its scans are used as they are.</summary>
public sealed record ScannerProfileDto(
    string Id,
    string Name,
    string? Software,
    bool BuiltIn,
    bool Verified,
    bool IsReference,
    IReadOnlyList<ScannerSettingLineDto> Settings,
    string? SettingsDownloadUrl,
    ScannerCalibrationDto Calibration,
    bool Detect = false);

/// <summary>A per-channel colour curve: output levels at inputs 0, 16 … 240, 255 (17 each).</summary>
public sealed record ToneCurveDto(int[] Red, int[] Green, int[] Blue);

/// <summary>How a scanner frames a card (see the server's <c>ScannerCalibration</c>). Ignored but for
/// <see cref="IsReference"/> when that's true.</summary>
public sealed record ScannerCalibrationDto(
    bool IsReference,
    double CenterOffsetXMm,
    double CenterOffsetYMm,
    double StretchX,
    double StretchY,
    int DefaultDpi,
    double MinCoverage,
    double MaxCoverage,
    ToneCurveDto? Tone);

/// <summary>A site's own default scanner.</summary>
public sealed record ScannerSiteDefaultDto(int SiteId, string ProfileId);

/// <summary>Every scanner profile, the overall default and the sites that have their own.</summary>
public sealed record ScannerProfilesResponse(
    IReadOnlyList<ScannerProfileDto> Profiles,
    string DefaultProfileId,
    IReadOnlyList<ScannerSiteDefaultDto> SiteDefaults);

public sealed record ScannerProfileDefaultRequest(string ProfileId);

/// <summary>A site's default scanner; null/blank = use the overall default.</summary>
public sealed record ScannerSiteDefaultRequest(string? ProfileId);

/// <summary>Creates or replaces a custom scanner profile (admin).</summary>
public sealed record ScannerProfileSaveRequest(
    string Name,
    string? Software,
    ScannerCalibrationDto Calibration,
    IReadOnlyList<ScannerSettingLineDto>? Settings);

// --- Auth ---

/// <summary>
/// Current authentication state for the SPA. <see cref="AuthRequired"/> is always true now (the app
/// uses per-user accounts) but is kept so older clients that branch on it keep working. When
/// <see cref="Authenticated"/>, <see cref="Username"/>/<see cref="IsAdmin"/> describe the signed-in user.
/// <see cref="Edition"/> is <c>Server</c> or <c>Personal</c> (one user, no sign-in: <see cref="AuthRequired"/>
/// false; the permissions leave out the features Personal doesn't offer).
/// </summary>
public sealed record AuthStatusDto(bool AuthRequired, bool Authenticated, string? Username = null, bool IsAdmin = false,
    IReadOnlyList<string>? Permissions = null, string Edition = "Server")
{
    /// <summary>Signed in with a PIN at a register: only the counter is reachable.</summary>
    public bool PinSession { get; init; }

    /// <summary>This browser's register, when it is one (it shows the PIN pad and locks when idle).</summary>
    public RegisterInfoDto? Register { get; init; }
}

/// <summary>Password sign-in. <see cref="Username"/> accepts the username or the account's email.</summary>
public sealed record LoginRequest
{
    public string Username { get; init; } = "";
    public string Password { get; init; } = "";
    public bool RememberMe { get; init; }
}

/// <summary>First sign-in step: the username or email the user typed.</summary>
public sealed record SignInStepRequest
{
    public string Login { get; init; } = "";
}

/// <summary>What to ask for next. <paramref name="Step"/> is "password", "setupKey" (enter the
/// admin-issued key + choose a new password) or "locked" (the key was voided; ask an admin for a new one).
/// Unknown accounts report "password" so the screen doesn't reveal which accounts exist.</summary>
public sealed record SignInStepDto(string Step);

/// <summary>Finish a first sign-in or an admin-required password reset with the setup key the admin gave
/// the user, choosing a new password. Signs in on success.</summary>
public sealed record CompleteSetupRequest
{
    public string Login { get; init; } = "";
    public string SetupKey { get; init; } = "";
    public string NewPassword { get; init; } = "";
    public bool RememberMe { get; init; }
}

/// <summary>A user account as exposed to the Administration UI (never carries the password hash).
/// <paramref name="RoleId"/> is the assigned role; <paramref name="Grant"/>/<paramref name="Deny"/>
/// are the per-user overrides layered on top. <paramref name="SetupPending"/> is true while the user still
/// has to choose a password: a setup key is pending (new account or required reset), or the key was voided
/// by too many wrong tries and the admin must issue another.</summary>
public sealed record UserDto(int Id, string Username, bool IsSystem, bool IsAdmin, DateTime CreatedAt,
    int? RoleId = null, IReadOnlyList<string>? Grant = null, IReadOnlyList<string>? Deny = null,
    string? Email = null, bool SetupPending = false)
{
    /// <summary>The user has a counter PIN.</summary>
    public bool HasPin { get; init; }
}

/// <summary>Create an account. There's no password: the admin picks a <see cref="SetupKey"/> (letters and
/// digits) and gives it to the user, who enters it at their first sign-in to choose a password.</summary>
public sealed record CreateUserRequest
{
    public string Username { get; init; } = "";
    public string? Email { get; init; }
    public string SetupKey { get; init; } = "";
    public bool IsAdmin { get; init; }
    public int? RoleId { get; init; }
    public IReadOnlyList<string>? Grant { get; init; }
    public IReadOnlyList<string>? Deny { get; init; }
}

/// <summary>Admin edit of a user: email (blank clears it), role, per-user overrides, and the admin flag.</summary>
public sealed record UpdateUserRequest
{
    public string? Email { get; init; }
    public int? RoleId { get; init; }
    public IReadOnlyList<string>? Grant { get; init; }
    public IReadOnlyList<string>? Deny { get; init; }
    public bool IsAdmin { get; init; }
}

/// <summary>A role (reusable permission bundle). System roles can't be deleted.</summary>
public sealed record RoleDto(int Id, string Name, bool IsSystem, IReadOnlyList<string> Permissions);

/// <summary>Create/update a role. On a system role, the name is ignored (only permissions are tunable).</summary>
public sealed record SaveRoleRequest
{
    public string Name { get; init; } = "";
    public IReadOnlyList<string> Permissions { get; init; } = [];
}

/// <summary>The permission catalog for the admin checklist UI: sections, each with their permissions.</summary>
public sealed record PermissionCatalogDto(IReadOnlyList<PermissionGroupDto> Groups);
public sealed record PermissionGroupDto(string Key, string Label, IReadOnlyList<PermissionItemDto> Permissions);
public sealed record PermissionItemDto(string Key, string Action, string Label);

/// <summary>The signed-in user's own account details, for the Account page.</summary>
public sealed record AccountDto(int Id, string Username, string? Email, bool IsAdmin, DateTime CreatedAt)
{
    /// <summary>The user has a counter PIN (Server only).</summary>
    public bool HasPin { get; init; }
}

/// <summary>One remembered UI setting of the signed-in user (<c>PUT /api/account/preferences/{key}</c>).
/// A blank <see cref="Value"/> forgets the setting.</summary>
public sealed record SetPreferenceRequest
{
    public string? Value { get; init; }
}

/// <summary>Self-service email change from the Account page. A blank <see cref="Email"/> removes it. The
/// current password is required because the email can be used to sign in.</summary>
public sealed record ChangeEmailRequest
{
    public string? Email { get; init; }
    public string CurrentPassword { get; init; } = "";
}

/// <summary>Self-service password change — the current password is required to set a new one.</summary>
public sealed record ChangePasswordRequest
{
    public string CurrentPassword { get; init; } = "";
    public string NewPassword { get; init; } = "";
}

/// <summary>Admin-required password reset: the user's current password stops working and they must enter
/// <see cref="SetupKey"/> (which the admin gives them) at their next sign-in to choose a new one.</summary>
public sealed record RequirePasswordResetRequest
{
    public string SetupKey { get; init; } = "";
}

// --- Sites ---------------------------------------------------------------------------------------

/// <summary>A site — a MAJOR physical location (a home, a shop) holding many storage locations — as
/// seen by the current user. <paramref name="Access"/> is the user's level on it: "Read" or "Write".
/// <paramref name="LocationCount"/> counts the site's locations.</summary>
public sealed record SiteDto(int Id, string Name, string? Description, bool IsDefault, int SortOrder,
    string Access, int LocationCount);

/// <summary>Admin create/update of a site.</summary>
public sealed record SaveSiteRequest
{
    public string Name { get; init; } = "";
    public string? Description { get; init; }
}

/// <summary>One access grant on a site. <paramref name="PrincipalType"/> is "User" or "Role";
/// <paramref name="Level"/> is "Read" or "Write" ("None" removes the grant when saving).</summary>
public sealed record SiteGrantDto(string PrincipalType, int PrincipalId, string Level);

/// <summary>Admin replace-all of a site's grants.</summary>
public sealed record SetSiteGrantsRequest
{
    public IReadOnlyList<SiteGrantDto> Grants { get; init; } = [];
}

/// <summary>Move a location to another site.</summary>
public sealed record SetLocationSiteRequest(int SiteId);

/// <summary>
/// The layout a saved view restores on the Collection / Location pages. <see cref="Sort"/> is a card
/// grid field (as sent to <c>/api/collection</c>); <see cref="HiddenColumns"/> / <see cref="ColumnOrder"/>
/// are grid column fields. <see cref="Display"/> ("table" / "stacks") and <see cref="GroupBy"/>
/// ("type" / "tag") only apply on Location pages.
/// </summary>
public sealed record SavedViewStateDto
{
    public string Q { get; init; } = "";
    public string Sort { get; init; } = "name";
    public string Dir { get; init; } = "asc";
    public int PageSize { get; init; } = 100;
    public bool Stacked { get; init; } = true;
    public IReadOnlyList<string> HiddenColumns { get; init; } = [];
    public IReadOnlyList<string> ColumnOrder { get; init; } = [];
    public string? Display { get; init; }
    public string? GroupBy { get; init; }
    /// <summary>Table row-grouping columns, outermost first (see <see cref="GroupedCollectionRequest"/>).
    /// Not to be confused with <see cref="GroupBy"/>, the Location "stacks" display's grouping.</summary>
    public IReadOnlyList<string> GroupColumns { get; init; } = [];
}

/// <summary>
/// A saved view as the current user sees it. <see cref="Page"/> is "Collection", "Location" or
/// "AllLocations"; <see cref="Game"/> is a game id, "all" (the All Games selection) or null (any game).
/// <see cref="Shared"/> views were published by an administrator for everyone; <see cref="CanEdit"/> is
/// whether the current user may save over, rename or delete it. <see cref="IsMyDefault"/> /
/// <see cref="IsEveryoneDefault"/> describe the page the list was requested for.
/// </summary>
public sealed record SavedViewDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Page { get; init; } = "";
    public int? ContainerId { get; init; }
    public string? Game { get; init; }
    public bool Shared { get; init; }
    public bool CanEdit { get; init; }
    public bool IsMyDefault { get; init; }
    public bool IsEveryoneDefault { get; init; }
    public SavedViewStateDto State { get; init; } = new();
}

/// <summary>The views offered on one page for one game, plus the view that page should open with
/// (<see cref="DefaultViewId"/>, null = the built-in layout).</summary>
public sealed record SavedViewListDto
{
    public IReadOnlyList<SavedViewDto> Views { get; init; } = [];
    public int? DefaultViewId { get; init; }
}

/// <summary>Create a view. <see cref="Shared"/> and <see cref="Page"/> = "AllLocations" are
/// administrator-only; <see cref="ContainerId"/> is required for "Location".</summary>
public sealed record CreateSavedViewRequest
{
    public string Name { get; init; } = "";
    public string Page { get; init; } = "Collection";
    public int? ContainerId { get; init; }
    public string? Game { get; init; }
    public bool Shared { get; init; }
    public SavedViewStateDto State { get; init; } = new();
}

/// <summary>Rename a view and/or save the current layout over it (null leaves that part unchanged).</summary>
public sealed record UpdateSavedViewRequest
{
    public string? Name { get; init; }
    public SavedViewStateDto? State { get; init; }
}

/// <summary>Copy a Location view to other locations (a same-named view there is overwritten), optionally
/// making it the default on each.</summary>
public sealed record CopySavedViewRequest
{
    public IReadOnlyList<int> ContainerIds { get; init; } = [];
    public bool SetDefault { get; init; }
}

public sealed record CopySavedViewResultDto(int Copied);

// ---- Tag rules (Settings ▸ Tag rules; applied on scan review + imports) ----

/// <summary>An admin-defined auto-tagging rule: cards of <see cref="Game"/> matching <see cref="Query"/>
/// get every tag in <see cref="Tags"/>. Additive only — rules never remove tags.</summary>
public sealed record TagRuleDto(
    int Id, string Name, string Game, string Query, IReadOnlyList<string> Tags, bool Enabled, DateTime UpdatedAt);

/// <summary>Create or replace a rule.</summary>
public sealed record TagRuleInput
{
    public string Name { get; init; } = "";
    public string Game { get; init; } = "";
    public string Query { get; init; } = "";
    public IReadOnlyList<string> Tags { get; init; } = [];
    public bool Enabled { get; init; } = true;
}

/// <summary>Check a draft query without saving it.</summary>
public sealed record TagRuleValidateRequest
{
    public string Game { get; init; } = "";
    public string Query { get; init; } = "";
}

/// <summary>Problems with a query (empty = valid).</summary>
public sealed record TagRuleValidationDto(IReadOnlyList<string> Errors);

/// <summary>Preview what a (possibly unsaved) rule would do to the existing collection.</summary>
public sealed record TagRulePreviewRequest
{
    public string Game { get; init; } = "";
    public string Query { get; init; } = "";
    public IReadOnlyList<string> Tags { get; init; } = [];
}

/// <summary>One owned card in a rule preview.</summary>
public sealed record TagRulePreviewCardDto(
    int Id, string Name, string SetCode, string CollectorNumber, string? Location, string Condition, bool IsFoil,
    IReadOnlyList<string> MissingTags);

/// <summary><see cref="MatchCount"/> owned cards match; <see cref="ChangeCount"/> of them lack at least one
/// of the rule's tags (what "Run now" would change). <see cref="Sample"/> lists some of those.</summary>
public sealed record TagRulePreviewDto(
    int MatchCount, int ChangeCount, IReadOnlyList<TagRulePreviewCardDto> Sample, IReadOnlyList<string> Errors);

/// <summary>Result of running a rule against the existing collection.</summary>
public sealed record TagRuleRunResultDto(int CardsTagged);

/// <summary>One unsaved scanned card to check against the tag rules. <see cref="Key"/> is the client's
/// item id, echoed back.</summary>
public sealed record ScanTagRuleItem
{
    public string Key { get; init; } = "";
    public string GameCardId { get; init; } = "";
    public string Name { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string CollectorNumber { get; init; } = "";
    public string Rarity { get; init; } = "";
    public string Condition { get; init; } = "NM";
    public string? Language { get; init; }
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    /// <summary>The scan's tags. Only scan validation looks at them (tag rules can't use <c>tag:</c>).</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}

/// <summary>Check scanned (not yet saved) cards of one game against the enabled tag rules.</summary>
public sealed record ScanTagRulesRequest
{
    public string Game { get; init; } = "";
    public IReadOnlyList<ScanTagRuleItem> Items { get; init; } = [];
    /// <summary>Buy List flag only: the location the cards will go to, so its site's want list applies
    /// (null = not chosen yet: every site's list flags).</summary>
    public int? LocationId { get; init; }
}

/// <summary>The rule tags for one scanned card (empty when no rule matches).</summary>
public sealed record ScanTagRuleResultDto(string Key, IReadOnlyList<string> Tags);

/// <summary>The lanes scanned (unsaved) cards of one game would get in a box split into lanes.</summary>
public sealed record ScanLaneSuggestionsRequest
{
    public int ContainerId { get; init; }
    public string Game { get; init; } = "";
    public IReadOnlyList<ScanTagRuleItem> Items { get; init; } = [];
}

/// <summary>The automatic lane for one scanned card, or null (no lanes, or no lane takes it).</summary>
public sealed record ScanLaneSuggestionDto(string Key, string? Lane);

// ---- Buy List (cards the collection's owner wants to buy, one list per game) ----

/// <summary>One Buy List entry as staff see it. <see cref="Foil"/>: true = foil only, false = non-foil only,
/// null = either. <see cref="OwnedCopies"/> counts copies in the collection this user can see that match
/// an active entry; fulfilled entries show 0.</summary>
public sealed record BuyListEntryDto
{
    public int Id { get; init; }
    public string Game { get; init; } = "";
    /// <summary>The site whose want list this is; null = the global list.</summary>
    public int? SiteId { get; init; }
    public string? SiteName { get; init; }
    public string Name { get; init; } = "";
    public string GameCardId { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? CollectorNumber { get; init; }
    public string? ImageUri { get; init; }
    /// <summary>Only the printing above matches, rather than any printing of the card.</summary>
    public bool PinPrinting { get; init; }
    public bool? Foil { get; init; }
    /// <summary>Graded copies (slabs) count too.</summary>
    public bool IncludeSlabs { get; init; }
    public int WantedQuantity { get; init; }
    public int AcquiredQuantity { get; init; }
    public string Priority { get; init; } = "Normal";
    public string? Note { get; init; }
    public int OwnedCopies { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>On a create: the card was already on the list, so its wanted quantity went up instead.</summary>
    public bool Merged { get; init; }
}

/// <summary>Add a card to its game's Buy List. The printing fields say which card was picked; it is only
/// pinned to that printing when <see cref="PinPrinting"/> is on.</summary>
public sealed record BuyListEntryCreateRequest
{
    public string Game { get; init; } = "";
    /// <summary>The site whose want list it goes on; null = the global list.</summary>
    public int? SiteId { get; init; }
    public string Name { get; init; } = "";
    public string GameCardId { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? CollectorNumber { get; init; }
    public string? ImageUri { get; init; }
    public bool PinPrinting { get; init; }
    public bool? Foil { get; init; }
    /// <summary>Graded copies (slabs) count too.</summary>
    public bool IncludeSlabs { get; init; }
    public int WantedQuantity { get; init; } = 1;
    public string Priority { get; init; } = "Normal";
    public string? Note { get; init; }
}

/// <summary>Edit an entry. <see cref="WantedQuantity"/> 0 marks it fulfilled; raising it again puts it back
/// on the active list.</summary>
public sealed record BuyListEntryUpdateRequest
{
    /// <summary>The site whose want list it's on; null = the global list.</summary>
    public int? SiteId { get; init; }
    public bool PinPrinting { get; init; }
    public bool? Foil { get; init; }
    /// <summary>Graded copies (slabs) count too.</summary>
    public bool IncludeSlabs { get; init; }
    public int WantedQuantity { get; init; } = 1;
    public string Priority { get; init; } = "Normal";
    public string? Note { get; init; }
}

/// <summary>The Buy List page: entries (all games when none was asked for) plus the asked-for game's
/// set-aside location in the asked-for site (the default site when none was).</summary>
public sealed record BuyListPageDto
{
    public IReadOnlyList<BuyListEntryDto> Items { get; init; } = [];
    public int ActiveCount { get; init; }
    public int FulfilledCount { get; init; }
    public int? SetAsideLocationId { get; init; }
    public string? SetAsideLocationName { get; init; }
}

/// <summary>Choose where a game's wanted copies coming into a site are set aside; a null location = they stay
/// with the rest. The site is the location's own; <see cref="SiteId"/> says which site to clear (default site
/// when null).</summary>
public sealed record BuyListSetAsideRequest(string Game, int? LocationId, int? SiteId = null);

/// <summary>Why a card is flagged: the best matching entry, and the copies wanted across every match.</summary>
public sealed record BuyListHitDto
{
    public int EntryId { get; init; }
    public string Priority { get; init; } = "Normal";
    public int WantedQuantity { get; init; }
    /// <summary>The staff note. Staff-only: never sent to customers.</summary>
    public string? Note { get; init; }
    /// <summary>Where wanted copies go when committed; null = no set-aside location.</summary>
    public string? SetAsideLocationName { get; init; }
    /// <summary>The best matching entry's site; null = it's on the global list.</summary>
    public string? SiteName { get; init; }
}

/// <summary>A scanned card that's on the Buy List. <see cref="Key"/> echoes the client's item id.</summary>
public sealed record ScanBuyListResultDto(string Key, BuyListHitDto Hit);

/// <summary>What a commit did with the Buy List. <see cref="SetAsideCopies"/> went to
/// <see cref="SetAsideLocations"/>; <see cref="NotSetAside"/> copies stayed with the rest because the user
/// can't write to the set-aside location's site.</summary>
public sealed record BuyListCommitResultDto(
    int MatchedCopies, int SetAsideCopies, IReadOnlyList<string> SetAsideLocations, int NotSetAside);

/// <summary>A Buy List card as customers see it: no quantities, prices or notes.</summary>
public sealed record KioskBuyListEntryDto
{
    public string Game { get; init; } = "";
    public string GameName { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>Filled only when a specific printing is wanted.</summary>
    public string? SetName { get; init; }
    public string? SetCode { get; init; }
    public string? ImageUri { get; init; }
    public bool? Foil { get; init; }
    public string Priority { get; init; } = "Normal";
}

// ---- Scan validation (Scan page: flag scanned cards that don't match a search) ----

/// <summary>A saved validation rule: a named search query for one game, shared by everyone who scans.</summary>
public sealed record ScanValidationRuleDto(int Id, string Game, string Name, string Query, DateTime UpdatedAt);

/// <summary>Save a validation rule. A rule with the same name (for that game) is replaced.</summary>
public sealed record ScanValidationRuleInput
{
    public string Game { get; init; } = "";
    public string Name { get; init; } = "";
    public string Query { get; init; } = "";
}

/// <summary>Check scanned (not yet saved) cards of one game against a validation query.</summary>
public sealed record ScanValidateRequest
{
    public string Game { get; init; } = "";
    public string Query { get; init; } = "";
    public IReadOnlyList<ScanTagRuleItem> Items { get; init; } = [];
}

/// <summary>The keys of the cards that don't match the query. When <see cref="Errors"/> isn't empty the
/// query is invalid and nothing was checked.</summary>
public sealed record ScanValidationResultDto(IReadOnlyList<string> FailedKeys, IReadOnlyList<string> Errors);

/// <summary>Admin "Reset collection": what a reset removes (preview) or removed (result) — lots/units,
/// orphaned products and non-sale movements, locations, sites, lists, trades, tags, tag rules — plus
/// what it keeps (cards still listed for sale, locations, orders, customers).</summary>
public sealed record CollectionResetCountsDto(
    int Lots, int Units, int Products, int Movements, int Locations, int Sites, int Lists, int Trades,
    int TradeSessions, int Tags, int TagRules, int KeptListedLots, int KeptLocations, int KeptOrders,
    int KeptCustomers, string ConfirmationPhrase);

/// <summary>Admin "Reset collection" request; <see cref="Confirmation"/> must be the exact phrase.</summary>
public sealed record CollectionResetRequest
{
    public string Confirmation { get; init; } = "";
}

// ---- Labels (user-designed label sheets for card holders) ----

/// <summary>A label template: the sheet layout (page size, margins, grid, spacing — millimetres) and the
/// pdfme design JSON of one label. <see cref="LabelWidthMm"/>/<see cref="LabelHeightMm"/> are derived.</summary>
public sealed record LabelTemplateDto(
    int Id,
    string Name,
    double PageWidthMm,
    double PageHeightMm,
    double MarginTopMm,
    double MarginRightMm,
    double MarginBottomMm,
    double MarginLeftMm,
    int Columns,
    int Rows,
    double ColumnGapMm,
    double RowGapMm,
    double LabelWidthMm,
    double LabelHeightMm,
    string Design,
    DateTime UpdatedAt);

/// <summary>Create or update a label template.</summary>
public sealed record LabelTemplateInput
{
    public string Name { get; init; } = "";
    public double PageWidthMm { get; init; }
    public double PageHeightMm { get; init; }
    public double MarginTopMm { get; init; }
    public double MarginRightMm { get; init; }
    public double MarginBottomMm { get; init; }
    public double MarginLeftMm { get; init; }
    public int Columns { get; init; } = 1;
    public int Rows { get; init; } = 1;
    public double ColumnGapMm { get; init; }
    public double RowGapMm { get; init; }
    public string Design { get; init; } = "";
}

/// <summary>The cards to print labels for: the given <see cref="LotIds"/> (in that order), or — when none
/// are given — every card in <see cref="ContainerId"/>, narrowed by <see cref="Game"/> and the search
/// <see cref="Q"/> like the Location page.</summary>
public sealed record LabelDataRequest
{
    public IReadOnlyList<int>? LotIds { get; init; }
    public int? ContainerId { get; init; }
    public string? Game { get; init; }
    public string? Q { get; init; }
}

/// <summary>The printable facts of one owned card (lot) — the values a label's fields are filled from.
/// <see cref="Quantity"/> lets the client print one label per copy.</summary>
public sealed record LabelCardDto
{
    public int Id { get; init; }
    public string Game { get; init; } = "";
    public string GameName { get; init; } = "";
    public string Name { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string SetName { get; init; } = "";
    public string CollectorNumber { get; init; } = "";
    public string Rarity { get; init; } = "";
    public string Condition { get; init; } = "";
    public string Language { get; init; } = "en";
    /// <summary>Finish name ("Foil", "Etched", …), empty for a non-foil copy.</summary>
    public string Finish { get; init; } = "";
    public int Quantity { get; init; } = 1;
    public decimal MarketPrice { get; init; }
    public string TcgPlayerUrl { get; init; } = "";
    /// <summary>The TCGplayer product id when known (deep link), else null.</summary>
    public int? TcgPlayerId { get; init; }
    public string? Location { get; init; }
}

/// <summary>Label data for a print run. <see cref="Truncated"/> is set when the request hit the cap.</summary>
public sealed record LabelDataDto(IReadOnlyList<LabelCardDto> Cards, bool Truncated);

// --- Customer kiosk (/kiosk) ---

/// <summary>What an enrolled (or not-yet-enrolled) kiosk device needs to draw its current screen.</summary>
public sealed record KioskStatusDto
{
    public bool Enrolled { get; init; }
    public string? DeviceName { get; init; }
    public bool Enabled { get; init; }
    /// <summary>False when no browsable location is configured (nothing to show customers).</summary>
    public bool HasLocations { get; init; }
    public bool ShowPrices { get; init; }
    public bool ShowBuyList { get; init; }
    /// <summary>Slabs are on show, in a list of their own.</summary>
    public bool ShowSlabs { get; init; }
    public int IdleTimeoutMinutes { get; init; }
    public string? WelcomeMessage { get; init; }
    /// <summary>The site this kiosk stands in (shown only when there are several sites).</summary>
    public string? SiteName { get; init; }
    /// <summary>Whether customers here may also search other sites' kiosk locations and hold cards there.</summary>
    public bool CanSearchOtherSites { get; init; }
    /// <summary>The customer currently browsing on this device, if any.</summary>
    public KioskSessionDto? Session { get; init; }
    /// <summary>Customers can sign in to their account here.</summary>
    public bool CustomerAccounts { get; init; }
    /// <summary>New customers can make their own account here.</summary>
    public bool CustomerSignUp { get; init; }
    /// <summary>Customers on file can set or reset their PIN with a code sent to their email address.</summary>
    public bool PinByEmail { get; init; }
    /// <summary>A customer is signed in on this device now (<c>GET /api/kiosk/account</c> says who).</summary>
    public bool CustomerSignedIn { get; init; }
}

/// <summary>An administrator's credentials, required to enroll a kiosk or to take a device out of kiosk mode.</summary>
public sealed record KioskCredentialsRequest(string Login, string Password, string? DeviceName = null);

public sealed record KioskStartSessionRequest(string Name);

/// <summary>Add/remove copies of a card group (<see cref="KioskCardDto.Key"/>) on the customer's pick list.</summary>
public sealed record KioskHoldRequest(string Key, int Quantity = 1);

public sealed record KioskGameDto(string Id, string DisplayName, int CardCount);

/// <summary>One browsable card: every available copy of a printing in one condition + language,
/// across the kiosk's locations.</summary>
public sealed record KioskCardDto
{
    /// <summary>Opaque group key (product + condition + language + site) used to hold copies.</summary>
    public string Key { get; init; } = "";
    /// <summary>The other site these copies are at; null when they're at this kiosk's own site.</summary>
    public string? SiteName { get; init; }
    public string Game { get; init; } = "";
    public string Name { get; init; } = "";
    public string SetName { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string Number { get; init; } = "";
    public string Rarity { get; init; } = "";
    /// <summary>A slab's is its grade ("PSA 10").</summary>
    public string Condition { get; init; } = "";
    public string Language { get; init; } = "";
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public string? ImageUri { get; init; }
    /// <summary>Market price per copy (a slab's in-store listing price); null when prices are hidden or unknown.</summary>
    public decimal? Price { get; init; }
    /// <summary>Copies the customer can still add.</summary>
    public int Available { get; init; }
    /// <summary>Copies already on this customer's pick list.</summary>
    public int InMyList { get; init; }
}

public sealed record KioskSessionItemDto
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string SetName { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string Number { get; init; } = "";
    public string Condition { get; init; } = "";
    public string Language { get; init; } = "";
    public bool IsFoil { get; init; }
    public string? ImageUri { get; init; }
    public int Quantity { get; init; }
    /// <summary>Null when prices are hidden.</summary>
    public decimal? UnitPrice { get; init; }
    /// <summary>The other site these copies are at; null when they're at this kiosk's own site.</summary>
    public string? SiteName { get; init; }
}

public sealed record KioskSessionDto
{
    public int Id { get; init; }
    public string CustomerName { get; init; } = "";
    public string Status { get; init; } = "";
    public IReadOnlyList<KioskSessionItemDto> Items { get; init; } = [];
    public int TotalQuantity { get; init; }
    /// <summary>Null when prices are hidden.</summary>
    public decimal? TotalPrice { get; init; }
}

public sealed record KioskSubmitResultDto(int SessionId, string CustomerName, int ItemCount);

/// <summary>A kiosk pick list as staff see it (Sales ▸ Kiosk).</summary>
public sealed record KioskQueueEntryDto
{
    public int Id { get; init; }
    public string CustomerName { get; init; } = "";
    public string Status { get; init; } = "";
    public string? DeviceName { get; init; }
    /// <summary>The site of the kiosk the list came from (where the order is made).</summary>
    public int SiteId { get; init; }
    public string? SiteName { get; init; }
    /// <summary>Whether the signed-in user can work this list (write access to its kiosk's site).</summary>
    public bool CanWrite { get; init; } = true;
    public DateTime CreatedAt { get; init; }
    public DateTime? SubmittedAt { get; init; }
    public DateTime LastActivityAt { get; init; }
    public string? ClaimedByName { get; init; }
    public IReadOnlyList<KioskQueueLineDto> Lines { get; init; } = [];
    public int TotalQuantity { get; init; }
    public decimal TotalPrice { get; init; }
}

/// <summary>One held lot: what to pull and where it is.</summary>
public sealed record KioskQueueLineDto
{
    public int HoldId { get; init; }
    public int LotId { get; init; }
    public string Name { get; init; } = "";
    public string SetName { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string Number { get; init; } = "";
    public string Condition { get; init; } = "";
    public string Language { get; init; } = "";
    public bool IsFoil { get; init; }
    public string? ImageUri { get; init; }
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public int? LocationId { get; init; }
    public string? LocationName { get; init; }
    public int? Page { get; init; }
    public int? Slot { get; init; }
    public string? Section { get; init; }
    /// <summary>The site the copy is in.</summary>
    public int SiteId { get; init; }
    public string? SiteName { get; init; }
}

public sealed record KioskQueueCountDto(int Queued, int Browsing);

/// <summary>Turn a pick list into an order: an existing customer, or a new one named
/// <see cref="CustomerName"/> (defaults to the name the customer gave at the kiosk).</summary>
public sealed record KioskCreateOrderRequest(int? CustomerId = null, string? CustomerName = null);

public sealed record KioskCreateOrderResultDto(int OrderId, int CustomerId);

public sealed record KioskSettingsDto
{
    public bool Enabled { get; init; } = true;
    public IReadOnlyList<int> LocationIds { get; init; } = [];
    public int IdleTimeoutMinutes { get; init; } = 15;
    public bool ShowPrices { get; init; } = true;
    public bool ShowBuyList { get; init; } = true;
    /// <summary>Customers may also browse slabs, on the kiosk and the public page.</summary>
    public bool ShowSlabs { get; init; }
    /// <summary>Customers can sign in to their account at a kiosk with their PIN.</summary>
    public bool CustomerAccounts { get; init; } = true;
    /// <summary>New customers can make their own account at a kiosk.</summary>
    public bool AllowSignUp { get; init; } = true;
    /// <summary>Seconds without a touch before a signed-in customer is signed out.</summary>
    public int CustomerTimeoutSeconds { get; init; } = 120;
    public bool AllowAddressEdit { get; init; } = true;
    /// <summary>Open buy list requests a customer can have before the kiosk takes no more from them.</summary>
    public int MaxActiveBuyListItems { get; init; } = 50;
    public string? WelcomeMessage { get; init; }
    /// <summary>Anyone may browse the same locations, read-only, at <c>/browse</c> without signing in.</summary>
    public bool PublicBrowsing { get; init; }
    public string? PublicTitle { get; init; }
    public string? PublicMessage { get; init; }
}

/// <summary>What one game's cards can be filtered by (kiosk and public browsing page): only what is on show.</summary>
public sealed record BrowseFiltersDto(IReadOnlyList<BrowseSetDto> Sets, IReadOnlyList<string> Conditions, IReadOnlyList<string> Rarities);

/// <summary><see cref="Name"/> is the value to filter by (the set code for a set without a name).</summary>
public sealed record BrowseSetDto(string Name, string Code);

// --- Public browsing page (/browse, /api/public/browse) ---
// These go to anyone on the internet. Add a field only when the whole world may see it: never costs, lots,
// suppliers, customers, notes, listing ids or where in the building a card is kept.

/// <summary>What the public page needs to draw itself.</summary>
public sealed record PublicBrowseInfoDto(string? Title, string? Message, bool ShowPrices, bool ShowSlabs = false);

public sealed record PublicGameDto(string Id, string Name);

/// <summary>One card on the public page: the free copies of a printing in one condition + language at one store.</summary>
public sealed record PublicCardDto
{
    /// <summary>Opaque; only tells one card on the page from another.</summary>
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Game { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string SetName { get; init; } = "";
    public string CollectorNumber { get; init; } = "";
    public string Rarity { get; init; } = "";
    /// <summary>A slab's is its grade ("PSA 10"); its certificate number isn't given out.</summary>
    public string Condition { get; init; } = "";
    public string Language { get; init; } = "";
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public int AvailableQuantity { get; init; }
    /// <summary>Null when the store hides prices or has none for the card.</summary>
    public decimal? DisplayPrice { get; init; }
    public string? ImageUrl { get; init; }
    /// <summary>The store (site) the copies are at, when there is more than one; never the storage location.</summary>
    public string? PublicLocationName { get; init; }
}

public sealed record KioskDeviceDto(int Id, string Name, DateTime CreatedAt, string? CreatedBy, DateTime? LastSeenAt, bool Revoked,
    int SiteId = 1, string? SiteName = null, bool SearchOtherSites = false);

/// <summary>Settings ▸ Kiosk: which site a kiosk stands in, and whether its customers may search other sites.</summary>
public sealed record UpdateKioskDeviceRequest(int SiteId, bool SearchOtherSites);

// ---------------------------------------------------------------------------------------------------
// Intake (buying singles over the counter)
// ---------------------------------------------------------------------------------------------------

/// <summary>What the seller is shown on a quote's customer view (offer totals always show).</summary>
public sealed record IntakeCustomerViewDto
{
    public bool ShowCardImages { get; init; } = true;
    public bool ShowCardDetails { get; init; } = true;
    public bool ShowCardPrices { get; init; } = true;
    public bool ShowCardOffers { get; init; } = true;
    public bool ShowMarketTotal { get; init; } = true;
}

/// <summary>Settings ▸ Intake. Percentages are 0–200; <see cref="ConditionPercents"/> is keyed by condition
/// code (NM, LP, MP, HP, DMG). Enums travel as their names: BulkMode = FlatRate|Exclude, RoundingScope =
/// PerCard|Total.</summary>
public sealed record IntakeSettingsDto
{
    public decimal CashPercent { get; init; } = 70m;
    public decimal TradePercent { get; init; } = 80m;
    /// <summary>Percentages for copies still wanted on the Buy List; null = the regular percentage.</summary>
    public decimal? BuyListCashPercent { get; init; }
    public decimal? BuyListTradePercent { get; init; }
    public IReadOnlyDictionary<string, decimal> ConditionPercents { get; init; } = new Dictionary<string, decimal>();
    public decimal BulkThreshold { get; init; }
    public string BulkMode { get; init; } = "FlatRate";
    public decimal BulkRate { get; init; }
    public decimal RoundingStep { get; init; }
    public string RoundingScope { get; init; } = "Total";
    /// <summary>The intake location of <see cref="SiteId"/> (each site has its own).</summary>
    public int? LocationId { get; init; }
    /// <summary>Read-only: the intake location's name (null when unset or deleted).</summary>
    public string? LocationName { get; init; }
    /// <summary>The site <see cref="LocationId"/> belongs to: the one asked for (default: the default site).
    /// On save, null = the chosen location's own site.</summary>
    public int? SiteId { get; init; }
    public IntakeCustomerViewDto CustomerView { get; init; } = new();
}

/// <summary>One scanned card on a quote. <see cref="Excluded"/> null = the default (bulk under the Exclude
/// rule starts excluded); <see cref="ManualPrice"/> is a staff-entered per-copy price that replaces the
/// catalog price; <see cref="Payout"/> is Cash or Trade. <see cref="Item"/> carries the card identity and
/// per-copy properties exactly as a scan commit does.</summary>
public sealed record IntakeQuoteLineRequest
{
    public ScanCommitItem Item { get; init; } = new();
    public decimal? ManualPrice { get; init; }
    public bool? Excluded { get; init; }
    public string Payout { get; init; } = "Cash";
}

/// <summary>Price a quote. <see cref="PriceBasis"/> = Market or Low.</summary>
public sealed record IntakeQuoteRequest
{
    public string PriceBasis { get; init; } = "Market";
    public IReadOnlyList<IntakeQuoteLineRequest> Lines { get; init; } = [];
    /// <summary>The site buying (its want list applies with the global one); null = the default site.</summary>
    public int? SiteId { get; init; }
}

/// <summary>A priced quote line (amounts per copy, averaged when only some copies get the Buy List rate),
/// parallel to the request's lines. <see cref="BuyList"/> and <see cref="BuyListCopies"/> are for staff:
/// the customer view never shows them.</summary>
public sealed record IntakeQuoteLineDto
{
    public decimal? MarketPrice { get; init; }
    public decimal? LowPrice { get; init; }
    public decimal? BasePrice { get; init; }
    public bool IsManualPrice { get; init; }
    public bool UsedMarketFallback { get; init; }
    public decimal ConditionPercent { get; init; }
    public bool IsBulk { get; init; }
    public bool Excluded { get; init; }
    public bool NeedsPrice { get; init; }
    public decimal CashUnit { get; init; }
    public decimal TradeUnit { get; init; }
    /// <summary>The Buy List entry this card matches, if any.</summary>
    public BuyListHitDto? BuyList { get; init; }
    /// <summary>Copies on this line still wanted on the Buy List. The rest are ordinary copies.</summary>
    public int BuyListCopies { get; init; }
}

public sealed record IntakeQuoteDto
{
    public IReadOnlyList<IntakeQuoteLineDto> Lines { get; init; } = [];
    public int CardCount { get; init; }
    public decimal MarketTotal { get; init; }
    public decimal CashOffer { get; init; }
    public decimal TradeOffer { get; init; }
    public decimal CashPaid { get; init; }
    public decimal TradePaid { get; init; }
    public decimal CashPercent { get; init; }
    public decimal TradePercent { get; init; }
    /// <summary>Cash and trade pay the same percentage — show a single offer.</summary>
    public bool SingleOffer { get; init; }
    /// <summary>Some included card still has no price; it must get one (or be excluded) before buying.</summary>
    public bool NeedsPrices { get; init; }
    /// <summary>Some included copy pays the Buy List rate, so the offers aren't a flat percentage.</summary>
    public bool BuyListRateApplied { get; init; }
}

/// <summary>Buy the quoted cards: price them again on the server, put them in the intake location, record
/// the intake and credit the customer for any trade-paid cards (a customer is required then).</summary>
public sealed record IntakeAcceptRequest
{
    public string PriceBasis { get; init; } = "Market";
    public IReadOnlyList<IntakeQuoteLineRequest> Lines { get; init; } = [];
    public int? CustomerId { get; init; }
    public string? Note { get; init; }
    /// <summary>The totals the staff member showed the seller; a mismatch (prices changed meanwhile) is
    /// refused with 409 so they can re-quote.</summary>
    public decimal ExpectedCashPaid { get; init; }
    public decimal ExpectedTradePaid { get; init; }
    /// <summary>The site buying: the cards go to its intake location. Null = the default site.</summary>
    public int? SiteId { get; init; }
}

public sealed record IntakeAcceptResultDto(
    int IntakeId, int CardCount, decimal CashPaid, decimal TradePaid, decimal? CustomerCreditBalance,
    BuyListCommitResultDto? BuyList = null)
{
    /// <summary>Bought cards that match customers' buy lists, flagged to hold for them.</summary>
    public IReadOnlyList<CustomerHoldDto>? CustomerHolds { get; init; }

    /// <summary>The seller (null = an anonymous cash buy), so the counter can start a sale for them.</summary>
    public int? CustomerId { get; init; }
}

public sealed record IntakeSummaryDto
{
    public int Id { get; init; }
    public DateTime CreatedAt { get; init; }
    public string CreatedByName { get; init; } = "";
    public int? CustomerId { get; init; }
    public string? CustomerName { get; init; }
    public string PriceBasis { get; init; } = "Market";
    public string LocationName { get; init; } = "";
    public int SiteId { get; init; } = 1;
    public string? SiteName { get; init; }
    public int CardCount { get; init; }
    public decimal MarketTotal { get; init; }
    public decimal CashPaid { get; init; }
    public decimal TradePaid { get; init; }
}

public sealed record IntakeLineDto
{
    public int Id { get; init; }
    public string Game { get; init; } = "";
    public string GameCardId { get; init; } = "";
    public string Name { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string SetName { get; init; } = "";
    public string CollectorNumber { get; init; } = "";
    public bool IsFoil { get; init; }
    public string? FoilType { get; init; }
    public string Condition { get; init; } = "NM";
    public string? Language { get; init; }
    public int Quantity { get; init; }
    public decimal? MarketPrice { get; init; }
    public decimal? LowPrice { get; init; }
    public decimal BasePrice { get; init; }
    public bool IsManualPrice { get; init; }
    public decimal ConditionPercent { get; init; }
    public bool IsBulk { get; init; }
    public string Payout { get; init; } = "Cash";
    public decimal UnitPaid { get; init; }
    public int? LotId { get; init; }
    public bool OnBuyList { get; init; }
    public string? SetAsideLocationName { get; init; }
}

public sealed record IntakeDetailDto
{
    public IntakeSummaryDto Summary { get; init; } = new();
    public decimal CashPercent { get; init; }
    public decimal TradePercent { get; init; }
    public int LocationId { get; init; }
    public string? Note { get; init; }
    public IReadOnlyList<IntakeLineDto> Lines { get; init; } = [];
    /// <summary>The intake settings in force at the time.</summary>
    public IntakeSettingsDto? Settings { get; init; }
}

/// <summary>A page of intake history (newest first).</summary>
public sealed record IntakePageDto(IReadOnlyList<IntakeSummaryDto> Items, int Total);

// ---------------------------------------------------------------------------------------------------
// Store credit
// ---------------------------------------------------------------------------------------------------

/// <summary>One movement of store credit. <see cref="Type"/>: <c>TradeInBuylist</c> | <c>ReturnRefund</c> |
/// <c>ManualAdjustment</c> | <c>OrderRedemption</c> | <c>OrderVoidReversal</c> |
/// <c>EventPrize</c>.</summary>
public sealed record StoreCreditEntryDto(
    int Id, string Type, decimal Amount, decimal BalanceAfter, DateTime CreatedAt, string CreatedByName, string Reason, int? IntakeId, int? OrderId = null);

/// <summary>The balance and a page of the ledger; <see cref="Total"/> = entries on every page.</summary>
public sealed record StoreCreditDto(decimal Balance, IReadOnlyList<StoreCreditEntryDto> Entries, int Total);

/// <summary>Manually credit (positive) or debit (negative) a customer's store credit, with a reason.</summary>
public sealed record StoreCreditAdjustRequest
{
    public decimal Amount { get; init; }
    public string Reason { get; init; } = "";
    /// <summary><c>ManualAdjustment</c>, or for credit given <c>TradeInBuylist</c> or <c>ReturnRefund</c>.</summary>
    public string Type { get; init; } = "ManualAdjustment";
}

// --- Dashboard widgets ---

/// <summary>A Dashboard: its widgets on a <see cref="Columns"/>-column grid.</summary>
public sealed record DashboardLayoutDto
{
    /// <summary>Grid width every widget's <see cref="DashboardWidgetDto.X"/>/<see cref="DashboardWidgetDto.W"/> is measured in.</summary>
    public const int Columns = 60;

    public int Version { get; init; } = 1;
    public List<DashboardWidgetDto> Widgets { get; init; } = [];
}

/// <summary>
/// One Dashboard widget: where it sits, where its data comes from and how it's drawn. One flat record
/// for every <see cref="Type"/>; fields a type doesn't use are null.
/// <list type="bullet">
/// <item><c>metric</c> — one holdings / sales total (<see cref="Metric"/>).</item>
/// <item><c>breakdown</c> — holdings by game or category, or sales by game (<see cref="GroupBy"/>).</item>
/// <item><c>search</c> — owned cards matching a search (<see cref="Query"/>) in one game or all
/// (<see cref="Game"/>), as a <see cref="Output"/> of summary / cards / groups.</item>
/// <item><c>sql</c> — a read-only SELECT (<see cref="Sql"/>) against the main store or a game's catalog
/// (<see cref="Database"/>).</item>
/// <item><c>note</c> — Markdown text (<see cref="Text"/>).</item>
/// </list>
/// Every data widget yields a table (<see cref="DashboardDataDto"/>) that <see cref="Display"/> draws as
/// a stat, a table or a chart.
/// </summary>
public sealed record DashboardWidgetDto
{
    public string Id { get; init; } = "";
    public string Type { get; init; } = "";

    /// <summary>Shown in the widget's header; null = a title derived from its settings.</summary>
    public string? Title { get; init; }

    public int X { get; init; }
    public int Y { get; init; }
    public int W { get; init; }
    public int H { get; init; }

    // --- data source ---------------------------------------------------------------------------
    public string? Metric { get; init; }
    public string? GroupBy { get; init; }
    public string? Game { get; init; }
    public string? Query { get; init; }
    public string? Output { get; init; }
    public string? Sort { get; init; }
    public int? Limit { get; init; }
    public string? Sql { get; init; }
    public string? Database { get; init; }
    public string? Text { get; init; }
    /// <summary>Price movers: the window in days, the smallest move in percent, and <c>both</c>/<c>up</c>/<c>down</c>.</summary>
    public int? Days { get; init; }
    public decimal? MinPercent { get; init; }
    public string? Direction { get; init; }
    /// <summary>Price movers and bulk cards: <c>all</c>, <c>hide</c> (cards bulk before and after) or <c>left</c>
    /// (only cards that left bulk).</summary>
    public string? Bulk { get; init; }

    // --- display -------------------------------------------------------------------------------
    /// <summary><c>stat</c>, <c>table</c> or <c>chart</c>.</summary>
    public string? Display { get; init; }

    /// <summary><c>bar</c>, <c>horizontalBar</c>, <c>line</c>, <c>area</c> or <c>pie</c>.</summary>
    public string? Chart { get; init; }

    /// <summary>The column naming each chart point; null = the first text column.</summary>
    public string? LabelColumn { get; init; }

    /// <summary>The columns charted (or shown, for a table); null/empty = every number column (every column).</summary>
    public List<string>? ValueColumns { get; init; }

    /// <summary>The column a stat shows (from the first row); null = the first number column.</summary>
    public string? StatColumn { get; init; }

    /// <summary>Per-column display format overrides: <c>number</c>, <c>money</c>, <c>percent</c>, <c>text</c>, <c>date</c>.</summary>
    public Dictionary<string, string>? Formats { get; init; }

    /// <summary>Stat shown green when ≥ 0 and red when negative.</summary>
    public bool ColorBySign { get; init; }
}

/// <summary>One column of widget data. <see cref="Kind"/>: <c>text</c>, <c>number</c>, <c>money</c>,
/// <c>percent</c>, <c>date</c> or <c>bool</c>.</summary>
public sealed record DashboardColumnDto(string Key, string Kind);

/// <summary>A widget's data as a table. <see cref="Truncated"/> = more rows matched than were returned.</summary>
public sealed record DashboardDataDto
{
    public List<DashboardColumnDto> Columns { get; init; } = [];
    public List<List<object?>> Rows { get; init; } = [];
    public bool Truncated { get; init; }
}

/// <summary>A database a SQL widget can query: the main store (<c>main</c>) or a game's catalog (the game id).</summary>
public sealed record DashboardSqlDatabaseDto(string Key, string Label);

/// <summary>
/// What the Dashboard page needs: the layout to show (<see cref="Source"/>: <c>personal</c>,
/// <c>default</c> or <c>builtIn</c>) and everyone's default (<see cref="DefaultSource"/>: <c>default</c>
/// or <c>builtIn</c>) to start editing from, plus what the user may change.
/// </summary>
public sealed record DashboardStateDto
{
    public DashboardLayoutDto Layout { get; init; } = new();
    public string Source { get; init; } = "builtIn";
    public DashboardLayoutDto DefaultLayout { get; init; } = new();
    public string DefaultSource { get; init; } = "builtIn";
    public bool CanEditDefault { get; init; }
    public bool CanWriteSql { get; init; }
    public bool CanSearchCollection { get; init; }
    /// <summary>May see the low-stock widget (<c>purchasing.view</c> or <c>purchasing.manage</c>).</summary>
    public bool CanSeeLowStock { get; init; }
    public List<DashboardSqlDatabaseDto> SqlDatabases { get; init; } = [];
}

/// <summary>The tables (and their columns) a SQL widget may read in one database.</summary>
public sealed record DashboardSqlSchemaDto(List<DashboardSqlTableDto> Tables);

public sealed record DashboardSqlTableDto(string Name, List<DashboardSqlColumnDto> Columns);

public sealed record DashboardSqlColumnDto(string Name, string Type);

// ── Custom SQL reports (Reports ▸ Custom SQL reports) ─────────────────────────────────────────────────

/// <summary>A saved custom SQL report. <see cref="Database"/>: a key from <see cref="CustomReportsStateDto.Databases"/>;
/// <see cref="Orientation"/>: <c>Auto</c>, <c>Portrait</c> or <c>Landscape</c> (its PDF).</summary>
public sealed record CustomReportDto(
    int Id,
    string Name,
    string? Description,
    string Database,
    string Sql,
    string Orientation,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string CreatedByName,
    string UpdatedByName);

/// <summary>Create or change a custom SQL report (<c>reports.sql</c>).</summary>
public sealed record CustomReportSaveRequest
{
    public string Name { get; init; } = "";
    public string? Description { get; init; }
    public string? Database { get; init; }
    public string Sql { get; init; } = "";
    public string? Orientation { get; init; }
}

/// <summary>The page's state: the saved reports (A→Z), whether the user may write SQL, the databases a query can
/// read and the limits every run has. <see cref="Dialect"/>: <c>SqlServer</c> (T-SQL) or <c>Sqlite</c>.</summary>
public sealed record CustomReportsStateDto(
    List<CustomReportDto> Reports,
    bool CanWriteSql,
    List<DashboardSqlDatabaseDto> Databases,
    int MaxRows,
    int TimeoutSeconds,
    string Dialect);

/// <summary>Run a query: a saved report's (<see cref="ReportId"/> with no <see cref="Sql"/>, <c>reports.read</c>) or the
/// given <see cref="Sql"/> against <see cref="Database"/> (<c>reports.sql</c>).</summary>
public sealed record CustomReportRunRequest
{
    public int? ReportId { get; init; }
    public string? Database { get; init; }
    public string? Sql { get; init; }
}

/// <summary>A query's result. <see cref="Truncated"/>: more rows matched than the <see cref="MaxRows"/> returned.</summary>
public sealed record CustomReportResultDto
{
    public List<DashboardColumnDto> Columns { get; init; } = [];
    public List<List<object?>> Rows { get; init; } = [];
    public bool Truncated { get; init; }
    public int MaxRows { get; init; }
    public long ElapsedMs { get; init; }
}

/// <summary>Print a query's result as a PDF or save it as CSV (<see cref="Format"/> <c>pdf</c> | <c>csv</c>). A saved
/// report's own SQL runs when <see cref="Sql"/> is empty; otherwise the given SQL runs (<c>reports.sql</c>) under
/// <see cref="Name"/>. <see cref="Orientation"/> overrides the report's.</summary>
public sealed record CustomReportExportRequest
{
    public int? ReportId { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }
    public string? Database { get; init; }
    public string? Sql { get; init; }
    public string? Orientation { get; init; }
    public string Format { get; init; } = "pdf";
}

/// <summary>One OmniCard Personal backup (Settings ▸ Backup). <see cref="Kind"/>: <c>Manual</c>, <c>Daily</c>
/// or <c>Safety</c> (taken before a database update or a restore).</summary>
public sealed record BackupDto(string Name, DateTime CreatedUtc, long SizeBytes, string Kind);

/// <summary>Settings ▸ Backup: the backups, newest first, and when the next daily one is due.</summary>
public sealed record BackupListDto(IReadOnlyList<BackupDto> Backups, DateTime? LastDailyUtc, string Folder);

// --- Moving from OmniCard Personal to OmniCard Server (transfer files) ---

/// <summary>How far a transfer file being written or imported has got: the step
/// (<c>checking</c>, <c>database</c>, <c>files</c>, <c>corrections</c>, <c>settings</c>, <c>done</c>) and the
/// fraction done (0..1).</summary>
public sealed record TransferProgressDto(string Step, double Fraction);

/// <summary>A transfer file written by OmniCard Personal.</summary>
public sealed record TransferFileDto(string Name, DateTime CreatedUtc, long SizeBytes);

/// <summary>Personal's Settings ▸ Move to OmniCard Server: the transfer file being written (State
/// <c>Idle</c>, <c>Running</c>, <c>Done</c> or <c>Failed</c>) and the ones already written, newest first.</summary>
public sealed record TransferExportStatusDto(
    string State,
    TransferProgressDto? Progress,
    string? Error,
    IReadOnlyList<TransferFileDto> Files,
    string Folder);

/// <summary>Opens the upload of a transfer file to the server.</summary>
public sealed record TransferImportStartRequest(string FileName, long Size);

/// <summary>One table of an import: rows the file said it had, rows copied, and whether it is one the
/// server keeps its own of (users, roles).</summary>
public sealed record TransferTableResultDto(string Table, long Expected, long Copied, bool Skipped);

/// <summary>What an import did.</summary>
public sealed record TransferImportReportDto(
    string AppVersion,
    string MachineName,
    DateTime CreatedUtc,
    IReadOnlyList<TransferTableResultDto> Tables,
    int FilesCopied,
    int FilesKept,
    IReadOnlyList<string> SettingsWritten,
    IReadOnlyList<string> SettingsKept,
    IReadOnlyDictionary<string, int> Corrections,
    IReadOnlyList<string> Games,
    IReadOnlyList<string> Warnings);

/// <summary>An import on the server: State <c>Receiving</c> (pieces arriving), <c>Importing</c>, <c>Done</c>
/// or <c>Failed</c>.</summary>
public sealed record TransferImportDto(
    string Id,
    string FileName,
    long Size,
    long Received,
    string State,
    TransferProgressDto? Progress,
    string? Error,
    DateTime CreatedUtc,
    TransferImportReportDto? Report);

/// <summary>Server's Settings ▸ Import from OmniCard Personal: whether this server can take one (it has no
/// collection yet; otherwise what's in the way), the upload limits, and the latest import.</summary>
public sealed record TransferImportStatusDto(
    bool CanImport,
    IReadOnlyList<string> Blocking,
    long MaxBytes,
    int ChunkSize,
    TransferImportDto? Latest);

// ── Counter checkout (Sales ▸ Counter) ────────────────────────────────────────────────────────────────

/// <summary>A copy the counter can ring up: free copies (after open orders, carts and kiosk holds), the shelf
/// price and where it is kept.</summary>
public sealed record CounterStockDto(
    int LotId, string Category, string Name, string SetName, string SetCode, string? CollectorNumber,
    string? Condition, string? Language, bool IsFoil, string? FoilType, int Available, decimal Price,
    decimal? MarketPrice, string? ListingChannel, string? LocationName, string? Section, int? Page, int? Slot);

/// <summary>One cart line. <see cref="Net"/> is after the line's discount and its share of the cart discount.</summary>
public sealed record CounterLineDto(
    int Id, int? LotId, string Category, string Name, string? Set, string? Condition, string? Language,
    bool IsFoil, string? FoilType, int Quantity, decimal UnitPrice, bool PriceOverridden, decimal Discount,
    decimal CartShare, decimal Net, bool Taxable, int Available, string? LocationName, string? Section,
    int? Page, int? Slot)
{
    /// <summary>The number of the gift card this line loads (Category "GiftCard"), in groups of four.</summary>
    public string? GiftCardCode { get; init; }
    /// <summary>The copy had no shelf price when it went in the cart: anyone who sells may price it.</summary>
    public bool Unpriced { get; init; }
    /// <summary>The department the line sells under (as recorded once the sale is complete).</summary>
    public string? Department { get; init; }
    /// <summary>The tax rate (percent) on this line: its department's, else the site's; 0 when untaxed.</summary>
    public decimal TaxRatePercent { get; init; }
    /// <summary>This line's share of the tax.</summary>
    public decimal Tax { get; init; }
    /// <summary>An ad-hoc item rung up under a department at a typed price (Category "AdHoc"): no stock behind it,
    /// and anyone who sells may change its price.</summary>
    public bool AdHoc { get; init; }
    /// <summary>The entry fee of a customer's seat at a store event: one seat, and its price is a set one.</summary>
    public bool EventEntry { get; init; }
}

/// <summary>A department the register can ring an ad-hoc item under. <see cref="TaxRatePercent"/>: its own tax rate
/// (null = the site's, 0 = exempt).</summary>
public sealed record CounterDepartmentDto(int Id, string? SystemKey, string Name, decimal? TaxRatePercent);

/// <summary>Ring up an ad-hoc item: a department, a price per copy (more than 0), how many, and an optional short note
/// shown on the ticket and receipt after the department's name.</summary>
public sealed record CounterAdHocRequest
{
    public int DepartmentId { get; init; }
    public decimal UnitPrice { get; init; }
    public int Quantity { get; init; } = 1;
    public string? Note { get; init; }
}

/// <summary>A scanned barcode at the register: every copy it names at the site (exact matches only: a card label
/// or a UPC), and <see cref="LotId"/>, the one to ring up (null when nothing matched or every copy is taken).</summary>
public sealed record CounterBarcodeResultDto(string Code, int? LotId, IReadOnlyList<CounterStockDto> Matches);

/// <summary>The tax at one rate on a sale (a sale whose departments have different rates has several).</summary>
public sealed record CounterTaxGroupDto(decimal RatePercent, decimal Taxable, decimal Tax);

/// <summary>A cart (a draft counter sale) or a completed one, with its totals as the receipt will show them.</summary>
public sealed record CounterCartDto(
    int Id, int SiteId, string Status, int CustomerId, string CustomerName, bool WalkIn, decimal? CustomerCredit,
    bool CustomerTaxExempt, bool TaxExempt, decimal? CartDiscountPercent, decimal CartDiscountAmount,
    IReadOnlyList<CounterLineDto> Lines, decimal Subtotal, decimal LineDiscounts, decimal CartDiscount,
    decimal TaxableAmount, decimal Tax, decimal TaxRate, string TaxLabel, bool PricesIncludeTax, decimal Total,
    string? Note, string? CashierName, DateTime CreatedAt, DateTime? CompletedAt)
{
    /// <summary>The tax per rate, lowest first (rates that came to nothing left out).</summary>
    public IReadOnlyList<CounterTaxGroupDto> TaxGroups { get; init; } = [];
    /// <summary>The customer's reward points on an open cart; null without a reward program or a named customer.</summary>
    public RewardPreviewDto? Rewards { get; init; }

    /// <summary>Goes up with every change to an open cart. Send it back as <c>?revision=</c> with the next change: it is
    /// refused (409) when another register changed the cart in between.</summary>
    public int Revision { get; init; }
    public DateTime? ParkedAt { get; init; }
    /// <summary>Every payment so far (a tab can be paid over several visits), oldest first.</summary>
    public IReadOnlyList<OrderPaymentDto> Payments { get; init; } = [];
    /// <summary>What the payments come to, less voids and money given back.</summary>
    public decimal Paid { get; init; }
    /// <summary>What's still to pay, reward points on the cart not counted.</summary>
    public decimal BalanceDue { get; init; }
    /// <summary>Unpaid, PartiallyPaid or Paid.</summary>
    public string PaymentStatus { get; init; } = "Unpaid";
    /// <summary>Paid beyond the total (items were taken off since): it goes back, or more items go on, before the cart
    /// can be parked, paid or completed. <see cref="OverpaidPoints"/> of it goes back as reward points.</summary>
    public decimal Overpaid { get; init; }
    public decimal OverpaidPoints { get; init; }
}

/// <summary>A cart waiting at the counter (parked or in progress).</summary>
public sealed record CounterDraftDto(
    int Id, DateTime CreatedAt, string CustomerName, bool WalkIn, int Items, decimal Total, string? Note,
    string? CashierName)
{
    public DateTime? ParkedAt { get; init; }
    public decimal Paid { get; init; }
    public decimal BalanceDue { get; init; }
    /// <summary>Unpaid, PartiallyPaid or Paid.</summary>
    public string PaymentStatus { get; init; } = "Unpaid";
}

/// <summary>Pay part (or all) of what's due on an open cart without completing it.</summary>
public sealed record CounterPartialPaymentRequest
{
    /// <summary>Cash, Card, Check, StoreCredit, GiftCard, RewardPoints (the amount is the credit they make) or Other.</summary>
    public string Tender { get; init; } = "Cash";
    /// <summary>What to put toward the balance. More than is due is refused, except in cash: the rest is change.</summary>
    public decimal Amount { get; init; }
    /// <summary>Cash handed over, when it's more than <see cref="Amount"/> (the rest is change).</summary>
    public decimal? Tendered { get; init; }
    /// <summary>A gift card's number (needed to pay with one), a check's number, a card slip, a note.</summary>
    public string? Reference { get; init; }
}

/// <summary>The cart after a partial payment, and the change to give.</summary>
public sealed record CounterPaymentResultDto(CounterCartDto Cart, int PaymentId, decimal Change);

/// <summary>Why a payment is voided (optional).</summary>
public sealed record CounterVoidPaymentRequest
{
    public string? Reason { get; init; }
}

/// <summary>Give back what was paid beyond the cart's total: the part points paid goes back as points, the rest in
/// <see cref="Tender"/> (Cash, Card, Check, StoreCredit or Other).</summary>
public sealed record CounterRefundExcessRequest
{
    public string Tender { get; init; } = "Cash";
    public string? Reference { get; init; }
}

/// <summary>Put a cart aside. <see cref="Note"/> names it (null leaves the name, "" clears it).</summary>
public sealed record CounterParkRequest
{
    public string? Note { get; init; }
}

public sealed record CounterCreateRequest
{
    /// <summary>The site whose stock the cart sells (null = the default site).</summary>
    public int? SiteId { get; init; }
}

public sealed record CounterAddRequest
{
    public int LotId { get; init; }
    public int Quantity { get; init; } = 1;
}

/// <summary>Change a cart line; a null field stays as it is.</summary>
public sealed record CounterLineUpdateRequest
{
    public int? Quantity { get; init; }
    public decimal? UnitPrice { get; init; }
    /// <summary>The line's discount in money for the whole line (0 = none).</summary>
    public decimal? Discount { get; init; }
    public bool? Taxable { get; init; }
}

public sealed record CounterCustomerRequest
{
    /// <summary>Null = the walk-in customer.</summary>
    public int? CustomerId { get; init; }
}

public sealed record CounterCartUpdateRequest
{
    /// <summary>Cart discount as a percentage (wins over <see cref="DiscountAmount"/>); null = use the amount.</summary>
    public decimal? DiscountPercent { get; init; }
    public decimal? DiscountAmount { get; init; }
    public bool? TaxExempt { get; init; }
    /// <summary>A name for a parked cart ("Sam's binder") — null leaves it, "" clears it.</summary>
    public string? Note { get; init; }
}

public sealed record CounterPaymentRequest
{
    /// <summary>Cash, Card, Check, StoreCredit, GiftCard, RewardPoints (the amount is the credit they make) or Other.</summary>
    public string Tender { get; init; } = "Cash";
    /// <summary>What was handed over for this tender (cash may be more than the total: the rest is change).</summary>
    public decimal Amount { get; init; }
    public string? Reference { get; init; }
}

public sealed record CounterCompleteRequest
{
    /// <summary>The total the cashier was shown; the sale is refused (409) when it moved since.</summary>
    public decimal ExpectedTotal { get; init; }
    /// <summary>What the cart's reward points were shown to pay (they pay first); 409 when that moved since. The
    /// <see cref="Payments"/> cover the rest.</summary>
    public decimal PointsCredit { get; init; }
    /// <summary>What the cashier was shown as already paid; 409 when that moved since.</summary>
    public decimal PaidBefore { get; init; }
    /// <summary>Covers what's left after <see cref="PaidBefore"/> and <see cref="PointsCredit"/> (none when that's 0).</summary>
    public IReadOnlyList<CounterPaymentRequest> Payments { get; init; } = [];
}

/// <summary>Sell (load) a gift card at the counter. A null <see cref="Code"/> makes a new number.</summary>
public sealed record CounterGiftCardRequest
{
    public string? Code { get; init; }
    public decimal Amount { get; init; }
}

/// <summary>A gift card's balance and history.</summary>
public sealed record GiftCardDto(int Id, string Code, decimal Balance, bool Disabled, DateTime CreatedAt, IReadOnlyList<GiftCardEntryDto> Entries);

public sealed record GiftCardEntryDto(DateTime CreatedAt, decimal Amount, string Reason, string CreatedByName, int? OrderId);

public sealed record GiftCardAdjustRequest
{
    public decimal Amount { get; init; }
    public string? Reason { get; init; }
}

public sealed record GiftCardUpdateRequest
{
    public bool Disabled { get; init; }
}

public sealed record CounterCompleteResultDto(int OrderId, decimal Total, decimal Paid, decimal Change, decimal? CustomerCredit)
{
    /// <summary>Reward points the sale earned and the customer's points now (null: no reward program or no customer),
    /// and the level it took them to, if it did.</summary>
    public int? PointsEarned { get; init; }
    public int? PointsBalance { get; init; }
    public string? NewLevel { get; init; }
}

/// <summary>One site's counter tax, and whether its counter sells only while the register is open.</summary>
public sealed record CounterSiteTaxDto(
    int SiteId, string SiteName, decimal RatePercent, string Label, bool PricesIncludeTax, bool TaxSingles, bool TaxSealed,
    bool RequireShift = false);

/// <summary>Administration ▸ Sales ▸ Counter: each site's tax and the shelf price of unlisted singles by condition.</summary>
public sealed record CounterSettingsDto(IReadOnlyList<CounterSiteTaxDto> Sites, IReadOnlyDictionary<string, decimal> ConditionPricePercents)
{
    /// <summary>Minutes without input before a register locks back to the PIN pad (0 = never). Null on a write = unchanged.</summary>
    public int? IdleLockMinutes { get; init; }

    /// <summary>Discounts over this percentage of a sale need <c>sales.counter.largediscount</c> or a manager (null = no limit).</summary>
    public decimal? DiscountLimitPercent { get; init; }
}

/// <summary>A payment on an order (for its panel and receipt). A refund is negative and names its return; a void is
/// negative and names the payment it took back.</summary>
public sealed record OrderPaymentDto(int Id, string Tender, decimal Amount, decimal? Tendered, string? Reference, DateTime CreatedAt, string CreatedByName)
{
    public int? ReturnId { get; init; }
    public int? ReversesPaymentId { get; init; }
    /// <summary>Reward points used (negative: given back).</summary>
    public int? PointsRedeemed { get; init; }
    /// <summary>When this payment was voided, and by whom (null: it stands).</summary>
    public DateTime? VoidedAt { get; init; }
    public string? VoidedByName { get; init; }
}

// ── Returns, refunds and voids ──────────────────────────────────────────────────────────────────

/// <summary>One line of an order as the Return dialog sees it.</summary>
/// <param name="Returnable">Copies that can still come back (sold − already returned); 0 with
/// <paramref name="NotReturnable"/> saying why when none can.</param>
/// <param name="RefundSteps">The default refund (tax and discounts included) for 1, 2, … <paramref name="Returnable"/>
/// copies: entry k−1 is what k copies paid.</param>
/// <param name="LocationId">Where the copies go back by default: where they were kept, else the site's intake
/// location (null = nowhere known; the dialog asks).</param>
public sealed record ReturnLinePreviewDto(
    int OrderLineId, string Name, string? Set, string? Condition, bool IsFoil, string? Language,
    int Sold, int Returned, int Returnable, IReadOnlyList<decimal> RefundSteps,
    int? LocationId, string? LocationName, string? NotReturnable)
{
    /// <summary>An ad-hoc item (a department and a price, no stock): it can be refunded, never put back into stock.</summary>
    public bool RefundOnly { get; init; }
    /// <summary>The tax in each of <see cref="RefundSteps"/>.</summary>
    public IReadOnlyList<decimal> TaxSteps { get; init; } = [];
}

/// <param name="MaxRefund">The most that can still be refunded on the order (what was paid, less refunds), or null
/// when it has no payments on record (a marketplace order: the refund is capped by the lines only).</param>
/// <param name="CanVoid">A same-day counter sale with nothing returned yet that this user may void.</param>
/// <param name="CanRefund">Whether this user may give money back on this order.</param>
/// <param name="CustomerCredit">The customer's store credit (null for the walk-in customer: no credit refunds).</param>
public sealed record ReturnPreviewDto(
    int OrderId, IReadOnlyList<ReturnLinePreviewDto> Lines, decimal? MaxRefund, bool CanVoid, bool CanRefund,
    decimal? CustomerCredit, IReadOnlyList<OrderPaymentDto> Payments)
{
    /// <summary>Money back (or a void) on this counter sale needs a manager's approval at this register.</summary>
    public bool RefundNeedsApproval { get; init; }
    /// <summary>What reward points paid on the order, less what went back: the most that can be given back as points.</summary>
    public decimal PointsCredit { get; init; }
    public int PointsRedeemed { get; init; }
    /// <summary>The tax on everything not returned yet. On an order paid partly with points, the money that stays has
    /// to cover the tax on what the customer keeps: points don't pay tax.</summary>
    public decimal TaxKept { get; init; }
}

public sealed record ReturnLineRequest
{
    public int OrderLineId { get; init; }
    public int Quantity { get; init; }
    /// <summary>Put the copies back into stock (false: damaged, kept by the customer or never sent back).</summary>
    public bool Restock { get; init; } = true;
    /// <summary>Where restocked copies go (required when <see cref="Restock"/>).</summary>
    public int? LocationId { get; init; }
}

public sealed record ReturnRequest
{
    public IReadOnlyList<ReturnLineRequest> Lines { get; init; } = [];
    /// <summary>Where the money goes back: Cash, Card, StoreCredit, GiftCard (number in Reference) or Other.</summary>
    public IReadOnlyList<CounterPaymentRequest> Refunds { get; init; } = [];
    public string? Reason { get; init; }
}

public sealed record VoidRequest
{
    public string? Reason { get; init; }
}

public sealed record OrderReturnLineDto(int OrderLineId, string Name, int Quantity, decimal Refund, bool Restocked, string? LocationName);

public sealed record OrderReturnDto(
    int Id, DateTime CreatedAt, string CreatedByName, string? Reason, decimal RefundTotal, bool IsVoid,
    IReadOnlyList<OrderReturnLineDto> Lines, IReadOnlyList<OrderPaymentDto> Refunds);

// ── Price history (2c) ──────────────────────────────────────────────────────────────────────────────

/// <summary>One step of a price series (a price holds until the next point).</summary>
public sealed record PricePointDto(DateOnly Date, decimal? Market, decimal? Low);

/// <summary>An item's stored price history plus its catalog price now (null when the catalog has none). Kind is
/// <c>Single</c> or <c>Sealed</c>; ItemId is the catalog card id or the TCGplayer product id.</summary>
public sealed record PriceHistoryDto(
    string Kind, string Game, string ItemId, bool Foil, IReadOnlyList<PricePointDto> Points, PricePointDto? Current);

/// <summary>A held item whose market price moved over the window.</summary>
public sealed record PriceMoverDto(
    string Kind, string Game, string ItemId, bool Foil, int ProductId, string Name, string? SetCode, string? SetName,
    string? CollectorNumber, string? ImageUri, decimal OldPrice, DateOnly OldDate, decimal NewPrice, DateOnly NewDate,
    decimal ChangePercent, int Copies, int ListedCopies, decimal? ListedPrice);

// ---- Pricing rules + reprice (Phase 2b) ----

/// <summary>A pricing rule. <see cref="ConditionPercents"/> null = the counter's table.</summary>
public sealed record PricingRuleDto(
    int Id, string Game, int? SiteId, string? SiteName, int Position, string Name, string Query, string Applies,
    string Base, decimal Percent, decimal? Floor, decimal? Ceiling, string Rounding,
    IReadOnlyDictionary<string, decimal>? ConditionPercents, decimal? FoilPercent, bool Enabled, DateTime UpdatedAt);

/// <summary>A pricing rule as saved from the editor.</summary>
public sealed record PricingRuleInput(
    string Game, int? SiteId, string Name, string Query, string Applies, string Base, decimal Percent,
    decimal? Floor, decimal? Ceiling, string Rounding, Dictionary<string, decimal>? ConditionPercents,
    decimal? FoilPercent, bool Enabled);

/// <summary>The rules of one game in their new order (ids, first tried first).</summary>
public sealed record PricingRuleOrderRequest(string Game, IReadOnlyList<int> Ids);

/// <summary>What a (possibly unsaved) rule would price: how many held copies (singles) or held products (sealed)
/// its search matches, and a sample priced by the rule alone.</summary>
public sealed record PricingRulePreviewDto(IReadOnlyList<string> Errors, int MatchCount, IReadOnlyList<PricingRuleSampleDto> Sample);

public sealed record PricingRuleSampleDto(
    string Name, string? SetCode, string? Number, string? Condition, bool Foil, decimal? Market, decimal? Low, decimal? Price);

/// <summary>The automatic reprice's settings.</summary>
public sealed record PricingSettingsDto(IReadOnlyList<int> AutoRepriceSiteIds, bool AutoRepriceSealed, decimal MaxChangePercent);

/// <summary>What to reprice: active listings (of <see cref="Channels"/>; all when empty) and/or held sealed
/// products' shelf prices, of a game (all when null) in a site (the readable ones when null).</summary>
public sealed record RepriceRequest(
    string? Game, int? SiteId, bool Listings, bool Products, IReadOnlyList<string>? Channels, bool IncludeLocked);

/// <summary>One price a reprice would change. <see cref="Kind"/> is <c>listing</c> (<see cref="Id"/> = listing id)
/// or <c>product</c> (<see cref="Id"/> = product id, whose shelf price changes). <see cref="ChangePercent"/> is a
/// fraction. <see cref="Manual"/>: a TCGplayer listing, whose new price must be typed in on TCGplayer.</summary>
public sealed record RepriceCandidateDto(
    string Kind, int Id, int? LotId, int ProductId, string Game, string Name, string? SetCode, string? Number,
    string? Condition, string? Language, bool Foil, string? Channel, string? SiteName, int Quantity,
    decimal OldPrice, decimal NewPrice, decimal ChangePercent, decimal? Market, decimal? Low,
    int RuleId, string RuleName, string BaseUsed, bool Locked, bool Manual, string? ImageUri);

/// <summary>A reprice preview: the prices that would change, and how many were left alone and why.</summary>
public sealed record RepricePreviewDto(
    IReadOnlyList<RepriceCandidateDto> Changes, int Unchanged, int NoRule, int NoPrice, int Locked, int Auctions);

/// <summary>One price to set: <see cref="OldPrice"/> is the price the preview showed (a price changed since is not
/// touched).</summary>
public sealed record RepriceApplyItem(string Kind, int Id, decimal OldPrice, decimal NewPrice);

public sealed record RepriceApplyRequest(IReadOnlyList<RepriceApplyItem> Items);

/// <summary>One line of an applied reprice; <see cref="Outcome"/> is <c>changed</c>, <c>manual</c> (type it in on
/// TCGplayer) or <c>failed</c>.</summary>
public sealed record RepriceRunLineDto(
    string Kind, int Id, string Name, string? SetCode, string? Number, string? Condition, bool Foil, string? Channel,
    int Quantity, decimal OldPrice, decimal NewPrice, string Outcome, string? Error, string? RuleName);

/// <summary>An applied reprice. <see cref="Lines"/> is empty in the list of runs.</summary>
public sealed record RepriceRunDto(
    long Id, DateTime At, string? UserName, bool Automatic, int Changed, int Failed, int ManualUpdates,
    IReadOnlyList<RepriceRunLineDto> Lines);

// ── Reports ──────────────────────────────────────────────────────────────────────────────────────────

/// <summary>The sales report: from/to are days in the server's time zone (both included); <see cref="Period"/> is
/// <c>day</c>, <c>week</c> (from Monday), <c>month</c> or <c>total</c>; <see cref="Breakdown"/> is <c>channel</c>,
/// <c>site</c>, <c>game</c>, <c>category</c>, <c>cashier</c>, <c>department</c> or null.</summary>
public sealed record SalesReportRequest(DateOnly From, DateOnly To, string? Period, string? Breakdown, int? SiteId);

/// <summary>One row of the sales report. <see cref="Period"/> is the first day of the period (null for the whole
/// range); <see cref="Key"/> is the breakdown's value (null = none / "—"). Money is before tax:
/// <see cref="NetSales"/> = <see cref="Gross"/> − <see cref="Discounts"/> − <see cref="Returns"/>;
/// <see cref="Margin"/> = net sales − cost; <see cref="Profit"/> = margin + shipping − fees − shipping cost −
/// <see cref="Shrinkage"/> (stolen/lost/damaged copies at cost, by when it happened, voids left out).
/// <see cref="MarginPercent"/> is a fraction of net sales.</summary>
public sealed record SalesReportRowDto(
    DateOnly? Period, string? Key, int Orders, int Items, decimal Gross, decimal Discounts, decimal Returns,
    decimal NetSales, decimal Tax, decimal Shipping, decimal Fees, decimal ShippingCost, decimal Cost,
    decimal Margin, decimal? MarginPercent, decimal Profit, decimal GiftCardsSold, decimal Shrinkage = 0m);

/// <summary>Money taken by one kind of payment: <see cref="Refunded"/> is a positive amount given back.</summary>
public sealed record TenderReportRowDto(string Tender, int Payments, decimal Taken, decimal Refunded, decimal Net);

public sealed record SalesReportDto(
    IReadOnlyList<SalesReportRowDto> Rows, SalesReportRowDto Totals, IReadOnlyList<TenderReportRowDto> Tenders);

/// <summary>Sales by department between two days (both included, server time zone). <see cref="Status"/> is
/// <c>all</c> (default), <c>active</c> or <c>archived</c>; <see cref="Tender"/> keeps orders paid at least partly
/// that way (a <c>PaymentTender</c> name; null = every order).</summary>
public sealed record DepartmentReportRequest(DateOnly From, DateOnly To, int? SiteId, string? Status, string? Tender);

/// <summary>One department's sales. <see cref="DepartmentId"/>/<see cref="Name"/> null = sales with no department
/// (imported orders without lines) or, on the totals row, every department. Money is before tax:
/// <see cref="NetSales"/> = gross − discounts − returns. <see cref="Units"/> is net of copies returned to stock;
/// <see cref="Share"/> is a fraction of all net sales in the report.</summary>
public sealed record DepartmentReportRowDto(
    int? DepartmentId, string? Name, bool IsActive, int Transactions, int Units, decimal Gross, decimal Discounts,
    decimal Returns, decimal NetSales, decimal Tax, decimal? Share);

public sealed record DepartmentReportDto(IReadOnlyList<DepartmentReportRowDto> Rows, DepartmentReportRowDto Totals);

// ── Customer purchases (Reports ▸ Customer purchases) ────────────────────────────────────────────────────

/// <summary>Who bought what. <see cref="Customer"/> matches name, email, phone or TCGplayer username, and
/// <see cref="Product"/> the line's name or set (every word must appear somewhere; a whole UPC matches too);
/// <see cref="CustomerId"/> keeps one customer. <see cref="From"/>/<see cref="To"/> are order days (both included,
/// server time zone; either may be left out). <see cref="Status"/> is <c>active</c> (default: not cancelled),
/// <c>sold</c> (shipped or completed), <c>open</c>, <c>cancelled</c> or <c>all</c>. <see cref="Sort"/> is
/// <c>date</c> (default), <c>customer</c>, <c>product</c>, <c>quantity</c>, <c>price</c>, <c>total</c> or <c>order</c>;
/// <see cref="Dir"/> <c>asc</c> or <c>desc</c>. <see cref="Page"/> counts from 0.</summary>
public sealed record CustomerPurchaseRequest(
    string? Customer = null, int? CustomerId = null, string? Product = null, DateOnly? From = null, DateOnly? To = null,
    string? Status = null, int? SiteId = null, int Page = 0, int PageSize = 50, string? Sort = null, string? Dir = null);

/// <summary>One order line a customer bought (or, for an imported order with no lines, the order itself:
/// <see cref="LineId"/> null, <see cref="Kind"/> <c>Imported</c>). <see cref="Kind"/> is <c>Single</c>,
/// <c>Sealed</c>, <c>AdHoc</c>, <c>GiftCard</c>, <c>Imported</c> or <c>Other</c> (no product on record).
/// <see cref="LineTotal"/> is after discounts, before tax; <see cref="ReturnedQuantity"/> the copies that came back.
/// <see cref="IsWalkIn"/> marks the counter's walk-in customer.</summary>
public sealed record CustomerPurchaseRowDto(
    int? LineId, int OrderId, string? OrderNumber, DateTime OrderDate, string Status, bool IsPreOrder, bool Voided,
    string Channel, int CustomerId, string? CustomerName, string? CustomerEmail, bool IsWalkIn, string? ProductName,
    string? SetName, string? Condition, bool Foil, string? FoilType, string? Language, string Kind, int Quantity,
    int ReturnedQuantity, decimal UnitPrice, decimal LineTotal, int SiteId, string? SiteName);

/// <summary>Totals over every row the filter matched (not just the page).</summary>
public sealed record CustomerPurchaseSummaryDto(int Lines, int Orders, int Customers, int Quantity, int Returned, decimal Total);

/// <summary>A page of <see cref="CustomerPurchaseRowDto"/>s. <see cref="CustomerName"/> is the
/// <see cref="CustomerPurchaseRequest.CustomerId"/> customer's name, when one was asked for.</summary>
public sealed record CustomerPurchaseReportDto(
    IReadOnlyList<CustomerPurchaseRowDto> Rows, int Page, int PageSize, CustomerPurchaseSummaryDto Summary, string? CustomerName);

/// <summary>Unlisted copies in stock by how long ago they came in. <see cref="Bucket"/> 0..4 = 0–30, 31–90,
/// 91–180, 181–365, over 365 days.</summary>
public sealed record AgingRowDto(string Game, int Bucket, int Copies, decimal Cost, decimal Market);

public sealed record AgingItemDto(
    int LotId, string Game, string Category, string Name, string? SetCode, string? Number, string? Condition, bool Foil,
    string? Location, string? SiteName, DateTime Acquired, int Days, int Copies, decimal? UnitCost, decimal? UnitMarket);

/// <summary>The stock aging report: totals per game and bucket, and the oldest unlisted copies.</summary>
public sealed record AgingReportDto(IReadOnlyList<AgingRowDto> Rows, IReadOnlyList<AgingItemDto> Oldest);

// ── Pick reports (Reports ▸ Stock aging ▸ Generate pick report; Reports ▸ Pick reports) ──────────────────────

/// <summary>Make a pick report of these aging lots (each lot's unlisted copies). <see cref="SiteId"/> is the top-bar site.</summary>
public sealed record CreatePickReportRequest(IReadOnlyList<int> LotIds, int? SiteId = null, string? Note = null);

/// <summary>A pick report in a list. Counts are lines; <see cref="Copies"/> sums them.</summary>
public sealed record PickReportSummaryDto(
    int Id, string Code, string Status, DateTime CreatedAt, string CreatedByName, string? SiteName, int Lines, int Copies,
    int Verified, DateTime? CompletedAt);

/// <summary>
/// One line of a pick report: what was printed (source), where the copies are now (<see cref="CurrentLocationId"/>,
/// from the lot they're in now) and what became of them. <see cref="State"/> is where the lot stands now:
/// <c>atSource</c> (not moved yet), <c>moved</c> (in another place), <c>gone</c> (sold, removed, traded or missing).
/// </summary>
public sealed record PickReportLineDto(
    int Id, int Position, int LotId, int ProductId, string Category, string Game, string ProductName, string? SetCode,
    string? CollectorNumber, string? Condition, bool Foil, int Quantity, int DaysAging,
    int? SourceLocationId, string? SourceLocationName, string? SourceSection, int? SourcePage, int? SourceSlot, string? SourceSiteName,
    string State, int? CurrentLocationId, string? CurrentLocationName, string? CurrentSection, int CurrentQuantity,
    string Outcome, bool IsVerified, int? DestinationLocationId, string? DestinationLocationName, string? DestinationSection,
    int? MovedQuantity, DateTime? VerifiedAt, string? VerifiedByName, bool CanWrite);

/// <summary>A pick report with its lines.</summary>
public sealed record PickReportDto(
    int Id, string Code, string Status, DateTime CreatedAt, string CreatedByName, string? SiteName, string? Note,
    DateTime? CompletedAt, IReadOnlyList<PickReportLineDto> Lines);

/// <summary>
/// Check lines off. <see cref="Action"/>: <c>move</c> (put the copies in <see cref="DestinationLocationId"/>, lane
/// <see cref="Lane"/> or automatic: moves what's still elsewhere, confirms what's already there), <c>confirm</c> (they
/// were moved on another screen: record where they are now) or <c>skip</c> (left in place, or gone).
/// </summary>
public sealed record VerifyPickLinesRequest(IReadOnlyList<int> LineIds, string Action, int? DestinationLocationId = null, string? Lane = null);

/// <summary>Put lines back to not checked (only lines nothing was moved for).</summary>
public sealed record ResetPickLinesRequest(IReadOnlyList<int> LineIds);

/// <summary>A sealed product's stock at one site: <see cref="Sold30"/> = copies sold in the last 30 days there.</summary>
public sealed record SealedStockRowDto(
    int ProductId, string Game, string Name, string? SetCode, string Category, string? SiteName, int Copies,
    decimal Cost, decimal? ShelfPrice, decimal? Market, int Sold30, DateTime? LastSold);

// ── Register shifts (Sales ▸ Counter) ─────────────────────────────────────────────────────────────────

/// <summary>A register shift. <see cref="ExpectedCash"/> is null for a cashier while the shift is open (the drawer
/// is counted blind); <see cref="OverShort"/> = counted − expected, once closed.</summary>
public sealed record RegisterShiftDto(
    int Id, int SiteId, string SiteName, DateTime OpenedAt, string OpenedByName, decimal OpeningFloat,
    DateTime? ClosedAt, string? ClosedByName, decimal? CountedCash, decimal? ExpectedCash, decimal? OverShort,
    string? Notes, int Sales);

public sealed record CashMovementDto(int Id, string Type, decimal Amount, string? Reason, DateTime CreatedAt, string CreatedByName);

public sealed record ShiftTenderDto(string Tender, int Count, decimal Taken, decimal Refunded, decimal Net);

/// <summary>A shift's X (open) or Z (closed) report: its counter sales, payments by tender and the drawer's cash.
/// Cash figures are null when the reader may not see the expected cash.</summary>
public sealed record RegisterShiftReportDto(
    RegisterShiftDto Shift, int Items, decimal Gross, decimal Discounts, decimal Returns, decimal NetSales, decimal Tax,
    decimal GiftCardsSold, IReadOnlyList<ShiftTenderDto> Tenders, IReadOnlyList<CashMovementDto> Movements,
    decimal? CashSales, decimal? CashRefunds, decimal PaidIn, decimal PaidOut, decimal? ExpectedCash);

public sealed record ShiftOpenRequest(int? SiteId, decimal OpeningFloat);
public sealed record CashMovementRequest(string Type, decimal Amount, string? Reason);
public sealed record ShiftCloseRequest(decimal CountedCash, string? Notes);

// ── Purchasing (Inventory ▸ Purchasing) ──────────────────────────────────────────────────────────────

public sealed record SupplierDto(
    int Id, string Name, string? ContactName, string? Email, string? Phone, string? AccountNumber, string? Notes, int OpenOrders);

public sealed record SupplierRequest(
    string Name, string? ContactName, string? Email, string? Phone, string? AccountNumber, string? Notes);

/// <summary>A purchase order in the list. <see cref="Total"/> = subtotal + shipping + fees.</summary>
public sealed record PurchaseOrderSummaryDto(
    int Id, int SiteId, string SiteName, int SupplierId, string SupplierName, string Status, string? Reference,
    DateTime CreatedAt, DateTime? OrderedAt, DateTime? ExpectedAt, DateTime? ReceivedAt,
    int Lines, int QuantityOrdered, int QuantityReceived, decimal Subtotal, decimal Total);

public sealed record PurchaseOrderLineDto(
    int Id, int ProductId, string Name, string? SetCode, string? Upc, string? Game, string? Category, string? ImageUri,
    int QuantityOrdered, int QuantityReceived, decimal UnitCost, decimal LandedUnitCost, bool ProductExists,
    /// <summary>The LocationDepartment its copies are in (null when the product was deleted), for location pickers.</summary>
    string? Department = null);

public sealed record PurchaseReceiptDto(
    int Id, int LineId, string Name, int Quantity, decimal LandedUnitCost, int? LotId, int? LocationId, string? LocationName,
    DateTime ReceivedAt, string ReceivedByName);

public sealed record PurchaseOrderDto(
    int Id, int SiteId, string SiteName, int SupplierId, string SupplierName, string Status, string? Reference,
    DateTime CreatedAt, string CreatedByName, DateTime? OrderedAt, DateTime? ExpectedAt, DateTime? ReceivedAt,
    int? ReceivingLocationId, string? ReceivingLocationName, decimal Shipping, decimal Fees, string? Notes,
    decimal Subtotal, decimal Total, IReadOnlyList<PurchaseOrderLineDto> Lines, IReadOnlyList<PurchaseReceiptDto> Receipts,
    bool CanWrite);

public sealed record PurchaseOrderCreateRequest(
    int? SiteId, int SupplierId, int? ReceivingLocationId, string? Reference, DateTime? ExpectedAt,
    decimal Shipping, decimal Fees, string? Notes);

public sealed record PurchaseOrderUpdateRequest(
    int SupplierId, int? ReceivingLocationId, string? Reference, DateTime? ExpectedAt, decimal Shipping, decimal Fees, string? Notes);

public sealed record PurchaseOrderLineRequest(int ProductId, int Quantity, decimal UnitCost);
public sealed record PurchaseOrderLineUpdateRequest(int Quantity, decimal UnitCost);

/// <summary>Receive copies of a line (by id, or by scanning the product's UPC). Over the quantity ordered needs
/// <see cref="AllowOver"/>; <see cref="LocationId"/> overrides the order's receiving location.</summary>
public sealed record PurchaseReceiveRequest(int? LineId, string? Upc, int Quantity, int? LocationId, bool AllowOver);

public sealed record PurchaseReceiveResultDto(PurchaseOrderDto Order, PurchaseReceiptDto Receipt)
{
    /// <summary>Copies of this delivery set aside for customers' pre-orders (in booking order).</summary>
    public IReadOnlyList<PreOrderAllocationDto> PreOrders { get; init; } = [];
}

/// <summary>A product's reorder point at a site, with what the site holds now.</summary>
public sealed record ReorderPointDto(
    int SiteId, string SiteName, int? ReorderAt, int? OrderUpTo, int? SupplierId, string? SupplierName, int OnHand, int OnOrder);

public sealed record ReorderPointRequest(int ReorderAt, int OrderUpTo, int? SupplierId);

public sealed record LowStockRowDto(
    int ProductId, string Name, string? SetCode, string Game, string Category, string? ImageUri,
    int SiteId, string SiteName, int OnHand, int OnOrder, int ReorderAt, int OrderUpTo, int Suggested,
    int? SupplierId, string? SupplierName, decimal? LastUnitCost)
{
    /// <summary>Copies promised to open pre-orders (set aside or waiting): taken off on hand for low stock and Reorder.</summary>
    public int PreOrdered { get; init; }
}

/// <summary>A sealed product that can go on a purchase order, with the last price paid for it.</summary>
public sealed record PurchasableProductDto(
    int Id, string Name, string? SetCode, string Game, string Category, string? Upc, string? ImageUri, decimal? LastUnitCost);

/// <summary>Reorder what's low at the site (null = every writable site); <see cref="Picks"/> narrows it to those
/// products at those sites.</summary>
public sealed record ReorderRequest(int? SiteId, IReadOnlyList<ReorderPick>? Picks);

public sealed record ReorderPick(int ProductId, int SiteId);

/// <summary>What Reorder did: the draft orders it made or added to, and products left out for having no supplier.</summary>
public sealed record ReorderResultDto(IReadOnlyList<int> OrderIds, int Lines, IReadOnlyList<string> NoSupplier);

// ── Pre-orders (Sales ▸ Pre-orders) ────────────────────────────────────────────────────────────────────

/// <summary>A pre-order in the list. <see cref="Status"/>: Waiting, PartlyReady, Ready, PickedUp or Cancelled.
/// <see cref="Total"/> is before tax.</summary>
public sealed record PreOrderSummaryDto(
    int Id, int SiteId, string SiteName, int CustomerId, string CustomerName, string? CustomerPhone, string? CustomerEmail,
    DateTime BookedAt, string Status, string Items, int Quantity, int SetAside, decimal Total, decimal Paid,
    DateTime? CustomerToldAt, DateTime? CompletedAt, string? Notes);

/// <summary>Where set-aside copies of a pre-ordered product are kept.</summary>
public sealed record PreOrderPlaceDto(int LotId, int Quantity, string? LocationName, string? Section);

/// <summary>One product on a pre-order: how many, at what price, how many are set aside (and where) and how many
/// still wait for stock, with what's on order for the site (and when it's expected).</summary>
public sealed record PreOrderItemDto(
    int ProductId, string Name, string? SetCode, string? Game, string? Category, string? ImageUri,
    int Quantity, decimal UnitPrice, int SetAside, int Waiting, IReadOnlyList<PreOrderPlaceDto> Places,
    int OnOrder, DateTime? ExpectedAt);

/// <summary>Picking up what's set aside now: its total with tax, what's still due after what was paid, the money
/// that moves on with the rest (<see cref="Partial"/>) or is given back (nothing left waiting).</summary>
public sealed record PreOrderPickUpDto(int Items, decimal Subtotal, decimal Tax, decimal Total, decimal Due,
    decimal MovesOn, decimal GivesBack, bool Partial);

public sealed record PreOrderDto(
    int Id, int SiteId, string SiteName, int CustomerId, string CustomerName, string? CustomerPhone, string? CustomerEmail,
    decimal? CustomerCredit, DateTime BookedAt, string Status, IReadOnlyList<PreOrderItemDto> Items,
    decimal Subtotal, decimal Tax, decimal Total, string TaxLabel, bool PricesIncludeTax, bool TaxExempt,
    decimal Paid, decimal DepositLeft, IReadOnlyList<OrderPaymentDto> Payments, PreOrderPickUpDto? PickUp,
    DateTime? CustomerToldAt, DateTime CreatedAt, DateTime? CompletedAt, string? Notes, bool CanWrite)
{
    /// <summary>The customer's reward points on picking up what's set aside.</summary>
    public RewardPreviewDto? Rewards { get; init; }
}

public sealed record PreOrderItemRequest(int ProductId, int Quantity, decimal? UnitPrice);

/// <summary>A sealed product that can be pre-ordered, with its shelf price (null: none yet).</summary>
public sealed record PreOrderableProductDto(
    int Id, string Name, string? SetCode, string Game, string Category, string? Upc, string? ImageUri, decimal? ShelfPrice);

public sealed record PreOrderCreateRequest
{
    public int? SiteId { get; init; }
    public int CustomerId { get; init; }
    public IReadOnlyList<PreOrderItemRequest> Items { get; init; } = [];
    public string? Notes { get; init; }
}

/// <summary>A product's new quantity (0 takes it off) and price (null keeps it).</summary>
public sealed record PreOrderItemUpdateRequest(int Quantity, decimal? UnitPrice);

public sealed record PreOrderUpdateRequest
{
    /// <summary>null leaves the notes, "" clears them.</summary>
    public string? Notes { get; init; }
    /// <summary>true notes the customer was told it's in, false clears that, null leaves it.</summary>
    public bool? Told { get; init; }
}

/// <summary>Pick up what's set aside: <see cref="ExpectedTotal"/> is the pickup total the cashier was shown (409 when it
/// moved). Overpaid money goes back in <see cref="GiveBackTender"/>.</summary>
public sealed record PreOrderPickUpRequest
{
    public decimal ExpectedTotal { get; init; }
    public IReadOnlyList<CounterPaymentRequest> Payments { get; init; } = [];
    public string GiveBackTender { get; init; } = "Cash";
}

public sealed record PreOrderPickUpResultDto(int OrderId, decimal Total, decimal Paid, decimal Change, decimal GivenBack,
    decimal? CustomerCredit, int? RestOrderId)
{
    public int? PointsEarned { get; init; }
    public int? PointsBalance { get; init; }
    public string? NewLevel { get; init; }
}

/// <summary>Cancel a pre-order, giving back <see cref="Refund"/> of what was paid in <see cref="Tender"/> (the rest is kept).</summary>
public sealed record PreOrderCancelRequest
{
    public decimal Refund { get; init; }
    public string Tender { get; init; } = "Cash";
    public string? Reference { get; init; }
    public string? Reason { get; init; }
}

/// <summary>Copies of a product set aside for one pre-order.</summary>
public sealed record PreOrderAllocationDto(int OrderId, string CustomerName, int ProductId, string ProductName, int Quantity);

/// <summary>Pre-order demand for a product at a site: copies pre-ordered (set aside + waiting), free copies on hand,
/// copies on open purchase orders and when the first is expected, and how many more are needed.</summary>
public sealed record PreOrderProductDto(
    int ProductId, string Name, string? SetCode, string Game, string? ImageUri, int SiteId, string SiteName,
    int PreOrders, int PreOrdered, int SetAside, int Waiting, int FreeOnHand, int OnOrder, DateTime? ExpectedAt, int Short);

// ── Staff controls: registers, PINs, manager approval, audit log ──────────────────────────────────────

/// <summary>This browser's register, when it is one (on <see cref="AuthStatusDto.Register"/>).</summary>
public sealed record RegisterInfoDto(int Id, string Name, int SiteId, int IdleLockMinutes);

/// <summary>Someone the PIN pad offers: a cashier to sign in, or a manager to approve.</summary>
public sealed record PinPersonDto(int Id, string Name);

/// <summary>The lock screen of a register: who can sign in with a PIN here.</summary>
public sealed record RegisterLockDto(RegisterInfoDto Register, IReadOnlyList<PinPersonDto> Cashiers);

public sealed record PinLoginRequest
{
    public int UserId { get; init; }
    public string Pin { get; init; } = "";
}

public sealed record SetPinRequest
{
    public string CurrentPassword { get; init; } = "";
    public string Pin { get; init; } = "";
}

/// <summary>A register as Administration ▸ Counter lists it.</summary>
public sealed record RegisterDeviceDto(int Id, string Name, int SiteId, string? SiteName, DateTime CreatedAt, string? CreatedBy,
    DateTime? LastSeenAt, DateTime? RevokedAt, bool ThisBrowser);

public sealed record RegisterEnrollRequest
{
    public string? Name { get; init; }
    public int? SiteId { get; init; }
}

public sealed record RegisterUpdateRequest
{
    public string? Name { get; init; }
    public int? SiteId { get; init; }
}

public sealed record ApprovalRequest
{
    /// <summary>The permission the action needs (from the 403's <c>approval</c>).</summary>
    public string Permission { get; init; } = "";
    public int UserId { get; init; }
    public string Pin { get; init; } = "";
}

/// <summary>A manager's approval: send <see cref="Token"/> in the <c>X-OmniCard-Approval</c> header with the action.</summary>
public sealed record ApprovalDto(string Token, string ApprovedBy);

/// <summary>One audit log line.</summary>
public sealed record AuditEventDto(long Id, DateTime At, string Kind, int? UserId, string UserName, int? ApprovedByUserId,
    string? ApprovedByName, int? SiteId, string? SiteName, int? OrderId, int? CustomerId, string? CustomerName, decimal? Amount,
    string Summary, string? Reason, string? Details);

public sealed record AuditPageDto(IReadOnlyList<AuditEventDto> Items, int Total, int Page, int PageSize);

// --- Bulk pricing ---

/// <summary>One bulk pricing rule. <see cref="Game"/> is a game id, or null for every game without a rule of its
/// own; <see cref="Finish"/> is <c>NonFoil</c>, <c>Foil</c> or <c>FoilType</c> (with <see cref="FoilType"/>).
/// Cards priced under <see cref="Threshold"/> (or with no price) count <see cref="Price"/> per
/// <see cref="PerCards"/> cards; <see cref="UnitValue"/> is one card's share (read-only).</summary>
public sealed record BulkPricingRuleDto(
    string? Game, string Finish, string? FoilType, decimal Threshold, decimal Price, int PerCards, decimal UnitValue = 0m);

/// <summary>The bulk pricing rules (Settings ▸ Pricing ▸ Bulk pricing).</summary>
public sealed record BulkPricingDto(IReadOnlyList<BulkPricingRuleDto> Rules);

// --- Open product + remove from inventory ---

/// <summary>A lot that can be opened (or have copies removed). <see cref="Free"/> leaves out copies on open orders,
/// pre-orders and kiosk holds and copies listed for sale; only free copies can be opened or removed.</summary>
public sealed record OpenableLotDto(int LotId, int Quantity, int Free, decimal? UnitCost, int? LocationId, string? LocationName,
    string? Section, int SiteId, string? SiteName, int Listed, int Reserved);

/// <summary>One row of what a product holds, per opened copy (<see cref="Kind"/>: <c>Product</c> or <c>Cards</c>).
/// A product row carries the child product's details and market price.</summary>
public sealed record ProductContentsRowDto(string Kind, int? ProductId, string? Name, string? SetCode, string? Category,
    decimal? MarketPrice, int Quantity, string? Game = null);

/// <summary>A product on the Open product page: its lots in readable sites and its saved contents.</summary>
public sealed record OpenProductDto(ProductDto Product, IReadOnlyList<OpenableLotDto> Lots, IReadOnlyList<ProductContentsRowDto> Contents);

/// <summary>One row of what came out (totals, not per opened copy). A <c>Product</c> row names the product and where
/// its new lot goes (<see cref="Lane"/>: a lane of a box split into lanes, null = automatic); a <c>Cards</c> row is
/// loose cards to scan. <see cref="ValueEach"/> is what one item is worth, for a split by value.</summary>
public sealed record OpenProductRowRequest(string Kind, int? ProductId, int Quantity, int? LocationId, string? Lane, decimal? ValueEach);

/// <summary>Open <see cref="Quantity"/> copies of a lot. <see cref="UnitCost"/> is used only when the lot has no cost
/// (0 = free). <see cref="Split"/>: <c>Even</c> (default) or <c>ByValue</c>. <see cref="RememberContents"/> saves the
/// rows, per opened copy, as the product's contents.</summary>
public sealed record OpenProductRequest(int LotId, int Quantity, decimal? UnitCost, string? Split,
    IReadOnlyList<OpenProductRowRequest> Rows, bool RememberContents, string? Note);

/// <summary>One row of what came out of an opening, with the cost of one item.</summary>
public sealed record OpeningOutputDto(string Kind, int? ProductId, string Name, int Quantity, decimal UnitCost, int? LotId,
    string? LocationName, string? Section);

/// <summary>An opening. <see cref="Cards"/>/<see cref="CardUnitCost"/>: loose cards to scan and what one cost.
/// <see cref="CanUndo"/>: still standing and none of its new lots has changed. <see cref="ContentsSaved"/>: the rows were
/// remembered as the product's contents (on the answer to an open).</summary>
public sealed record OpeningDto(int Id, int ProductId, string ProductName, int Quantity, decimal UnitCost, decimal TotalCost,
    string Split, int SiteId, string? SiteName, DateTime OpenedAt, string OpenedByName, string? Note, DateTime? UndoneAt,
    string? UndoneByName, IReadOnlyList<OpeningOutputDto> Outputs, int Cards, decimal? CardUnitCost, bool CanUndo,
    bool ContentsSaved = false);

/// <summary>A lot copies can be removed from: its free copies, cost and market price per copy.</summary>
public sealed record WriteOffTargetDto(int LotId, int ProductId, string Name, string? SetCode, string Category, string Game,
    int Quantity, int Free, decimal? UnitCost, decimal? UnitMarket, int SiteId, string? LocationName);

/// <summary>Remove copies from inventory. <see cref="Reason"/>: <c>Gift</c>, <c>Giveaway</c>, <c>Damaged</c>,
/// <c>Lost</c>, <c>Stolen</c>, <c>PersonalUse</c>, <c>OpenedNotKept</c> or <c>Other</c>. A gift needs a recipient (a
/// customer, or a name such as "Walk-in") and a note saying why; <c>Other</c> needs a note. <see cref="OccurredAt"/> is
/// when it happened (null = now; never in the future).</summary>
public sealed record WriteOffRequest(int LotId, int Quantity, string Reason, int? CustomerId, string? RecipientName, string? Note,
    DateTime? OccurredAt = null);

/// <summary>One lot's copies in a <see cref="WriteOffBatchRequest"/>.</summary>
public sealed record WriteOffLineRequest(int LotId, int Quantity);

/// <summary>Several lots removed for one reason in one go (Record shrinkage on a selection): all or nothing.</summary>
public sealed record WriteOffBatchRequest(IReadOnlyList<WriteOffLineRequest> Lines, string Reason, int? CustomerId, string? RecipientName,
    string? Note, DateTime? OccurredAt = null);

/// <summary>Void a write-off made by mistake: its copies come back and it stops counting. A reason is required.</summary>
public sealed record WriteOffVoidRequest(string? Reason);

/// <summary>Copies removed from inventory, with what they cost and were worth then. <see cref="OccurredAt"/> is when
/// it happened (reports count it then), <see cref="CreatedAt"/> when it was recorded. <see cref="IsShrinkage"/>:
/// theft, loss or damage. <see cref="MissingCost"/>: the copies had no cost (or $0), so the loss shows as $0.
/// A voided one (<see cref="VoidedAt"/>) no longer counts anywhere.</summary>
public sealed record WriteOffDto(int Id, DateTime CreatedAt, string Reason, int ProductId, string ProductName, string Category,
    string Game, int? LotId, int Quantity, decimal? UnitCost, decimal TotalCost, decimal? UnitMarket, decimal TotalMarket,
    int? CustomerId, string? RecipientName, string? Note, int SiteId, string? SiteName, string CreatedByName,
    DateTime OccurredAt = default, string? SetCode = null, string? LocationName = null, bool IsShrinkage = false,
    bool MissingCost = false, DateTime? VoidedAt = null, string? VoidedByName = null, string? VoidReason = null);

/// <summary>Reports ▸ Shrinkage filters. <see cref="Period"/>: <c>day</c>, <c>week</c> (from Monday) or <c>month</c>
/// (default). <see cref="Reason"/>: Stolen/Lost/Damaged (null = all three); <see cref="ItemType"/>: <c>card</c> or
/// <c>sealed</c>; <see cref="Location"/> matches the location's name (case ignored).</summary>
public sealed record ShrinkageReportRequest(DateOnly From, DateOnly To, int? SiteId = null, string? Period = null, string? Reason = null,
    string? Game = null, string? ItemType = null, string? Location = null, bool IncludeVoided = false);

/// <summary>Shrinkage of one reason (or every reason on the totals): copies, what they cost, what they were worth.</summary>
public sealed record ShrinkageTotalDto(string? Reason, int Records, int Units, decimal Cost, decimal Market, int MissingCost);

/// <summary>One period of the trend (<see cref="Period"/> = its first day), split by reason.</summary>
public sealed record ShrinkagePeriodDto(DateOnly Period, decimal Cost, int Units, IReadOnlyList<ShrinkageTotalDto> ByReason);

/// <summary>Shrinkage grouped by game or location, most cost first.</summary>
public sealed record ShrinkageGroupDto(string Key, int Units, decimal Cost);

/// <summary>Reports ▸ Shrinkage: totals (voided entries never count), by reason, the trend per period, the games and
/// locations hit hardest and the ledger (voided entries only when asked for).</summary>
public sealed record ShrinkageReportDto(
    ShrinkageTotalDto Totals, IReadOnlyList<ShrinkageTotalDto> ByReason, IReadOnlyList<ShrinkagePeriodDto> Periods,
    IReadOnlyList<ShrinkageGroupDto> ByGame, IReadOnlyList<ShrinkageGroupDto> ByLocation, IReadOnlyList<WriteOffDto> Rows,
    IReadOnlyList<string> Locations);

// --- Reward program ---

/// <summary>A reward level's badge.</summary>
public sealed record RewardLevelRefDto(int Id, string Name, string? BadgeColor);

/// <summary>A level of the reward program. <see cref="QualificationType"/>: LifetimePoints, RollingPoints, LifetimeSpend
/// or RollingSpend (the rolling ones over <see cref="QualificationDays"/>).</summary>
public sealed record RewardLevelDto(
    int Id, string Name, int SortOrder, string? BadgeColor, string QualificationType, decimal QualificationThreshold,
    int? QualificationDays, decimal PointMultiplier, int LevelUpBonusPoints, int PerOrderBonusPoints, int Customers);

public sealed record RewardLevelSaveRequest
{
    public string? Name { get; init; }
    public string? BadgeColor { get; init; }
    public string QualificationType { get; init; } = "LifetimePoints";
    public decimal QualificationThreshold { get; init; }
    public int? QualificationDays { get; init; }
    public decimal PointMultiplier { get; init; } = 1m;
    public int LevelUpBonusPoints { get; init; }
    public int PerOrderBonusPoints { get; init; }
}

public sealed record RewardLevelReorderRequest(IReadOnlyList<int> Ids);

/// <summary>What a department's sales earn: a point per <see cref="DollarsPerPoint"/> (null = the default rate), or
/// nothing when not <see cref="IsEligible"/>.</summary>
public sealed record RewardDepartmentRuleDto(int DepartmentId, string Name, bool IsActive, decimal? DollarsPerPoint, bool IsEligible);

public sealed record RewardDepartmentRuleRequest(int DepartmentId, decimal? DollarsPerPoint, bool IsEligible);

/// <summary>Settings ▸ Reward program.</summary>
public sealed record RewardProgramDto(
    bool Enabled, decimal DefaultDollarsPerPoint, bool AllowRedemption, decimal PointsPerDollar, int MinimumRedemptionPoints,
    bool AllowNegativeBalance, IReadOnlyList<RewardDepartmentRuleDto> Departments, IReadOnlyList<RewardLevelDto> Levels);

public sealed record RewardProgramSaveRequest
{
    public bool Enabled { get; init; }
    public decimal DefaultDollarsPerPoint { get; init; }
    public bool AllowRedemption { get; init; }
    public decimal PointsPerDollar { get; init; }
    public int MinimumRedemptionPoints { get; init; }
    /// <summary>Whether a refund of points already spent takes the balance below zero (off: they're let go).</summary>
    public bool AllowNegativeBalance { get; init; } = true;
    public IReadOnlyList<RewardDepartmentRuleRequest> Departments { get; init; } = [];
}

/// <summary>Whether the store runs a reward program, for pages that only show it when it does.</summary>
public sealed record RewardStatusDto(bool Enabled, bool AllowRedemption);

/// <summary>A customer's rewards on a sale that isn't paid yet.</summary>
/// <param name="Balance">The customer's points (below 0 after a refund took back points already spent).</param>
/// <param name="CreditValue">What the whole balance is worth.</param>
/// <param name="MaxPoints">The most points this sale can use, never for its tax (0 = none: too few, or redeeming is off).</param>
/// <param name="RedeemPoints">The points on the sale now, and <paramref name="RedeemCredit"/> what they pay.</param>
/// <param name="EstimatedPoints">What the sale earns as it stands, its per-sale bonus included.</param>
public sealed record RewardPreviewDto(
    RewardLevelRefDto? Level, decimal Multiplier, int Balance, decimal CreditValue, decimal PointsPerDollar,
    bool AllowRedemption, int MinimumPoints, int MaxPoints, decimal MaxCredit, int RedeemPoints, decimal RedeemCredit,
    int EstimatedPoints);

/// <summary>Use points on a cart: a number of <see cref="Points"/>, or the points a <see cref="Credit"/> costs. 0 takes
/// them off.</summary>
public sealed record CounterPointsRequest
{
    public int? Points { get; init; }
    public decimal? Credit { get; init; }
}

/// <summary>How far a customer is toward a level, in its points or money.</summary>
public sealed record RewardProgressDto(RewardLevelRefDto Level, string QualificationType, int? QualificationDays, decimal Current, decimal Threshold);

/// <summary>An entry of the points ledger. <see cref="Type"/>: Earned, LevelUpBonus, OrderBonus, Redeemed,
/// RedemptionReversal, EarnedReversal or ManualAdjustment.</summary>
public sealed record RewardTransactionDto(
    int Id, string Type, int Points, int BalanceAfter, string Description, DateTime CreatedAt, string CreatedByName, int? OrderId);

public sealed record CustomerRewardsDto(
    int CustomerId, bool Enabled, bool WalkIn, RewardLevelRefDto? Level, bool LevelLocked, int Balance, decimal CreditValue,
    int LifetimePoints, RewardProgressDto? Next, IReadOnlyList<RewardLevelRefDto> Levels, IReadOnlyList<RewardTransactionDto> Entries);

/// <summary>Add (positive) or take (negative) points by hand, with a reason.</summary>
public sealed record RewardAdjustRequest
{
    public int Points { get; init; }
    public string Reason { get; init; } = "";
}

/// <summary>Put a customer on a level by hand (null = none). <see cref="Locked"/>: sales never change it.</summary>
public sealed record RewardLevelSetRequest
{
    public int? LevelId { get; init; }
    public bool Locked { get; init; }
}
