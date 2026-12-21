using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using OmniCard.Shared.Audit;

namespace OmniCard.Audit.Exporters;

/// <summary>
/// Reports ▸ Shrinkage as a Letter PDF: the range and scope, a summary per reason, the trend per period, then every
/// record (voided ones struck through and left out of the totals), with page numbers in the footer.
/// </summary>
public sealed class ShrinkageReportPdfExporter : IShrinkageReportPdfExporter
{
    private static readonly Color HeaderFill = Colors.Grey.Lighten2;
    private static readonly Color RowStripe = Colors.Grey.Lighten4;
    private static readonly Color GridLine = Colors.Grey.Lighten2;

    public byte[] Export(ShrinkageReportPdf report)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.FontDiscoveryPaths.Clear();

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(8));

                page.Header().Column(col =>
                {
                    col.Item().Text(report.Title).FontSize(16).Bold();
                    col.Item().PaddingTop(2).Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(9));
                        t.Span(report.Range);
                        if (!string.IsNullOrWhiteSpace(report.Scope)) t.Span($" · {report.Scope}");
                    });
                    col.Item().PaddingTop(2).Text($"Generated {report.GeneratedAt:yyyy-MM-dd HH:mm}")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingVertical(6).LineHorizontal(1).LineColor(GridLine);
                });

                page.Content().Column(content =>
                {
                    content.Spacing(10);
                    content.Item().Text("Summary").FontSize(11).Bold();
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(d =>
                        {
                            d.RelativeColumn(3);
                            d.RelativeColumn(1.5f);
                            d.RelativeColumn(1.5f);
                            d.RelativeColumn(2);
                            d.RelativeColumn(2);
                        });
                        Header(table, ("Reason", false), ("Records", true), ("Copies", true), ("Cost", true), ("Market value", true));
                        var i = 0;
                        foreach (var total in report.Totals)
                        {
                            var last = i == report.Totals.Count - 1;
                            var fill = i++ % 2 == 0 ? Colors.White : RowStripe;
                            Cell(table, fill, total.Label, bold: last);
                            Cell(table, fill, total.Records.ToString("N0", CultureInfo.InvariantCulture), right: true, bold: last);
                            Cell(table, fill, total.Units.ToString("N0", CultureInfo.InvariantCulture), right: true, bold: last);
                            Cell(table, fill, Money(total.Cost), right: true, bold: last);
                            Cell(table, fill, Money(total.Market), right: true, bold: last);
                        }
                    });

                    if (report.Periods.Count > 0)
                    {
                        content.Item().Text("Over time").FontSize(11).Bold();
                        content.Item().Table(table =>
                        {
                            table.ColumnsDefinition(d =>
                            {
                                d.RelativeColumn(2);
                                for (var c = 0; c < 5; c++) d.RelativeColumn(1.5f);
                            });
                            Header(table, ("Period", false), ("Copies", true), ("Cost", true), ("Stolen", true), ("Lost", true), ("Damaged", true));
                            var i = 0;
                            foreach (var p in report.Periods)
                            {
                                var fill = i++ % 2 == 0 ? Colors.White : RowStripe;
                                Cell(table, fill, p.Label);
                                Cell(table, fill, p.Units.ToString("N0", CultureInfo.InvariantCulture), right: true);
                                Cell(table, fill, Money(p.Cost), right: true);
                                Cell(table, fill, Money(p.Stolen), right: true);
                                Cell(table, fill, Money(p.Lost), right: true);
                                Cell(table, fill, Money(p.Damaged), right: true);
                            }
                        });
                    }

                    content.Item().Text("Records").FontSize(11).Bold();
                    if (report.Rows.Count == 0)
                    {
                        content.Item().Text("Nothing was recorded as stolen, lost or damaged.").Italic();
                        return;
                    }
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(d =>
                        {
                            d.RelativeColumn(1.6f); // date
                            d.RelativeColumn(1.2f); // reason
                            d.RelativeColumn(4);    // item
                            d.RelativeColumn(1.4f); // game
                            d.RelativeColumn(2.4f); // location
                            d.RelativeColumn(0.8f); // qty
                            d.RelativeColumn(1.3f); // cost
                            d.RelativeColumn(1.3f); // market
                            d.RelativeColumn(3);    // note
                            d.RelativeColumn(1.4f); // by
                        });
                        Header(table, ("Occurred", false), ("Reason", false), ("Item", false), ("Game", false), ("Location", false),
                            ("Qty", true), ("Cost", true), ("Market", true), ("Note", false), ("By", false));
                        var i = 0;
                        foreach (var r in report.Rows)
                        {
                            var fill = i++ % 2 == 0 ? Colors.White : RowStripe;
                            var item = r.SetCode is { Length: > 0 } set ? $"{r.Item} ({set.ToUpperInvariant()})" : r.Item;
                            Cell(table, fill, r.OccurredAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), voided: r.Voided);
                            Cell(table, fill, r.Voided ? $"{r.Reason} (voided)" : r.Reason, voided: r.Voided);
                            Cell(table, fill, item, voided: r.Voided);
                            Cell(table, fill, r.Game, voided: r.Voided);
                            Cell(table, fill, r.Location ?? "—", voided: r.Voided);
                            Cell(table, fill, r.Quantity.ToString("N0", CultureInfo.InvariantCulture), right: true, voided: r.Voided);
                            Cell(table, fill, r.MissingCost ? "no cost" : Money(r.Cost), right: true, voided: r.Voided);
                            Cell(table, fill, r.Market is decimal m ? Money(m) : "—", right: true, voided: r.Voided);
                            Cell(table, fill, r.Note ?? "", voided: r.Voided);
                            Cell(table, fill, r.RecordedBy, voided: r.Voided);
                        }
                    });
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("Page ");
                    t.CurrentPageNumber();
                    t.Span(" of ");
                    t.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    private static string Money(decimal value) => value.ToString("$#,##0.00;-$#,##0.00", CultureInfo.InvariantCulture);

    private static void Header(TableDescriptor table, params (string Text, bool Right)[] columns) =>
        table.Header(header =>
        {
            foreach (var (text, right) in columns)
            {
                var cell = header.Cell().Background(HeaderFill).Padding(3);
                (right ? cell.AlignRight() : cell).Text(text).Bold();
            }
        });

    private static void Cell(TableDescriptor table, Color fill, string text, bool right = false, bool bold = false, bool voided = false)
    {
        var cell = table.Cell().Background(fill).BorderBottom(0.5f).BorderColor(GridLine).Padding(3);
        var span = (right ? cell.AlignRight() : cell).Text(text);
        if (bold) span.Bold();
        if (voided) span.Strikethrough().FontColor(Colors.Grey.Darken1);
    }
}
