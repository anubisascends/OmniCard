using OmniCard.Audit.Barcodes;
using OmniCard.Audit.Exporters;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;

namespace OmniCard.Tests.Services.Audit;

/// <summary>The pick report PDF and the Code 128 barcode it prints its code as.</summary>
public class PickReportPdfExporterTests
{
    [Fact]
    public void Code128_Table_HasEveryStandardSymbolWellFormed()
    {
        Assert.Equal(107, Code128.Patterns.Count);
        Assert.Equal(107, Code128.Patterns.Distinct().Count());
        for (var i = 0; i < 106; i++)
        {
            var widths = Code128.Patterns[i].Select(c => c - '0').ToArray();
            Assert.Equal(6, widths.Length);
            Assert.Equal(11, widths.Sum());
            Assert.All(widths, w => Assert.InRange(w, 1, 4));
            // Code 128's bars always add up to an even number of modules (its built-in parity check).
            Assert.Equal(0, (widths[0] + widths[2] + widths[4]) % 2);
        }
        Assert.Equal("2331112", Code128.Patterns[106]);
    }

    [Fact]
    public void Code128_Symbols_AreStartB_TheText_TheCheckSymbol_AndStop()
    {
        // "PK-7KQ2MX": P=48 K=43 -=13 7=23 K=43 Q=49 2=18 M=45 X=56 (character - 32).
        var symbols = Code128.Symbols("PK-7KQ2MX");
        int[] data = [48, 43, 13, 23, 43, 49, 18, 45, 56];
        var check = (104 + data.Select((v, i) => v * (i + 1)).Sum()) % 103;
        Assert.Equal([104, .. data, check, 106], symbols);

        var widths = Code128.Encode("PK-7KQ2MX");
        Assert.Equal(11 * (data.Length + 2) + 13, widths.Sum());
        Assert.Equal(6 * (data.Length + 2) + 7, widths.Count); // odd: starts and ends with a bar
    }

    [Fact]
    public void Code128_RefusesCharactersOutsidePrintableAscii()
    {
        Assert.Throws<ArgumentException>(() => Code128.Symbols("PK-é"));
        Assert.Throws<ArgumentException>(() => Code128.Symbols("PK\n1"));
    }

    [Fact]
    public void Export_WritesAPdf_ForMixedLines_AndForNone()
    {
        var report = new PickReport
        {
            Code = "PK-7KQ2MX",
            CreatedAt = new DateTime(2026, 12, 18, 15, 0, 0, DateTimeKind.Utc),
            CreatedByName = "andrew",
            Note = "Move the old stock to the front case",
            Lines =
            [
                new PickReportLine { Position = 0, ProductName = "Lightning Bolt", SetCode = "lea", CollectorNumber = "161", Condition = "NM", Foil = true,
                    Quantity = 3, DaysAging = 400, SourceLocationName = "Binder A", SourcePage = 3, SourceSlot = 4, Game = CardGame.Mtg },
                new PickReportLine { Position = 1, ProductName = "Play Booster Display", Category = ProductCategory.Box, Quantity = 1,
                    DaysAging = 200, SourceLocationName = "Back room", SourceSection = "Shelf 2" },
                new PickReportLine { Position = 2, ProductName = "Island", Quantity = 40, DaysAging = 35 },
            ],
        };

        foreach (var (r, site) in new[] { (report, (string?)"Main store"), (new PickReport { Code = "PK-AAAAAA" }, null) })
        {
            var path = Path.Combine(Path.GetTempPath(), $"pick-report-{Guid.NewGuid():N}.pdf");
            try
            {
                new PickReportPdfExporter().Export(r, site, path);
                var bytes = File.ReadAllBytes(path);
                Assert.True(bytes.Length > 1000);
                Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }

    [Fact]
    public void Details_ShowSetNumberConditionFoilAndProductType()
    {
        Assert.Equal("LEA #161  ·  NM  ·  Foil",
            PickReportPdfExporter.Details(new PickReportLine { SetCode = "lea", CollectorNumber = "161", Condition = "NM", Foil = true }));
        Assert.Equal("Box", PickReportPdfExporter.Details(new PickReportLine { Category = ProductCategory.Box }));
    }
}
