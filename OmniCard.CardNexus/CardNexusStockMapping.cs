using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Slabs;

namespace OmniCard.CardNexus;

/// <summary>How CardNexus names what OmniCard has: finishes, conditions, languages, grading companies.</summary>
public static class CardNexusStockMapping
{
    private const string Standard = "Standard";

    /// <summary>What a line is of. A lot that becomes something else needs another line.</summary>
    public static string Identity(InventoryLot lot, Product p) => p.Category != ProductCategory.Single
        ? $"{p.Id}|{p.TcgplayerProductId}"
        : string.Join('|', p.GameCardId, p.Foil ? FoilName(p.FoilType) : Standard, lot.Language,
            lot.IsSlab() ? $"{lot.GradingCompany} {lot.Grade} {lot.CertNumber}" : Condition(lot.Condition));

    private static string FoilName(string? type) => string.IsNullOrWhiteSpace(type) ? "Foil" : type.Trim();

    /// <summary>CardNexus's names for a foil finish, best first. One it has no name for is a plain foil.</summary>
    private static readonly Dictionary<string, string[]> Foils = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Reverse Holofoil"] = ["Reverse Holo"],
        ["Holofoil"] = ["Holofoil", "Holographic"],
        ["Etched"] = ["Etched"],
        ["Surge"] = ["Surge Foil"],
        ["Galaxy"] = ["Galaxy Foil"],
        ["Serialized"] = ["Serialized"],
        ["Rainbow"] = ["Rainbow Foil", "Rainbow"],
        ["Rainbow Foil"] = ["Rainbow Foil", "Rainbow"],
        ["Cold Foil"] = ["Cold Foil"],
        ["Gold Cold Foil"] = ["Gold Foil"],
        ["Gold Foil"] = ["Gold Foil"],
        ["Gold Stamped"] = ["Gold Stamp"],
    };

    /// <summary>Foils that are another article than the plain foil: never listed as one.</summary>
    private static readonly HashSet<string> Distinct = new(StringComparer.OrdinalIgnoreCase)
        { "Reverse Holofoil", "Etched", "Surge", "Galaxy", "Serialized", "Cold Foil", "Gold Cold Foil" };

    /// <summary>The copy's finish among those CardNexus's product comes in, or null when it has none that fits.</summary>
    /// <param name="sold">The finishes the copy's TCGplayer product stands for there, when CardNexus says so.</param>
    public static string? Finish(IReadOnlyList<string> finishes, IReadOnlyList<string> sold, bool foil, string? foilType)
    {
        var narrowed = finishes.Intersect(sold).ToList();
        return Pick(narrowed, foil, foilType) ?? Pick(finishes, foil, foilType);
    }

    private static string? Pick(IReadOnlyList<string> finishes, bool foil, string? foilType)
    {
        if (finishes.Count == 0) return null;
        if (!foil) return finishes.Contains(Standard) ? Standard : finishes.Count == 1 ? finishes[0] : null;
        var type = FoilName(foilType);
        foreach (var name in Foils.GetValueOrDefault(type, []).Append(type))
            if (finishes.FirstOrDefault(f => f.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } exact)
                return exact;
        // The game's only foil goes by whatever name CardNexus gives it.
        var foils = finishes.Where(f => f != Standard).ToList();
        if (foils.Count == 1 && !(Distinct.Contains(type) && foils[0] == "Foil")) return foils[0];
        if (Distinct.Contains(type)) return null;
        if (foils.Contains("Foil")) return "Foil";
        // A product that only comes in foil may be called standard.
        return finishes.Count == 1 ? finishes[0] : null;
    }

    /// <summary>OmniCard's null is English; a language the product doesn't come in is sent as it is and refused there.</summary>
    public static string Language(string? stored, IReadOnlyList<string> languages) => stored switch
    {
        null or "" => languages.Contains("en") || languages.Count != 1 ? "en" : languages[0],
        "zhs" => "zh-Hans",
        "zht" => "zh-Hant",
        "ph" => "art-x-phyrexian",
        "pt" => languages.Contains("pt-PT") && !languages.Contains("pt-BR") ? "pt-PT" : "pt-BR",
        _ => stored,
    };

    /// <summary>A copy without a condition is near mint, as everywhere in OmniCard.</summary>
    public static string Condition(string? condition) =>
        condition?.Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "") switch
        {
            "LP" or "SP" or "EX" or "EXCELLENT" or "LIGHTLYPLAYED" or "SLIGHTLYPLAYED" => "LP",
            "MP" or "PL" or "PLAYED" or "MODERATELYPLAYED" => "MP",
            "HP" or "HEAVILYPLAYED" => "HP",
            "DMG" or "D" or "DM" or "PO" or "POOR" or "DAMAGED" => "DMG",
            _ => "NM",
        };

    /// <summary>CardNexus's name of the company, or null when it doesn't take its slabs.</summary>
    public static string? GradingService(GradingCompany? company) => company switch
    {
        GradingCompany.Psa => "PSA",
        GradingCompany.Bgs => "Beckett",
        GradingCompany.Cgc => "CGC",
        GradingCompany.Tag => "TAG",
        _ => null,
    };
}
