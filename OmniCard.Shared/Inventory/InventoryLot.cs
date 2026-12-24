using OmniCard.Shared.Scanning;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Trades;
namespace OmniCard.Shared.Inventory;

public class InventoryLot : ISlabbed
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Quantity { get; set; } = 1;
    public decimal? UnitCost { get; set; }
    public DateTime AcquisitionDate { get; set; } = DateTime.UtcNow;
    public string? Source { get; set; }
    public int? LocationId { get; set; }   // existing StorageContainer.Id
    // Single copy attributes (unused in Phase 1; filled by Phase 2 migration).
    public string? Condition { get; set; }
    /// <summary>Free-text user note on this physical copy (e.g. "signed", "creased corner").</summary>
    public string? Note { get; set; }
    /// <summary>The printed language of this physical copy as a <see cref="OmniCard.Shared.Games.CardLanguages"/>
    /// code (e.g. "ja"). Null means English — the implied default, so pre-existing lots need no backfill.
    /// A per-copy attribute (like <see cref="Condition"/>): a Japanese copy can be owned even when the
    /// game's catalog has no Japanese row, in which case it rides on the English printing.</summary>
    public string? Language { get; set; }
    public string? ScanImagePath { get; set; }
    public int? Page { get; set; }
    public int? Slot { get; set; }
    public string? Section { get; set; }

    /// <summary>Where this copy was before it went into a deck box — the location id, and the pocket
    /// (<see cref="OriginPage"/>/<see cref="OriginSlot"/>) and <see cref="OriginSection"/> it held there. Set
    /// when the copy moves from any non-deck location into a deck box, carried along when it moves from one
    /// deck box to another, and cleared when it leaves the deck boxes. Read when a deck is deconstructed (or
    /// a card is returned) so the copy can go back where it came from (see <c>DeckOrigin</c>). Null = no
    /// known origin (added straight into the deck, or there before origins were tracked). No FK: the
    /// location may since have been deleted, which the return handles.</summary>
    public int? OriginLocationId { get; set; }
    public int? OriginPage { get; set; }
    public int? OriginSlot { get; set; }
    public string? OriginSection { get; set; }

    // Added in the Phase 2a unified-store migration (Task 2) to carry over
    // CollectionCard.IsMissing/FlagReason faithfully.
    public bool IsMissing { get; set; }
    public FlagReason? FlagReason { get; set; }

    // Set by TradeImportService when a web-app trade record for this lot is applied.
    public bool IsTraded { get; set; }
    public string? TradeNote { get; set; }
    public string? TradePhotoPath { get; set; }

    /// <summary>Legacy: set when this lot was added as the replacement for a linked scan under the
    /// old single-card model. Superseded by <see cref="FulfilledTradeSessionId"/>; retained for
    /// reading data written before multi-card trade sessions.</summary>
    public int? FulfilledTradeId { get; set; }

    /// <summary>Set when this lot was added as the replacement for a linked scan at commit time
    /// (see CardService.CommitScans) — the <see cref="TradeSession"/> this card came in for.</summary>
    public int? FulfilledTradeSessionId { get; set; }

    // Grading details (null GradingCompany = a raw card). A slab's lot always has Quantity 1 and is never merged.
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
    /// <summary>The verified certificate (a <see cref="SlabVerificationResult"/>) as JSON; null when typed by hand.</summary>
    public string? SlabMetadataJson { get; set; }

    /// <summary>The slab's details, or null for a raw card. Setting null makes it a raw card.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public SlabInfo? Slab
    {
        get
        {
            if (GradingCompany is null) return null;
            var info = new SlabInfo { MetadataJson = SlabMetadataJson };
            info.CopySlabFrom(this);
            return info;
        }
        set
        {
            this.CopySlabFrom(value ?? new SlabInfo());
            SlabMetadataJson = value?.MetadataJson;
        }
    }
}
