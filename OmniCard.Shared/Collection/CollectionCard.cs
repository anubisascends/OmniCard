using System.ComponentModel;
using System.ComponentModel.DataAnnotations.Schema;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;

namespace OmniCard.Shared.Collection;

public class CollectionCard : INotifyPropertyChanged, ISlabbed
{
    public int Id { get; set; }
    public CardGame Game { get; set; }
    public string GameCardId { get; set; } = "";
    public string Name { get; set; } = "";
    public string SetName { get; set; } = "";
    public string SetCode { get; set; } = "";
    public string Number { get; set; } = "";
    public string Rarity { get; set; } = "";
    public string? ImageUri { get; set; }
    public string? ScanImagePath { get; set; }
    public string Condition { get; set; } = "NM";
    /// <summary>Printed language of this physical copy (<see cref="OmniCard.Shared.Games.CardLanguages"/> code).
    /// Mirrors <see cref="InventoryLot.Language"/>, with null (English) surfaced as "en".</summary>
    public string Language { get; set; } = "en";
    public bool IsFoil { get; set; }
    /// <summary>Foil finish sub-type (e.g. "Etched", "Reverse Holofoil"). Null for non-foil.
    /// Mirrors <see cref="Product.FoilType"/>. See <see cref="FoilTypes"/>.</summary>
    public string? FoilType { get; set; }
    public decimal? PurchasePrice { get; set; }
    /// <summary>Free-text user note on this physical copy. Mirrors <see cref="InventoryLot.Note"/>.</summary>
    public string? Note { get; set; }
    public DateTime DateAdded { get; set; } = DateTime.UtcNow;

    public int? ContainerId { get; set; }
    public StorageContainer? Container { get; set; }

    /// <summary>Name of the copy's site (its location's; no location = the default site). Not projected
    /// by the collection query: filled on demand by <c>CollectionQueryBuilder.PopulateSiteNames</c>.</summary>
    public string? SiteName { get; set; }
    public int? Page { get; set; }
    public int? Slot { get; set; }
    public string? Section { get; set; }
    public string? Color { get; set; }
    public string? CardType { get; set; }

    /// <summary>Full catalog type line (e.g. "Legendary Creature — Human Wizard"), hydrated on
    /// demand for deck-box grouping. Not persisted on the lot/product — looked up from the game
    /// catalog. Null until hydrated (or for games without a type line).</summary>
    [NotMapped]
    public string? TypeLine { get; set; }

    /// <summary>Converted mana value / total mana cost, hydrated on demand for deck-box grouping.
    /// Not persisted — looked up from the game catalog. Null until hydrated (or non-MTG cards).</summary>
    [NotMapped]
    public double? ManaValue { get; set; }

    /// <summary>Filled only when <c>is:buylist</c> is evaluated in memory; SQL filters use a subquery.</summary>
    [NotMapped]
    public bool OnBuyList { get; set; }

    public bool IsMissing { get; set; }
    public FlagReason? FlagReason { get; set; }
    public EbayListing? EbayListing { get; set; }
    public bool IsTraded { get; set; }
    public string? TradeNote { get; set; }

    // Grading details, mirroring InventoryLot's (null GradingCompany = a raw card).
    public GradingCompany? GradingCompany { get; set; }
    public string? CertNumber { get; set; }
    public string? Grade { get; set; }
    public double? GradeValue { get; set; }
    public string? GradeDescription { get; set; }
    public string? AutographGrade { get; set; }
    public int? SlabSpecId { get; set; }
    public int? TotalPopulation { get; set; }
    public int? PopulationHigher { get; set; }
    public DateTime? SlabVerifiedAt { get; set; }
    /// <summary>The verified certificate, only carried in with a new slab (lists don't load it).</summary>
    [NotMapped]
    public string? SlabMetadataJson { get; set; }

    /// <summary>User-defined tags on this physical copy. Populated in a separate pass after the
    /// base query, same as <see cref="ListingStatus"/> — there's no scalar tags column to
    /// project directly. Reassigning (not mutating in place) notifies bound tile badges.</summary>
    public List<string> Tags
    {
        get => _tags;
        set
        {
            _tags = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tags)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasTags)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TagsDisplay)));
        }
    }
    private List<string> _tags = [];

    [NotMapped]
    public bool HasTags => Tags.Count > 0;

    [NotMapped]
    public string TagsDisplay => string.Join(", ", Tags);

    /// <summary>Cached market price for display and sorting. Not persisted.</summary>
    [NotMapped]
    public decimal MarketPrice
    {
        get => _marketPrice;
        set
        {
            if (_marketPrice == value) return;
            _marketPrice = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MarketPrice)));
        }
    }
    private decimal _marketPrice;

    /// <summary>Whether this copy counts as bulk at its <see cref="MarketPrice"/> (see
    /// <see cref="Pricing.BulkRules"/>); set with the price. Not persisted.</summary>
    [NotMapped]
    public bool IsBulk { get; set; }

    /// <summary>What one copy counts for in value totals: the bulk rate when <see cref="IsBulk"/>, else
    /// <see cref="MarketPrice"/>. Not persisted.</summary>
    [NotMapped]
    public decimal ValueUnit => IsBulk ? BulkUnitValue : MarketPrice;

    /// <summary>The bulk rate of one copy when <see cref="IsBulk"/>. Not persisted.</summary>
    [NotMapped]
    public decimal BulkUnitValue { get; set; }

    /// <summary>Marks the copy bulk or not by <paramref name="rules"/> at its current <see cref="MarketPrice"/>.
    /// Singles only; traded copies and slabs are never bulk.</summary>
    public void ApplyBulk(Pricing.BulkRules rules)
    {
        var value = IsTraded ? default : rules.Evaluate(Game, IsFoil, FoilType, MarketPrice, this.IsSlab());
        IsBulk = value.IsBulk;
        BulkUnitValue = value.IsBulk ? value.UnitValue : 0m;
    }

    /// <summary>Display-only quantity when stacking identical cards. Not persisted.</summary>
    [NotMapped]
    public int Quantity { get; set; } = 1;

    /// <summary>Active listing status for this lot (Listed/Picked), or null if not on the market. Not persisted.</summary>
    [NotMapped]
    public ListingStatus? ListingStatus { get; set; }

    /// <summary>How the lot's CardNexus listing is doing (<c>CardNexusListingStatus</c>), or null. Not persisted.</summary>
    [NotMapped]
    public string? CardNexusStatus { get; set; }

    /// <summary>Copies held for customers (customer buy list holds), and whom for. Not persisted.</summary>
    [NotMapped]
    public int HeldCopies { get; set; }

    [NotMapped]
    public string? HeldFor { get; set; }

    /// <summary>All card IDs in this stack (including this card). Only populated when stacked.</summary>
    [NotMapped]
    public List<int>? StackedIds { get; set; }

    /// <summary>Transient UI selection state for the deck-box stacks view (the flat ListBox uses its
    /// own ListBoxItem.IsSelected instead). Not persisted. Reactive so the tile border updates.</summary>
    [NotMapped]
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }
    private bool _isSelected;

    public event PropertyChangedEventHandler? PropertyChanged;
}
