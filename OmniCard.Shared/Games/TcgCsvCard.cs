using OmniCard.Shared.Cards;
namespace OmniCard.Shared.Games;

// Shared persistence entity for all TCGCSV-backed games (Pokémon, Yu-Gi-Oh!, Final Fantasy TCG, Cyberpunk TCG, Lorcana, Star Wars: Unlimited, Union Arena, Flesh and Blood, Gundam Card Game, Sorcery: Contested Realm, Digimon Card Game, Dragon Ball Super CCG).
// One row per printing (per TCGplayer productId). Populated by TcgCsvGameService subclasses.
public class TcgCsvCard
{
    // TCGplayer productId — unique per printing. Primary key. Exposed as GameCardId (ToString()).
    public int ProductId { get; set; }

    public CardGame Game { get; set; }

    /// <summary>Card language (CardLanguages code) of the TCGCSV category this row came from — "en"
    /// for a game's main category, "ja" for e.g. Pokémon Japan (category 85).</summary>
    public string Lang { get; set; } = "en";

    public string Name { get; set; } = "";
    public string? CleanName { get; set; }

    public int GroupId { get; set; }              // TCGCSV group (set) id, used for API fetches
    public string SetCode { get; set; } = "";      // the code in use: UpstreamSetCode unless corrected (SetCodeResolver)
    /// <summary>The set code as the source gives it — the group abbreviation, or GroupId when blank (with
    /// any language prefix). Differs from <see cref="SetCode"/> only while a set-code override or an
    /// automatic fix corrects it. Null on rows stored before corrections existed (= SetCode).</summary>
    public string? UpstreamSetCode { get; set; }
    public string SetName { get; set; } = "";

    public string CollectorNumber { get; set; } = ""; // extendedData "Number" (e.g. "123/198", "1-001H")
    public string Rarity { get; set; } = "";
    public string CardType { get; set; } = "";

    public string? ImageUrl { get; set; }
    public string? Url { get; set; }

    // Full extendedData array serialized verbatim as JSON — retains every game-specific attribute.
    public string? ExtendedDataJson { get; set; }

    // Computed locally, not from API.
    public ulong? ImageHash { get; set; }
    public ulong? EdgeHash { get; set; }
    // pHash of the card's other face, for games whose TCGplayer listing carries it as a second image
    // (Star Wars: Unlimited leaders: the landscape leader side is the main image, the unit side the second).
    // Matched like ImageHash, so a copy scanned on either face finds the printing.
    public ulong? BackImageHash { get; set; }
    public string? LocalImagePath { get; set; }

    /// <summary>The TCGplayer product that sells this printing's foil, when TCGplayer lists the foil as a product
    /// of its own ("Scorched Earth (Foil)" beside "Scorched Earth") instead of as a price subtype. The foil product
    /// is folded into this row (see <c>TcgCsvGameService.PrepareGroupRows</c>) and its price fills the foil
    /// prices here, so a foil copy stays one printing with its foil flag set. Null for games that price foils as
    /// a subtype.</summary>
    public int? FoilProductId { get; set; }

    // Pricing — populated from TCGCSV prices, keyed by ProductId.
    public decimal? MarketPrice { get; set; }        // "Normal" subtype market price
    public decimal? FoilMarketPrice { get; set; }    // game's principal foil subtype market price
    public decimal? LowPrice { get; set; }           // the same subtypes' TCGplayer low listing price
    public decimal? FoilLowPrice { get; set; }
    public DateTime? PriceUpdatedAt { get; set; }     // UTC
}
