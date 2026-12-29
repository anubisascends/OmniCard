using OmniCard.Shared.Binder;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;

namespace OmniCard.Shared.Storage;

public interface IStorageContainerService
{
    List<StorageContainer> GetAll();
    StorageContainer GetBulk();

    /// <summary>True if another location in site <paramref name="siteId"/> (null = the default site) already
    /// uses <paramref name="name"/> (trimmed, case-insensitive) for <paramref name="game"/>. A location's name is
    /// unique per name + game + site, and "no game" counts as its own game: an MTG and a Pokémon "Sales Binder"
    /// may sit side by side (and a no-game one too), but not two MTG ones in one site. The system Bulk location
    /// is a no-game location in the default site. Pass <paramref name="excludeId"/> to ignore one location
    /// (e.g. the one being renamed).</summary>
    bool NameExists(string name, CardGame? game, int? siteId, int? excludeId = null);

    /// <summary>Creates a location. <paramref name="game"/> fixes the location to one game (any type but
    /// Bulk; a deck box may be created without one, but callers that require it should validate first).
    /// <paramref name="deckTypeId"/> applies only to a <see cref="ContainerType.DeckBox"/>.
    /// <paramref name="defaultSets"/> are the set codes the location's card searches start on (kept only
    /// with a game). <paramref name="siteId"/> is the <see cref="Sites.Site"/> the location is created in
    /// (null = the default site); callers check the user may write to it. Throws
    /// <see cref="LocationNameTakenException"/> when the name is taken for that game in that site.
    /// <paramref name="locationTypeId"/> is the user-named type (null = the built-in one of <paramref name="type"/>, which
    /// must be its kind).</summary>
    StorageContainer Create(string name, ContainerType type, int slotsPerPage = 9,
        CardGame? game = null, int? deckTypeId = null, int? siteId = null,
        IEnumerable<string>? defaultSets = null, int? locationTypeId = null);
    /// <summary>Renames a location. Throws <see cref="LocationNameTakenException"/> when another location of
    /// the same game in the same site already uses the name.</summary>
    void Rename(int id, string newName);

    /// <summary>Moves a location (and therefore every card in it) to another <see cref="Sites.Site"/>.
    /// Throws <see cref="InvalidOperationException"/> for the system Bulk location (it always stays in
    /// the default site) or an unknown location/site, and <see cref="LocationNameTakenException"/> when the
    /// target site already has a location of that name and game.</summary>
    void SetSite(int containerId, int siteId);

    /// <summary>Assigns (or reassigns) a deck box's game system and deck type. Throws
    /// <see cref="InvalidOperationException"/> if the container isn't a deck box, or if the box
    /// already holds cards from a different game (which would violate the single-game invariant);
    /// <see cref="LocationNameTakenException"/> when the new game already has a location of that name in the site.</summary>
    void SetDeckBox(int containerId, CardGame game, int? deckTypeId);

    /// <summary>Sets a location's game (null = any game) and default sets (the set codes its card searches
    /// start on; dropped when there's no game). Throws <see cref="InvalidOperationException"/> for the
    /// system Bulk location, for clearing a deck box's game, or when the location already holds cards
    /// from a game other than <paramref name="game"/>; <see cref="LocationNameTakenException"/> when that game
    /// already has a location of this name in the site. Changing a deck box's game clears its deck type.
    /// Cards outside the default sets are left where they are — the sets are only a search default.</summary>
    void SetCardFilter(int containerId, CardGame? game, IEnumerable<string>? defaultSets);

    /// <summary>Deck boxes that have no game assigned yet (legacy, pre-feature), each with the game
    /// inferred from the cards currently inside it when unambiguous. Backs the "assign game" prompt.</summary>
    List<DeckBoxNeedsGame> GetDeckBoxesMissingGame();
    void Delete(int id, bool moveCardsToBulk = true);
    int GetCardCount(int containerId);
    void SetCoverCard(int containerId, int? cardId);
    List<CollectionCard> GetCardsInContainer(int containerId);
    void SetExcludeFromDeckCheck(int containerId, bool exclude);

