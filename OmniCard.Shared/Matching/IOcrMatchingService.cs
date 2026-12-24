namespace OmniCard.Shared.Matching;

public interface IOcrMatchingService
{
    Task<OcrMatchResult> AnalyzeCardAsync(byte[] imageData);
    /// <summary>Synchronous set symbol detection only — no OCR. Fast enough for the scan pipeline.</summary>
    (List<string> SetCodes, double Confidence) DetectSetSymbol(byte[] imageData);
    /// <summary>OCR the collector number from an OPTCG card (e.g. "OP15-043").</summary>
    Task<(string? CollectorNumber, double Confidence)> DetectOptcgCollectorNumberAsync(byte[] imageData);
    /// <summary>Raw OCR text of the OPTCG collector-number line (located on the card, best first), for
    /// the catalog to resolve fuzzily — see OcrMatchResult.CollectorTexts. Default wraps the strict
    /// <see cref="DetectOptcgCollectorNumberAsync"/> read so test doubles needn't implement it.</summary>
    async Task<IReadOnlyList<string>> ReadOptcgCollectorTextsAsync(byte[] imageData)
    {
        var (number, confidence) = await DetectOptcgCollectorNumberAsync(imageData);
        return number is null || confidence < 0.5 ? [] : [number];
    }
    /// <summary>OCR the collector line from a Riftbound card, returning "{SET}-{number}" (e.g. "UNL-150").</summary>
    Task<(string? CollectorNumber, double Confidence)> DetectRiftboundCollectorNumberAsync(byte[] imageData);
    /// <summary>OCR a collector number using a per-game crop/regex spec (Pokémon, Yu-Gi-Oh!, FFTCG).</summary>
    Task<(string? CollectorNumber, double Confidence)> DetectCollectorNumberAsync(byte[] imageData, OcrCollectorSpec spec);
    /// <summary>OCR the modern MTG bottom-left corner, returning the set code (e.g. "MKC") and collector
    /// number (e.g. "66"). Both are needed to identify a printing; either being null means the read
    /// isn't usable for a ground-truth lookup (e.g. pre-2015 cards that print neither).</summary>
    Task<(string? SetCode, string? CollectorNumber, double Confidence)> DetectMtgSetAndNumberAsync(byte[] imageData);
    /// <summary>Every distinct (set code, collector number) the OCR passes read from the MTG bottom-left
    /// corner, best first (empty when nothing usable was read). The first entry is what
    /// <see cref="DetectMtgSetAndNumberAsync"/> returns; the rest are alternates for the catalog lookup to
    /// weigh against the image when the passes disagree. Default wraps the single best read so test doubles
    /// needn't implement it; the real service overrides it.</summary>
    async Task<(IReadOnlyList<MtgPrintedIdentity> Reads, double Confidence)> DetectMtgSetAndNumberCandidatesAsync(byte[] imageData)
    {
        var (set, number, confidence) = await DetectMtgSetAndNumberAsync(imageData);
        return set is null || number is null ? ([], 0) : ([new MtgPrintedIdentity(set, number, 1)], confidence);
    }
    /// <summary>Detects the MTG Planeswalker "hand" glyph printed in the bottom-left collector block of
    /// The List (plst) reprints. When present the card is a plst reprint even though its printed set code
    /// is the original set's — see WebScanMatchingService's MTG branch, which remaps the lookup to plst.
    /// Default no-op so test doubles needn't implement it; the real service overrides it.</summary>
    Task<(bool Present, double Confidence)> DetectMtgListSymbolAsync(byte[] imageData)
        => Task.FromResult((false, 0.0));
    /// <summary>Reads the finish printed on a modern (M15+) MTG card: the mark between the set code and the
    /// language is a star on foils ("MID ★ EN") and a bullet on non-foils ("MID • EN"). True = foil,
    /// false = non-foil, null = no such line found (older frames, rotated scan). Default null so test
    /// doubles needn't implement it; the real service overrides it.</summary>
    Task<bool?> DetectMtgFoilMarkerAsync(byte[] imageData)
        => Task.FromResult<bool?>(null);
    /// <summary>OCR the Yu-Gi-Oh! lower-left edition line, returning "1st Edition"/"Limited Edition"
    /// when present, or null when no edition text is printed (Unlimited). Default no-op so test doubles
    /// and non-OCR implementations needn't implement it; the real service overrides it.</summary>
    Task<(string? Edition, double Confidence)> DetectYugiohEditionAsync(byte[] imageData)
        => Task.FromResult<(string?, double)>((null, 0));
    /// <summary>Reads a Cyberpunk TCG card's lower-left corner: the vertical product code ("MS01 - WNC [A]")
    /// and the diagonal collector number in the yellow box ("120", "β120" on Beta). Default
    /// <see cref="CyberpunkPrintedCode.Empty"/> so test doubles needn't implement it.</summary>
    Task<CyberpunkPrintedCode> ReadCyberpunkCodeAsync(byte[] imageData)
        => Task.FromResult(CyberpunkPrintedCode.Empty);
    /// <summary>Reads a Disney Lorcana card's bottom-left collector line ("54/204 • EN • 1": number, language,
    /// set number). Default <see cref="LorcanaPrintedCode.Empty"/> so test doubles needn't implement it.</summary>
    Task<LorcanaPrintedCode> ReadLorcanaCodeAsync(byte[] imageData)
        => Task.FromResult(LorcanaPrintedCode.Empty);
    /// <summary>Reads a Flesh and Blood card's bottom line ("CRU038 …" or "EN | PEN210 …": the number, and the
    /// language on 2025+ frames). Default <see cref="FleshAndBloodPrintedCode.Empty"/> so test doubles needn't
    /// implement it.</summary>
    Task<FleshAndBloodPrintedCode> ReadFleshAndBloodCodeAsync(byte[] imageData)
        => Task.FromResult(FleshAndBloodPrintedCode.Empty);
    /// <summary>Reads a Digimon Card Game card's number ("BT1-065", at the right end of the name bar): every number
    /// the reads may mean, most voted first, for the catalog to pick from. Default empty so test doubles needn't
    /// implement it.</summary>
    Task<IReadOnlyList<string>> ReadDigimonNumbersAsync(byte[] imageData)
        => Task.FromResult<IReadOnlyList<string>>([]);
    /// <summary>Reads a Dragon Ball Super CCG card's number ("BT14-041", white on the coloured tab at the bottom
    /// right): the numbers it may be, best first, for the catalog to pick from. Default empty so test doubles needn't
    /// implement it.</summary>
    Task<DragonBallSuperNumberRead> ReadDragonBallSuperNumberAsync(byte[] imageData)
        => Task.FromResult(DragonBallSuperNumberRead.Empty);
    /// <summary>Reads a Gundam Card Game card's number ("GD03-083", white on the tab in the top right corner):
    /// every number the reads may mean, most voted first, for the catalog to pick from. Default empty so test
    /// doubles needn't implement it.</summary>
    Task<IReadOnlyList<string>> ReadGundamNumbersAsync(byte[] imageData)
        => Task.FromResult<IReadOnlyList<string>>([]);
    /// <summary>Reads a Star Wars: Unlimited card's bottom-right code line ("TWI • EN [rarity] 080/257": set code,
    /// language, number over set size). A landscape card (leader front, base) must be passed turned upright.
    /// Default <see cref="StarWarsUnlimitedPrintedCode.Empty"/> so test doubles needn't implement it.</summary>
    Task<StarWarsUnlimitedPrintedCode> ReadStarWarsUnlimitedCodeAsync(byte[] imageData)
        => Task.FromResult(StarWarsUnlimitedPrintedCode.Empty);
    /// <summary>Reads a Scarlet &amp; Violet-era Pokémon card's bottom-left code line ("[H] [SCR EN] 017/142": set
    /// code, language, number over set size). Older cards read as <see cref="PokemonPrintedCode.Empty"/>, as does
    /// the default, so test doubles needn't implement it.</summary>
    Task<PokemonPrintedCode> ReadPokemonCodeAsync(byte[] imageData)
        => Task.FromResult(PokemonPrintedCode.Empty);
    /// <summary>Reads a Sorcery: Contested Realm card's printed name: the title bar along the top, or a Site's name
    /// bar down the side, either way up. Every plausible read is returned (best placed first; a Site's read carries
    /// its type line after the name) for the catalog to match fuzzily. Default empty so test doubles needn't
    /// implement it.</summary>
    Task<IReadOnlyList<string>> ReadSorceryNamesAsync(byte[] imageData)
        => Task.FromResult<IReadOnlyList<string>>([]);
    /// <summary>Reads the printing cues of an old-frame (pre-2015) MTG card — title, border colour and the
    /// bottom credit/copyright line — for when there is no set code + collector number to OCR. Default
    /// returns no evidence so test doubles needn't implement it; the real service overrides it.</summary>
    Task<MtgPrintEvidence> ReadMtgPrintEvidenceAsync(byte[] imageData)
        => Task.FromResult(MtgPrintEvidence.Empty);
    /// <summary>OCR of an old-frame MTG card's text box. Only requested when same-art candidate printings
    /// differ solely in flavor text (e.g. Alliances' a/b variants). Default null (no read).</summary>
    Task<string?> ReadMtgTextBoxAsync(byte[] imageData)
        => Task.FromResult<string?>(null);
    Dictionary<string, ulong> SymbolHashes { get; set; }
}
