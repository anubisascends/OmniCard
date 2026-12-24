using System.Numerics;
using OmniCard.Shared.Matching;
using SkiaSharp;

namespace OmniCard.Imaging;

/// <summary>
/// Reads the number of a Dragon Ball Super CCG card ("BT14-041", "SD1-04", "EX03-21", "P-554"): white on a small pointed
/// tab in the card's colour at the bottom right, the rarity just after it ("BT14-041 C"). It sits in the same place in
/// the same typeface on every frame since 2017 and on both faces of a Leader, and at the bottom right of a card printed
/// sideways (a Z-Extra) once turned to be read.
/// <para>The numbers have few shapes and evenly spaced digits, so every shape is laid over the tab glyph by glyph
/// (normalised correlation with <see cref="DragonBallSuperGlyphs"/>) and the best place, width and digits win. Tesseract
/// read few real scans: the tab's outline and the art around it end up in its line, and it takes the halftone dots of a
/// yellow tab for parts of the digits (8, 9, 3 and 0 change places).</para>
/// </summary>
public static class DragonBallSuperNumberReader
{
    /// <summary>Where the tab is, with room for a scan that keeps the bed's margin and an image cut to the card's edges.
    /// Fractions of the image.</summary>
    internal static readonly (double X, double Y, double W, double H)
        TabArea = (0.780, 0.930, 0.210, 0.066), SidewaysTabArea = (0.835, 0.895, 0.155, 0.090);

    /// <summary>A capital's height as a share of the card's long side.</summary>
    private const double CapHeight = 0.0113;

    /// <summary>The line's width against the plain one: with a longer rarity ("UC", "SCR") the print is squeezed to fit.</summary>
    private static readonly double[] Widths = [1, 0.94, 0.885, 0.83];

    /// <summary>The numbers' shapes ('#' a digit): boosters, themed boosters and draft boxes have three digits, starter
    /// and expert decks, expansion sets and the Battle Evolution booster two; promos and energy markers no set number.</summary>
    private static readonly string[] Shapes =
    [
        "BT##-###", "BT#-###", "TB##-###", "TB#-###", "DB##-###", "DB#-###", "SD##-##", "SD#-##", "XD##-##", "XD#-##",
        "EX##-##", "EX#-##", "EB##-##", "EB#-##", "P-###", "M-##",
    ];

    /// <summary>Glyphs agreeing less than this speak against a shape, so a longer one that fits beats a part of it.</summary>
    private const double NeutralAgreement = 0.35;

    /// <summary>Below this mean agreement nothing was read; from <see cref="SureAgreement"/> the read is as good as
    /// certain.</summary>
    internal const double MinAgreement = 0.72, SureAgreement = 0.84;

    /// <summary>Other numbers are offered only this close to the best (in summed agreement).</summary>
    private const double AlternativeMargin = 0.12;

    private const int MaxNumbers = 6;

    /// <summary>The widths of the first, rough look, and the agreement below which it saw no number at all.</summary>
    private static readonly double[] RoughWidths = [0.98, 0.885];
    private const double RoughAgreement = 0.45;

    // A glyph as zero-mean, unit-length rows.
    private sealed record Template(char Character, double Advance, int Width, float[] Values);

    private static readonly Template[] Templates = DragonBallSuperGlyphs.All.Select(g =>
    {
        var values = g.Rows.SelectMany(r => r.Select(c => (float)Convert.ToInt32(c.ToString(), 16))).ToArray();
        var mean = values.Average();
        for (var i = 0; i < values.Length; i++) values[i] -= mean;
        var length = (float)Math.Sqrt(values.Sum(v => v * v));
        for (var i = 0; i < values.Length; i++) values[i] /= length;
        return new Template(g.Character, g.Advance, g.Rows[0].Length, values);
    }).ToArray();

    private static int IndexOf(char c) => Array.FindIndex(Templates, t => t.Character == c);