    /// <summary>Marks a location as "always available": grouped with the system Bulk location in the
    /// collection overview and never hidden by the active game filter. No-op semantics for the
    /// system Bulk location, which is always available regardless.</summary>
    void SetAlwaysAvailable(int containerId, bool alwaysAvailable);

    BinderLayout GetBinderLayout(int containerId);

    /// <summary>Appends a new physical sheet (leaf) to the end of the binder.
    /// <paramref name="doubleSided"/> true (the default in the UI) adds a front and a back — two
    /// logical pages; false adds a single-sided sheet — one logical page — for a single-pocket
    /// page or when the back isn't wanted.</summary>
    void AddBinderSheet(int containerId, bool doubleSided);

    /// <summary>Describes the physical sheet that owns the given 1-based logical page — its page
    /// range, side count, position, and how many cards it currently holds. For remove/insert/move
    /// confirmations and pickers.</summary>
    BinderSheetInfo GetSheetForPage(int containerId, int page);

    /// <summary>All physical sheets of the binder in reading order, each with its page range, side
    /// count, and card count — for the insert/move position pickers.</summary>
    List<BinderSheetInfo> GetSheets(int containerId);

    /// <summary>Inserts a new empty sheet at <paramref name="insertIndex"/> (0 = before the first
    /// sheet, sheet-count = at the end). <paramref name="doubleSided"/> adds a front and back (two
    /// pages) or a single page. Every page at or after the insertion point shifts up.</summary>
    void InsertBinderSheet(int containerId, int insertIndex, bool doubleSided);

    /// <summary>Moves the sheet that owns <paramref name="fromPage"/> to <paramref name="toIndex"/>
    /// — an insertion index into the list of the other sheets (0 = before the first, sheet-count − 1
    /// = at the end). Every card on a page whose number changes is renumbered (slots preserved);
    /// nothing is unplaced. Mirrors pulling a page out of a binder and slotting it in elsewhere.</summary>
    void MoveBinderSheet(int containerId, int fromPage, int toIndex);

    /// <summary>Removes the physical sheet that owns the given 1-based logical page (both sides of a
    /// double-sided sheet). Cards on the removed sheet are returned to the binder's Unplaced pool;
    /// every trailing page shifts down to close the gap. Throws if the page isn't in the binder or
    /// it's the binder's only sheet.</summary>
    void RemoveBinderSheet(int containerId, int page);

    /// <summary>Shifts the placed cards on <paramref name="page"/> — and, per <paramref name="scope"/>,
    /// the pages before or after it — by <paramref name="deltaPages"/> logical pages: negative toward
    /// the front (left / lower page numbers), positive toward the back (right / higher page numbers).
    /// Each moved card keeps its slot; the affected pages move as a rigid block, so they never collide
    /// with each other. Used to fix an off-by-a-page data-entry mistake from a chosen page onward (or
    /// up to it). Throws <see cref="InvalidOperationException"/> if any moved card would fall off the
    /// binder (before page 1 or past the last page), or would land on a page/slot already holding a
    /// card that is <em>not</em> being moved (a collision); in either case nothing is changed and the
    /// caller must add pages, choose a different scope/direction, or clear the target first. No-op when
    /// <paramref name="deltaPages"/> is 0.</summary>
    void ShiftPage(int containerId, int page, int deltaPages, BinderShiftScope scope);

    void SetSlotsPerPage(int containerId, int slotsPerPage);
    void SetColumns(int containerId, int columns);
    List<CollectionCard> GetPlacedCardsOnPage(int containerId, int page);
    void AssignCardToSlot(int lotId, int containerId, int page, int slot);

    /// <summary>Clears a card's page/slot placement, returning it to the binder's Unplaced Cards
    /// pool without moving it out of the container.</summary>
    void UnassignFromPage(int lotId);
}
