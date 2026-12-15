using System.Text.RegularExpressions;
using SkiaSharp;

namespace OmniCard.Imaging;

/// <summary>
/// Pokémon cards from Scarlet &amp; Violet on (2023+, and the Mega Evolution sets after them) print their identity
/// on the bottom-left, under the illustrator: <c>[H] [SCR EN] 017/142 ●</c> — the regulation mark in a white box,
/// the set code and language white on a black box, then the number over the set size in dark italics and the
/// rarity symbol. The set code is TCGplayer's set abbreviation, so the line names the exact printing (the number
/// alone repeats across every 88-card set, and Prize Pack reprints share it). Whole-card image hashes tell
/// Pokémon cards apart poorly (one frame layout per type colour), so this read is what decides most cards.
/// The black box is found on the scan (<see cref="FindSetBox"/>: the one solid dark rectangle of the right
/// shape); the set code is read inside it and the number just right of it (see
/// <c>OcrMatchingService.ReadPokemonCode</c>). Older cards print no box, and their scans aren't read here.
/// Measured on fi-8170 scans: box ≈ 0.055–0.075 of the card wide, ≈ 0.020 tall, at y ≈ 0.925–0.945.
/// </summary>
public static partial class PokemonCodeReader
{
    /// <summary>Where to look for the black set-code box (fractions of the upright card): the bottom-left, with
    /// room for framing drift and a scan that kept some of the scanner bed beside the card.</summary>
    internal static readonly (double X, double Y, double W, double H) SearchArea = (0.02, 0.86, 0.40, 0.125);

    internal const string SetWhitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    internal const string NumberWhitelist = "0123456789/";

    // Language markers printed after the set code ("SCR EN"). English cards print EN.
    private static readonly HashSet<string> Languages = new(StringComparer.Ordinal) { "EN", "FR", "DE", "IT", "ES", "PT" };

    /// <summary>The set-code box, in pixels of the searched area. <see cref="Inverted"/>: a white box with dark
    /// letters, printed on dark-banded cards (Darkness, Fighting, Metal…), whose number is white too.</summary>
    internal readonly record struct Box(int X0, int Y0, int X1, int Y1, bool Inverted = false)
    {
        public int Width => X1 - X0 + 1;
        public int Height => Y1 - Y0 + 1;
    }

    /// <summary>The set code + language box in a BGRA area of the card: the connected run of box-coloured pixels
    /// (near-black; on a dark band, near-white) whose bounding box is a text-high rectangle 1.5–2.8× as wide as tall
    /// (three letters + language; the number runs ~3.4×; a white box holding the letters alone, 1.2×), well filled (the letters are holes in it) and solid along
    /// its edge. The regulation mark's box is square, the number and illustrator text are thin glyphs, so none of
    /// them qualifies. When several qualify the most filled, largest wins. Both colours are looked for and the
    /// bigger box is kept: the letters inside a box can pass for a small box of the other colour (a white box's
    /// dark "POR"), but never enclose the real one. A white box can sit close enough to the number's white backing
    /// that their glow joins them; when no white box stands alone, one eroded pixel parts them.</summary>
    internal static Box? FindSetBox(byte[] bgra, int width, int height, int cardHeight)
    {
        var black = FindSetBox(bgra, width, height, cardHeight, inverted: false, erode: false);
        var white = FindSetBox(bgra, width, height, cardHeight, inverted: true, erode: false)
                    ?? FindSetBox(bgra, width, height, cardHeight, inverted: true, erode: true);
        if (black is not { } k) return white;
        if (white is not { } w) return black;
        return w.Width * w.Height > k.Width * k.Height ? w : k;
    }

