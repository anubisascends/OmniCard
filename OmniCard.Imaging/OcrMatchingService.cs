using System.Collections.Concurrent;
using System.Drawing;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using Tesseract;
using OmniCard.Shared.Matching;

namespace OmniCard.Imaging;

public sealed class OcrMatchingService : IOcrMatchingService, IDisposable
{
    private readonly IPerceptualHashService _hashService;
    private readonly ILogger<OcrMatchingService> _logger;

    // Tesseract engines are not thread-safe and are expensive to construct, so we keep a
    // small pool that grows to the actual OCR concurrency. OCR runs off the UI thread
    // (Task.Run below) because the TWAIN message pump owns the UI thread; a pool lets
    // multiple scanned cards OCR in parallel without sharing an engine.
    private readonly ConcurrentBag<TesseractEngine> _enginePool = [];
    private readonly string _tessdataPath;
    private readonly bool _ocrAvailable;

    // Restrict OCR to the characters that appear in an OPTCG collector number (e.g. "OP15-043").
    // A whitelist massively reduces misreads (0→O, 1→I, etc.) feeding the pattern regex below.
    private const string CollectorNumberWhitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-";

    // Collector-number pattern: 2-4 letters + 2 digits + dash + 2-3 digits (e.g. OP15-043, EB01-021).
    // Compiled once and reused — this runs on the OCR hot path (once per scanned One Piece card).
    private static readonly System.Text.RegularExpressions.Regex CollectorNumberPattern =
        new(@"([A-Za-z]{2,4}\d{2})\s*[-—]\s*(\d{2,3})",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    // Compiled-regex cache for per-game OcrCollectorSpec patterns (Pokémon, Yu-Gi-Oh!, FFTCG, etc.).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Text.RegularExpressions.Regex> _specRegexCache = new();

    // Name crop regions as percentage of card image: (X%, Y%, Width%, Height%)
    internal static readonly (double X, double Y, double W, double H)[] NameCropRegions =
    [
        (0.07, 0.03, 0.75, 0.07), // Modern frame (post-2003)
        (0.05, 0.02, 0.80, 0.08), // Borderless / full art
        (0.10, 0.05, 0.70, 0.07), // Retro (pre-8th edition)
    ];

    // Set symbol crop region (MTG)
    internal static readonly (double X, double Y, double W, double H) SymbolCropRegion =
        (0.82, 0.43, 0.12, 0.07);

    // OPTCG collector number crop region — bottom-right of the card (e.g., "OP15-043").
    // Kept to the right of center so it isolates the collector number and excludes the
    // centered subtype banner (e.g., "Straw Hat Crew") that shares the same row; a wider
    // region caused OCR to read the subtype instead and never match the number pattern.
    internal static readonly (double X, double Y, double W, double H) OptcgCollectorNumberRegion =
        (0.68, 0.925, 0.24, 0.055);

    // Riftbound collector line — lower-LEFT: "{SET} • {n}/{total}" (e.g. "UNL • 150/219").
    // Portrait cards (Units/Spells/Legends) vs landscape cards (Battlefields) place it
    // differently, so we pick a region by the scanned card's aspect ratio.
    internal static readonly (double X, double Y, double W, double H) RiftboundPortraitRegion =
        (0.02, 0.945, 0.40, 0.05);
    // Landscape cards (Battlefields, turned upright) are read from several overlapping bands: the line sits
    // at ~0.92 of the height on an fi-8170 scan fed sideways (the scanner bed's margin lifts it), lower on a
    // full-bleed image. Each band is read raw and binarized and the parsed reads vote
    // (see ReadRiftboundLandscape); a single band missed the line on ~95% of real sideways scans.
    internal static readonly (double X, double Y, double W, double H)[] RiftboundLandscapeRegions =
    [
        (0.03, 0.910, 0.25, 0.050),
        (0.03, 0.900, 0.25, 0.060),
        (0.03, 0.915, 0.25, 0.045),
        (0.03, 0.925, 0.25, 0.050),
        (0.03, 0.940, 0.25, 0.050),
    ];

    // Restrict OCR to characters that appear in a Riftbound collector line.
    private const string RiftboundWhitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789•·./- ";

    // "{SET} [sep] {collector}/{total}". Captures set code + collector number; the /total is
    // matched only to anchor the pattern and is discarded.
    private static readonly System.Text.RegularExpressions.Regex RiftboundPattern =
        new(@"([A-Za-z]{2,4})\s*[•·.\-]{0,2}\s*(\d{1,3})\s*/\s*\d{1,3}",
            System.Text.RegularExpressions.RegexOptions.Compiled);

    // A token prints no total: "{SET} • T{nn}" (e.g. "UNL • T03", the Brush token battlefield).
    private static readonly System.Text.RegularExpressions.Regex RiftboundTokenPattern =
        new(@"\b([A-Za-z]{2,4})\s*[•·.\-]{0,2}\s*T\s*([0-9O]{1,2})\b",
            System.Text.RegularExpressions.RegexOptions.Compiled);

    // MTG bottom-left corner (modern frame, 2015+): two small lines that read as
    //   line 1: "{rarity} {collector}"        e.g. "R 0066"  (or older "066/281")
    //   line 2: "{setcode} • {lang} {artist}" e.g. "MKC • EN  SVETLIN VELINOV"
    // The (set code, collector number) pair uniquely identifies a Scryfall printing, so this is the
    // primary MTG match signal — see CardService's MTG scan branch and ScryfallService Phase 0. The
    // crop starts at the far left and is kept narrow so most of the artist credit on line 2 falls
    // outside it; the multi-line block read is robust to the two lines drifting vertically card-to-card.
    // Two-line bottom-left block: line 1 is rarity + collector number ("R 0172"), line 2 is
    // set code + language + artist ("SOC • EN · Artist"). The region must span BOTH lines because
    // TryExtractMtgSetAndNumber needs the collector number from line 1 and the set code from line 2.
    internal static readonly (double X, double Y, double W, double H) MtgCollectorRegion =
        (0.02, 0.912, 0.34, 0.066);

    // Whitelist: the codes are upper-case letters + digits; the bullet/separator and slash vary
    // (the • often OCRs as ., *, or nothing), so allow the common separators through for the regex.
    private const string MtgCollectorWhitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789/•·.*- ";

    // Language codes that print after the set code on line 2. Used to anchor the set-code parse
    // (the token immediately before the language is the set code) and to reject a language token
    // being mistaken for a set code.
    private static readonly HashSet<string> MtgLanguageCodes =
        new(StringComparer.OrdinalIgnoreCase) { "EN", "DE", "FR", "IT", "ES", "SP", "PT", "JA", "JP", "KO", "KR", "RU", "ZH", "CT", "CS", "PH" };

    // Matches "{setcode} {sep} {lang}" on line 2, e.g. "MKC • EN", "DMU•EN", "M21 . EN".
    // Group 1 is the set code (3-5 alphanumerics); the separator and language anchor it. At least one
    // separator (space and/or bullet/punctuation) is required between the set code and the language so
    // the language can't be matched as a substring of an ordinary word (e.g. "ES" inside "RULES").
    // A single stray letter may sit between the separator and the language code: the promo/special
    // "★" printed between set code and language OCRs as a whitelisted letter (e.g. "SOC ★ EN" → "SOC XEN").
    private static readonly System.Text.RegularExpressions.Regex MtgSetCodePattern =
        new(@"\b([A-Z0-9]{3,5})[\s•·.*\-]+[A-Z]?(EN|DE|FR|IT|ES|SP|PT|JA|JP|KO|KR|RU|ZH|CT|CS|PH)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    // Last-resort set-code read: a two-character token before the language marker. No real set code is
    // that short — a narrow glyph beside the bullet got swallowed ("SOI • JP" → "SO* JP"). It's kept so
    // ScryfallService.CorrectOcrSetCodes can restore it from the catalog, and so the language still reads.
    private static readonly System.Text.RegularExpressions.Regex MtgTruncatedSetCodePattern =
        new(@"\b([A-Z0-9]{2})[\s•·.*\-]+[A-Z]?(EN|DE|FR|IT|ES|SP|PT|JA|JP|KO|KR|RU|ZH|CT|CS|PH)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    // Matches the collector number: a run of 1-4 digits, optionally "{collector}/{total}".
    // Group 1 is the collector number (the numerator). The loosest fallback — see TryExtractMtgSetAndNumber.
    private static readonly System.Text.RegularExpressions.Regex MtgCollectorNumberPattern =
        new(@"\b(\d{1,4})\s*(?:/\s*\d{1,4})?\b",
            System.Text.RegularExpressions.RegexOptions.Compiled);

    // "{collector}/{total}" (e.g. "040/277") — how 2015-2022 frames print line 1. Group 1 is the collector.
    private static readonly System.Text.RegularExpressions.Regex MtgCollectorFractionPattern =
        new(@"(?<!\d)(\d{1,4})\s*/\s*\d{2,4}(?!\d)",
            System.Text.RegularExpressions.RegexOptions.Compiled);

    // A zero-padded 3-4 digit collector (e.g. "0012", "025") — how 2023+ frames print line 1, after the
    // rarity letter. Bounded by non-digits rather than \b, because OCR often glues the rarity letter to the
    // number ("C0012"), which a word boundary rejects.
    private static readonly System.Text.RegularExpressions.Regex MtgCollectorPaddedPattern =
        new(@"(?<!\d)(\d{3,4})(?!\d)",
            System.Text.RegularExpressions.RegexOptions.Compiled);

    // How strongly a parsed collector number is anchored to where it's printed (line 1, directly above the
    // set-code line). Used to rank reads across OCR passes: stray digits from the rules-text box above the
    // corner or from border texture only ever reach the Loose tier.
    internal const int MtgEvidenceLoose = 0;             // first plausible digit run anywhere in the crop
    internal const int MtgEvidenceFractionElsewhere = 1; // "nnn/ttt" not on the line above the set code
    internal const int MtgEvidencePaddedAboveSet = 2;    // zero-padded "0012" on the line above the set code
    internal const int MtgEvidenceFractionAboveSet = 3;  // "nnn/ttt" on the line above the set code

    // Reported confidence when every OCR pass independently read the same anchored (set, collector).
    // Deliberately at/above WebScanMatchingService's set-filter override bar (0.95): three agreeing
    // reads of the printed identity are trusted over the user's "Sets (art fallback)" selection, whereas
    // a split or single read stays at the 0.9 floor and remains bound by that filter.
    private const double MtgUnanimousReadConfidence = 0.96;

    // Since M15 the mark between the set code and the language on line 2 tells the finish: a round
    // bullet ("MID • EN") on a non-foil, a star ("MID ★ EN") on a foil. Tesseract can't read the star,
    // so the mark is measured instead (see ClassifyMtgFoilMarker). On 2,600+ real scans the two never
    // overlapped: bullets stand ≤0.50 of the neighbouring letters' height and fill ≥0.68 of their box,
    // stars stand ≥0.67 and fill ≤0.63 (a five-pointed star leaves its box corners empty).
    private const int MtgFoilMarkerRasterW = 700;
    private const double MtgFoilMarkerMinStarHeight = 0.58;
    private const double MtgFoilMarkerMaxStarFill = 0.66;

    public Dictionary<string, ulong> SymbolHashes { get; set; } = [];

    // The List (plst) reprints print the MTG Planeswalker "hand" logo immediately left of the collector
    // number. We locate it with normalized cross-correlation (NCC) of a search window around that spot
    // against a template built from real reference crops. NCC normalizes out local brightness/contrast,
    // so the glyph is found the same on a blank dark border, a busy filigree border, or a bright foil —
    // where a plain pHash of the crop was swamped by border texture. Tuned on real scans: cards with the
    // glyph score ~0.69–0.88, cards without (regular printings, MB2, playtest) score ≤0.54. See
    // MtgListSymbolDetectionTests. The reference crops in Assets/ were extracted at TemplateRegion.
    internal static readonly (double X, double Y, double W, double H) MtgListSymbolTemplateRegion =
        (0.021, 0.905, 0.062, 0.070);
    // Wider window the template slides within, absorbing card-to-card drift of the collector line.
    internal static readonly (double X, double Y, double W, double H) MtgListSymbolSearchRegion =
        (0.005, 0.885, 0.110, 0.110);
    private const int ListTemplateW = 40, ListTemplateH = 48;   // template raster size
    private const int ListWindowW = 80, ListWindowH = 90;       // search-window raster size
    // Peak NCC at/above which the glyph counts as present. 0.60 sits in the wide gap between the two
    // clusters (~0.15 margin either side), so scanner/lighting variation doesn't flip the decision.
    private const double MtgListSymbolMinCorrelation = 0.60;

    // Zero-mean template built once from the embedded reference glyph crops, plus its L2 norm for NCC.
    private float[]? _listTemplate;
    private double _listTemplateNorm;

    public OcrMatchingService(IPerceptualHashService hashService, ILogger<OcrMatchingService> logger)
    {
        _hashService = hashService;
        _logger = logger;

        LoadListSymbolReferences();

        _tessdataPath = Path.Combine(AppContext.BaseDirectory, "tessdata");
        TesseractNativeSetup.EnsureConfigured(_logger);

        // Validate the engine can be constructed (native libs + language data present).
        // Mirror the previous behaviour: if OCR is unavailable, log a warning and degrade
        // gracefully — scanning still works via perceptual-hash matching.
        try
        {
            if (!File.Exists(Path.Combine(_tessdataPath, "eng.traineddata")))
            {
                _logger.LogWarning("Tesseract language data not found at {Path} — OCR matching disabled", _tessdataPath);
            }
            else
            {
                // Construct one engine up front both to validate and to prime the pool.
                _enginePool.Add(CreateEngine());
                _ocrAvailable = true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to initialize Tesseract OCR engine — OCR matching disabled");
        }
    }

    private TesseractEngine CreateEngine() => new(_tessdataPath, "eng", EngineMode.Default);

    private TesseractEngine RentEngine() => _enginePool.TryTake(out var engine) ? engine : CreateEngine();

    private void ReturnEngine(TesseractEngine engine) => _enginePool.Add(engine);

    public Task<OcrMatchResult> AnalyzeCardAsync(byte[] imageData) => Task.Run(() => AnalyzeCard(imageData));

    private OcrMatchResult AnalyzeCard(byte[] imageData)
    {
        string? bestName = null;
        double bestConfidence = 0;
        var candidateSetCodes = new List<string>();
        double symbolConfidence = 0;

        if (SymbolHashes.Count == 0)
            _logger.LogWarning("AnalyzeCardAsync: SymbolHashes is empty — symbol detection will be skipped");

        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            var width = bitmap.Width;
            var height = bitmap.Height;

            // OCR card name — try multiple crop regions
            if (_ocrAvailable)
            {
                foreach (var region in NameCropRegions)
                {
                    var rect = ToPixelRect(region, width, height);
                    if (rect.Width < 10 || rect.Height < 5) continue;

                    var (text, confidence) = OcrCroppedRegion(bitmap, rect, PageSegMode.SingleLine, whitelist: null);
                    if (confidence > bestConfidence && !string.IsNullOrWhiteSpace(text))
                    {
                        bestName = text.Trim();
                        bestConfidence = confidence;
                    }
                }
            }

            // Set symbol pHash comparison
            if (SymbolHashes.Count > 0)
            {
                var symbolRect = ToPixelRect(SymbolCropRegion, width, height);
                if (symbolRect.Width >= 5 && symbolRect.Height >= 5)
                {
                    var (codes, conf) = MatchSymbol(bitmap, symbolRect);
                    candidateSetCodes = codes;
                    symbolConfidence = conf;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OCR analysis failed");
        }

        return new OcrMatchResult
        {
            RecognizedName = bestName,
            NameConfidence = bestConfidence,
            CandidateSetCodes = candidateSetCodes,
            SymbolConfidence = symbolConfidence,
        };
    }

    public (List<string> SetCodes, double Confidence) DetectSetSymbol(byte[] imageData)
    {
        if (SymbolHashes.Count == 0)
        {
            _logger.LogWarning("DetectSetSymbol called with empty SymbolHashes dictionary — no set detection possible");
            return ([], 0);
        }

        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            var symbolRect = ToPixelRect(SymbolCropRegion, bitmap.Width, bitmap.Height);
            if (symbolRect.Width < 5 || symbolRect.Height < 5)
                return ([], 0);

            return MatchSymbol(bitmap, symbolRect);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Symbol detection failed");
            return ([], 0);
        }
    }

    internal static Rectangle ToPixelRect((double X, double Y, double W, double H) pct, int imgWidth, int imgHeight)
    {
        var x = (int)(pct.X * imgWidth);
        var y = (int)(pct.Y * imgHeight);
        var w = Math.Min((int)(pct.W * imgWidth), imgWidth - x);
        var h = Math.Min((int)(pct.H * imgHeight), imgHeight - y);
        return new Rectangle(x, y, w, h);
    }

    private (string Text, double Confidence) OcrCroppedRegion(SKBitmap source, Rectangle cropRect, PageSegMode psm, string? whitelist)
    {
        // Crop
        using var cropped = ImageOps.Crop(source, cropRect);

        // Upscale if too small (OCR works better with larger text)
        SKBitmap toOcr = cropped;
        bool needsDispose = false;
        if (cropped.Width < 200)
        {
            var scale = 200.0 / cropped.Width;
            var newWidth = (int)(cropped.Width * scale);
            var newHeight = (int)(cropped.Height * scale);
            toOcr = ImageOps.Resize(cropped, newWidth, newHeight);
            needsDispose = true;
        }

        try { return RunOcr(toOcr, psm, whitelist); }
        finally { if (needsDispose) toOcr.Dispose(); }
    }

    // Runs Tesseract on an already-prepared bitmap. Extracted so the plain crop path and the
    // binarized collector-number path share one engine-pool + whitelist discipline.
    private (string Text, double Confidence) RunOcr(SKBitmap toOcr, PageSegMode psm, string? whitelist)
    {
        var engine = RentEngine();
        try
        {
            // Whitelist is per-recognition state on the shared engine; set it for this call
            // and clear it afterward so a pooled engine doesn't leak the restriction.
            engine.SetVariable("tessedit_char_whitelist", whitelist ?? string.Empty);

            using var pix = Pix.LoadFromMemory(ImageOps.EncodePng(toOcr));
            using var page = engine.Process(pix, psm);

            var text = page.GetText() ?? string.Empty;
            var confidence = string.IsNullOrWhiteSpace(text) ? 0.0 : page.GetMeanConfidence();
            return (text.Trim(), confidence);
        }
        finally
        {
            engine.SetVariable("tessedit_char_whitelist", string.Empty);
            ReturnEngine(engine);
        }
    }

    /// <summary>Where the last <paramref name="count"/> glyphs of a word start: the word's columns (dark on light,
    /// <paramref name="box"/> in <paramref name="image"/>) split into runs of inked columns, and the
    /// <paramref name="count"/>-th from the right begins there. Null when the word doesn't split into that many.</summary>
    private static int? LastGlyphsStart(SKBitmap image, Rectangle box, int count)
    {
        var px = ImageOps.GetBgra(image);
        var inked = new bool[box.Width];
        for (var x = 0; x < box.Width; x++)
            for (var y = box.Top; y < box.Bottom && !inked[x]; y++)
            {
                var i = (y * image.Width + box.Left + x) * 4;
                if (i >= 0 && i + 2 < px.Length && px[i + 1] < 128) inked[x] = true;
            }
        var starts = new List<int>();
        for (var x = 0; x < box.Width; x++)
            if (inked[x] && (x == 0 || !inked[x - 1])) starts.Add(x);
        return starts.Count > count ? box.Left + starts[^count] : null;
    }

    // Runs Tesseract like RunOcr and returns each word it read with its box in toOcr's pixels.
    private List<(string Text, Rectangle Box)> RunOcrWords(SKBitmap toOcr, PageSegMode psm, string? whitelist)
    {
        var words = new List<(string, Rectangle)>();
        var engine = RentEngine();
        try
        {
            engine.SetVariable("tessedit_char_whitelist", whitelist ?? string.Empty);
            using var pix = Pix.LoadFromMemory(ImageOps.EncodePng(toOcr));
            using var page = engine.Process(pix, psm);
            using var iter = page.GetIterator();
            iter.Begin();
            do
            {
                var text = iter.GetText(PageIteratorLevel.Word);
                if (!string.IsNullOrWhiteSpace(text) && iter.TryGetBoundingBox(PageIteratorLevel.Word, out var b))
                    words.Add((text.Trim(), new Rectangle(b.X1, b.Y1, b.Width, b.Height)));
            } while (iter.Next(PageIteratorLevel.Word));
            return words;
        }
        finally
        {
            engine.SetVariable("tessedit_char_whitelist", string.Empty);
            ReturnEngine(engine);
        }
    }

    // Upscale a crop to targetW and convert to high-contrast grayscale. Small holofoil set-code
    // text (Yu-Gi-Oh!) reads far better enlarged and desaturated than at native size in colour.
    private static SKBitmap UpscaleGray(SKBitmap crop, int targetW, float contrast)
    {
        var scale = (double)targetW / crop.Width;
        int nw = targetW, nh = Math.Max(1, (int)(crop.Height * scale));
        // The grey/contrast colour matrix GDI+ applied (to the source pixels, before scaling):
        // v = (0.299 R + 0.587 G + 0.114 B) * contrast + (0.5 - 0.5 * contrast), alpha unchanged.
        float t = 0.5f - 0.5f * contrast;
        var px = ImageOps.GetBgra(crop);
        for (int i = 0; i < px.Length; i += 4)
        {
            double v = (0.299f * contrast * px[i + 2] + 0.587f * contrast * px[i + 1] + 0.114f * contrast * px[i]) / 255.0 + t;
            px[i] = px[i + 1] = px[i + 2] = (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
        }
        using var gray = ImageOps.FromBgra(px, crop.Width, crop.Height);
        return ImageOps.Resize(gray, nw, nh);
    }

    // Upscale + grayscale + Otsu threshold to a clean black-on-white binary, auto-picking polarity
    // so the code reads whether it's dark-on-light or light-on-dark against the card border.
    private static SKBitmap BinarizeOtsu(SKBitmap crop, int targetW)
    {
        using var gray = UpscaleGray(crop, targetW, 1.0f);
        int w = gray.Width, h = gray.Height, total = w * h;
        var px = ImageOps.GetBgra(gray);
        var lum = new byte[total];
        var hist = new int[256];
        for (int i = 0; i < total; i++)
        {
            int l = (int)(0.299 * px[i * 4 + 2] + 0.587 * px[i * 4 + 1] + 0.114 * px[i * 4]);
            lum[i] = (byte)l; hist[l]++;
        }

        int thr = OtsuThreshold(hist, total);

        int dark = 0; for (int i = 0; i < total; i++) if (lum[i] <= thr) dark++;
        bool textIsDark = dark <= total / 2; // ink = the minority tone

        var outPx = new byte[total * 4];
        for (int i = 0; i < total; i++)
        {
            bool isDark = lum[i] <= thr;
            bool ink = textIsDark ? isDark : !isDark;
            byte v = ink ? (byte)0 : (byte)255;
            outPx[i * 4] = outPx[i * 4 + 1] = outPx[i * 4 + 2] = v;
            outPx[i * 4 + 3] = 255;
        }
        return ImageOps.FromBgra(outPx, w, h);
    }

    // Otsu's threshold over a 256-bin luminance histogram: the level that best splits it into two tones.
    private static int OtsuThreshold(int[] hist, int total)
    {
        double sum = 0; for (int i = 0; i < 256; i++) sum += i * hist[i];
        double sumB = 0; int wB = 0; double maxVar = 0; int thr = 127;
        for (int i = 0; i < 256; i++)
        {
            wB += hist[i]; if (wB == 0) continue;
            int wF = total - wB; if (wF == 0) break;
            sumB += i * hist[i];
            double mB = sumB / wB, mF = (sum - sumB) / wF;
            double between = (double)wB * wF * (mB - mF) * (mB - mF);
            if (between > maxVar) { maxVar = between; thr = i; }
        }
        return thr;
    }

    public Task<(string? CollectorNumber, double Confidence)> DetectOptcgCollectorNumberAsync(byte[] imageData)
        => Task.Run(() => DetectOptcgCollectorNumber(imageData));

    private (string? CollectorNumber, double Confidence) DetectOptcgCollectorNumber(byte[] imageData)
    {
        if (!_ocrAvailable)
            return (null, 0);

        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            var rect = ToPixelRect(OptcgCollectorNumberRegion, bitmap.Width, bitmap.Height);
            if (rect.Width < 10 || rect.Height < 5)
                return (null, 0);

            var (text, confidence) = OcrCroppedRegion(bitmap, rect, PageSegMode.SingleLine, CollectorNumberWhitelist);
            if (string.IsNullOrWhiteSpace(text))
                return (null, 0);

            // Extract collector number (e.g. OP15-043, EB01-021, ST01-001) using the shared pattern.
            var match = CollectorNumberPattern.Match(text);

            if (match.Success)
            {
                var collectorNumber = $"{match.Groups[1].Value.ToUpperInvariant()}-{match.Groups[2].Value}";
                // A successful structured match is strong evidence on its own; floor the
                // confidence so it always clears the downstream lookup gate, but never
                // report below Tesseract's actual reading confidence.
                var reportedConfidence = Math.Max(0.9, confidence);
                _logger.LogInformation("OPTCG collector number detected: {Number} (raw: {Raw}, ocrConf: {Conf:F2})",
                    collectorNumber, text, confidence);
                return (collectorNumber, reportedConfidence);
            }

            _logger.LogDebug("OPTCG collector number OCR text did not match pattern: {Text}", text);
            return (null, 0);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OPTCG collector number detection failed");
            return (null, 0);
        }
    }

    public Task<IReadOnlyList<string>> ReadOptcgCollectorTextsAsync(byte[] imageData)
        => Task.Run(() => ReadOptcgCollectorTexts(imageData));

    // Raw OCR of the located collector-number line(s), right-most first, then the legacy fixed-region
    // read as a fallback for scans where no line was found. Left raw on purpose: Tesseract garbles the
    // card font's prefix ("P14-109", "EBO3-054"), so OptcgCollectorNumberResolver snaps these to the
    // catalog rather than a strict pattern here.
    private IReadOnlyList<string> ReadOptcgCollectorTexts(byte[] imageData)
    {
        if (!_ocrAvailable) return [];
        var reads = new List<string>();
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            foreach (var line in OptcgCollectorLineLocator.Locate(bitmap))
                using (line)
                {
                    var (text, _) = RunOcr(line, PageSegMode.SingleLine, CollectorNumberWhitelist);
                    if (!string.IsNullOrWhiteSpace(text)) reads.Add(text);
                }

            var rect = ToPixelRect(OptcgCollectorNumberRegion, bitmap.Width, bitmap.Height);
            if (rect.Width >= 10 && rect.Height >= 5)
            {
                var (text, _) = OcrCroppedRegion(bitmap, rect, PageSegMode.SingleLine, CollectorNumberWhitelist);
                if (!string.IsNullOrWhiteSpace(text)) reads.Add(text);
            }
            _logger.LogDebug("OPTCG collector line reads: {Reads}", string.Join(" | ", reads));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OPTCG collector line read failed");
        }
        return reads;
    }

    // Extracts "{SET}-{collector}" from an OCR'd Riftbound collector line, or false if no match. A token's
    // line ("UNL • T03") comes out as "UNL-T03" (see RiftboundService.TryParseOcrCollectorNumber).
    internal static bool TryExtractRiftboundNumber(string ocrText, out string? formatted)
    {
        formatted = null;
        if (string.IsNullOrWhiteSpace(ocrText)) return false;
        var m = RiftboundPattern.Match(ocrText);
        if (m.Success)
        {
            formatted = $"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value}";
            return true;
        }
        var t = RiftboundTokenPattern.Match(ocrText);
        if (!t.Success) return false;
        var tokenNumber = t.Groups[2].Value.Replace('O', '0').PadLeft(2, '0');
        if (tokenNumber == "00") return false;   // tokens count from T01; "T00" is noise read upside down
        formatted = $"{t.Groups[1].Value.ToUpperInvariant()}-T{tokenNumber}";
        return true;
    }

    public Task<(string? CollectorNumber, double Confidence)> DetectRiftboundCollectorNumberAsync(byte[] imageData)
        => Task.Run(() => DetectRiftboundCollectorNumber(imageData));

    // Reported confidence of a landscape read: agreed on by several crops (strong enough to lift the set
    // filter, see WebScanMatchingService.EffectiveFilter), or a lone / contested one.
    private const double RiftboundAgreedConfidence = 0.95;
    private const double RiftboundSingleConfidence = 0.9;

    /// <summary>Reads a landscape (Battlefield, turned upright) card's collector line from
    /// <see cref="RiftboundLandscapeRegions"/>, each band raw and binarized (the white-on-black text reads
    /// better one way or the other card to card); the parsed reads vote. Also returns the raw reads, for
    /// diagnostics and tests.</summary>
    internal (string? CollectorNumber, double Confidence, List<string> Reads) ReadRiftboundLandscape(SKBitmap bitmap)
    {
        var reads = new List<string>();
        var votes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var band = 0; band < RiftboundLandscapeRegions.Length; band++)
        {
            // Two reads agreeing and nothing else read: done (the usual case, after one band). Nothing
            // parsed after three bands: this isn't a Battlefield the right way up (a portrait card turned
            // sideways while its line is hunted for), so don't spend the remaining passes.
            if (votes.Count == 1 && votes.Values.First() >= 2) break;
            if (band == 3 && votes.Count == 0) break;
            var region = RiftboundLandscapeRegions[band];
            var rect = ToPixelRect(region, bitmap.Width, bitmap.Height);
            if (rect.Width < 10 || rect.Height < 5) continue;
            var (raw, _) = OcrCroppedRegion(bitmap, rect, PageSegMode.SingleLine, RiftboundWhitelist);
            using var crop = ImageOps.Crop(bitmap, rect);
            using var binary = BinarizeOtsu(crop, CollectorBinarizeTargetWidth);
            var (bin, _) = RunOcr(binary, PageSegMode.SingleLine, RiftboundWhitelist);
            foreach (var text in (string[])[raw, bin])
            {
                reads.Add(text);
                if (TryExtractRiftboundNumber(text, out var formatted))
                    votes[formatted!] = votes.GetValueOrDefault(formatted!) + 1;
            }
        }
        if (votes.Count == 0) return (null, 0, reads);
        var ranked = votes.OrderByDescending(v => v.Value).ToList();
        var agreed = ranked[0].Value >= 2 && (ranked.Count == 1 || ranked[0].Value >= 2 * ranked[1].Value);
        return (ranked[0].Key, agreed ? RiftboundAgreedConfidence : RiftboundSingleConfidence, reads);
    }

    /// <summary>Landscape read of an encoded image, for diagnostics and tests.</summary>
    internal (string? CollectorNumber, double Confidence, List<string> Reads) ReadRiftboundLandscape(byte[] imageData)
    {
        using var bitmap = ImageOps.Decode(imageData);
        return ReadRiftboundLandscape(bitmap);
    }

    private (string? CollectorNumber, double Confidence) DetectRiftboundCollectorNumber(byte[] imageData)
    {
        if (!_ocrAvailable) return (null, 0);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            // Landscape cards (Battlefields) are wider than tall; portrait cards ~0.72 ratio.
            if (bitmap.Width > bitmap.Height)
            {
                var (number, conf, reads) = ReadRiftboundLandscape(bitmap);
                if (number is not null)
                    _logger.LogInformation("Riftbound landscape collector detected: {Number} (conf {Conf:F2}, reads: {Reads})",
                        number, conf, string.Join(" | ", reads));
                return (number, conf);
            }
            var region = RiftboundPortraitRegion;
            var rect = ToPixelRect(region, bitmap.Width, bitmap.Height);
            if (rect.Width < 10 || rect.Height < 5) return (null, 0);

            var (text, confidence) = OcrCroppedRegion(bitmap, rect, PageSegMode.SingleLine, RiftboundWhitelist);
            if (string.IsNullOrWhiteSpace(text)) return (null, 0);

            if (TryExtractRiftboundNumber(text, out var formatted))
            {
                var reported = Math.Max(0.9, confidence);
                _logger.LogInformation("Riftbound collector detected: {Number} (raw: {Raw}, ocrConf: {Conf:F2})",
                    formatted, text, confidence);
                return (formatted, reported);
            }
            _logger.LogDebug("Riftbound collector OCR text did not match pattern: {Text}", text);
            return (null, 0);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Riftbound collector number detection failed");
            return (null, 0);
        }
    }

    // Applies a spec's regex to OCR text; returns the first capture group, whitespace-stripped and upper-cased.
    internal static bool TryExtractCollectorNumber(string ocrText, string pattern, out string? formatted)
    {
        formatted = null;
        if (string.IsNullOrWhiteSpace(ocrText)) return false;
        var rx = _specRegexCache.GetOrAdd(pattern, p =>
            new System.Text.RegularExpressions.Regex(p,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled));
        var m = rx.Match(ocrText);
        if (!m.Success) return false;
        var raw = (m.Groups.Count > 1 ? m.Groups[1].Value : m.Value);
        formatted = System.Text.RegularExpressions.Regex.Replace(raw, @"\s+", "").ToUpperInvariant();
        return formatted.Length > 0;
    }

    public Task<(string? CollectorNumber, double Confidence)> DetectCollectorNumberAsync(byte[] imageData, OcrCollectorSpec spec)
        => Task.Run(() => DetectCollectorNumber(imageData, spec));

    private const int CollectorBinarizeTargetWidth = 700;

    private (string? CollectorNumber, double Confidence) DetectCollectorNumber(byte[] imageData, OcrCollectorSpec spec)
    {
        if (!_ocrAvailable) return (null, 0);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            var landscape = bitmap.Width > bitmap.Height;
            var regions = spec.RegionsFor(landscape);

            string? bestToken = null;
            double bestConfidence = 0;
            int bestDigits = -1;
            bool bestShaped = false;

            foreach (var region in regions)
            {
                var rect = ToPixelRect(region, bitmap.Width, bitmap.Height);
                if (rect.Width < 10 || rect.Height < 5) continue;

                // Try each preprocessing variant; the same holofoil crop reads under one but not the
                // other. Prefer a token that looks like a set code (letters then digits) over a merely
                // digit-rich one, so a stray read of the passcode/ATK line can't outrank the real code.
                foreach (var (text, confidence) in ReadRegion(bitmap, rect, spec))
                {
                    if (string.IsNullOrWhiteSpace(text)) continue;

                    string? token = spec.LooseExtraction
                        ? ExtractLooseToken(text, spec.AllowLetterOnlyToken)
                        : (TryExtractCollectorNumber(text, spec.RegexPattern, out var f) ? f : null);
                    if (token is null) continue;

                    var shaped = LooksLikeSetCode(token);
                    var digits = token.Count(char.IsDigit);
                    bool better = (shaped, digits, confidence).CompareTo((bestShaped, bestDigits, bestConfidence)) > 0;
                    if (better)
                    {
                        bestToken = token; bestConfidence = confidence; bestDigits = digits; bestShaped = shaped;
                    }
                }
            }

            if (bestToken is null)
            {
                _logger.LogDebug("Collector OCR found no usable token across {Count} region(s)", regions.Count);
                return (null, 0);
            }

            // Floor the reported confidence so it clears the caller's gate — the real gate for the
            // fuzzy path is the catalog edit-distance + pHash agreement downstream, not Tesseract's
            // (unreliable, often near-zero) mean confidence on small holofoil text.
            var reported = Math.Max(0.9, bestConfidence);
            _logger.LogInformation("Collector token detected: {Token} (ocrConf: {Conf:F2})", bestToken, bestConfidence);
            return (bestToken, reported);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Collector number detection failed");
            return (null, 0);
        }
    }

