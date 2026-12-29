using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using OmniCard.Shared.Audit;

namespace OmniCard.Audit.Exporters;

/// <summary>Reports ▸ Sales tax and Reports ▸ Accounting export as a Letter PDF: a heading, then one table per
/// section, with page numbers in the footer.</summary>
public sealed class FinancialReportPdfExporter : IFinancialReportPdfExporter
{
    private static readonly Color HeaderFill = Colors.Grey.Lighten2;
    private static readonly Color RowStripe = Colors.Grey.Lighten4;
    private static readonly Color GridLine = Colors.Grey.Lighten2;

    public byte[] Export(FinancialReportPdf report)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.FontDiscoveryPaths.Clear();

        return Document.Create(container => container.Page(page =>
        {
            page.Size(report.Landscape ? PageSizes.Letter.Landscape() : PageSizes.Letter);
            page.Margin(30);
            page.DefaultTextStyle(x => x.FontSize(8));
            page.Header().Column(col =>
            {
                col.Item().Text(report.Title).FontSize(16).Bold();
                col.Item().PaddingTop(2).Text(string.IsNullOrWhiteSpace(report.Scope) ? report.Range : $"{report.Range} · {report.Scope}").FontSize(9);
                col.Item().PaddingTop(2).Text($"Generated {report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
                col.Item().PaddingVertical(6).LineHorizontal(1).LineColor(GridLine);
            });
            page.Content().Column(content =>
            {
                content.Spacing(10);
                foreach (var section in report.Sections)
                {
                    content.Item().EnsureSpace(60).Text(section.Heading).FontSize(11).Bold();
                    if (section.Note is { Length: > 0 } note)
                        content.Item().Text(note).FontColor(Colors.Grey.Darken2);
                    if (section.Rows.Count > 0)
                        content.Item().Table(table => Fill(table, section));
                }
            });
            page.Footer().AlignCenter().Text(t =>
            {
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        })).GeneratePdf();
    }

    private static void Fill(TableDescriptor table, FinancialPdfSection section)
    {
        table.ColumnsDefinition(d =>
        {
            foreach (var column in section.Columns) d.RelativeColumn(column.Width);
        });
        table.Header(header =>
        {
            foreach (var column in section.Columns)
            {
                var cell = header.Cell().Background(HeaderFill).Padding(3);
                (column.Right ? cell.AlignRight() : cell).Text(column.Title).Bold();
            }
        });
        for (var r = 0; r < section.Rows.Count; r++)
        {
            var bold = section.TotalRow && r == section.Rows.Count - 1;
            for (var c = 0; c < section.Columns.Count; c++)
            {
                var cell = table.Cell().Background(r % 2 == 0 ? Colors.White : RowStripe).BorderBottom(0.5f).BorderColor(GridLine).Padding(3);
                var span = (section.Columns[c].Right ? cell.AlignRight() : cell).Text(section.Rows[r][c]);
                if (bold) span.Bold();
            }
        }
    }
}
