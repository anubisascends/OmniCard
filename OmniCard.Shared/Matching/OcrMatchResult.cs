namespace OmniCard.Shared.Matching;

public class OcrMatchResult
{
    public string? RecognizedName { get; init; }

    /// <summary>The OCR reads of the card's printed name, best first — for a game whose cards print no number
    /// (Sorcery: Contested Realm), where the name finds the card and the image picks the printing (the game
    /// service's name phase, <c>TcgCsvGameService.MatchByName</c>). Reads are raw: they may carry trailing text
    /// read with the name (a Site's type line).</summary>
    public IReadOnlyList<string> NameReads { get; init; } = [];
    public double NameConfidence { get; init; }
    public List<string> CandidateSetCodes { get; init; } = [];
    public double SymbolConfidence { get; init; }

    /// <summary>Collector number detected via OCR (e.g. "OP15-043"). Used for OPTCG direct lookup.</summary>
    public string? CollectorNumber { get; init; }
    public double CollectorNumberConfidence { get; init; }

    /// <summary>OPTCG: the raw OCR reads of the collector-number line. OptcgService Phase 0 snaps
    /// them to catalog numbers (OptcgCollectorNumberResolver) and lets the scan's image hash settle
    /// disagreements and the alt-art variant. Star Wars: Unlimited: the other numbers the OCR passes read
    /// ("1/84" beside "17/84"), all looked up with the image picking. Considered alongside
    /// <see cref="CollectorNumber"/>.</summary>
    public IReadOnlyList<string> CollectorTexts { get; init; } = [];

    /// <summary>Set code read via OCR (e.g. "MKC"). For MTG the collector number is not unique on its
    /// own, so the (SetCode, CollectorNumber) pair is what identifies a printing — see
    /// ScryfallService.FindClosestMatch Phase 0. Null for games that look up by collector number alone.</summary>
    public string? SetCode { get; init; }

    /// <summary>MTG and Disney Lorcana: other (set, collector) reads the OCR passes disagreed on, besides
    /// <see cref="SetCode"/>/<see cref="CollectorNumber"/>. ScryfallService Phase 0 / LorcanaService resolve each
    /// and let the scan's image hash pick between them, so one misread digit can't pin the wrong printing.</summary>
    public IReadOnlyList<MtgPrintedIdentity> AlternateSetNumbers { get; init; } = [];

    /// <summary>The scan's perceptual hashes as a landscape card — turned upright either way — computed when first
    /// asked for. A game whose landscape cards are fed sideways (Disney Lorcana Locations: TCGplayer's art is
    /// landscape, a scanner feeds them portrait) compares those rows' art with these instead of the image hash.
    /// Null when the caller didn't provide them.</summary>
    public Func<IReadOnlyList<ulong>>? LandscapeImageHashes { get; init; }

    /// <summary>The card language read from the print (MTG's "• JP" marker), as a canonical
    /// <see cref="OmniCard.Shared.Games.CardLanguages"/> code. When several catalog rows share the read
    /// (set, collector) — one per downloaded language — this picks the matching one. Null ⇒ unread.</summary>
    public string? Language { get; init; }
}
