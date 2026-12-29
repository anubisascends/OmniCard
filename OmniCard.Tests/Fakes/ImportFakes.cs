using System.Collections.ObjectModel;
using OmniCard.Shared.Binder;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Lists;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Sets;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;

namespace OmniCard.Tests.Fakes;

/// <summary>ICardGameService whose lookup methods are set per-test via delegates.</summary>
public sealed class ConfigurableGameService : ICardGameService
{
    public Func<string, int, List<CardMatch>> OnSearchCards = (_, _) => [];
    public Func<string, List<CardMatch>> OnGetPrintings = _ => [];
    public Func<IEnumerable<string>, bool, Dictionary<string, decimal>> OnGetCurrentPrices = (_, _) => new();
    public Func<string, object?> OnFindCardById = _ => null;
    public IReadOnlyList<SetInfo> Sets = [];

    public CardGame Game => CardGame.Mtg;
    public List<CardMatch> SearchCards(string query, int maxResults = 20) => OnSearchCards(query, maxResults);
    public List<CardMatch> GetPrintings(string cardName) => OnGetPrintings(cardName);
    public Dictionary<string, decimal> GetCurrentPrices(IEnumerable<string> gameCardIds, bool isFoil) => OnGetCurrentPrices(gameCardIds, isFoil);

