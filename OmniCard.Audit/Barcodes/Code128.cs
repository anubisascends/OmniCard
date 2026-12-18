namespace OmniCard.Audit.Barcodes;

/// <summary>
/// Code 128 (code set B: printable ASCII) as bar/space widths, for barcodes printed on PDFs that a USB or Bluetooth
/// scanner reads back as typed text. <see cref="Encode"/> gives the start symbol, the data, the check symbol and the
/// stop symbol; quiet zones are the caller's.
/// </summary>
public static class Code128
{
    private const int StartB = 104;
    private const int Stop = 106;

    /// <summary>Each symbol's element widths in modules, bar first (the stop symbol has a seventh, final bar).</summary>
    public static readonly IReadOnlyList<string> Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    /// <summary>The symbol values for <paramref name="text"/>: start B, one per character, the check symbol, stop.
    /// Throws for characters outside printable ASCII (space to <c>~</c>).</summary>
    public static IReadOnlyList<int> Symbols(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var symbols = new List<int>(text.Length + 3) { StartB };
        var sum = StartB;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c < ' ' || c > '~')
                throw new ArgumentException($"Code 128 set B can't hold '{c}'.", nameof(text));
            var value = c - ' ';
            symbols.Add(value);
            sum += value * (i + 1);
        }
        symbols.Add(sum % 103);
        symbols.Add(Stop);
        return symbols;
    }

    /// <summary>The element widths in modules, alternating bar, space, bar… starting and ending with a bar.</summary>
    public static IReadOnlyList<int> Encode(string text) =>
        Symbols(text).SelectMany(s => Patterns[s]).Select(c => c - '0').ToList();
}
