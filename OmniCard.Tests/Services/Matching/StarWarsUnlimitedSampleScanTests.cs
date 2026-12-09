using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Imaging;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Local-only evaluation over the full fi-8170 sample folder of Star Wars: Unlimited scans (90 cards: Twin Suns,
/// SOR, SHD, TWI, JTL, LOF, SEC, LAW, tokens, a sideways base, two leaders scanned on their unit side). Set
/// <c>OMNICARD_SWU_SCANS</c> to the folder ("0001.png" …) to run it; without it the test does nothing. The
/// committed fixtures (<see cref="StarWarsUnlimitedCodeOcrTests"/>) are a slice of the same scans.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class StarWarsUnlimitedSampleScanTests(ITestOutputHelper output)
{
    /// <summary>The code line printed on each sample, as read by eye: set, number/total. Null = nothing printed
    /// on the scanned face (a leader's unit side). 0002 is a base fed sideways.</summary>
    internal static readonly Dictionary<string, (string Set, string Number)?> Truth = new()
    {
        ["0001"] = ("TS26", "T1/T4"), ["0002"] = ("TS26", "10/84"), ["0003"] = ("TS26", "T4/T4"),
        ["0004"] = ("TS26", "T4/T4"), ["0005"] = ("TS26", "T4/T4"), ["0006"] = ("TS26", "T3/T4"),
        ["0007"] = ("TS26", "T3/T4"), ["0008"] = ("TS26", "T3/T4"), ["0009"] = null, ["0010"] = null,
        ["0011"] = ("TS26", "16/84"), ["0012"] = ("TWI", "80/257"), ["0013"] = ("TS26", "38/84"),
        ["0014"] = ("TS26", "73/84"), ["0015"] = ("TWI", "183/257"), ["0016"] = ("TS26", "49/84"),
        ["0017"] = ("TS26", "50/84"), ["0018"] = ("TS26", "75/84"), ["0019"] = ("JTL", "191/262"),
        ["0020"] = ("TS26", "13/84"), ["0021"] = ("TWI", "85/257"), ["0022"] = ("TWI", "187/257"),
        ["0023"] = ("SOR", "38/252"), ["0024"] = ("SOR", "71/252"), ["0025"] = ("TS26", "33/84"),
        ["0026"] = ("SOR", "122/252"), ["0027"] = ("TWI", "207/257"), ["0028"] = ("TS26", "53/84"),
        ["0029"] = ("LAW", "97/264"), ["0030"] = ("TS26", "43/84"), ["0031"] = ("TWI", "252/257"),
        ["0032"] = ("TS26", "15/84"), ["0033"] = ("SOR", "178/252"), ["0034"] = ("TWI", "79/257"),
        ["0035"] = ("SEC", "215/264"), ["0036"] = ("TWI", "210/257"), ["0037"] = ("JTL", "33/262"),
        ["0038"] = ("SHD", "29/262"), ["0039"] = ("TWI", "31/257"), ["0040"] = ("TS26", "17/84"),
        ["0041"] = ("TWI", "180/257"), ["0042"] = ("TS26", "76/84"), ["0043"] = ("SEC", "217/264"),
        ["0044"] = ("TWI", "229/257"), ["0045"] = ("TWI", "33/257"), ["0046"] = ("TWI", "81/257"),
        ["0047"] = ("TWI", "181/257"), ["0048"] = ("LOF", "110/264"), ["0049"] = ("TS26", "74/84"),
        ["0050"] = ("TWI", "230/257"), ["0051"] = ("SOR", "83/252"), ["0052"] = ("SHD", "31/262"),
        ["0053"] = ("TS26", "44/84"), ["0054"] = ("LOF", "65/264"), ["0055"] = ("TS26", "77/84"),
        ["0056"] = ("TS26", "27/84"), ["0057"] = ("SEC", "33/264"), ["0058"] = ("TS26", "54/84"),
        ["0059"] = ("SEC", "263/264"), ["0060"] = ("TWI", "113/257"), ["0061"] = ("TS26", "78/84"),
        ["0062"] = ("TWI", "36/257"), ["0063"] = ("TWI", "84/257"), ["0064"] = ("TS26", "51/84"),
        ["0065"] = ("SEC", "118/264"), ["0066"] = ("TS26", "42/84"), ["0067"] = ("TWI", "185/257"),
        ["0068"] = ("JTL", "71/262"), ["0069"] = ("LOF", "120/264"), ["0070"] = ("JTL", "229/262"),
        ["0071"] = ("SHD", "71/262"), ["0072"] = ("TS26", "79/84"), ["0073"] = ("TS26", "56/84"),
        ["0074"] = ("TS26", "81/84"), ["0075"] = ("SOR", "186/252"), ["0076"] = ("TS26", "52/84"),
        ["0077"] = ("SEC", "39/264"), ["0078"] = ("TWI", "238/257"), ["0079"] = ("TS26", "83/84"),
        ["0080"] = ("TWI", "128/257"), ["0081"] = ("TS26", "60/84"), ["0082"] = ("TS26", "47/84"),
        ["0083"] = ("TS26", "37/84"), ["0084"] = ("SEC", "91/264"), ["0085"] = ("TWI", "190/257"),
        ["0086"] = ("SEC", "123/264"), ["0087"] = ("TS26", "48/84"), ["0088"] = ("TS26", "45/84"),
        ["0089"] = ("TS26", "61/84"), ["0090"] = ("SOR", "92/252"),
    };

    internal static string? Folder =>
        Environment.GetEnvironmentVariable("OMNICARD_SWU_SCANS") is { Length: > 0 } dir && Directory.Exists(dir) ? dir : null;

    /// <summary>Every upright card that prints a line: the number must be among the reads (primary or an
    /// alternate — the catalog lookup tries them all and the image picks) and the set code no more than a
    /// letter off (the lookup snaps it to the catalog's codes).</summary>
    [Fact]
    public async Task UprightScans_ReadSetAndNumber()
    {
        if (Folder is not { } dir) return;
        using var ocr = new OcrMatchingService(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            NullLogger<OcrMatchingService>.Instance);

        var upright = Truth.Where(t => t.Value is not null && t.Key != "0002").OrderBy(t => t.Key).ToList();
        var results = await ParallelImages.MapAsync(upright, t =>
        {
            var (code, reads) = ocr.ReadStarWarsUnlimitedCodeWithReads(File.ReadAllBytes(Path.Combine(dir, t.Key + ".png")));
            var (set, number) = t.Value!.Value;
            var top = code.CatalogNumber == number;
            var any = top || code.AlternateNumbers.Contains(number);
            var setOk = code.SetCode is { } s && CardMatching.Games.StarWarsUnlimitedService.EditDistance(s, set) <= 1;
            return Task.FromResult((t.Key, top, any, setOk, Exact: code.SetCode == set,
                Line: $"{t.Key} want {set} {number} got {code.SetCode} {code.Language} {code.CatalogNumber} alt [{string.Join(",", code.AlternateNumbers)}]  reads [{string.Join(" | ", reads)}]"));
        });

        foreach (var r in results.Where(r => !r.top || !r.Exact)) output.WriteLine((r.any && r.setOk ? "weak " : "MISS ") + r.Line);
        output.WriteLine($"number: top {results.Count(r => r.top)}/{results.Length}, among reads {results.Count(r => r.any)}; " +
                         $"set: exact {results.Count(r => r.Exact)}, within a letter {results.Count(r => r.setOk)}");
        var usable = results.Where(r => !Truth[r.Key]!.Value.Number.StartsWith('T')).ToList();
        Assert.All(usable, r => Assert.True(r.any && r.setOk, r.Line));
    }
}