    // Unused members
    public MatchDiagnostics? LastMatchDiagnostics => null;
    public Task DownloadBulkDataAsync(IProgress<string>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
    public Task UpdatePricesAsync(IProgress<PriceUpdateProgress>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
    public Task ComputeImageHashesAsync(bool forceAll = false, IProgress<string>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
    public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null, IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null) => null;
    public decimal? GetCurrentPrice(string gameCardId, bool isFoil) => null;
    public void RecordCorrection(ulong scanHash, string correctCardId, ulong? artScanHash = null) { }
    public IReadOnlyList<SetInfo> GetAvailableSets() => Sets;
    public Task<List<SetCompletionSummary>> GetSetCompletionAsync(IEnumerable<CollectionCard> ownedCards, IProgress<string>? progress = null) => Task.FromResult(new List<SetCompletionSummary>());
    public List<MissingCard> GetMissingCards(string setCode, IEnumerable<string> ownedCollectorNumbers) => [];
    public List<SetCatalogCard> GetSetCards(string setCode) => [];
    public object? FindCardById(string gameCardId) => OnFindCardById(gameCardId);
}

/// <summary>ICardService that exposes a single active game service and records AddCardToCollection calls.</summary>
public sealed class RecordingCardService(ICardGameService active) : ICardService
{
    public sealed record AddCall(CardMatch Match, CardGame Game, string Condition, bool IsFoil, string? FoilType, decimal? PurchasePrice, int Quantity, StorageContainer? Container);
    public List<AddCall> Added { get; } = [];

    public sealed record MoveQtyCall(int LotId, int Quantity, int ContainerId, string? Section);
    public List<MoveQtyCall> MovedQuantities { get; } = [];
    private int _nextMovedLotId = 10_000;

    public ICardGameService ActiveGameService => active;
    public ICardGameService GetGameService(CardGame game) => active;
    public void AddMissingCardToSlot(CardMatch match, CardGame game, string condition, bool isFoil, string? foilType, decimal? purchasePrice, int containerId, int page, int slot) { }
    public void AddCardToCollection(CardMatch match, CardGame game, string condition, bool isFoil, string? foilType, decimal? purchasePrice, int quantity, StorageContainer? container, int? page, int? slot, string? section)
        => Added.Add(new AddCall(match, game, condition, isFoil, foilType, purchasePrice, quantity, container));

    // Unused members
    public ObservableCollection<ScannedCard> ScannedCards { get; } = [];
    public CardGame SelectedGame { get; set; }
    public HashSet<string>? SelectedSetFilter { get; set; }
    public bool DefaultIsFoil { get; set; }
    public string? DefaultFoilType { get; set; }
    public decimal? DefaultPurchasePrice { get; set; }
    public IReadOnlyList<CardGame> AvailableGames => [];
    public Action<HashStageResult>? OnHashStage { get; set; }
    public ulong LastComputedHash => 0;
    public IOcrMatchingService OcrService => null!;
    public void AddFromStream(Stream stream) => throw new NotImplementedException();
    public void ReprocessScans() => throw new NotImplementedException();
    public void CommitScans(IEnumerable<ScannedCard> scannedCards) => throw new NotImplementedException();
    public void CommitScans(IEnumerable<ScannedCard> scannedCards, StorageContainer? activeContainer, int? page, int? slot, string? section, IProgress<string>? progress = null) => throw new NotImplementedException();
    public void SearchCollection(string query, CardGame? gameFilter, ObservableCollection<CollectionCard> results) => throw new NotImplementedException();
    public void SearchCollection(string query, CardGame? gameFilter, int? containerFilter, ObservableCollection<CollectionCard> results) => throw new NotImplementedException();
    public void SearchCollection(string query, CardGame? gameFilter, int? containerFilter, SortPreset? sortPreset, FilterPreset? filterPreset, ObservableCollection<CollectionCard> results) => throw new NotImplementedException();
    public void SearchCollection(string query, CardGame? gameFilter, int? containerFilter, SortPreset? sortPreset, FilterPreset? filterPreset, bool stacked, ObservableCollection<CollectionCard> results) => throw new NotImplementedException();
    public void SearchCollection(string query, CardGame? gameFilter, int? containerFilter, SortPreset? sortPreset, FilterPreset? filterPreset, bool stacked, int skip, int take, ObservableCollection<CollectionCard> results) => throw new NotImplementedException();
    public int GetSearchCount(string query, CardGame? gameFilter, int? containerFilter, FilterPreset? filterPreset, bool stacked) => throw new NotImplementedException();
    public HashSet<int> GetMatchingContainerIds(string query, CardGame? gameFilter = null) => throw new NotImplementedException();
    public List<CollectionCard> GetUnplacedBinderCards(int containerId, FilterPreset? filterPreset) => throw new NotImplementedException();
    public void MoveCardsToContainer(IEnumerable<int> cardIds, int containerId, string? section = null) => throw new NotImplementedException();
    public int MoveQuantityToContainer(int lotId, int quantity, int containerId, string? section = null)
    {
        MovedQuantities.Add(new MoveQtyCall(lotId, quantity, containerId, section));
        return _nextMovedLotId++;
    }
    public void BulkUpdateField(IEnumerable<int> cardIds, Action<CollectionCard> update) => throw new NotImplementedException();
    public List<CollectionCard> GetCollectionCards(IEnumerable<int> cardIds) => throw new NotImplementedException();
    public void UpdateCollectionCard(CollectionCard card) => throw new NotImplementedException();
    public void DeleteCollectionCard(int id) => throw new NotImplementedException();
    public void SetCardMissing(int lotId) => throw new NotImplementedException();
    public Task<List<SetCompletionSummary>> CalculateSetCompletionAsync(CardGame game, IProgress<string>? progress = null) => throw new NotImplementedException();
    public Task<List<SetCompletionSummary>> CalculateSetCompletionAsync(CardGame? game, IProgress<string>? progress = null) => throw new NotImplementedException();
    public IReadOnlyDictionary<string, decimal> GetCurrentPrices(CardGame game, IEnumerable<string> gameCardIds, bool foil) => throw new NotImplementedException();
    public List<string> GetDistinctFieldValues(string field, CardGame game) => throw new NotImplementedException();
    public List<MissingCard> GetMissingCardsForSet(CardGame game, string setCode) => throw new NotImplementedException();
    public void RemoveTempFile(ScannedCard card) => throw new NotImplementedException();
    public void ClearTempFiles() => throw new NotImplementedException();
    public void StartNewDiagnosticSession() => throw new NotImplementedException();
    public (int FlagResolutions, int MismatchLogs, int DiagnosticEvents) ClearDiagnosticLogs() => throw new NotImplementedException();
    public (int Deleted, int Errors) DeleteOrphanedScans(IProgress<string>? progress = null) => throw new NotImplementedException();
    public int ImportCollectionCards(IEnumerable<CollectionCard> cards, bool skipDuplicates) => throw new NotImplementedException();
    public ulong ComputeHashFromStream(Stream stream) => throw new NotImplementedException();
    public ulong ComputeEdgeHashFromStream(Stream stream) => throw new NotImplementedException();
    public (CardMatch? Match, CardGame Game) FindBestMatch(ulong hash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null, IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, ulong? scanEdgeHash = null) => throw new NotImplementedException();
    public bool IsFirstCopy(CardGame game, string gameCardId, bool isFoil) => throw new NotImplementedException();
    public void AnnotateScan(ScannedCard scan) => throw new NotImplementedException();
}

/// <summary>ITagService that records AddTagToLots calls (one entry per lot).</summary>
public sealed class RecordingTagService : ITagService
{
    public sealed record TagCall(int LotId, string TagName);
    public List<TagCall> Added { get; } = [];

    public void AddTagToLots(IEnumerable<int> lotIds, string tagName)
    {
        foreach (var id in lotIds) Added.Add(new TagCall(id, tagName));
    }

    // Unused members
    public List<TagSummary> GetAllTags() => [];
    public List<string> GetTagsForLot(int lotId) => [];
    public Dictionary<int, List<string>> GetTagsByLots(IEnumerable<int> lotIds) => [];
    public void SetTagsForLot(int lotId, IEnumerable<string> tagNames) => throw new NotImplementedException();
    public void RemoveTagFromLots(IEnumerable<int> lotIds, string tagName) => throw new NotImplementedException();
    public void RenameTag(int tagId, string newName) => throw new NotImplementedException();
    public void DeleteTag(int tagId) => throw new NotImplementedException();
    public void MergeTags(int sourceTagId, int targetTagId) => throw new NotImplementedException();
}

/// <summary>IListService that records AddPrinting/CreateList calls.</summary>
public sealed class RecordingListService : IListService
{
    public sealed record AddPrintingCall(int ListId, CardMatch Printing, bool IsFoil, string? FoilType, int Quantity, ListItemSource Source, int? SourceLotId);
    public List<AddPrintingCall> Printings { get; } = [];
    public List<CardList> Lists { get; } = [];
    private int _nextId = 500;

    public IReadOnlyList<CardList> GetLists(CardGame game) => Lists.Where(l => l.Game == game).ToList();
    public CardList CreateList(string name, CardGame game)
    {
        var l = new CardList { Id = _nextId++, Name = name, Game = game };
        Lists.Add(l);
        return l;
    }
    public CardListItem AddPrinting(int listId, CardMatch printing, bool isFoil, string? foilType, int quantity, ListItemSource source, int? sourceLotId = null)
    {
        Printings.Add(new AddPrintingCall(listId, printing, isFoil, foilType, quantity, source, sourceLotId));
        return new CardListItem { CardListId = listId, GameCardId = printing.GameSpecificId, Quantity = quantity, Source = source, IsFoil = isFoil, FoilType = foilType, SourceLotId = sourceLotId };
    }

    // Unused members
    public CardListItem AddOwnedLot(int listId, int lotId, int quantity) => throw new NotImplementedException();
    public void RenameList(int listId, string name) => throw new NotImplementedException();
    public void DeleteList(int listId) => throw new NotImplementedException();
    public IReadOnlyList<CardListItem> GetItems(int listId) => throw new NotImplementedException();
    public void RemoveItem(int itemId) => throw new NotImplementedException();
    public void SetQuantity(int itemId, int quantity) => throw new NotImplementedException();
    public bool ConsumeItems(int listId, IReadOnlyList<ListItemConsumption> consumed) => throw new NotImplementedException();
    public void SetLanguage(int listId, string? language) => throw new NotImplementedException();
    public void SetSourceUrl(int listId, string? url) => throw new NotImplementedException();
    public ListUpdatePreview PreviewUpdate(int listId, string deckName, IEnumerable<DecklistEntry> entries) => throw new NotImplementedException();
    public void ApplyUpdate(int listId, IReadOnlyList<ListUpdateRow> approved) => throw new NotImplementedException();
    public void ApplySubstitutions(int listId, IReadOnlyList<ListSubstitution> substitutions) => throw new NotImplementedException();
    public AddCardsResult AddCardsByName(int listId, IEnumerable<DecklistEntry> entries, ListItemSource source = ListItemSource.Paste) => throw new NotImplementedException();
    public void RefreshPrices(int listId) => throw new NotImplementedException();
    public List<DecklistEntry> ToDecklistEntries(int listId) => throw new NotImplementedException();
    public CommitToLocationResult CommitToLocation(int listId, StorageContainer container, string condition) => throw new NotImplementedException();
}

/// <summary>IStorageContainerService that records Create and serves a seeded list.</summary>
public sealed class RecordingContainerService : IStorageContainerService
{
    public List<StorageContainer> Containers { get; } = [];
    public StorageContainer Bulk { get; set; } = new() { Id = 1, Name = "Bulk", IsSystem = true };
    public List<(string Name, ContainerType Type)> Created { get; } = [];
    private int _nextId = 900;

    public List<StorageContainer> GetAll() => Containers;
    public StorageContainer GetBulk() => Bulk;
    public bool NameExists(string name, CardGame? game, int? siteId, int? excludeId = null) =>
        Containers.Any(c => (excludeId == null || c.Id != excludeId) && c.Game == game
            && c.SiteId == (siteId ?? OmniCard.Shared.Sites.Site.DefaultSiteId)
            && string.Equals(c.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
    public StorageContainer Create(string name, ContainerType type, int slotsPerPage = 9,
        CardGame? game = null, int? deckTypeId = null, int? siteId = null, IEnumerable<string>? defaultSets = null, int? locationTypeId = null)
    {
        Created.Add((name, type));
        var c = new StorageContainer
        {
            Id = _nextId++, Name = name, ContainerType = type, SlotsPerPage = slotsPerPage,
            Game = type == ContainerType.DeckBox ? game : null,
            DeckTypeId = type == ContainerType.DeckBox ? deckTypeId : null,
        };
        Containers.Add(c);
        return c;
    }

    // Unused members
    public void SetDeckBox(int containerId, CardGame game, int? deckTypeId) => throw new NotImplementedException();
    public void SetCardFilter(int containerId, CardGame? game, IEnumerable<string>? defaultSets) => throw new NotImplementedException();
    public List<DeckBoxNeedsGame> GetDeckBoxesMissingGame() => throw new NotImplementedException();
    public void Rename(int id, string newName) => throw new NotImplementedException();
    public void SetSite(int containerId, int siteId) => throw new NotImplementedException();
    public void Delete(int id, bool moveCardsToBulk = true) => throw new NotImplementedException();
    public int GetCardCount(int containerId) => throw new NotImplementedException();
    public void SetCoverCard(int containerId, int? cardId) => throw new NotImplementedException();
    public List<CollectionCard> GetCardsInContainer(int containerId) => throw new NotImplementedException();
    public void SetExcludeFromDeckCheck(int containerId, bool exclude) => throw new NotImplementedException();
    public void SetAlwaysAvailable(int containerId, bool alwaysAvailable) => throw new NotImplementedException();
    public BinderLayout GetBinderLayout(int containerId) => throw new NotImplementedException();
    public void AddBinderSheet(int containerId, bool doubleSided) => throw new NotImplementedException();
    public BinderSheetInfo GetSheetForPage(int containerId, int page) => throw new NotImplementedException();
    public List<BinderSheetInfo> GetSheets(int containerId) => throw new NotImplementedException();
    public void InsertBinderSheet(int containerId, int insertIndex, bool doubleSided) => throw new NotImplementedException();
    public void MoveBinderSheet(int containerId, int fromPage, int toIndex) => throw new NotImplementedException();
    public void ShiftPage(int containerId, int page, int deltaPages, BinderShiftScope scope) => throw new NotImplementedException();
    public void RemoveBinderSheet(int containerId, int page) => throw new NotImplementedException();
    public void SetSlotsPerPage(int containerId, int slotsPerPage) => throw new NotImplementedException();
    public void SetColumns(int containerId, int columns) => throw new NotImplementedException();
    public List<CollectionCard> GetPlacedCardsOnPage(int containerId, int page) => throw new NotImplementedException();
    public void UnassignFromPage(int lotId) => throw new NotImplementedException();
    public void AssignCardToSlot(int lotId, int containerId, int page, int slot) => throw new NotImplementedException();
}

/// <summary>IDecklistService that returns canned printing entries.</summary>
public sealed class FakeDecklistParseService : IDecklistService
{
    public List<DecklistEntry> Printings { get; set; } = [];
    public List<DecklistEntry> ParseDecklistPrintings(string text) => Printings;

    public Func<string, (string DeckName, List<DecklistEntry> Entries)?> OnFetch = _ => null;
    public Task<(string DeckName, List<DecklistEntry> Entries)?> FetchDecklistAsync(string url) => Task.FromResult(OnFetch(url));

    public (string DeckName, List<DecklistEntry> Entries) ParseDecklistText(string text) => throw new NotImplementedException();
    public DecklistCheckResult CheckAgainstCollection(string deckName, string deckSource, List<DecklistEntry> entries, CardGame game, IReadOnlyCollection<int>? siteIds = null) => throw new NotImplementedException();
}

