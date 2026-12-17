using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using OmniCard.Shared.Audit;

namespace OmniCard.Audit.Exporters;

/// <summary>
/// A custom SQL report as a Letter PDF: title, description, when it was made and how many rows; then the
/// result as a table whose header repeats on every page, columns as wide as their contents (within limits),
/// smaller type as the columns add up, and page numbers in the footer.
/// </summary>
public sealed class CustomReportPdfExporter : ICustomReportPdfExporter
{
    private static readonly Color HeaderFill = Colors.Grey.Lighten2;
    private static readonly Color RowStripe = Colors.Grey.Lighten4;
    private static readonly Color GridLine = Colors.Grey.Lighten2;

    /// <summary>Rows looked at to size the columns.</summary>
    private const int SampleRows = 300;

    public byte[] Export(CustomReportPdf report)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.FontDiscoveryPaths.Clear();

        var columns = report.Columns.Count;
        var fontSize = columns <= 6 ? 9f : columns <= 10 ? 8f : columns <= 16 ? 7f : 6f;
        var weights = Weights(report);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(report.Landscape ? PageSizes.Letter.Landscape() : PageSizes.Letter);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(fontSize));

                page.Header().Column(col =>
                {
                    col.Item().Text(report.Title).FontSize(16).Bold();
                    if (!string.IsNullOrWhiteSpace(report.Description))
                        col.Item().PaddingTop(2).Text(report.Description).FontSize(9);
                    col.Item().PaddingTop(2).Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
                        t.Span($"Generated {report.GeneratedAt:yyyy-MM-dd HH:mm} · {report.Rows.Count:N0} row{(report.Rows.Count == 1 ? "" : "s")}");
                        if (!string.IsNullOrWhiteSpace(report.Source))
                            t.Span($" · {report.Source}");
                    });
                    if (report.Truncated)
                        col.Item().PaddingTop(2).Text($"Only the first {report.MaxRows:N0} rows are shown: the query returned more.")
                            .FontSize(8).Bold().FontColor(Colors.Orange.Darken3);
                    col.Item().PaddingVertical(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().Column(content =>
                {
                    if (columns == 0)
                    {
                        content.Item().Text("The query returned no columns.").Italic();
                        return;
                    }
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(def =>
                        {
                            foreach (var weight in weights)
                                def.RelativeColumn(weight);
                        });

                        table.Header(header =>
                        {
                            foreach (var column in report.Columns)
                            {
                                var cell = header.Cell().Background(HeaderFill).Padding(3);
                                (column.Numeric ? cell.AlignRight() : cell).Text(column.Name).Bold();
                            }
                        });

                        var stripe = 0;
                        foreach (var row in report.Rows)
                        {
                            var fill = stripe++ % 2 == 0 ? Colors.White : RowStripe;
                            for (var i = 0; i < columns; i++)
                            {
                                var cell = table.Cell().Background(fill).BorderBottom(0.5f).BorderColor(GridLine).Padding(3);
                                var text = i < row.Count ? row[i] : "";
                                (report.Columns[i].Numeric ? cell.AlignRight() : cell).Text(text);
                            }
                        }
                    });
                    if (report.Rows.Count == 0)
                        content.Item().PaddingTop(6).Text("No rows.").Italic();
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(8));
                    t.Span("Page ");
                    t.CurrentPageNumber();
                    t.Span(" of ");
                    t.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    /// <summary>Each column's share of the width: its longest header (with slack) or value among the first rows, kept between
    /// 4 and 40 characters so one long text column can't squeeze the rest to nothing.</summary>
    public static float[] Weights(CustomReportPdf report)
    {
        var weights = new float[report.Columns.Count];
        for (var i = 0; i < weights.Length; i++)
        {
            // Headers are bold and never break mid-word if they can help it: a little slack over their length.
            var longest = (int)Math.Ceiling(report.Columns[i].Name.Length * 1.15) + 1;
            foreach (var row in report.Rows.Take(SampleRows))
                if (i < row.Count)
                    longest = Math.Max(longest, row[i].Length);
            weights[i] = Math.Clamp(longest, 4, 40);
        }
        return weights;
    }
}
