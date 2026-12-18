using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using OmniCard.Audit.Barcodes;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Inventory;

namespace OmniCard.Audit.Exporters;

/// <summary>Renders a pick report: its code as text and as a Code 128 barcode (scanned to open the report again),
/// then one row per lot with a tick-box, the product, how many copies, where they are now, how long they've been in
/// stock and a blank to write the new location in. Table styling mirrors <see cref="DeckReturnPdfExporter"/>.</summary>
public sealed class PickReportPdfExporter : IPickReportPdfExporter
{
    private static readonly Color HeaderFill = Colors.Grey.Lighten2;
    private static readonly Color RowStripe = Colors.Grey.Lighten4;
    private static readonly Color GridLine = Colors.Grey.Lighten2;

    /// <summary>One module of the barcode, in points: wide enough for any handheld scanner from a laser print.</summary>
    private const float Module = 1.25f;
    private const float BarHeight = 38f;
    private const int QuietZone = 10;

    private static void HeaderCell(TableCellDescriptor header, string text, bool right = false)
    {
        var cell = header.Cell().Background(HeaderFill).Padding(4);
        (right ? cell.AlignRight() : cell).Text(text).Bold();
    }

    private static IContainer BodyCell(TableDescriptor table, Color fill) =>
        table.Cell().Background(fill).BorderBottom(1).BorderColor(GridLine).Padding(4);

    private static void CheckboxCell(TableDescriptor table, Color fill) =>
        table.Cell().Background(fill).BorderBottom(1).BorderColor(GridLine)
            .Padding(4).AlignCenter().AlignMiddle()
            .Width(12).Height(12).Border(1).BorderColor(Colors.Grey.Darken1);

    private static string Plural(int n, string one, string other) => n == 1 ? one : other;

    /// <summary>"Set #number · Cond · Foil", skipping absent parts.</summary>
    public static string Details(PickReportLine l)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(l.SetCode))
            parts.Add(string.IsNullOrWhiteSpace(l.CollectorNumber) ? l.SetCode!.ToUpperInvariant() : $"{l.SetCode!.ToUpperInvariant()} #{l.CollectorNumber}");
        if (!string.IsNullOrWhiteSpace(l.Condition)) parts.Add(l.Condition!);
        if (l.Foil) parts.Add("Foil");
        if (l.Category != ProductCategory.Single) parts.Add(l.Category.ToString());
        return string.Join("  ·  ", parts);
    }

    /// <summary>The bars of <paramref name="code"/>, drawn as boxes (no image, so it prints sharp at any size).</summary>
    public static void Barcode(IContainer container, string code)
    {
        var widths = Code128.Encode(code);
        container.Height(BarHeight).Row(row =>
        {
            row.ConstantItem(QuietZone * Module);
            for (var i = 0; i < widths.Count; i++)
            {
                var item = row.ConstantItem(widths[i] * Module);
                if (i % 2 == 0) item.Background(Colors.Black);
            }
            row.ConstantItem(QuietZone * Module);
        });
    }

    public void Export(PickReport report, string? siteName, string filePath)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.FontDiscoveryPaths.Clear();

        var lines = report.Lines.OrderBy(l => l.Position).ThenBy(l => l.Id).ToList();
        var copies = lines.Sum(l => l.Quantity);
        var summary = $"{lines.Count} {Plural(lines.Count, "item", "items")}, {copies} {Plural(copies, "copy", "copies")}";
        var by = report.CreatedByName is { Length: > 0 } user ? $" by {user}" : "";
        var where = siteName is { Length: > 0 } ? $"  ·  {siteName}" : "";

        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(40);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("Stock Aging Pick Report").FontSize(18).Bold();
                            left.Item().Text(report.Code).FontSize(14).Bold().LetterSpacing(0.05f);
                            left.Item().Text($"{summary}{where}").FontSize(9).FontColor(Colors.Grey.Darken1);
                            left.Item().Text($"Generated {report.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm}{by}")
                                .FontSize(9).FontColor(Colors.Grey.Medium);
                            if (!string.IsNullOrWhiteSpace(report.Note))
                                left.Item().PaddingTop(2).Text(report.Note).FontSize(9).Italic();
                        });
                        row.AutoItem().AlignRight().AlignMiddle().Column(right =>
                        {
                            right.Item().Element(c => Barcode(c, report.Code));
                            right.Item().AlignCenter().Text("Scan in OmniCard to check off the moves")
                                .FontSize(7).FontColor(Colors.Grey.Medium);
                        });
                    });
                    col.Item().PaddingVertical(8).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingTop(4).Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.ConstantColumn(24);   // Moved (tick-box)
                        columns.RelativeColumn(0.5f); // Qty
                        columns.RelativeColumn(3.4f); // Product
                        columns.RelativeColumn(2.2f); // Current location
                        columns.RelativeColumn(0.6f); // Days
                        columns.RelativeColumn(2f);   // New location (write-in)
                    });

                    table.Header(header =>
                    {
                        HeaderCell(header, "");
                        HeaderCell(header, "Qty");
                        HeaderCell(header, "Product");
                        HeaderCell(header, "Current location");
                        HeaderCell(header, "Days", right: true);
                        HeaderCell(header, "New location");
                    });

                    var row = 0;
                    foreach (var l in lines)
                    {
                        Color fill = row++ % 2 == 0 ? Colors.White : RowStripe;
                        CheckboxCell(table, fill);
                        BodyCell(table, fill).Text(l.Quantity.ToString());
                        BodyCell(table, fill).Column(c =>
                        {
                            c.Item().Text(l.ProductName);
                            if (Details(l) is { Length: > 0 } details)
                                c.Item().Text(details).FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                        BodyCell(table, fill).Column(c =>
                        {
                            c.Item().Text(l.SourceLocationName ?? "No location");
                            var pos = DeckReturnPdfExporter.FormatPosition(l.SourceSection, l.SourcePage, l.SourceSlot);
                            if (pos.Length > 0)
                                c.Item().Text(pos).FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                        BodyCell(table, fill).AlignRight().Text(l.DaysAging.ToString());
                        // A ruled blank to write the new place in.
                        BodyCell(table, fill).PaddingTop(12).LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);
                    }

                    if (lines.Count == 0)
                        table.Cell().ColumnSpan(6).Padding(12).AlignCenter()
                            .Text("Nothing to move.").Italic().FontColor(Colors.Grey.Medium);
                });

                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text(report.Code).FontSize(8).FontColor(Colors.Grey.Medium);
                    row.RelativeItem().AlignCenter().Text(t =>
                    {
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" of ");
                        t.TotalPages();
                    });
                    row.RelativeItem();
                });
            });
        }).GeneratePdf(filePath);
    }
}