    private static Box? FindSetBox(byte[] bgra, int width, int height, int cardHeight, bool inverted, bool erode)
    {
        // "dark" = the box's colour: near-black, or near-white when inverted.
        var dark = new bool[width * height];
        for (int i = 0, p = 0; p < dark.Length; i += 4, p++)
        {
            int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
            dark[p] = inverted ? Math.Min(r, Math.Min(g, b)) > 165 : Math.Max(r, Math.Max(g, b)) < 130;
        }
        if (erode) dark = Erode(dark, width, height);

        int minH = Math.Max(6, cardHeight * 15 / 1000), maxH = Math.Max(minH + 2, cardHeight * 36 / 1000);
        var seen = new bool[dark.Length];
        var stack = new Stack<int>();
        Box? best = null;
        double bestScore = 0;
        for (int start = 0; start < dark.Length; start++)
        {
            if (!dark[start] || seen[start]) continue;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, count = 0;
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                int x = p % width, y = p / width;
                count++;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
                if (x > 0 && dark[p - 1] && !seen[p - 1]) { seen[p - 1] = true; stack.Push(p - 1); }
                if (x < width - 1 && dark[p + 1] && !seen[p + 1]) { seen[p + 1] = true; stack.Push(p + 1); }
                if (y > 0 && dark[p - width] && !seen[p - width]) { seen[p - width] = true; stack.Push(p - width); }
                if (y < height - 1 && dark[p + width] && !seen[p + width]) { seen[p + width] = true; stack.Push(p + width); }
            }

            int w = x1 - x0 + 1, h = y1 - y0 + 1;
            // A white box can hold the set code alone, the language printed white on the band after it.
            if (h < minH || h > maxH || w < h * (inverted ? 12 : 15) / 10 || w > h * 28 / 10) continue;
            var fill = (double)count / (w * h);
            if (fill < 0.28) continue;
            // A box is dark all along its edge; a run of glyphs touches its bounding box only here and there.
            // Measured one pixel in: the box's corners are rounded and its outermost pixels blend into the rim.
            int ex0 = x0 + 1, ex1 = x1 - 1, ey0 = y0 + 1, ey1 = y1 - 1;
            int edge = 0, edgeDark = 0;
            for (int x = ex0; x <= ex1; x++)
            {
                edge += 2;
                if (dark[ey0 * width + x]) edgeDark++;
                if (dark[ey1 * width + x]) edgeDark++;
            }
            for (int y = ey0 + 1; y < ey1; y++)
            {
                edge += 2;
                if (dark[y * width + ex0]) edgeDark++;
                if (dark[y * width + ex1]) edgeDark++;
            }
            if (edgeDark < edge * 6 / 10) continue;
            var score = fill * w * h;
            if (score > bestScore)
            {
                bestScore = score;
                // An eroded shape is a pixel short of the box on every side.
                best = erode
                    ? new Box(Math.Max(0, x0 - 1), Math.Max(0, y0 - 1), Math.Min(width - 1, x1 + 1), Math.Min(height - 1, y1 + 1), true)
                    : new Box(x0, y0, x1, y1, inverted);
            }
        }
        return best;
    }

    // A mask pixel survives when it and its four neighbours are all set.
    private static bool[] Erode(bool[] mask, int width, int height)
    {
        var eroded = new bool[mask.Length];
        for (int y = 1; y < height - 1; y++)
            for (int x = 1; x < width - 1; x++)
            {
                int p = y * width + x;
                eroded[p] = mask[p] && mask[p - 1] && mask[p + 1] && mask[p - width] && mask[p + width];
            }
        return eroded;
    }

    /// <summary>The set code and language in one read of the box ("SCREN" → ("SCR", "EN")), or null. Every code
    /// printed in the box is three characters starting with a letter; the small language letters after it often
    /// read as junk or not at all, and then the language is null. Two letters are a code with a thin letter lost
    /// ("CR" for CRI): the catalog's codes one letter off it, narrowed by the number's total, name the set.</summary>
    public static (string Set, string? Language)? ParseSet(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var compact = new string(text.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (compact.Length == 2 && compact.All(char.IsLetter)) return (compact, null);
        if (compact.Length < 3 || !char.IsLetter(compact[0]) || compact.Length > 6) return null;
        var rest = compact[3..];
        return (compact[..3], Languages.Contains(rest) ? rest : null);
    }

    /// <summary>The number's columns on the line, traced in the scan from just right of the set-code box (dark ink,
    /// or white for an <paramref name="inverted"/> line): the first ink within ~1.2 box heights, then on while the
    /// gaps stay under ~0.3 box heights (the digits sit closer; the rarity symbol usually sits ~0.45 further on).
    /// Null when there's no ink there (a full-art card) or the run isn't number-wide (2–5.5 box heights).</summary>
    internal static (int Start, int End)? FindNumberSpan(SKBitmap bitmap, int fromX, int y0, int y1, int boxHeight, bool inverted)
    {
        int limit = Math.Min(bitmap.Width, fromX + boxHeight * 6);
        if (limit - fromX < boxHeight * 2) return null;
        var crop = new System.Drawing.Rectangle(fromX, y0, limit - fromX, y1 - y0 + 1);
        using var band = ImageOps.Crop(bitmap, crop);
        var px = ImageOps.GetBgra(band);
        int w = band.Width, h = band.Height;
        var ink = new bool[w];
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h && !ink[x]; y++)
            {
                int i = (y * w + x) * 4;
                ink[x] = inverted
                    ? Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])) > 165
                    : Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) < 130;
            }

        // The number is the first run of ink (glyphs no further apart than a third of the box's height) that is
        // wide enough; beside a white box a run no wider than the box is high before it is the language printed
        // outside the box ("EN"), skipped when the next run starts close after it.
        int start = Array.IndexOf(ink, true);
        if (start < 0 || start > boxHeight * 12 / 10) return null;
        int maxGap = Math.Max(2, boxHeight * 3 / 10);
        while (true)
        {
            int end = start, next = -1;
            for (int x = start + 1; x < w; x++)
            {
                if (!ink[x]) continue;
                if (x - end > maxGap) { next = x; break; }
                end = x;
            }
            int width = end - start + 1;
            if (width >= boxHeight * 2)
                return width > boxHeight * 55 / 10 ? null : (fromX + start, fromX + end);
            if (!inverted || width > boxHeight || next < 0 || next - end > boxHeight * 12 / 10) return null;
            start = next;
        }
    }

    /// <summary>Glyph canvas: each glyph is scaled to <see cref="GlyphHeight"/> rows (keeping its width, so a "1" stays
    /// narrow) and centred in <see cref="GlyphWidth"/> columns.</summary>
    internal const int GlyphWidth = 16, GlyphHeight = 24;

    /// <summary>The glyphs of an upright (sheared) number line, left to right, each normalized to the glyph canvas
    /// (row-major, true = ink). The line's ink is split into column runs; specks (under half the tallest run's
    /// height) are dropped, and a run much wider than a digit — two glyphs whose bold strokes touch — is cut into
    /// equal parts.</summary>
    internal static List<bool[]> SegmentGlyphs(bool[] ink, int width, int height)
    {
        var runs = new List<(int X0, int X1)>();
        int start = -1;
        for (int x = 0; x <= width; x++)
        {
            bool any = false;
            if (x < width)
                for (int y = 0; y < height && !any; y++) any = ink[y * width + x];
            if (any && start < 0) start = x;
            if (!any && start >= 0) { runs.Add((start, x - 1)); start = -1; }
        }

        (int Y0, int Y1) Rows(int x0, int x1)
        {
            int top = -1, bottom = -1;
            for (int y = 0; y < height; y++)
                for (int x = x0; x <= x1; x++)
                    if (ink[y * width + x])
                    {
                        if (top < 0) top = y;
                        bottom = y;
                        break;
                    }
            return (top, bottom);
        }

        var glyphs = runs.Select(r => (r.X0, r.X1, Rows: Rows(r.X0, r.X1))).ToList();
        if (glyphs.Count == 0) return [];
        int tallest = glyphs.Max(g => g.Rows.Y1 - g.Rows.Y0 + 1);
        glyphs = glyphs.Where(g => g.Rows.Y1 - g.Rows.Y0 + 1 >= tallest / 2).ToList();

        // A run past ~1.15 of the height holds touching digits: cut into as many digits as fit, each where the ink
        // is thinnest near its expected boundary (bold strokes touch at a point, not along a column).
        double digitWidth = tallest * DigitWidthRatio;
        var cut = new List<(int X0, int X1)>();
        foreach (var g in glyphs)
        {
            int w = g.X1 - g.X0 + 1;
            int parts = w > tallest * 115 / 100 ? Math.Max(2, (int)Math.Round(w / digitWidth)) : 1;
            int from = g.X0;
            for (int i = 1; i < parts; i++)
            {
                int expected = g.X0 + w * i / parts, reach = Math.Max(1, w / parts / 3);
                int best = expected, bestInk = int.MaxValue;
                for (int x = Math.Max(from + 1, expected - reach); x <= Math.Min(g.X1 - 1, expected + reach); x++)
                {
                    int count = 0;
                    for (int y = 0; y < height; y++) if (ink[y * width + x]) count++;
                    if (count < bestInk || (count == bestInk && Math.Abs(x - expected) < Math.Abs(best - expected)))
                    {
                        bestInk = count;
                        best = x;
                    }
                }
                cut.Add((from, best - 1));
                from = best + 1;
            }
            cut.Add((from, g.X1));
        }

        var result = new List<bool[]>();
        foreach (var (x0, x1) in cut)
        {
            var (y0, y1) = Rows(x0, x1);
            if (y0 < 0) continue;
            int gw = x1 - x0 + 1, gh = y1 - y0 + 1;
            double scale = (double)GlyphHeight / gh;
            int sw = Math.Min(GlyphWidth, Math.Max(1, (int)Math.Round(gw * scale)));
            int left = (GlyphWidth - sw) / 2;
            var canvas = new bool[GlyphWidth * GlyphHeight];
            for (int cy = 0; cy < GlyphHeight; cy++)
                for (int cx = 0; cx < sw; cx++)
                {
                    // Area sample: ink when at least half the source pixels under this cell are ink.
                    int sx0 = x0 + cx * gw / sw, sx1 = Math.Max(sx0, x0 + (cx + 1) * gw / sw - 1);
                    int sy0 = y0 + cy * gh / GlyphHeight, sy1 = Math.Max(sy0, y0 + (cy + 1) * gh / GlyphHeight - 1);
                    int on = 0, all = 0;
                    for (int sy = sy0; sy <= sy1; sy++)
                        for (int sx = sx0; sx <= sx1; sx++) { all++; if (ink[sy * width + sx]) on++; }
                    canvas[cy * GlyphWidth + left + cx] = on * 2 >= all;
                }
            result.Add(canvas);
        }
        return result;
    }

    /// <summary>Reads an upright (sheared) number line by template: each glyph from <see cref="SegmentGlyphs"/> takes
    /// the character whose template it agrees with best, or '?' when none agrees well (a rarity symbol, a speck).
    /// Tesseract reads this italic face's "1" as "7" more often than not; the shapes don't confuse.</summary>
    internal static string ReadGlyphs(bool[] ink, int width, int height)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var glyph in SegmentGlyphs(ink, width, height))
        {
            char best = '?';
            double bestScore = 0;
            foreach (var (c, template) in Templates)
            {
                int agree = 0;
                for (int i = 0; i < glyph.Length; i++) if (glyph[i] == template[i]) agree++;
                double score = (double)agree / glyph.Length;
                if (score > bestScore) { bestScore = score; best = c; }
            }
            sb.Append(bestScore >= MinGlyphAgreement ? best : '?');
        }
        return sb.ToString();
    }

    // How much of the canvas a glyph must share with its best template to be read as that character.
    private const double MinGlyphAgreement = 0.78;

    // A digit's width per unit of its height, as SegmentGlyphs counts touching digits.
    private const double DigitWidthRatio = 0.82;

    // The number's glyphs ("0"–"9", "/"), averaged from fi-8170 scans of Scarlet & Violet and Mega Evolution cards
    // (sheared upright, normalized as SegmentGlyphs does; '#' = ink in at least half the samples).
    internal static readonly Dictionary<char, bool[]> Templates = new Dictionary<char, string[]>
    {
        ['/'] =
        [
            "...........###..",
            "..........####..",
            ".........#####..",
            ".........#####..",
            "........#####...",
            "........#####...",
            "........#####...",
            "........#####...",
            "........####....",
            ".......#####....",
            ".......####.....",
            "......#####.....",
            ".....#####......",
            ".....#####......",
            "....#####.......",
            "....#####.......",
            "....#####.......",
            "....#####.......",
            "...######.......",
            "...#####........",
            "..######........",
            "..#####.........",
            "..####..........",
            "..####..........",
        ],
        ['0'] =
        [
            ".....######.....",
            ".....#######....",
            "...##########...",
            "..############..",
            "..############..",
            ".######..######.",
            ".######....####.",
            ".#####.....#####",
            "..####.....#####",
            ".#####.....#####",
            "#####......#####",
            "#####......#####",
            "#####......#####",
            "#####.....######",
            "#####.....######",
            "#####......#####",
            ".#####.....#####",
            "..#####....#####",
            "..#####...#####.",
            "..#############.",
            "...###########..",
            "...##########...",
            "....########....",
            ".....#######....",
        ],
        ['1'] =
        [
            "........#####...",
            ".......######...",
            ".....########...",
            "...##########...",
            "..###########...",
            ".#############..",
            "...###########..",
            "....##########..",
            "......########..",
            "........######..",
            "........######..",
            "........#####...",
            "........#####...",
            ".......######...",
            ".......######...",
            ".......######...",
            "........######..",
            "........######..",
            "........######..",
            "........#####...",
            ".......######...",
            ".......######...",
            "........#####...",
            "........####....",
        ],
        ['2'] =
        [
            "...########.....",
            "..##########....",
            ".############...",
            ".#############..",
            "...#...########.",
            ".........######.",
            "..........######",
            "...........#####",
            "...........#####",
            "..........######",
            ".........######.",
            "........#######.",
            ".......#######..",
            ".......######...",
            "......#######...",
            ".....#######....",
            "....########....",
            "...########.....",
            ".##########.....",
            "############....",
            "###############.",
            "###############.",
            ".##############.",
            ".##############.",
        ],
        ['3'] =
        [
            "...########.....",
            "..##########....",
            ".############...",
            "..############..",
            ".......########.",
            "........#######.",
            ".........######.",
            ".........######.",
            ".........######.",
            ".....##########.",
            "....##########..",
            "....#########...",
            "....#########...",
            ".....#########..",
            "......#########.",
            ".........######.",
            "..........######",
            "..........######",
            ".........#######",
            "........########",
            "###############.",
            "##############..",
            ".###########....",
            ".###########....",
        ],
        ['4'] =
        [
            "........#####...",
            "........######..",
            ".......#######..",
            "......########..",
            ".....#########..",
            ".....#########..",
            ".....#########..",
            ".....##########.",
            "....##########..",
            "...###########..",
            "...###########..",
            "..#####..#####..",
            ".#####...#####..",
            "######...#####..",
            "##############..",
            "###############.",
            "################",
            "################",
            "..##############",
            "...#############",
            "........#######.",
            ".........#####..",
            ".........####...",
            ".........####...",
        ],
        ['5'] =
        [
            "...###########..",
            "..#############.",
            ".##############.",
            ".#############..",
            "#######.........",
            ".######.........",
            ".######.........",
            ".#######........",
            "..#######.......",
            ".###########....",
            ".############...",
            "..############..",
            "......########..",
            "........#######.",
            ".........######.",
            "..........######",
            "..........######",
            "..........######",
            ".........#######",
            "........#######.",
            ".##############.",
            "##############..",
            ".############...",
            "..###########...",
        ],
        ['6'] =
        [
            "......########..",
            ".....#########..",
            "...############.",
            "...###########..",
            "..#######.......",
            ".#######........",
            ".######.........",
            ".#######........",
            ".#########......",
            ".############...",
            "#############...",
            "##############..",
            "###############.",
            "######...######.",
            "######....#####.",
            "######....#####.",
            ".#####.....#####",
            "..#####....#####",
            "..#####...######",
            "..######.######.",
            "...############.",
            "...###########..",
            "....#########...",
            ".....########...",
        ],
        ['7'] =
        [
            ".###############",
            "################",
            "################",
            ".###############",
            ".....###########",
            "........########",
            ".........#######",
            ".........#######",
            ".........######.",
            ".........######.",
            "........######..",
            ".......######...",
            ".......######...",
            "......######....",
            ".....#######....",
            ".....######.....",
            ".....######.....",
            ".....######.....",
            ".....######.....",
            "....#######.....",
            "...######.......",
            "...######.......",
            "...#####........",
            "..######........",
        ],
        ['8'] =
        [
            "....########....",
            "....########....",
            "..############..",
            ".##############.",
            ".######..######.",
            ".######...#####.",
            ".######....#####",
            "..#####....#####",
            "..######..######",
            "...############.",
            "...############.",
            "..############..",
            "..############..",
            ".#############..",
            "###############.",
            "######....######",
            "######.....#####",
            "######.....#####",
            ".######....#####",
            ".######...######",
            "..#############.",
            "..#############.",
            "....#########...",
            "....#########...",
        ],
        ['9'] =
        [
            "....#######.....",
            "....########....",
            "..###########...",
            ".#############..",
            "#######.######..",
            "######...######.",
            "######.....####.",
            ".#####.....#####",
            ".#####.....#####",
            ".#####.....#####",
            ".######...######",
            "..##############",
            "..##############",
            "..##############",
            "...#############",
            "......##########",
            ".........#######",
            "..........######",
            ".........######.",
            "........#######.",
            "..############..",
            "..###########...",
            "..##########....",
            "..#########.....",
        ],
    }.ToDictionary(kv => kv.Key, kv => string.Concat(kv.Value).Select(ch => ch == '#').ToArray());

    // "{n}/{total}" or a lone number (promos, energies print "002"). 'O' never reads here: digits-only whitelist.
    // A rarity symbol printed tight against the total can read as one more digit after it ("088" + "0").
    [GeneratedRegex(@"(?<![0-9])([0-9]{1,3})\s*(?:/\s*([0-9]{2,3})[0-9]?)?(?![0-9])")]
    private static partial Regex NumberPattern();

    /// <summary>The number and total in one read ("017/142" → ("17", "142"); "002" → ("2", null)), or null.
    /// The first number with a total wins over a lone number.</summary>
    public static (string Number, string? Total)? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        (string, string?)? lone = null;
        foreach (Match m in NumberPattern().Matches(text))
        {
            var number = m.Groups[1].Value.TrimStart('0');
            if (number.Length == 0) continue;
            if (m.Groups[2].Success)
            {
                var total = m.Groups[2].Value.TrimStart('0');
                if (total.Length == 0) continue;
                // A secret rare runs past the set size, but not by more than the set again.
                if (int.Parse(number) > 2 * int.Parse(total) + 20) continue;
                return (number, total);
            }
            lone ??= (number, null);
        }
        return lone;
    }

    /// <summary>Whether a number read fits a template read with unknown glyphs ('?'): printed with its zeros
    /// ("078/088"), it lines up somewhere in <paramref name="glyphs"/> with every known glyph it covers agreeing,
    /// and at least two known glyphs among them, so an all-'?' read backs nothing.</summary>
    public static bool FitsGlyphs(string number, string? total, string glyphs)
    {
        var printed = total is null ? number.PadLeft(3, '0') : $"{number.PadLeft(3, '0')}/{total.PadLeft(3, '0')}";
        for (int offset = 0; offset + printed.Length <= glyphs.Length; offset++)
        {
            int known = 0;
            bool fits = true;
            for (int i = 0; i < printed.Length && fits; i++)
            {
                var g = glyphs[offset + i];
                if (g == '?') continue;
                if (g != printed[i]) fits = false;
                else known++;
            }
            if (fits && known >= 2) return true;
        }
        return false;
    }

    /// <summary>Canonical form of a catalog or printed number for comparison: leading zeros dropped from each
    /// part ("009/088" → "9/88").</summary>
    public static string CanonicalNumber(string number) =>
        string.Join('/', number.Trim().ToUpperInvariant().Split('/').Select(p =>
        {
            var digits = p.Trim().TrimStart('0');
            return digits.Length == 0 ? "0" : digits;
        }));
}