    public Task<CyberpunkPrintedCode> ReadCyberpunkCodeAsync(byte[] imageData)
        => Task.Run(() => ReadCyberpunkCodeWithReads(imageData).Code);

    /// <summary>Reads a Cyberpunk TCG card's product code and collector number (see
    /// <see cref="CyberpunkCodeReader"/>). Each straightened line is OCR'd as a line and as a word; the
    /// parsed reads vote. Also returns the raw reads, for diagnostics and tests.</summary>
    internal (CyberpunkPrintedCode Code, List<string> ProductReads, List<string> NumberReads) ReadCyberpunkCodeWithReads(byte[] imageData)
    {
        var productReads = new List<string>();
        var numberReads = new List<string>();
        if (!_ocrAvailable) return (CyberpunkPrintedCode.Empty, productReads, numberReads);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            PageSegMode[] modes = [PageSegMode.SingleLine, PageSegMode.SingleWord];

            var productVotes = new Dictionary<(string Product, string SetCode, string? Variant), int>();
            var productLines = CyberpunkCodeReader.RenderProductLines(bitmap);
            try
            {
                foreach (var line in productLines)
                    foreach (var psm in modes)
                    {
                        var (text, _) = RunOcr(line, psm, CyberpunkCodeReader.ProductWhitelist);
                        productReads.Add(text);
                        if (CyberpunkCodeReader.ParseProduct(text) is { } p)
                            productVotes[p] = productVotes.GetValueOrDefault(p) + 1;
                    }
            }
            finally
            {
                foreach (var line in productLines) line.Dispose();
            }

            var numberVotes = new Dictionary<(string Number, bool Beta), int>();
            var numberLines = CyberpunkCodeReader.RenderNumberLines(bitmap);
            try
            {
                foreach (var line in numberLines)
                    foreach (var psm in modes)
                    {
                        var (text, _) = RunOcr(line, psm, CyberpunkCodeReader.NumberWhitelist);
                        numberReads.Add(text);
                        if (CyberpunkCodeReader.ParseNumber(text) is { } n)
                            numberVotes[n] = numberVotes.GetValueOrDefault(n) + 1;
                    }
            }
            finally
            {
                foreach (var line in numberLines) line.Dispose();
            }

            // Most votes wins; a read with the variant beats the same set without it.
            var product = productVotes.Count == 0 ? ((string, string, string?)?)null
                : productVotes.OrderByDescending(v => v.Value).ThenByDescending(v => v.Key.Variant is not null).First().Key;
            var number = numberVotes.Count == 0 ? ((string, bool)?)null
                : numberVotes.OrderByDescending(v => v.Value).First().Key;

            var code = new CyberpunkPrintedCode(product?.Item1, product?.Item2, product?.Item3, number?.Item1, number?.Item2 ?? false);
            _logger.LogInformation("Cyberpunk code read: {Product} {Set} [{Variant}] {Number} (product reads: {ProductReads}; number reads: {NumberReads})",
                code.Product, code.SetCode, code.Variant, code.CatalogNumber,
                string.Join(" | ", productReads), string.Join(" | ", numberReads));
            return (code, productReads, numberReads);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cyberpunk code read failed");
            return (CyberpunkPrintedCode.Empty, productReads, numberReads);
        }
    }

    public Task<LorcanaPrintedCode> ReadLorcanaCodeAsync(byte[] imageData)
        => Task.Run(() => ReadLorcanaCodeWithReads(imageData).Code);

    /// <summary>Reads a Disney Lorcana card's collector line ("54/204 • EN • 1", see
    /// <see cref="LorcanaCodeReader"/>). Each crop is binarized (the white-on-black text becomes black on
    /// white) and read as one line; the parsed reads vote on (number, set) and, separately, on the
    /// language. A landscape image (a Location turned upright) is read in <see cref="LorcanaCodeReader.LandscapeRegions"/>.
    /// The winner comes back with the other parsed reads as <see cref="LorcanaPrintedCode.Alternates"/> (a digit
    /// often reads differently on one crop, and the image settles it). Also returns the raw reads, for
    /// diagnostics and tests.</summary>
    internal (LorcanaPrintedCode Code, List<string> Reads) ReadLorcanaCodeWithReads(byte[] imageData)
    {
        var reads = new List<string>();
        if (!_ocrAvailable) return (LorcanaPrintedCode.Empty, reads);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            // Insertion order breaks vote ties: the tight crop reads most reliably.
            var votes = new Dictionary<(string Number, string Set), int>();
            var languageVotes = new Dictionary<string, int>();

            void ReadRegions((double X, double Y, double W, double H)[] regions)
            {
                foreach (var region in regions)
                {
                    var rect = ToPixelRect(region, bitmap.Width, bitmap.Height);
                    if (rect.Width < 10 || rect.Height < 5) continue;
                    using var crop = ImageOps.Crop(bitmap, rect);
                    using var binary = BinarizeOtsu(crop, CollectorBinarizeTargetWidth);
                    var (text, _) = RunOcr(binary, PageSegMode.SingleLine, LorcanaCodeReader.Whitelist);
                    reads.Add(text);
                    if (LorcanaCodeReader.Parse(text) is not { Number: { } number, SetCode: { } set } parsed) continue;
                    votes[(number, set)] = votes.GetValueOrDefault((number, set)) + 1;
                    if (parsed.Language is { } lang) languageVotes[lang] = languageVotes.GetValueOrDefault(lang) + 1;
                }
            }

            ReadRegions(LorcanaCodeReader.RegionsFor(bitmap.Width, bitmap.Height));

            if (votes.Count == 0)
            {
                _logger.LogDebug("Lorcana collector line not read (reads: {Reads})", string.Join(" | ", reads));
                return (LorcanaPrintedCode.Empty, reads);
            }
            var ranked = votes.OrderByDescending(v => v.Value).Select(v => v.Key).ToList();
            var language = languageVotes.Count == 0 ? null : languageVotes.OrderByDescending(v => v.Value).First().Key;
            var code = new LorcanaPrintedCode(ranked[0].Number, language, ranked[0].Set)
            {
                Alternates = ranked.Skip(1).Select(r => new LorcanaPrintedCode(r.Number, language, r.Set)).ToList(),
            };
            _logger.LogInformation("Lorcana collector line read: {Number} {Language} set {Set} (reads: {Reads})",
                code.Number, code.Language, code.SetCode, string.Join(" | ", reads));
            return (code, reads);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lorcana collector line read failed");
            return (LorcanaPrintedCode.Empty, reads);
        }
    }

    public Task<IReadOnlyList<string>> ReadGundamNumbersAsync(byte[] imageData)
        => Task.Run(() => (IReadOnlyList<string>)ReadGundamNumbersWithReads(imageData).Numbers);

    /// <summary>How a Gundam number region is prepared: the number is white on the dark tab, so the min channel
    /// inverted (white ink stays bright in every channel, the coloured art beside it doesn't), the same thresholded,
    /// or Otsu's two tones.</summary>
    internal enum GundamInk { MinChannel, MinChannelThreshold, Otsu }

    /// <summary>The passes over <see cref="GundamNumberReader.Regions"/>, as (region index, preparation).</summary>
    internal static readonly (int Region, GundamInk Ink)[] GundamPasses =
    [
        (0, GundamInk.MinChannel), (0, GundamInk.MinChannelThreshold), (0, GundamInk.Otsu),
        (1, GundamInk.MinChannel), (1, GundamInk.MinChannelThreshold),
    ];

    // Passes agreeing on a number this often (votes) settle it.
    private const double GundamSettledVotes = 2.0;

    // The number's glyphs are scaled to about this height (px) before reading.
    private const int GundamTextHeight = 64;

    /// <summary>Reads a Gundam Card Game card's number (see <see cref="GundamNumberReader"/>) in several passes:
    /// every number a read may mean gets a vote (the token as read a full one, its look-alike variants less), and
    /// the numbers come back by vote. Also returns the raw reads.</summary>
    internal (List<string> Numbers, List<string> Reads) ReadGundamNumbersWithReads(byte[] imageData,
        IReadOnlyList<(int Region, GundamInk Ink)>? passes = null, string? whitelist = GundamNumberReader.Whitelist)
    {
        var reads = new List<string>();
        if (!_ocrAvailable) return ([], reads);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            if (bitmap.Width > bitmap.Height) return ([], reads);
            var votes = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var (region, ink) in passes ?? GundamPasses)
            {
                var r = GundamNumberReader.Regions[region];
                var rect = ToPixelRect(r, bitmap.Width, bitmap.Height);
                if (rect.Width < 10 || rect.Height < 5) continue;
                using var crop = ImageOps.Crop(bitmap, rect);
                // The glyphs fill about GundamNumberReader.TextShare of the region's height.
                double scale = GundamTextHeight / (rect.Height * GundamNumberReader.TextShare[region]);
                using var prepared = ink switch
                {
                    GundamInk.Otsu => BinarizeOtsu(crop, (int)Math.Round(crop.Width * scale)),
                    GundamInk.MinChannelThreshold => SwuPrepare(crop, scale, SwuInk.MinChannelThreshold),
                    _ => SwuPrepare(crop, scale, SwuInk.MinChannel),
                };
                using var padded = PadWhite(prepared, 20);
                var (text, _) = RunOcr(padded, PageSegMode.SingleLine, whitelist);
                reads.Add(text.ReplaceLineEndings(" "));
                var numbers = GundamNumberReader.Numbers(text);
                for (var i = 0; i < numbers.Count; i++)
                    votes[numbers[i]] = votes.GetValueOrDefault(numbers[i]) + (i == 0 ? 1.0 : 0.5);
                if (votes.Count > 0 && votes.Values.Max() >= GundamSettledVotes) break;
            }
            var byVote = votes.OrderByDescending(v => v.Value).Select(v => v.Key).ToList();
            if (byVote.Count > 0)
                _logger.LogInformation("Gundam number read: {Numbers} (reads: {Reads})",
                    string.Join(", ", byVote.Take(6)), string.Join(" | ", reads));
            else
                _logger.LogDebug("Gundam number not read (reads: {Reads})", string.Join(" | ", reads));
            return (byVote, reads);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Gundam number read failed");
            return ([], reads);
        }
    }

    public Task<IReadOnlyList<string>> ReadDigimonNumbersAsync(byte[] imageData)
        => Task.Run(() => (IReadOnlyList<string>)ReadDigimonNumbersWithReads(imageData).Numbers);

    /// <summary>How a Digimon number region is prepared: dark ink kept (grey), white ink turned dark (min channel),
    /// or Otsu's two tones.</summary>
    internal enum DigimonInk { Gray, MinChannel, Otsu }

    /// <summary>The passes over <see cref="DigimonNumberReader.Regions"/>, as (region index, preparation).</summary>
    /// <summary>The passes over <see cref="DigimonNumberReader.Regions"/>, as (region index, preparation). Tuned on
    /// 48 TCGplayer card images (BT1 to BT26, starters, EX, promos; 44 read): Otsu on the block reads the most, grey
    /// and min channel take the dark- and the white-ink frames, and the band reads a few the block misses.</summary>
    internal static readonly (int Region, DigimonInk Ink)[] DigimonPasses =
    [
        (0, DigimonInk.Otsu), (0, DigimonInk.MinChannel), (0, DigimonInk.Gray),
        (1, DigimonInk.Gray), (1, DigimonInk.MinChannel),
    ];

    // The block's passes agreeing on a number this often (votes) settle it: the band isn't read.
    private const double DigimonSettledVotes = 2.0;

    /// <summary>Reads a Digimon Card Game card's number (see <see cref="DigimonNumberReader"/>) in several passes:
    /// every number a read may mean gets a vote (the token as read a full one, its look-alike variants less), and
    /// the numbers come back by vote. Also returns the raw reads.</summary>
    internal (List<string> Numbers, List<string> Reads) ReadDigimonNumbersWithReads(byte[] imageData,
        IReadOnlyList<(int Region, DigimonInk Ink)>? passes = null, string? whitelist = DigimonNumberReader.Whitelist)
    {
        var reads = new List<string>();
        if (!_ocrAvailable) return ([], reads);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            if (bitmap.Width > bitmap.Height) return ([], reads);
            var votes = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var (region, ink) in passes ?? DigimonPasses)
            {
                var rect = ToPixelRect(DigimonNumberReader.Regions[region], bitmap.Width, bitmap.Height);
                if (rect.Width < 10 || rect.Height < 5) continue;
                using var crop = ImageOps.Crop(bitmap, rect);
                using var prepared = ink switch
                {
                    DigimonInk.MinChannel => SwuPrepare(crop, (double)CollectorBinarizeTargetWidth / crop.Width, SwuInk.MinChannel),
                    DigimonInk.Otsu => BinarizeOtsu(crop, CollectorBinarizeTargetWidth),
                    _ => UpscaleGray(crop, CollectorBinarizeTargetWidth, 1.7f),
                };
                using var padded = PadWhite(prepared, 20);
                var (text, _) = RunOcr(padded, PageSegMode.SparseText, whitelist);
                reads.Add(text.ReplaceLineEndings(" "));
                var numbers = DigimonNumberReader.Numbers(text);
                for (var i = 0; i < numbers.Count; i++)
                    votes[numbers[i]] = votes.GetValueOrDefault(numbers[i]) + (i == 0 ? 1.0 : 0.5);
                if (region == 0 && votes.Count > 0 && votes.Values.Max() >= DigimonSettledVotes) break;
            }
            var byVote = votes.OrderByDescending(v => v.Value).Select(v => v.Key).ToList();
            if (byVote.Count > 0)
                _logger.LogInformation("Digimon number read: {Numbers} (reads: {Reads})",
                    string.Join(", ", byVote.Take(6)), string.Join(" | ", reads));
            else
                _logger.LogDebug("Digimon number not read (reads: {Reads})", string.Join(" | ", reads));
            return (byVote, reads);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Digimon number read failed");
            return ([], reads);
        }
    }

    public Task<DragonBallSuperNumberRead> ReadDragonBallSuperNumberAsync(byte[] imageData) => Task.Run(() =>
    {
        try
        {
            using var card = ImageOps.Decode(imageData);
            var read = DragonBallSuperNumberReader.Read(card);
            _logger.LogInformation("Dragon Ball Super number read: {Numbers} (agreement {Agreement:F2})",
                read.Numbers.Count == 0 ? "none" : string.Join(", ", read.Numbers), read.Agreement);
            return read;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Dragon Ball Super number read failed");
            return DragonBallSuperNumberRead.Empty;
        }
    });

    public Task<FleshAndBloodPrintedCode> ReadFleshAndBloodCodeAsync(byte[] imageData)
        => Task.Run(() => ReadFleshAndBloodCodeWithReads(imageData).Code);

    // The passes over the Flesh and Blood line, as (text-band height in px after scaling, preparation).
    private static readonly (int Height, SwuInk Ink)[] FleshAndBloodPasses =
        [(48, SwuInk.MinChannel), (48, SwuInk.Otsu), (64, SwuInk.MinChannel), (64, SwuInk.MinChannelThreshold)];

    /// <summary>Reads a Flesh and Blood card's bottom line (see <see cref="FleshAndBloodCodeReader"/>): the line is
    /// found in the bottom band, then read in a few passes; every number a read could be gets a vote (the first, as
    /// read, a full one; the shorter-prefix fallbacks less), and the language votes apart. Also returns the raw
    /// reads.</summary>
    internal (FleshAndBloodPrintedCode Code, List<string> Reads) ReadFleshAndBloodCodeWithReads(byte[] imageData)
    {
        var reads = new List<string>();
        if (!_ocrAvailable) return (FleshAndBloodPrintedCode.Empty, reads);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            var votes = new Dictionary<string, double>(StringComparer.Ordinal);
            var languageVotes = new Dictionary<string, int>(StringComparer.Ordinal);
            var pitchRect = ToPixelRect(FleshAndBloodCodeReader.PitchArea, bitmap.Width, bitmap.Height);
            string? pitch;
            using (var pitchCrop = ImageOps.Crop(bitmap, pitchRect))
                pitch = FleshAndBloodCodeReader.ReadPitch(ImageOps.GetBgra(pitchCrop), pitchCrop.Width, pitchCrop.Height);
            var empty = new FleshAndBloodPrintedCode([], null, pitch);
            var area = ToPixelRect(FleshAndBloodCodeReader.SearchArea, bitmap.Width, bitmap.Height);
            using var areaCrop = ImageOps.Crop(bitmap, area);
            if (FleshAndBloodCodeReader.FindLine(ImageOps.GetBgra(areaCrop), areaCrop.Width, areaCrop.Height) is not { } line)
            {
                _logger.LogDebug("Flesh and Blood code line not found (pitch {Pitch})", pitch);
                return (empty, reads);
            }
            using var crop = ImageOps.Crop(areaCrop, new Rectangle(line.X, line.Y, line.Width, line.Height));
            foreach (var pass in FleshAndBloodPasses)
            {
                using var prepared = SwuPrepare(crop, (double)pass.Height / line.Height, pass.Ink);
                using var padded = PadWhite(prepared, 20);
                var words = RunOcrWords(padded, PageSegMode.SingleLine, FleshAndBloodCodeReader.Whitelist);
                var text = string.Join(' ', words.Select(w => w.Text));
                reads.Add(text);
                var numbers = FleshAndBloodCodeReader.Numbers(text);
                for (var i = 0; i < numbers.Count; i++)
                    votes[numbers[i]] = votes.GetValueOrDefault(numbers[i]) + (i == 0 ? 1.0 : 0.5);
                if (FleshAndBloodCodeReader.Language(text) is { } lang)
                    languageVotes[lang] = languageVotes.GetValueOrDefault(lang) + 1;

                // With letters allowed Tesseract reads this font's 8 and 9 as 'S' (→ 5) or 0: the number word's
                // last three glyphs are read again as digits only, and that read counts most.
                foreach (var (word, box) in words)
                {
                    if (FleshAndBloodCodeReader.Numbers(word) is not [var asRead, ..]) continue;
                    var margin = box.Height / 4;
                    var left = LastGlyphsStart(padded, box, 3)
                               ?? box.Right - (int)Math.Ceiling(box.Width * Math.Min(1.0, 3.0 / Math.Max(1, word.Length)));
                    var digitsBox = Rectangle.FromLTRB(Math.Max(0, left - 2),
                        Math.Max(0, box.Top - margin), Math.Min(padded.Width, box.Right + margin),
                        Math.Min(padded.Height, box.Bottom + margin));
                    using var digitsCrop = ImageOps.Crop(padded, digitsBox);
                    using var digitsPadded = PadWhite(digitsCrop, 20);
                    var (digitsText, _) = RunOcr(digitsPadded, PageSegMode.SingleLine, "0123456789");
                    var digits = new string(digitsText.Where(char.IsDigit).ToArray());
                    reads.Add("#" + digitsText);
                    if (digits.Length < 3) continue;
                    var number = asRead[..^3] + digits[^3..];
                    votes[number] = votes.GetValueOrDefault(number) + 1.5;
                }
            }

            if (votes.Count == 0)
            {
                _logger.LogDebug("Flesh and Blood code line not read (pitch {Pitch}; reads: {Reads})", pitch, string.Join(" | ", reads));
                return (empty, reads);
            }
            var numbersByVote = votes.OrderByDescending(v => v.Value).Select(v => v.Key).ToList();
            var language = languageVotes.Count == 0 ? null : languageVotes.OrderByDescending(v => v.Value).First().Key;
            var code = new FleshAndBloodPrintedCode(numbersByVote, language, pitch);
            _logger.LogInformation("Flesh and Blood code line read: {Numbers} {Language}, pitch {Pitch} (reads: {Reads})",
                string.Join(", ", numbersByVote), language, pitch, string.Join(" | ", reads));
            return (code, reads);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Flesh and Blood code line read failed");
            return (FleshAndBloodPrintedCode.Empty, reads);
        }
    }

    public Task<StarWarsUnlimitedPrintedCode> ReadStarWarsUnlimitedCodeAsync(byte[] imageData)
        => Task.Run(() => ReadStarWarsUnlimitedCodeWithReads(imageData).Code);

    // How a Star Wars: Unlimited code-line crop is prepared for Tesseract (see SwuPrepare).
    private enum SwuInk { Otsu, MinChannel, MinChannelThreshold }

    // The passes over the line, the number and the set + language, as (text height in px, preparation). Tuned
    // on 87 fi-8170 scans: the min-channel passes read the number best (white ink stays bright in every channel
    // while the coloured rarity icon and frame go dark); Otsu reads the set code best. Each alone gets ~85% of
    // numbers; together the right number is among the reads for every card that prints one.
    private static readonly (double Height, SwuInk Ink)[] SwuNumberPasses =
        [(70, SwuInk.MinChannel), (90, SwuInk.MinChannel), (50, SwuInk.MinChannel)];
    private static readonly (double Height, SwuInk Ink)[] SwuSetPasses =
        [(90, SwuInk.Otsu), (70, SwuInk.Otsu), (70, SwuInk.MinChannelThreshold)];

    /// <summary>Reads a Star Wars: Unlimited card's bottom-right code line ("TWI • EN [rarity] 080/257", see
    /// <see cref="StarWarsUnlimitedCodeReader"/>). The line's runs (set + language, rarity icon, number) are found
    /// on the scan; the whole line and the number are read with the <see cref="SwuNumberPasses"/>, the set part
    /// with the <see cref="SwuSetPasses"/>. The parses vote separately on the set (+ language) and the number;
    /// every other number read rides along as an alternate. Fixed whole-line crops stand in when the runs
    /// can't be found. Also returns the raw reads, for diagnostics and tests.</summary>
    internal (StarWarsUnlimitedPrintedCode Code, List<string> Reads) ReadStarWarsUnlimitedCodeWithReads(byte[] imageData)
    {
        var reads = new List<string>();
        if (!_ocrAvailable) return (StarWarsUnlimitedPrintedCode.Empty, reads);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            var setVotes = new Dictionary<(string Set, string Language), int>();
            var numberVotes = new Dictionary<(string Number, string? Total), int>();

            string Read(Rectangle rect, int textHeight, (double Height, SwuInk Ink) pass, string whitelist)
            {
                using var crop = ImageOps.Crop(bitmap, rect);
                using var prepared = SwuPrepare(crop, pass.Height / Math.Max(1, textHeight), pass.Ink);
                using var padded = PadWhite(prepared, prepared.Height / 2);
                var (text, _) = RunOcr(padded, PageSegMode.SingleLine, whitelist);
                reads.Add(text);
                return text;
            }
            void VoteSet(string text)
            {
                if (StarWarsUnlimitedCodeReader.ParseSet(text) is { } set) setVotes[set] = setVotes.GetValueOrDefault(set) + 1;
            }
            void VoteNumber(string text, bool numberRun = false)
            {
                (string, string?)? n = StarWarsUnlimitedCodeReader.ParseNumber(text) is { } read ? read : null;
                // A number printed without a total (a foil's "721"): the number run read alone, or the end of a
                // whole-line read.
                n ??= numberRun ? StarWarsUnlimitedCodeReader.ParseBareNumber(text) : StarWarsUnlimitedCodeReader.ParseLineBareNumber(text);
                if (n is { } key) numberVotes[key] = numberVotes.GetValueOrDefault(key) + 1;
            }

            var area = ToPixelRect(StarWarsUnlimitedCodeReader.SearchArea, bitmap.Width, bitmap.Height);
            List<StarWarsUnlimitedCodeReader.Segment> segments;
            using (var areaCrop = ImageOps.Crop(bitmap, area))
                segments = StarWarsUnlimitedCodeReader.FindSegments(ImageOps.GetBgra(areaCrop), areaCrop.Width, areaCrop.Height, bitmap.Width);

            if (segments.Count >= 2)
            {
                var band = segments[0];
                int textHeight = band.Y1 - band.Y0 + 1;
                int padY = Math.Max(2, textHeight * 4 / 10), padX = Math.Max(2, bitmap.Width * 4 / 1000);
                Rectangle Span(int first, int last) => Rectangle.FromLTRB(
                    Math.Max(0, area.X + segments[first].X0 - padX), Math.Max(0, area.Y + band.Y0 - padY),
                    Math.Min(bitmap.Width, area.X + segments[last].X1 + padX + 1), Math.Min(bitmap.Height, area.Y + band.Y1 + padY + 1));

                // Number = the last run; set + language = the runs before the rarity icon (the run before the
                // number), or the first run when there's no separate icon run.
                var line = Span(0, segments.Count - 1);
                var number = Span(segments.Count - 1, segments.Count - 1);
                var set = Span(0, segments.Count >= 3 ? segments.Count - 3 : 0);
                foreach (var pass in SwuNumberPasses)
                {
                    var text = Read(line, textHeight, pass, StarWarsUnlimitedCodeReader.LineWhitelist);
                    VoteNumber(text);
                    VoteSet(text);
                    VoteNumber(Read(number, textHeight, pass, StarWarsUnlimitedCodeReader.NumberWhitelist), numberRun: true);
                }
                foreach (var pass in SwuSetPasses)
                    VoteSet(Read(set, textHeight, pass, StarWarsUnlimitedCodeReader.SetWhitelist));
            }

            if (setVotes.Count == 0 || numberVotes.Count == 0)
                foreach (var region in StarWarsUnlimitedCodeReader.FallbackRegions)
                {
                    var rect = ToPixelRect(region, bitmap.Width, bitmap.Height);
                    if (rect.Width < 10 || rect.Height < 5) continue;
                    var text = Read(rect, rect.Height * 6 / 10, SwuNumberPasses[0], StarWarsUnlimitedCodeReader.LineWhitelist);
                    VoteSet(text);
                    VoteNumber(text);
                }

            var bestSet = setVotes.Count == 0 ? ((string, string)?)null : setVotes.OrderByDescending(v => v.Value).First().Key;
            // Most votes first; on a tie a read with its total, which says more.
            var numbers = numberVotes.OrderByDescending(v => v.Value).ThenBy(v => v.Key.Total is null)
                .Select(v => v.Key).ToList();
            var code = new StarWarsUnlimitedPrintedCode(bestSet?.Item1, bestSet?.Item2,
                numbers.Count > 0 ? numbers[0].Number : null, numbers.Count > 0 ? numbers[0].Total : null)
            {
                AlternateNumbers = numbers.Skip(1).Select(n => n.Total is null ? n.Number : $"{n.Number}/{n.Total}").ToList(),
            };
            if (code.Number is null)
                _logger.LogDebug("Star Wars: Unlimited code line not read (reads: {Reads})", string.Join(" | ", reads));
            else
                _logger.LogInformation("Star Wars: Unlimited code line read: {Set} {Language} {Number} (alternates {Alternates}; reads: {Reads})",
                    code.SetCode, code.Language, code.CatalogNumber, string.Join(", ", code.AlternateNumbers), string.Join(" | ", reads));
            return (code, reads);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Star Wars: Unlimited code line read failed");
            return (StarWarsUnlimitedPrintedCode.Empty, reads);
        }
    }

    public Task<IReadOnlyList<string>> ReadSorceryNamesAsync(byte[] imageData)
        => Task.Run(() => (IReadOnlyList<string>)ReadSorceryNamesWithVariants(imageData).Select(r => r.Text).Distinct().ToList());

    // How a Sorcery name crop is prepared: as scanned (upscaled colour), and as a light-ink mask (the names are
    // light glyphs outlined in black on a coloured bar or over the art).
    internal enum SorceryPrepare { Color, LightInk }

    /// <summary>Reads a Sorcery: Contested Realm card's name wherever it may be printed (see
    /// <see cref="SorceryNameReader"/>): the title bar and a Site's sideways name bar, with the card as scanned and
    /// turned half way, each crop read as scanned and as a light-ink mask. Every read with some letters is
    /// returned (upright title first); the catalog decides which named a card.</summary>
    internal List<(string Text, int Orientation, bool Site, SorceryPrepare Prepare)> ReadSorceryNamesWithVariants(byte[] imageData)
    {
        var reads = new List<(string, int, bool, SorceryPrepare)>();
        if (!_ocrAvailable) return reads;
        try
        {
            using var scan = CropToCard(ImageOps.Decode(imageData));
            using var card = ImageOps.Rotate(scan, SorceryNameReader.ToPortrait(scan.Width, scan.Height));
            foreach (var orientation in SorceryNameReader.Orientations)
            {
                using var oriented = ImageOps.Rotate(card, orientation);
                foreach (var (site, region) in SorceryNameReader.TitleRegions.Select(r => (false, r))
                             .Append((true, SorceryNameReader.SiteNameRegion)))
                {
                    // A Site is read landscape: a quarter turn back puts its name bar along the bottom, upright.
                    using var view = ImageOps.Rotate(oriented, site ? 270 : 0);
                    var rect = ToPixelRect(region, view.Width, view.Height);
                    if (rect.Width < 10 || rect.Height < 10) continue;
                    using var crop = ImageOps.Crop(view, rect);
                    foreach (var prepare in new[] { SorceryPrepare.Color, SorceryPrepare.LightInk })
                    {
                        using var prepared = prepare == SorceryPrepare.Color
                            ? UpscaleColor(crop, SorceryNameReader.ReadWidth)
                            : InkMask(crop, SorceryNameReader.ReadWidth, IsLightInk, clean: true, levels: true);
                        if (SorceryNameReader.Clean(RunOcr(prepared, PageSegMode.SingleLine, null).Text) is { } text)
                            reads.Add((text, orientation, site, prepare));
                    }
                }
            }
            _logger.LogDebug("Sorcery name reads: {Reads}", string.Join(" | ", reads.Select(r => r.Item1)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Sorcery name read failed");
        }
        return reads;
    }

    public Task<PokemonPrintedCode> ReadPokemonCodeAsync(byte[] imageData)
        => Task.Run(() => ReadPokemonCodeWithReads(imageData).Code);

    // Passes over the set-code box: the box height it's scaled to, and how far above Otsu's threshold a pixel
    // must be to count as (white) letter — the JPEG bleeds the letters into each other at Otsu's own level.
    private static readonly (int Height, double Bias)[] PokemonSetPasses = [(70, 0.35), (50, 0.2), (90, 0.5)];
    // Box heights (px) the number crops are scaled to, one per crop.
    private static readonly int[] PokemonNumberHeights = [60, 80, 50];
    // When the number's ink can't be traced: where it ends, in box heights right of the box. It starts ~0.55 box
    // heights after it and runs to ~4.2; the rarity symbol follows from ~4.6 and would read as a junk digit.
    private static readonly double[] PokemonNumberEnds = [4.35, 4.15, 4.45];

    /// <summary>Reads a Scarlet &amp; Violet-era Pokémon card's bottom-left code line ("[H] [SCR EN] 017/142", see
    /// <see cref="PokemonCodeReader"/>). The black set-code box is found on the scan; the set code is read inside
    /// it (white on black, binarized to black on white) and the number from the band right of it (dark ink: the
    /// brightest channel, so the type-coloured background goes white). The parses vote separately on the set
    /// (+ language) and the number; every other number read rides along as an alternate. No box, no read.
    /// Also returns the raw reads, for diagnostics and tests.</summary>
    internal (PokemonPrintedCode Code, List<string> Reads) ReadPokemonCodeWithReads(byte[] imageData)
    {
        var reads = new List<string>();
        if (!_ocrAvailable) return (PokemonPrintedCode.Empty, reads);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            if (bitmap.Width > bitmap.Height) return (PokemonPrintedCode.Empty, reads);

            var area = ToPixelRect(PokemonCodeReader.SearchArea, bitmap.Width, bitmap.Height);
            PokemonCodeReader.Box? found;
            using (var areaCrop = ImageOps.Crop(bitmap, area))
                found = PokemonCodeReader.FindSetBox(ImageOps.GetBgra(areaCrop), areaCrop.Width, areaCrop.Height, bitmap.Height);
            if (found is not { } box)
            {
                _logger.LogDebug("Pokémon code line: no set-code box found");
                return (PokemonPrintedCode.Empty, reads);
            }

            var setVotes = new Dictionary<(string Set, string? Language), double>();
            var numberVotes = new Dictionary<(string Number, string? Total), double>();
            int h = box.Height;

            // The letters sit inside the box's rounded rim: an inset crop keeps the rim's corners out of the read.
            int insetX = Math.Max(1, h * 12 / 100), insetY = Math.Max(1, h * 10 / 100);
            var setRect = new Rectangle(area.X + box.X0 + insetX, area.Y + box.Y0 + insetY,
                Math.Max(1, box.Width - 2 * insetX), Math.Max(1, h - 2 * insetY));
            foreach (var (target, bias) in PokemonSetPasses)
            {
                using var crop = ImageOps.Crop(bitmap, setRect);
                using var prepared = PokemonBoxPrepare(crop, (double)target / h, bias, box.Inverted);
                using var padded = PadWhite(prepared, prepared.Height / 2);
                var (text, _) = RunOcr(padded, PageSegMode.SingleLine, PokemonCodeReader.SetWhitelist);
                reads.Add(text);
                // A whole code outweighs two-letter reads (a thin letter lost) of it.
                if (PokemonCodeReader.ParseSet(text) is { } set)
                    setVotes[set] = setVotes.GetValueOrDefault(set) + (set.Set.Length < 3 ? 0.4 : 1);
            }

            int padY = Math.Max(1, h * 15 / 100);
            int numberTop = Math.Max(0, area.Y + box.Y0 - padY);
            int numberBottom = Math.Min(bitmap.Height, area.Y + box.Y1 + padY + 1);
            // The crops to read the number in: around the run of ink found after the box, then (or else) ending at
            // fixed distances from the box.
            List<Rectangle> NumberCrops((int Start, int End)? span)
            {
                var list = new List<Rectangle>();
                if (span is { } s)
                {
                    int pad = Math.Max(1, h * 2 / 10);
                    list.Add(Rectangle.FromLTRB(Math.Max(0, s.Start - pad), numberTop, Math.Min(bitmap.Width, s.End + pad + 1), numberBottom));
                    list.Add(Rectangle.FromLTRB(Math.Max(0, s.Start - pad), numberTop, Math.Min(bitmap.Width, s.End + pad / 2 + 1), numberBottom));
                }
                int left = area.X + box.X1 + Math.Max(1, h / 4);
                foreach (var end in PokemonNumberEnds)
                    list.Add(Rectangle.FromLTRB(left, numberTop, Math.Min(bitmap.Width, area.X + box.X1 + (int)Math.Round(end * h)), numberBottom));
                return list;
            }

            // How the number is printed: beside a white box, dark on a white backing or white on the dark band;
            // beside a dark box, dark — but some dark-band cards outline a dark box in white and print the number
            // white on the band, so with no dark run of ink after a dark box a light one is tried too.
            var span = PokemonCodeReader.FindNumberSpan(bitmap, area.X + box.X1 + 1, area.Y + box.Y0, area.Y + box.Y1, h, box.Inverted);
            var layouts = new List<(List<Rectangle> Crops, PokemonInk Ink)>();
            if (box.Inverted)
            {
                var crops = NumberCrops(span);
                layouts.Add((crops, PokemonInk.DarkOnBacking));
                layouts.Add((crops, PokemonInk.Light));
            }
            else
            {
                layouts.Add((NumberCrops(span), PokemonInk.Dark));
                if (span is null && PokemonCodeReader.FindNumberSpan(bitmap, area.X + box.X1 + 1, area.Y + box.Y0, area.Y + box.Y1, h, inverted: true) is { } light)
                    layouts.Add((NumberCrops(light), PokemonInk.Light));
            }

            // Tesseract reads the italic "1" as "7" all too often: read the glyphs against the digit templates too
            // (sheared upright). A whole read weighs more than one Tesseract pass; a part read ("07?/08?") backs the
            // Tesseract reads that fit it. The layout whose glyphs read best is the one Tesseract reads too.
            string? glyphs = null;
            var (numberCrops, ink) = layouts[0];
            foreach (var layout in layouts)
            {
                if (layout.Crops[0].Width < h) continue;
                using var crop = ImageOps.Crop(bitmap, layout.Crops[0]);
                var read = ReadPokemonGlyphs(crop, (double)PokemonGlyphHeight / h, layout.Ink);
                if (glyphs is null || KnownGlyphs(read) > KnownGlyphs(glyphs)) (glyphs, numberCrops, ink) = (read, layout.Crops, layout.Ink);
            }
            if (glyphs is not null)
            {
                reads.Add($"glyphs:{glyphs}");
                if (!glyphs.Contains('?') && PokemonCodeReader.ParseNumber(glyphs) is { } g)
                    numberVotes[g] = numberVotes.GetValueOrDefault(g) + PokemonGlyphVotes;
            }

            for (int i = 0; i < numberCrops.Count && i < PokemonNumberHeights.Length; i++)
            {
                var rect = numberCrops[i];
                if (rect.Width < h) continue;
                using var crop = ImageOps.Crop(bitmap, rect);
                using var prepared = PokemonNumberPrepare(crop, (double)PokemonNumberHeights[i] / h, ink);
                using var padded = PadWhite(prepared, prepared.Height / 2);
                var (text, _) = RunOcr(padded, PageSegMode.SingleLine, PokemonCodeReader.NumberWhitelist);
                reads.Add(text);
                if (PokemonCodeReader.ParseNumber(text) is { } n) numberVotes[n] = numberVotes.GetValueOrDefault(n) + 1;
            }

            // A read with the total beats the same number without one.
            var numbers = numberVotes
                .OrderByDescending(v => v.Value + (v.Key.Total is null ? 0 : 0.5)
                    + (glyphs is not null && PokemonCodeReader.FitsGlyphs(v.Key.Number, v.Key.Total, glyphs) ? PokemonGlyphFitBonus : 0))
                .Select(v => v.Key).ToList();
            var bestSet = setVotes.Count == 0 ? ((string, string?)?)null
                : setVotes.OrderByDescending(v => v.Value + (v.Key.Language is null ? 0 : 0.5)).First().Key;
            var code = new PokemonPrintedCode(bestSet?.Item1, bestSet?.Item2,
                numbers.Count > 0 ? numbers[0].Number : null, numbers.Count > 0 ? numbers[0].Total : null)
            {
                AlternateNumbers = numbers.Skip(1).Select(n => n.Total is null ? n.Number : $"{n.Number}/{n.Total}").ToList(),
            };
            if (code.Number is null)
                _logger.LogDebug("Pokémon code line not read (reads: {Reads})", string.Join(" | ", reads));
            else
                _logger.LogInformation("Pokémon code line read: {Set} {Language} {Number} (alternates {Alternates}; reads: {Reads})",
                    code.SetCode, code.Language, code.CatalogNumber, string.Join(", ", code.AlternateNumbers), string.Join(" | ", reads));
            return (code, reads);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Pokémon code line read failed");
            return (PokemonPrintedCode.Empty, reads);
        }
    }

    /// <summary>Scales a Pokémon set-code box (white letters on black) and turns it black-on-white: grey, then a
    /// pixel is letter when it is brighter than Otsu's threshold moved <paramref name="bias"/> of the way to white —
    /// or, for a white box with dark letters (<paramref name="darkLetters"/>), darker than it moved that far to black.</summary>
    private static SKBitmap PokemonBoxPrepare(SKBitmap crop, double scale, double bias, bool darkLetters)
    {
        int tw = Math.Max(1, (int)Math.Round(crop.Width * scale));
        using var gray = UpscaleGray(crop, tw, 1.0f);
        var px = ImageOps.GetBgra(gray);
        int total = gray.Width * gray.Height;
        var hist = new int[256];
        for (int i = 0; i < total; i++) hist[px[i * 4 + 2]]++;
        int otsu = OtsuThreshold(hist, total);
        int thr = darkLetters ? otsu - (int)Math.Round(otsu * bias) : otsu + (int)Math.Round((255 - otsu) * bias);
        for (int i = 0; i < total; i++)
        {
            bool letter = darkLetters ? px[i * 4 + 2] < thr : px[i * 4 + 2] > thr;
            byte v = letter ? (byte)0 : (byte)255;
            px[i * 4] = px[i * 4 + 1] = px[i * 4 + 2] = v;
            px[i * 4 + 3] = 255;
        }
        return ImageOps.FromBgra(px, gray.Width, gray.Height);
    }

    /// <summary>How a Pokémon card prints its number: dark on the type-coloured band, dark on a white backing inside
    /// a dark band, or white straight on a dark band.</summary>
    internal enum PokemonInk { Dark, DarkOnBacking, Light }

    private static int KnownGlyphs(string glyphs) => glyphs.Count(c => c != '?');

    /// <summary>The number crop read by digit template (<see cref="PokemonCodeReader.ReadGlyphs"/>), sheared upright.</summary>
    private static string ReadPokemonGlyphs(SKBitmap crop, double scale, PokemonInk inkStyle)
    {
        using var prepared = PokemonNumberPrepare(crop, scale, inkStyle, PokemonGlyphSlant);
        var px = ImageOps.GetBgra(prepared);
        var ink = new bool[prepared.Width * prepared.Height];
        for (int p = 0; p < ink.Length; p++) ink[p] = px[p * 4 + 2] < 128;
        return PokemonCodeReader.ReadGlyphs(ink, prepared.Width, prepared.Height);
    }

    /// <summary>Scales a Pokémon number crop and turns it black-on-white. Dark ink: each pixel's brightest channel
    /// (the ink is dark in every channel, the type-coloured band is bright in at least one), Otsu-thresholded; on a
    /// white backing (<see cref="PokemonInk.DarkOnBacking"/>) only dark pixels with backing above and below them in
    /// their column are ink, which clears the band around it. Light ink: each pixel's darkest channel, brighter than
    /// Otsu's threshold.</summary>
    private static SKBitmap PokemonNumberPrepare(SKBitmap crop, double scale, PokemonInk inkStyle, double slant = PokemonNumberSlant)
    {
        int w = crop.Width, h = crop.Height;
        int th = Math.Max(1, (int)Math.Round(h * scale));
        var px = ImageOps.GetBgra(crop);
        var hist = new int[256];
        var values = new byte[w * h];
        bool light = inkStyle == PokemonInk.Light;
        for (int i = 0, p = 0; i < px.Length; i += 4, p++)
        {
            var value = light
                ? Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]))
                : Math.Max(px[i], Math.Max(px[i + 1], px[i + 2]));
            values[p] = value;
            hist[value]++;
        }
        // On a backing, only pixels between a column's first and last pixel of white backing count, for the
        // threshold too: the dark band around it would pull Otsu's threshold down and thin the digits.
        var inside = new bool[w * h];
        if (inkStyle == PokemonInk.DarkOnBacking)
        {
            Array.Clear(hist);
            for (int x = 0; x < w; x++)
            {
                int top = -1, bottom = -1;
                for (int y = 0; y < h; y++)
                {
                    int i = (y * w + x) * 4;
                    if (Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])) <= 165) continue;
                    if (top < 0) top = y;
                    bottom = y;
                }
                for (int y = top + 1; y < bottom; y++)
                {
                    inside[y * w + x] = true;
                    hist[values[y * w + x]]++;
                }
            }
        }
        else Array.Fill(inside, true);
        int thr = OtsuThreshold(hist, Math.Max(1, hist.Sum()));
        var ink = new bool[w * h];
        for (int p = 0; p < ink.Length; p++) ink[p] = inside[p] && (light ? values[p] > thr : values[p] <= thr);

        for (int i = 0, p = 0; i < px.Length; i += 4, p++)
        {
            byte v = ink[p] ? (byte)0 : (byte)255;
            px[i] = px[i + 1] = px[i + 2] = v;
            px[i + 3] = 255;
        }

        // Shear the lower rows right by the slant (the number is set in italics), so the digits stand upright.
        int extra = (int)Math.Ceiling(h * slant);
        int sw = w + extra;
        var sheared = new byte[sw * h * 4];
        Array.Fill(sheared, (byte)255);
        for (int y = 0; y < h; y++)
        {
            int shift = (int)Math.Round(y * slant);
            Buffer.BlockCopy(px, y * w * 4, sheared, (y * sw + shift) * 4, w * 4);
        }
        using var binary = ImageOps.FromBgra(sheared, sw, h);
        return ImageOps.Resize(binary, Math.Max(1, (int)Math.Round(sw * scale)), th);
    }

    // Tesseract reads the number as printed (shearing it upright gave it junk digits); the template read shears it
    // by the italics' slant (horizontal run per unit of height) at this height.
    private const double PokemonNumberSlant = 0;
    private const double PokemonGlyphSlant = 0.2;
    private const int PokemonGlyphHeight = 60;
    private const double PokemonGlyphVotes = 2.5;
    private const double PokemonGlyphFitBonus = 1;

    /// <summary>Scales a code-line crop by <paramref name="scale"/> and turns it black-on-white: Otsu on luminance,
    /// or the darkest channel inverted (white ink is bright in every channel, coloured frame and icon aren't),
    /// as grey or thresholded.</summary>
    private static SKBitmap SwuPrepare(SKBitmap crop, double scale, SwuInk ink)
    {
        int tw = Math.Max(1, (int)Math.Round(crop.Width * scale)), th = Math.Max(1, (int)Math.Round(crop.Height * scale));
        if (ink == SwuInk.Otsu) return BinarizeOtsu(crop, tw);
        var px = ImageOps.GetBgra(crop);
        for (int i = 0; i < px.Length; i += 4)
        {
            var min = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
            var v = ink == SwuInk.MinChannelThreshold ? (min > 120 ? (byte)0 : (byte)255) : (byte)(255 - min);
            px[i] = px[i + 1] = px[i + 2] = v;
        }
        using var inverted = ImageOps.FromBgra(px, crop.Width, crop.Height);
        return ImageOps.Resize(inverted, tw, th);
    }

    // A white margin around a prepared line: Tesseract misses glyphs that touch the image edge.
    private static SKBitmap PadWhite(SKBitmap source, int margin)
    {
        var padded = ImageOps.Create(source.Width + 2 * margin, source.Height + 2 * margin, SKColors.White);
        ImageOps.DrawOver(padded, source, margin, margin);
        return padded;
    }

    // Yu-Gi-Oh! edition text location varies by frame era:
    //  • Modern (2020+): bottom line next to the password — "{8-digit password} 1st Edition".
    //  • Older reprints (e.g. Legendary Collection): just ABOVE the effect box on the LEFT.
    // Unlimited prints carry NO edition text in either spot, so ANY "Edition" word read here means the
    // card is 1st (or, rarely, Limited) Edition. Both bands are tried; the adjacent password/copyright
    // are harmless (we scan for the word "Edition", not a code). Validated on the 2026091401 batch.
    internal static readonly (double X, double Y, double W, double H)[] YugiohEditionRegions =
    [
        (0.12, 0.934, 0.34, 0.030), // modern: bottom line, right of the password
        (0.05, 0.703, 0.30, 0.034), // older: above the effect box, left side
    ];
    // Back-compat alias for the modern region (used by tests).
    internal static (double X, double Y, double W, double H) YugiohEditionRegion => YugiohEditionRegions[0];

    // The edition text is mixed-case ("1st Edition"), so the whitelist must include lowercase too —
    // an uppercase-only whitelist makes Tesseract misread the lowercase glyphs. ClassifyEdition
    // uppercases before matching.
    private const string EditionWhitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 ";

    public Task<(string? Edition, double Confidence)> DetectYugiohEditionAsync(byte[] imageData)
        => Task.Run(() => DetectYugiohEdition(imageData));

    // Reads the lower-left edition line and classifies it. Returns "1st Edition" / "Limited Edition"
    // when the edition text is present, else null (Unlimited — no edition text is printed).
    private (string? Edition, double Confidence) DetectYugiohEdition(byte[] imageData)
    {
        if (!_ocrAvailable) return (null, 0);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            foreach (var region in YugiohEditionRegions)
            {
                var rect = ToPixelRect(region, bitmap.Width, bitmap.Height);
                if (rect.Width < 10 || rect.Height < 5) continue;

                using var crop = ImageOps.Crop(bitmap, rect);
                // Same cheap-to-aggressive passes as the collector-code path; the text is the same size/finish.
                IEnumerable<(string Text, double Confidence)> Passes()
                {
                    yield return OcrCroppedRegion(bitmap, rect, PageSegMode.SparseText, EditionWhitelist);
                    using var otsu = BinarizeOtsu(crop, CollectorBinarizeTargetWidth);
                    yield return RunOcr(otsu, PageSegMode.SparseText, EditionWhitelist);
                    using var gray = UpscaleGray(crop, CollectorBinarizeTargetWidth, 1.7f);
                    yield return RunOcr(gray, PageSegMode.SparseText, EditionWhitelist);
                }

                foreach (var (text, confidence) in Passes())
                {
                    var edition = ClassifyEdition(text);
                    if (edition is not null)
                    {
                        _logger.LogInformation("Yu-Gi-Oh! edition detected: {Edition} (raw: {Raw}, ocrConf: {Conf:F2})",
                            edition, text.Replace("\n", " ").Trim(), confidence);
                        return (edition, Math.Max(0.9, confidence));
                    }
                }
            }
            return (null, 0);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Yu-Gi-Oh! edition detection failed");
            return (null, 0);
        }
    }

    // Classifies an OCR'd edition line. Tolerant of the usual small-text confusions: matches the robust
    // core "EDITI" and "LIMITE" rather than the full words. Null when no edition marker is present.
    internal static string? ClassifyEdition(string? ocrText)
    {
        if (string.IsNullOrWhiteSpace(ocrText)) return null;
        var upper = System.Text.RegularExpressions.Regex.Replace(ocrText.ToUpperInvariant(), "[^A-Z0-9]", "");
        bool hasEdition = upper.Contains("EDITI") || upper.Contains("DITION") || upper.Contains("EDITON");
        if (!hasEdition) return null;
        if (upper.Contains("LIMITE") || upper.Contains("LIMTE")) return "Limited Edition";
        return "1st Edition";
    }

    // Yields OCR (text, confidence) for a region: plain when Binarize is off, else both the Otsu
    // binarization and a high-contrast grayscale pass (each wins on different card finishes).
    private IEnumerable<(string Text, double Confidence)> ReadRegion(SKBitmap bitmap, Rectangle rect, OcrCollectorSpec spec)
    {
        var psm = ResolvePsm(spec);
        if (!spec.Binarize)
        {
            yield return OcrCroppedRegion(bitmap, rect, psm, spec.Whitelist);
            yield break;
        }

        using var crop = ImageOps.Crop(bitmap, rect);
        // For block/multi-line crops (FFTCG), add a plain upscaled pass: on codes printed over
        // artwork (no light footer, e.g. FFTCG full-art) the raw crop often reads cleaner than a
        // binarization the busy background corrupts. Scoring keeps whichever pass is best-shaped.
        // Skipped for single-line specs (Yu-Gi-Oh!) to preserve their tuned two-pass behaviour.
        if (spec.MultiLine)
            yield return OcrCroppedRegion(bitmap, rect, psm, spec.Whitelist);
        using var otsu = BinarizeOtsu(crop, CollectorBinarizeTargetWidth);
        yield return RunOcr(otsu, psm, spec.Whitelist);
        using var gray = UpscaleGray(crop, CollectorBinarizeTargetWidth, 1.7f);
        yield return RunOcr(gray, psm, spec.Whitelist);
    }

    // Maps the spec's provider-neutral page-seg mode to Tesseract's, preserving the legacy default
    // (SingleBlock for multi-line specs, SingleLine otherwise) when the spec doesn't override it.
    private static PageSegMode ResolvePsm(OcrCollectorSpec spec) => spec.PageSegMode switch
    {
        OcrPageSegMode.SingleLine => PageSegMode.SingleLine,
        OcrPageSegMode.SingleBlock => PageSegMode.SingleBlock,
        OcrPageSegMode.SparseText => PageSegMode.SparseText,
        _ => spec.MultiLine ? PageSegMode.SingleBlock : PageSegMode.SingleLine,
    };

    public async Task<(string? SetCode, string? CollectorNumber, double Confidence)> DetectMtgSetAndNumberAsync(byte[] imageData)
    {
        var (reads, confidence) = await DetectMtgSetAndNumberCandidatesAsync(imageData);
        return reads.Count == 0 ? (null, null, 0) : (reads[0].SetCode, reads[0].CollectorNumber, confidence);
    }

    public Task<(IReadOnlyList<MtgPrintedIdentity> Reads, double Confidence)> DetectMtgSetAndNumberCandidatesAsync(byte[] imageData)
        => Task.Run(() => DetectMtgSetAndNumber(imageData));

    private (IReadOnlyList<MtgPrintedIdentity> Reads, double Confidence) DetectMtgSetAndNumber(byte[] imageData)
    {
        if (!_ocrAvailable) return ([], 0);
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            // Only meaningful for portrait card scans; skip clearly non-card / landscape crops.
            if (bitmap.Width > bitmap.Height) return ([], 0);

            var rect = ToPixelRect(MtgCollectorRegion, bitmap.Width, bitmap.Height);
            // The List (plst) prints its Planeswalker glyph right against both lines ("[glyph]110/269 U",
            // "[glyph]AKH • EN"), and the OCR reads it as part of them: "110" → "7", "2XM" → "VXM". With
            // the glyph there, start the block just right of it.
            var (listPeak, glyphRight) = FindListSymbol(bitmap);
            if (listPeak >= MtgListSymbolMinCorrelation && glyphRight is { } right && right > rect.X && right < rect.Right - 10)
                rect = new Rectangle(right, rect.Y, rect.Right - right, rect.Height);
            if (rect.Width < 10 || rect.Height < 5) return ([], 0);

            // Read the two-line block with three preprocessing passes: plain crop → Otsu binarization →
            // high-contrast grayscale upscale (each wins on different finishes; the gray pass rescues foil
            // glare that the binarization crushes). All three always run: on real scans the first pass to
            // parse was often the wrong one (a stray digit from the rules box, or a misread digit that two
            // passes shared), so the passes vote and every anchored read is kept as a candidate.
            using var crop = ImageOps.Crop(bitmap, rect);

            IEnumerable<(string Text, double Confidence)> Passes()
            {
                yield return OcrCroppedRegion(bitmap, rect, PageSegMode.SingleBlock, MtgCollectorWhitelist);
                using var otsu = BinarizeOtsu(crop, CollectorBinarizeTargetWidth);
                yield return RunOcr(otsu, PageSegMode.SingleBlock, MtgCollectorWhitelist);
                using var gray = UpscaleGray(crop, CollectorBinarizeTargetWidth, 1.7f);
                yield return RunOcr(gray, PageSegMode.SingleBlock, MtgCollectorWhitelist);
            }

            var parsed = new List<(string Set, string Number, int Evidence, double Confidence, string? Language)>();
            var raw = new List<string>();
            int passCount = 0;
            foreach (var (text, confidence) in Passes())
            {
                passCount++;
                raw.Add(text.Replace("\n", " | ").Trim());
                if (TryExtractMtgSetAndNumber(text, out var setCode, out var number, out var evidence, out var language))
                    parsed.Add((setCode!, number!, evidence, confidence, language));
            }

            if (parsed.Count == 0)
            {
                _logger.LogDebug("MTG set/number OCR found no usable (set, collector) pair (raw: {Raw})", string.Join(" || ", raw));
                return ([], 0);
            }

            var reads = RankMtgReads(parsed.Select(p => (p.Set, p.Number, p.Evidence, p.Language)).ToList());
            var best = reads[0];
            var bestEvidence = parsed.Where(p => p.Set == best.SetCode && p.Number == best.CollectorNumber).Max(p => p.Evidence);
            var bestConfidence = parsed.Where(p => p.Set == best.SetCode && p.Number == best.CollectorNumber).Max(p => p.Confidence);

            // Floor the reported confidence: the real gate is the exact (set, collector) DB lookup
            // downstream, which either resolves to a printing or it doesn't. A unanimous anchored read is
            // raised past the set-filter override bar (see MtgUnanimousReadConfidence).
            var unanimous = reads.Count == 1 && best.Votes == passCount && bestEvidence >= MtgEvidencePaddedAboveSet;
            var reported = Math.Max(unanimous ? MtgUnanimousReadConfidence : 0.9, bestConfidence);
            _logger.LogInformation("MTG set/number detected: {Set} #{Number} ({Votes}/{Passes} passes{Alts}; raw: {Raw})",
                best.SetCode, best.CollectorNumber, best.Votes, passCount,
                reads.Count > 1 ? "; alternates " + string.Join(", ", reads.Skip(1).Select(r => $"{r.SetCode} #{r.CollectorNumber}")) : "",
                string.Join(" || ", raw));
            return (reads, reported);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "MTG set/number detection failed");
            return ([], 0);
        }
    }

    // Collapses per-pass reads into distinct (set, collector) candidates, best first: anchored reads
    // (evidence ≥ FractionElsewhere) outrank loose digit runs, then more agreeing passes, then stronger
    // anchoring. Loose reads are dropped as alternates (border noise would only offer random printings)
    // and survive only as the sole candidate when nothing anchored was read.
    internal static List<MtgPrintedIdentity> RankMtgReads(IReadOnlyList<(string Set, string Number, int Evidence)> parsed)
        => RankMtgReads(parsed.Select(p => (p.Set, p.Number, p.Evidence, (string?)null)).ToList());

    // As above, carrying each pass's printed-language read. A candidate's language is the one most of its
    // passes agreed on (passes that didn't read a language abstain).
    internal static List<MtgPrintedIdentity> RankMtgReads(IReadOnlyList<(string Set, string Number, int Evidence, string? Language)> parsed)
    {
        var ranked = parsed
            .GroupBy(p => (p.Set, p.Number))
            .Select(g => (g.Key.Set, g.Key.Number, Votes: g.Count(), Evidence: g.Max(p => p.Evidence),
                Language: g.Where(p => p.Language is not null).GroupBy(p => p.Language)
                    .OrderByDescending(l => l.Count()).Select(l => l.Key).FirstOrDefault()))
            .OrderByDescending(g => g.Evidence >= MtgEvidenceFractionElsewhere)
            .ThenByDescending(g => g.Votes)
            .ThenByDescending(g => g.Evidence)
            .ToList();
        return ranked
            .Where((g, i) => i == 0 || g.Evidence >= MtgEvidenceFractionElsewhere)
            .Select(g => new MtgPrintedIdentity(g.Set, g.Number, g.Votes, g.Language))
            .ToList();
    }

    public Task<(bool Present, double Confidence)> DetectMtgListSymbolAsync(byte[] imageData)
        => Task.Run(() => DetectMtgListSymbol(imageData));

    // Detects the Planeswalker "hand" glyph The List (plst) prints left of the collector number. We
    // pHash a small bottom-left box and compare against embedded reference crops of the glyph. Cards
    // drift a few pixels scan-to-scan, so we sample a small grid of offsets around the nominal box and
    // keep the closest match — the glyph only has to line up on one of them. Blank borders (any color)
    // stay far from every reference because the glyph's bright shape dominates the low-frequency DCT.
    internal (bool Present, double Confidence) DetectMtgListSymbol(byte[] imageData)
    {
        var peak = PeakListSymbolCorrelation(imageData);
        var present = peak >= MtgListSymbolMinCorrelation;
        if (present)
            _logger.LogInformation("MTG List (plst) Planeswalker glyph detected (NCC {Peak:F3})", peak);
        else
            _logger.LogDebug("MTG List glyph not detected (peak NCC {Peak:F3})", peak);
        // Report the peak correlation itself as the confidence — it already lives in [0,1].
        return (present, Math.Max(0, peak));
    }

    // Peak normalized cross-correlation between the glyph template and the bottom-left search window.
    // Exposed internal so the validation test can inspect the raw separation. Returns -1 when the
    // template is missing or the image isn't a usable portrait crop.
    internal double PeakListSymbolCorrelation(byte[] imageData)
    {
        if (_listTemplate is null) return -1;
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            return FindListSymbol(bitmap).Peak;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "MTG List symbol detection failed");
            return -1;
        }
    }

    // Where the glyph ends, as a fraction of the template's width: the reference crops (Assets/) hold the
    // glyph at ~55–85% of their width, with the collector line starting just past the crop.
    private const double ListGlyphRightFraction = 0.9;

    // Peak NCC of the glyph template in the bottom-left search window, and the image x just right of the
    // glyph at that peak (where the collector line starts). (-1, null) when the template is missing or the
    // bitmap isn't a usable portrait crop.
    private (double Peak, int? GlyphRight) FindListSymbol(SKBitmap bitmap)
    {
        if (_listTemplate is null) return (-1, null);
        // Portrait card scans only — the glyph position is defined for upright cards.
        if (bitmap.Width > bitmap.Height) return (-1, null);

        var rect = ToPixelRect(MtgListSymbolSearchRegion, bitmap.Width, bitmap.Height);
        // The crop is resized up to the window raster regardless, so only reject degenerate crops.
        if (rect.Width < 8 || rect.Height < 8) return (-1, null);

        var window = GrayResize(bitmap, rect, ListWindowW, ListWindowH);
        var (peak, ox) = MaxNcc(window, ListWindowW, ListWindowH, _listTemplate, _listTemplateNorm, ListTemplateW, ListTemplateH);
        var right = rect.X + (int)Math.Round((ox + ListTemplateW * ListGlyphRightFraction) * rect.Width / (double)ListWindowW);
        return (peak, right);
    }

    // Crop `rect`, resize to w×h, return row-major luminance in [0,255].
    private static float[] GrayResize(SKBitmap source, Rectangle rect, int w, int h)
    {
        using var cropped = ImageOps.Crop(source, rect);
        using var resized = ImageOps.Resize(cropped, w, h);
        var c = ImageOps.GetBgra(resized);
        var px = new float[w * h];
        for (int i = 0; i < px.Length; i++)
            px[i] = 0.299f * c[i * 4 + 2] + 0.587f * c[i * 4 + 1] + 0.114f * c[i * 4];
        return px;
    }

    // Slide a zero-mean template over the window and return the highest Pearson correlation (ZNCC) over
    // all offsets. Template is pre-zero-meaned with L2 norm `tNorm`; each candidate patch is zero-meaned
    // per position (so the score is invariant to the local border's brightness and contrast). Also returns
    // the x offset (in window raster pixels) of the best position.
    private static (double Peak, int X) MaxNcc(float[] win, int ww, int wh, float[] tmpl, double tNorm, int tw, int th)
    {
        if (tNorm <= 0) return (-1, 0);
        double best = -1;
        int bestX = 0;
        int n = tw * th;
        for (int oy = 0; oy <= wh - th; oy++)
        {
            for (int ox = 0; ox <= ww - tw; ox++)
            {
                double sum = 0;
                for (int y = 0; y < th; y++)
                {
                    int wrow = (oy + y) * ww + ox;
                    for (int x = 0; x < tw; x++)
                        sum += win[wrow + x];
                }
                double mean = sum / n;
                double num = 0, energy = 0;
                for (int y = 0; y < th; y++)
                {
                    int wrow = (oy + y) * ww + ox;
                    int trow = y * tw;
                    for (int x = 0; x < tw; x++)
                    {
                        double d = win[wrow + x] - mean;
                        num += d * tmpl[trow + x];
                        energy += d * d;
                    }
                }
                if (energy <= 0) continue;
                double ncc = num / (Math.Sqrt(energy) * tNorm);
                if (ncc > best) { best = ncc; bestX = ox; }
            }
        }
        return (best, bestX);
    }

    // Builds the zero-mean glyph template from the embedded reference crops. Each crop is grayscaled,
    // resized to the template raster, and per-crop contrast-normalized before averaging so all references
    // contribute equally regardless of their border brightness. Runs once at construction.
    private void LoadListSymbolReferences()
    {
        try
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            var accum = new double[ListTemplateW * ListTemplateH];
            int count = 0;
            foreach (var name in asm.GetManifestResourceNames())
            {
                if (!name.Contains("mtg-list-glyph", StringComparison.OrdinalIgnoreCase)) continue;
                using var stream = asm.GetManifestResourceStream(name);
                if (stream is null) continue;
                using var bmp = ImageOps.Decode(stream);
                var g = GrayResize(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height), ListTemplateW, ListTemplateH);
                // Per-crop z-normalize.
                double mean = g.Average(v => (double)v);
                double var = g.Average(v => (v - mean) * (v - mean));
                double std = Math.Sqrt(var) + 1e-3;
                for (int i = 0; i < accum.Length; i++) accum[i] += (g[i] - mean) / std;
                count++;
            }
            if (count == 0)
            {
                _logger.LogWarning("No MTG List glyph reference templates found — List (plst) detection disabled");
                return;
            }
            // Average, then zero-mean the template and record its L2 norm for the NCC denominator.
            var tmpl = new float[accum.Length];
            for (int i = 0; i < accum.Length; i++) tmpl[i] = (float)(accum[i] / count);
            double tmean = tmpl.Average(v => (double)v);
            double norm = 0;
            for (int i = 0; i < tmpl.Length; i++) { tmpl[i] = (float)(tmpl[i] - tmean); norm += tmpl[i] * (double)tmpl[i]; }
            _listTemplate = tmpl;
            _listTemplateNorm = Math.Sqrt(norm);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load MTG List glyph references — detection disabled");
        }
    }

    public Task<bool?> DetectMtgFoilMarkerAsync(byte[] imageData) => Task.Run(() => DetectMtgFoilMarker(imageData));

    // Reads the finish off the set-code line: true for the foil star, false for the non-foil bullet, null
    // when that line can't be found (pre-M15 frames print none, or the scan is rotated/cropped).
    private bool? DetectMtgFoilMarker(byte[] imageData)
    {
        try
        {
            using var bitmap = ImageOps.Decode(imageData);
            if (bitmap.Width > bitmap.Height) return null;
            var rect = ToPixelRect(MtgCollectorRegion, bitmap.Width, bitmap.Height);
            if (rect.Width < 10 || rect.Height < 5) return null;

            // Enlarge so the bullet (a few pixels at scanner resolution) has a measurable shape.
            int w = MtgFoilMarkerRasterW, h = Math.Max(1, (int)(rect.Height * (double)w / rect.Width));
            var foil = ClassifyMtgFoilMarker(GrayResize(bitmap, rect, w, h), w, h);
            _logger.LogDebug("MTG foil marker: {Marker}", foil switch { true => "star", false => "bullet", null => "not found" });
            return foil;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "MTG foil marker detection failed");
            return null;
        }
    }

    // A connected run of ink pixels in the binarized corner crop.
    private readonly record struct InkBlob(int X0, int Y0, int X1, int Y1, int Area)
    {
        public int W => X1 - X0;
        public int H => Y1 - Y0;
        public double CenterY => (Y0 + Y1) / 2.0;
    }

    // Finds the mark between the set code and the language in the MTG collector-block raster (row-major
    // luminance) and classifies it: true = star (foil), false = bullet (non-foil), null = not found.
    // The mark is the blob that sits mid-height between two letters with a 2–5 character set code
    // running left of it and a 1–2 character language right of it, each ended by a word gap — the
    // layout rules out letters and the collector line above. Exposed internal for the tests.
    internal static bool? ClassifyMtgFoilMarker(float[] lum, int w, int h)
    {
        var hist = new int[256];
        foreach (var v in lum) hist[Math.Clamp((int)v, 0, 255)]++;
        int thr = OtsuThreshold(hist, lum.Length);
        var ink = new bool[lum.Length];
        int bright = 0;
        for (int i = 0; i < lum.Length; i++) if (ink[i] = lum[i] > thr) bright++;
        // Ink is the minority tone: light text on the usual black border, dark text on a white one.
        if (bright > lum.Length / 2)
            for (int i = 0; i < ink.Length; i++) ink[i] = !ink[i];

        var blobs = FindInkBlobs(ink, w, h);
        // Letter-sized: a text line's height range within the two-line crop, not touching its edges.
        bool IsLetter(InkBlob b) => b.H >= 0.12 * h && b.H <= 0.40 * h && b.W <= b.H * 1.8 && b.Y0 > 0 && b.Y1 < h;

        InkBlob? best = null;
        double bestRel = 0, bestFill = 0;
        foreach (var s in blobs)
        {
            if (s.W < 3 || s.H < 3 || s.W < 0.6 * s.H || s.W > 1.6 * s.H) continue;
            var cy = s.CenterY;
            var line = blobs.Where(l => l != s && IsLetter(l) && l.Y0 < cy && cy < l.Y1).ToList();
            var lineLeft = line.Where(l => l.X1 <= s.X0).ToList();
            var lineRight = line.Where(l => l.X0 >= s.X1).ToList();
            if (lineLeft.Count == 0 || lineRight.Count == 0) continue;
            var nearLeft = lineLeft.MaxBy(l => l.X1);
            var nearRight = lineRight.MinBy(l => l.X0);
            double letterH = (nearLeft.H + nearRight.H) / 2.0;
            if (Math.Abs(nearLeft.H - nearRight.H) > 0.2 * letterH) continue;
            if (s.H < 0.2 * letterH || s.H > 0.97 * letterH) continue;
            double mid = (nearLeft.CenterY + nearRight.CenterY) / 2;
            if (Math.Abs(cy - mid) > 0.2 * letterH) continue;

            // Every mark on the line — letters, bullets, punctuation — so a short letter ("L", "T") can't
            // pose as the mark: its neighbour on one side would be the real bullet, not a letter.
            int top = Math.Min(nearLeft.Y0, nearRight.Y0), bottom = Math.Max(nearLeft.Y1, nearRight.Y1);
            var marks = blobs.Where(k => k != s && k.H >= 0.2 * letterH
                    && k.CenterY >= top - 0.1 * letterH && k.CenterY <= bottom + 0.1 * letterH)
                .OrderBy(k => k.X0).ToList();
            var left = marks.Where(k => k.X1 <= s.X0).ToList();
            var right = marks.Where(k => k.X0 >= s.X1).ToList();
            if (left.Count == 0 || right.Count == 0 || !IsLetter(left[^1]) || !IsLetter(right[0])) continue;
            if (s.X0 - left[^1].X1 > 1.2 * letterH || right[0].X0 - s.X1 > 1.2 * letterH) continue;

            double wordGap = 0.8 * letterH;
            int setChars = 1;
            for (int j = left.Count - 1; j > 0 && left[j].X0 - left[j - 1].X1 <= wordGap; j--) setChars++;
            int langChars = 1;
            for (int j = 0; j < right.Count - 1 && right[j + 1].X0 - right[j].X1 <= wordGap; j++) langChars++;
            if (setChars is < 2 or > 5 || langChars > 2) continue;

            // Several lines can qualify (rarely); the set code is on the lower one, leftmost first.
            if (best is { } b && !(cy > b.CenterY + 0.5 * letterH || (Math.Abs(cy - b.CenterY) <= 0.5 * letterH && s.X0 < b.X0)))
                continue;
            best = s;
            bestRel = s.H / letterH;
            bestFill = (double)s.Area / (s.W * s.H);
        }

        if (best is null) return null;
        if (bestRel < MtgFoilMarkerMinStarHeight) return false;
        return bestFill <= MtgFoilMarkerMaxStarFill ? true : null;
    }

    // 8-connected components of the ink mask.
    private static List<InkBlob> FindInkBlobs(bool[] ink, int w, int h)
    {
        var blobs = new List<InkBlob>();
        var seen = new bool[ink.Length];
        var stack = new Stack<int>();
        for (int start = 0; start < ink.Length; start++)
        {
            if (!ink[start] || seen[start]) continue;
            int x0 = w, y0 = h, x1 = 0, y1 = 0, area = 0;
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int p = stack.Pop(), px = p % w, py = p / w;
                area++;
                x0 = Math.Min(x0, px); x1 = Math.Max(x1, px + 1);
                y0 = Math.Min(y0, py); y1 = Math.Max(y1, py + 1);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = px + dx, ny = py + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int n = ny * w + nx;
                        if (ink[n] && !seen[n]) { seen[n] = true; stack.Push(n); }
                    }
            }
            blobs.Add(new InkBlob(x0, y0, x1, y1, area));
        }
        return blobs;
    }

    // Parses the modern MTG bottom-left block into (set code, collector number). Both must be found
    // for a usable result. Exposed internal for the OCR tuning tests.
    internal static bool TryExtractMtgSetAndNumber(string ocrText, out string? setCode, out string? collectorNumber)
        => TryExtractMtgSetAndNumber(ocrText, out setCode, out collectorNumber, out _);

    // As above, also reporting how well-anchored the collector number is (MtgEvidence* constants).
    // The collector number is read from where it's printed — line 1, directly above the set-code line —
    // before falling back to looser matches. Taking the first digit run anywhere (the old behaviour) picked
    // up stray digits from the rules-text box above the corner ("5 2G…" before "040/277") and missed
    // numbers OCR'd with the rarity letter attached ("C0012"), landing on the wrong printing.
    internal static bool TryExtractMtgSetAndNumber(string ocrText, out string? setCode, out string? collectorNumber, out int evidence)
        => TryExtractMtgSetAndNumber(ocrText, out setCode, out collectorNumber, out evidence, out _);

    // As above, also returning the printed language marker that anchored the set code ("• JP" → "ja"),
    // normalized to a CardLanguages code.
    internal static bool TryExtractMtgSetAndNumber(string ocrText, out string? setCode, out string? collectorNumber, out int evidence, out string? language)
    {
        language = null;
        setCode = null;
        collectorNumber = null;
        evidence = MtgEvidenceLoose;
        if (string.IsNullOrWhiteSpace(ocrText)) return false;

        var upper = ocrText.ToUpperInvariant();
        var lines = upper.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

        // Set code: the alphanumeric token immediately before the "• EN" language marker on line 2.
        // A language code can't be a set code (guards "EN • EN"-style misreads); a valid set code
        // carries at least one letter (pure-digit tokens are the collector/total, not a set).
        int setLine = -1, setIndex = 0;
        foreach (var pattern in new[] { MtgSetCodePattern, MtgTruncatedSetCodePattern })
        {
            for (int i = 0; i < lines.Count && setCode is null; i++)
            {
                foreach (System.Text.RegularExpressions.Match m in pattern.Matches(lines[i]))
                {
                    var candidate = m.Groups[1].Value;
                    if (MtgLanguageCodes.Contains(candidate) || !candidate.Any(char.IsLetter)) continue;
                    setCode = candidate;
                    language = OmniCard.Shared.Games.CardLanguages.Normalize(m.Groups[2].Value);
                    setLine = i;
                    setIndex = m.Index;
                    break;
                }
            }
            if (setCode is not null) break;
        }

        // Collector number, strongest anchoring first. "Above the set" is the line before the set-code
        // line plus anything preceding the set code on its own line (OCR sometimes merges the two lines).
        string? number = null;
        if (setLine >= 0)
        {
            var aboveSet = (setLine > 0 ? lines[setLine - 1] : "") + " " + lines[setLine][..setIndex];
            number = FirstCollector(MtgCollectorFractionPattern, aboveSet);
            if (number is not null) evidence = MtgEvidenceFractionAboveSet;
            else if ((number = FirstCollector(MtgCollectorPaddedPattern, aboveSet)) is not null) evidence = MtgEvidencePaddedAboveSet;
        }
        if (number is null && (number = FirstCollector(MtgCollectorFractionPattern, upper)) is not null)
            evidence = MtgEvidenceFractionElsewhere;
        // Loosest: the first digit run anywhere (e.g. a set line read with no line above it).
        number ??= FirstCollector(MtgCollectorNumberPattern, upper);

        if (number is not null)
        {
            // Leading zeros stripped to match how Scryfall stores it ("0066" → "66").
            var normalized = number.TrimStart('0');
            collectorNumber = normalized.Length == 0 ? "0" : normalized;
        }

        return setCode is not null && collectorNumber is not null;
    }

    // First group-1 match of `pattern` in `text`, skipping 4-digit tokens in the 1990-2099 year range when
    // any other match exists (the copyright year prints on the same corner block on some frames).
    private static string? FirstCollector(System.Text.RegularExpressions.Regex pattern, string text)
    {
        var numbers = pattern.Matches(text).Select(m => m.Groups[1].Value).ToList();
        if (numbers.Count == 0) return null;
        var nonYear = numbers.Where(n => !(n.Length == 4 && int.TryParse(n, out var y) && y is >= 1990 and <= 2099)).ToList();
        return (nonYear.Count > 0 ? nonYear : numbers)[0];
    }

    // Best code-like token from noisy OCR text: split on non-code characters, then take the run
    // carrying both letters and digits (a set code always has both; a copyright year or a plain
    // word does not) with the most digits.
    // A set code reads as some letters/prefix, an optional region code, then a run of digits at the
    // end (e.g. "GRCR-EN049", or a mis-read "3RCR-ENO49"). Passcodes and ATK/DEF are pure digits;
    // copyright words have no trailing digit group — neither looks like this.
    internal static bool LooksLikeSetCode(string token) =>
        System.Text.RegularExpressions.Regex.IsMatch(token, "^[A-Z0-9]{2,6}-?[A-Z]{1,3}[A-Z0-9]{0,2}[0-9]{2,4}$");

    // When allowLetterOnly is set, tokens with letters but no digits are also eligible — a holofoil
    // read often turns the collector digits into letters ("DAMA-EN012" → "DAMA-ENULZ"), and the
    // confusion-aware fuzzy catalog matcher maps them back. Digit-bearing tokens still rank first, so
    // a clean read always wins; letter-only tokens only surface when nothing better was read.
    internal static string? ExtractLooseToken(string text, bool allowLetterOnly = false)
    {
        var spaced = System.Text.RegularExpressions.Regex.Replace(text.ToUpperInvariant(), "[^A-Z0-9-]", " ");
        return spaced.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Trim('-'))
            .Where(v => v.Length >= 4 && v.Any(char.IsLetter) && (allowLetterOnly || v.Any(char.IsDigit)))
            // No set code contains ATK/DEF — guards against a crop that catches a Monster's stat line.
            .Where(v => !v.Contains("ATK") && !v.Contains("DEF"))
            .OrderByDescending(v => v.Count(char.IsDigit))
            .ThenByDescending(v => v.Length)
            .FirstOrDefault();
    }

    // ── Old-frame (pre-2015) MTG printing evidence ─────────────────────────────────────────────────────
    // These frames print no set code / collector number bottom-left, and same-art reprints hash identically,
    // so the printing is told apart by physical cues instead (see MtgPrintEvidence). Regions are fractions
    // of the scan, calibrated on real 1993–2003 frame scans (Revised through Legions, plus MH2 retro).

    // Title bar, stopping short of the mana cost.
    internal static readonly (double X, double Y, double W, double H) OldFrameTitleRegion = (0.06, 0.04, 0.64, 0.065);
    // Illustrator credit + copyright line (+ "nnn/ttt" collector on 1999–2003 frames).
    internal static readonly (double X, double Y, double W, double H) OldFrameBottomRegion = (0.05, 0.915, 0.90, 0.07);
    // Rules/flavor text box.
    internal static readonly (double X, double Y, double W, double H) OldFrameTextBoxRegion = (0.10, 0.60, 0.80, 0.31);

    // Border classification by the median luminance of a band just inside the card edge. Measured on real
    // scans: white borders sit at ~230–240, black at ~25–100 (FEM's grainy black is the brightest).
    private const int WhiteBorderMinLuminance = 170;
    private const int BlackBorderMaxLuminance = 120;

    public Task<MtgPrintEvidence> ReadMtgPrintEvidenceAsync(byte[] imageData) => Task.Run(() => ReadMtgPrintEvidence(imageData));

    private MtgPrintEvidence ReadMtgPrintEvidence(byte[] imageData)
    {
        try
        {
            using var bitmap = CropToCard(ImageOps.Decode(imageData));
            var border = ClassifyBorder(bitmap);
            if (!_ocrAvailable)
                return new MtgPrintEvidence { BorderColor = border };

            var titles = new List<string>();
            var bottoms = new List<string>();
            using (var title = ImageOps.Crop(bitmap, ToPixelRect(OldFrameTitleRegion, bitmap.Width, bitmap.Height)))
            {
                // Old-frame titles are white glyphs with a dark drop shadow on a coloured bar. Keeping only
                // bright, near-neutral pixels as ink isolates the glyphs from the frame texture — the plain
                // crop reads "Elvish Scout" as "Wei. |", the white-ink mask reads it cleanly. The plain read is
                // kept for the frames where it does better (light title bars, 2003 frame).
                using (var plain = UpscaleColor(title, 1400)) AddRead(titles, RunOcr(plain, PageSegMode.SingleLine, null).Text);
                // White-frame cards (white artifacts/lands, Chronicles white) put the white title on a cream bar,
                // which the white-ink mask can't separate; only the brightest pixels are glyph there. The mask
                // then also catches the card's white border (blanked as near-solid rows/columns) and speckle.
                // Each mask is read as scanned and auto-levelled: levelling rescues dim scans but can push a
                // well-exposed cream bar over the threshold, and the name lookup keeps the best read anyway.
                foreach (var levels in new[] { false, true })
                {
                    using (var ink = InkMask(title, 1400, IsWhiteInk, levels: levels)) AddRead(titles, RunOcr(ink, PageSegMode.SingleLine, null).Text);
                    using (var bright = InkMask(title, 1400, IsBrightInk, clean: true, levels: levels)) AddRead(titles, RunOcr(bright, PageSegMode.SingleLine, null).Text);
                }
            }
            using (var bottom = ImageOps.Crop(bitmap, ToPixelRect(OldFrameBottomRegion, bitmap.Width, bitmap.Height)))
            {
                // The credit/copyright text is small and light-on-dark; each variant reads some frames the
                // others garble, so all are kept and the catalog side looks for its cues across them.
                using (var plain = UpscaleColor(bottom, 1800)) AddRead(bottoms, RunOcr(plain, PageSegMode.SingleBlock, null).Text);
                using (var light = InkMask(bottom, 1800, IsLightInk, levels: true)) AddRead(bottoms, RunOcr(light, PageSegMode.SingleBlock, null).Text);
                using (var white = InkMask(bottom, 1800, IsWhiteInk, levels: true)) AddRead(bottoms, RunOcr(white, PageSegMode.SingleBlock, null).Text);
            }
            return new MtgPrintEvidence { TitleReads = titles, BorderColor = border, BottomLineReads = bottoms };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Old-frame MTG print evidence read failed");
            return MtgPrintEvidence.Empty;
        }

        static void AddRead(List<string> reads, string text)
        {
            text = text.Replace('\n', ' ').Trim();
            if (text.Length > 0) reads.Add(text);
        }
    }

    public Task<string?> ReadMtgTextBoxAsync(byte[] imageData) => Task.Run(() => ReadMtgTextBox(imageData));

    private string? ReadMtgTextBox(byte[] imageData)
    {
        if (!_ocrAvailable) return null;
        try
        {
            using var bitmap = CropToCard(ImageOps.Decode(imageData));
            using var box = ImageOps.Crop(bitmap, ToPixelRect(OldFrameTextBoxRegion, bitmap.Width, bitmap.Height));
            using var gray = UpscaleGray(box, 1400, 1.2f);
            var text = RunOcr(gray, PageSegMode.SingleBlock, null).Text.Replace('\n', ' ').Trim();
            return text.Length > 0 ? text : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Old-frame MTG text box read failed");
            return null;
        }
    }

    /// <summary>Takes ownership of <paramref name="scan"/> and returns it cropped to the card when it sits on
    /// a visible margin of scanner bed / mat (<see cref="FindCardBounds"/>), else unchanged. The old-frame
    /// regions are fractions of the card, so a margin would shift every crop.</summary>
    private static SKBitmap CropToCard(SKBitmap scan)
    {
        var bounds = FindCardBounds(scan);
        if (bounds.Width == scan.Width && bounds.Height == scan.Height)
            return scan;
        using (scan)
            return ImageOps.Crop(scan, bounds);
    }

    /// <summary>
    /// The card's rectangle within a scan that has a uniform margin around it, or the whole image. The
    /// background colour is read from the corners (rounded card corners expose it even on tight scans). Only
    /// a background that can't be mistaken for a card border is trimmed — mid-grey or coloured, not
    /// near-white or near-black — since trimming a white lid off a white-bordered card would eat the border.
    /// </summary>
    internal static Rectangle FindCardBounds(SKBitmap bitmap)
    {
        int w = bitmap.Width, h = bitmap.Height;
        var full = new Rectangle(0, 0, w, h);
        if (w < 50 || h < 50) return full;
        var buf = ImageOps.GetBgra(bitmap);
        int stride = w * 4;

        (int R, int G, int B) Px(int x, int y) { var i = y * stride + x * 4; return (buf[i + 2], buf[i + 1], buf[i]); }

        // Background = median colour over four small corner patches.
        int patch = Math.Max(2, Math.Min(w, h) / 70);
        var rs = new List<int>(); var gs = new List<int>(); var bs = new List<int>();
        foreach (var (cx, cy) in new[] { (0, 0), (w - patch, 0), (0, h - patch), (w - patch, h - patch) })
            for (int y = cy; y < cy + patch; y++)
                for (int x = cx; x < cx + patch; x++)
                {
                    var (r, g, b) = Px(x, y); rs.Add(r); gs.Add(g); bs.Add(b);
                }
        rs.Sort(); gs.Sort(); bs.Sort();
        var bg = (R: rs[rs.Count / 2], G: gs[gs.Count / 2], B: bs[bs.Count / 2]);
        var bgLum = 0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B;
        var bgChroma = Math.Max(bg.R, Math.Max(bg.G, bg.B)) - Math.Min(bg.R, Math.Min(bg.G, bg.B));
        bool bgLooksLikeBorder = bgChroma < 40 && (bgLum > 215 || bgLum < 60);
        if (bgLooksLikeBorder) return full;

        const int Tolerance = 24;
        bool IsBg((int R, int G, int B) p) =>
            Math.Abs(p.R - bg.R) <= Tolerance && Math.Abs(p.G - bg.G) <= Tolerance && Math.Abs(p.B - bg.B) <= Tolerance;
        // A row/column is margin when nearly all of its middle 60% is background.
        bool RowIsBg(int y) { int n = 0, t = 0; for (int x = w / 5; x < w * 4 / 5; x += 2) { t++; if (IsBg(Px(x, y))) n++; } return n >= t * 0.9; }
        bool ColIsBg(int x) { int n = 0, t = 0; for (int y = h / 5; y < h * 4 / 5; y += 2) { t++; if (IsBg(Px(x, y))) n++; } return n >= t * 0.9; }

        int maxW = w * 15 / 100, maxH = h * 15 / 100;
        int top = 0; while (top < maxH && RowIsBg(top)) top++;
        int bottom = 0; while (bottom < maxH && RowIsBg(h - 1 - bottom)) bottom++;
        int left = 0; while (left < maxW && ColIsBg(left)) left++;
        int right = 0; while (right < maxW && ColIsBg(w - 1 - right)) right++;
        if (top + bottom + left + right == 0) return full;
        return new Rectangle(left, top, w - left - right, h - top - bottom);
    }

    /// <summary>"white"/"black" from the median luminance of a band 1–2.5% inside each edge (corners
    /// skipped — rounded corners show the scanner background), or null when it's neither clearly.</summary>
    internal static string? ClassifyBorder(SKBitmap bitmap)
    {
        int w = bitmap.Width, h = bitmap.Height;
        if (w < 50 || h < 50) return null;
        var stride = w * 4;
        var buf = ImageOps.GetBgra(bitmap);
        int Lum(int x, int y)
        {
            var i = y * stride + x * 4; // BGRA
            return (int)(0.114 * buf[i] + 0.587 * buf[i + 1] + 0.299 * buf[i + 2]);
        }
        var lums = new List<int>();
        for (double t = 0.15; t <= 0.85; t += 0.01)
            for (double d = 0.010; d <= 0.0251; d += 0.005)
            {
                lums.Add(Lum((int)(t * w), (int)(d * h)));
                lums.Add(Lum((int)(t * w), (int)((1 - d) * h)));
                lums.Add(Lum((int)(d * w), (int)(t * h)));
                lums.Add(Lum((int)((1 - d) * w), (int)(t * h)));
            }
        lums.Sort();
        var median = lums[lums.Count / 2];
        return median >= WhiteBorderMinLuminance ? "white" : median <= BlackBorderMaxLuminance ? "black" : null;
    }

    // Bright and near-neutral: the white title/credit glyphs, not the coloured frame behind them.
    private static bool IsWhiteInk(byte r, byte g, byte b)
    {
        int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
        return mn > 175 && mx - mn < 60;
    }

    private static bool IsLightInk(byte r, byte g, byte b) => 0.299 * r + 0.587 * g + 0.114 * b > 170;

    // Brighter and more neutral than the cream of a white frame's title bar.
    private static bool IsBrightInk(byte r, byte g, byte b)
    {
        int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
        return mn > 228 && mx - mn < 35;
    }

    private static SKBitmap UpscaleColor(SKBitmap crop, int targetW)
    {
        var scale = (double)targetW / crop.Width;
        return ImageOps.Resize(crop, targetW, Math.Max(1, (int)(crop.Height * scale)));
    }

    /// <summary>Upscales <paramref name="crop"/> and renders pixels passing <paramref name="isInk"/> black on
    /// white — Tesseract's preferred polarity. With <paramref name="levels"/> the crop is auto-levelled first
    /// (<see cref="AutoLevels"/>); with <paramref name="clean"/>, near-solid ink rows/columns (a border caught
    /// in the crop) are blanked and speckle is removed with a 3×3 majority filter.</summary>
    private static SKBitmap InkMask(SKBitmap crop, int targetW, Func<byte, byte, byte, bool> isInk, bool clean = false, bool levels = false)
    {
        using var upscaled = UpscaleColor(crop, targetW);
        int w = upscaled.Width, h = upscaled.Height, stride = w * 4;
        var buf = ImageOps.GetBgra(upscaled);
        if (levels)
            AutoLevels(buf, stride, w, h);
        var ink = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var i = y * stride + x * 4; // BGRA
                ink[y * w + x] = isInk(buf[i + 2], buf[i + 1], buf[i]);
            }
        if (clean)
            ink = CleanInk(ink, w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var i = y * stride + x * 4;
                byte v = ink[y * w + x] ? (byte)0 : (byte)255;
                buf[i] = buf[i + 1] = buf[i + 2] = v;
                buf[i + 3] = 255;
            }
        return ImageOps.FromBgra(buf, w, h);
    }

    /// <summary>Stretches a BGRA buffer's luminance range (1st–99.5th percentile) to full scale, all channels
    /// by the same factor so chroma is kept. The ink predicates use absolute thresholds, which a dim or
    /// low-contrast scan would otherwise fall under; a normally exposed crop is left nearly unchanged.</summary>
    private static void AutoLevels(byte[] buf, int stride, int w, int h)
    {
        var hist = new int[256];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var i = y * stride + x * 4;
                hist[(int)(0.114 * buf[i] + 0.587 * buf[i + 1] + 0.299 * buf[i + 2])]++;
            }
        int total = w * h, lo = 0, hi = 255;
        for (int acc = 0; lo < 255 && (acc += hist[lo]) < total * 0.01; lo++) { }
        for (int acc = 0; hi > 0 && (acc += hist[hi]) < total * 0.005; hi--) { }
        if (hi - lo < 40 || (lo <= 8 && hi >= 245)) return; // flat crop, or already full-range
        var lut = new byte[256];
        for (int v = 0; v < 256; v++)
            lut[v] = (byte)Math.Clamp((v - lo) * 255 / (hi - lo), 0, 255);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var i = y * stride + x * 4;
                buf[i] = lut[buf[i]]; buf[i + 1] = lut[buf[i + 1]]; buf[i + 2] = lut[buf[i + 2]];
            }
    }

    private static bool[] CleanInk(bool[] ink, int w, int h)
    {
        const double SolidFraction = 0.6;
        for (int y = 0; y < h; y++)
        {
            int n = 0;
            for (int x = 0; x < w; x++) if (ink[y * w + x]) n++;
            if (n > w * SolidFraction) Array.Fill(ink, false, y * w, w);
        }
        for (int x = 0; x < w; x++)
        {
            int n = 0;
            for (int y = 0; y < h; y++) if (ink[y * w + x]) n++;
            if (n > h * SolidFraction) for (int y = 0; y < h; y++) ink[y * w + x] = false;
        }
        var outInk = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int n = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx >= 0 && yy >= 0 && xx < w && yy < h && ink[yy * w + xx]) n++;
                    }
                outInk[y * w + x] = n >= 5;
            }
        return outInk;
    }

    private (List<string> SetCodes, double Confidence) MatchSymbol(SKBitmap source, Rectangle symbolRect)
    {
        // Crop and hash the symbol region
        using var cropped = ImageOps.Crop(source, symbolRect);

        // Resize to 32x32 for pHash (same as reference symbols)
        using var resized = ImageOps.Resize(cropped, 32, 32);

        using var ms = new MemoryStream(ImageOps.EncodePng(resized));
        var scanSymbolHash = _hashService.ComputeHash(ms);

        // Compare against all known symbol hashes
        var results = new List<(string SetCode, int Distance)>();
        foreach (var (setCode, refHash) in SymbolHashes)
        {
            var distance = PerceptualHashService.HammingDistance(scanSymbolHash, refHash);
            results.Add((setCode, distance));
        }

        // Return top 5 closest matches
        var topMatches = results.OrderBy(r => r.Distance).Take(5).ToList();
        var codes = topMatches.Select(r => r.SetCode).ToList();
        var bestDistance = topMatches.Count > 0 ? topMatches[0].Distance : 64;
        var confidence = Math.Max(0, 1.0 - (bestDistance / 20.0)); // 0 distance = 1.0, 20+ = 0.0

        return (codes, confidence);
    }

    public void Dispose()
    {
        while (_enginePool.TryTake(out var engine))
            engine.Dispose();
    }
}