    /// <summary>Reads the number of an upright card, or of a sideways one turned to be read (a landscape image).</summary>
    public static DragonBallSuperNumberRead Read(SKBitmap card)
    {
        var area = card.Width > card.Height ? SidewaysTabArea : TabArea;
        int x = (int)(area.X * card.Width), y = (int)(area.Y * card.Height);
        int w = (int)(area.W * card.Width), h = (int)(area.H * card.Height);
        if (w < 20 || h < 10) return DragonBallSuperNumberRead.Empty;
        using var crop = ImageOps.Crop(card, new System.Drawing.Rectangle(x, y, w, h));
        var scale = DragonBallSuperGlyphs.CapHeight / (Math.Max(card.Width, card.Height) * CapHeight);

        SKBitmap Scaled(double width) => ImageOps.Resize(crop, (int)Math.Round(w * scale / width), (int)Math.Round(h * scale));

        // Every other row at a wide and a narrow print shows how high the line sits; then every width is read just there.
        var last = (int)Math.Round(h * scale) - DragonBallSuperGlyphs.Height;
        if (last < 0) return DragonBallSuperNumberRead.Empty;
        var everyOther = Enumerable.Range(0, last + 1).Where(r => r % 2 == 0).ToArray();
        (double Total, double Agreement, int Row) rough = (0, 0, 0);
        foreach (var width in RoughWidths)
        {
            using var scaled = Scaled(width);
            var look = ReadLine(scaled, everyOther, null);
            if (look.Total > rough.Total) rough = look;
        }
        if (rough.Agreement < RoughAgreement) return new([], rough.Agreement, false);
        var rows = Enumerable.Range(rough.Row - 2, 5).Where(r => r >= 0 && r <= last).ToArray();

        (double Total, double Agreement, int Row) best = (0, 0, 0);
        var found = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var width in Widths)
        {
            using var scaled = Scaled(width);
            var read = ReadLine(scaled, rows, found);
            if (read.Total > best.Total) best = read;
        }
        if (best.Agreement < MinAgreement) return new([], best.Agreement, false);
        var numbers = found.Where(f => f.Value >= best.Total - AlternativeMargin)
            .OrderByDescending(f => f.Value).ThenBy(f => f.Key, StringComparer.Ordinal).Take(MaxNumbers).Select(f => f.Key).ToList();
        return new(numbers, best.Agreement, best.Agreement >= SureAgreement);
    }

    /// <summary>Lays every shape over the given rows (a glyph's top edge): the best one's sum, mean agreement and row.
    /// The numbers it may be go into <paramref name="found"/>.</summary>
    private static (double Total, double Agreement, int Row) ReadLine(SKBitmap line, int[] tops, Dictionary<string, double>? found)
    {
        int width = line.Width, rows = tops.Length;
        // White stands out from every tab colour in the lowest channel (yellow's blue, red's green …).
        var px = ImageOps.GetBgra(line);
        var white = new float[width * line.Height];
        for (var i = 0; i < white.Length; i++) white[i] = Math.Min(px[i * 4], Math.Min(px[i * 4 + 1], px[i * 4 + 2]));

        var maps = Correlate(white, width, line.Height, tops);
        var digits = new float[width * rows];
        Array.Fill(digits, -1);
        for (var d = 0; d < 10; d++)
            for (var i = 0; i < digits.Length; i++) digits[i] = Math.Max(digits[i], maps[d][i]);

        (double Total, double Agreement, int Row) best = (0, 0, 0);
        foreach (var shape in Shapes)
        {
            // Where each glyph starts, from the first one's place.
            var offsets = new int[shape.Length];
            var glyphs = new float[shape.Length][];
            double at = 0;
            for (var i = 0; i < shape.Length; i++)
            {
                var template = shape[i] == '#' ? 0 : IndexOf(shape[i]);
                (offsets[i], glyphs[i]) = ((int)Math.Round(at), shape[i] == '#' ? digits : maps[template]);
                at += Templates[template].Advance;
            }
            var (total, place) = (double.MinValue, -1);
            for (var y = 0; y < rows; y++)
                for (var x = 0; x + offsets[^1] < width; x++)
                {
                    double sum = 0;
                    for (var i = 0; i < shape.Length; i++)
                        sum += (glyphs[i][y * width + x + offsets[i]] - NeutralAgreement) * (shape[i] == '-' ? 0.5 : 1);
                    if (sum > total) (total, place) = (sum, y * width + x);
                }
            if (place < 0) continue;
            if (total > best.Total)
                best = (total, Enumerable.Range(0, shape.Length).Average(i => glyphs[i][place + offsets[i]]), tops[place / width]);
            if (found is null) continue;

            // The likeliest digits there, each step keeping the best few numbers.
            List<(double Total, string Number)> numbers = [(total, "")];
            for (var i = 0; i < shape.Length; i++)
            {
                if (shape[i] != '#') { numbers = numbers.Select(n => (n.Total, n.Number + shape[i])).ToList(); continue; }
                var cell = place + offsets[i];
                numbers = numbers.SelectMany(n => Enumerable.Range(0, 10)
                        .Select(d => (Total: n.Total - (digits[cell] - maps[d][cell]), Number: n.Number + d)))
                    .OrderByDescending(n => n.Total).Take(MaxNumbers * 2).ToList();
            }
            foreach (var (t, number) in numbers)
                if (found.GetValueOrDefault(number, double.MinValue) < t) found[number] = t;
        }
        return best;
    }

    /// <summary>For each glyph, how well it agrees with the image at every place (index into the rows * width + column; -1 where it
    /// doesn't fit), the better of a place and its two neighbours: rounding puts a glyph a pixel off.</summary>
    private static float[][] Correlate(float[] image, int width, int height, int[] tops)
    {
        const int high = DragonBallSuperGlyphs.Height;
        var rows = tops.Length;
        // Running sums give every window's mean and spread at once.
        var sums = new double[(width + 1) * (height + 1)];
        var squares = new double[sums.Length];
        for (var y = 0; y < height; y++)
        {
            double sum = 0, square = 0;
            for (var x = 0; x < width; x++)
            {
                double v = image[y * width + x];
                (sum, square) = (sum + v, square + v * v);
                var i = (y + 1) * (width + 1) + x + 1;
                (sums[i], squares[i]) = (sums[i - width - 1] + sum, squares[i - width - 1] + square);
            }
        }

        return Templates.Select(t =>
        {
            var map = new float[width * rows];
            Array.Fill(map, -1);
            var n = t.Width * high;
            for (var row = 0; row < rows; row++)
                for (var x = 0; x + t.Width <= width; x++)
                {
                    var y = tops[row];
                    float dot = 0;
                    for (var r = 0; r < high; r++)
                        dot += Dot(image.AsSpan((y + r) * width + x, t.Width), t.Values.AsSpan(r * t.Width, t.Width));
                    double Window(double[] s) => s[(y + high) * (width + 1) + x + t.Width] - s[y * (width + 1) + x + t.Width]
                                                 - s[(y + high) * (width + 1) + x] + s[y * (width + 1) + x];
                    double mean = Window(sums) / n, spread = Math.Sqrt(Math.Max(0, Window(squares) / n - mean * mean));
                    // Hardly any contrast is noise, not a glyph.
                    map[row * width + x] = (float)(dot / (Math.Max(spread, 8) * Math.Sqrt(n)));
                }
            var near = new float[map.Length];
            for (var y = 0; y < rows; y++)
                for (var x = 0; x < width; x++)
                {
                    var i = y * width + x;
                    near[i] = Math.Max(map[i], Math.Max(x > 0 ? map[i - 1] : -1, x < width - 1 ? map[i + 1] : -1));
                }
            return near;
        }).ToArray();
    }

    private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        float sum = 0;
        var i = 0;
        for (; i <= a.Length - Vector<float>.Count; i += Vector<float>.Count)
            sum += Vector.Dot(new Vector<float>(a[i..]), new Vector<float>(b[i..]));
        for (; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }
}
