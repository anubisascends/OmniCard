using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Sales;

namespace OmniCard.Audit.Exporters;

/// <summary>A <see cref="SlipDocument"/> on a continuous roll the receipt's width, laid out like the receipt.</summary>
public sealed class SlipPdfExporter : ISlipPdfExporter
{
    public byte[] Export(SlipDocument doc)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.FontDiscoveryPaths.Clear();
        var size = (float)doc.FontPointSize;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.ContinuousSize((float)doc.WidthMm, Unit.Millimetre);
                page.Margin((float)doc.MarginMm, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontSize(size));

                page.Content().Column(col =>
                {
                    if (doc.CompanyLogoAbsolutePath is not null && File.Exists(doc.CompanyLogoAbsolutePath))
                        col.Item().AlignCenter().MaxHeight(60).Image(doc.CompanyLogoAbsolutePath).FitHeight();
                    if (!string.IsNullOrWhiteSpace(doc.CompanyName))
                        col.Item().AlignCenter().Text(doc.CompanyName).Bold().FontSize(size + 3);
                    if (!string.IsNullOrWhiteSpace(doc.CompanyAddressBlock))
                        col.Item().AlignCenter().Text(doc.CompanyAddressBlock);
                    if (!string.IsNullOrWhiteSpace(doc.CompanyPhone))
                        col.Item().AlignCenter().Text(doc.CompanyPhone);
                    if (!string.IsNullOrWhiteSpace(doc.CompanyEmail))
                        col.Item().AlignCenter().Text(doc.CompanyEmail);

                    col.Item().PaddingVertical(4).LineHorizontal(0.5f);
                    if (!string.IsNullOrWhiteSpace(doc.Title))
                        col.Item().AlignCenter().Text(doc.Title).Bold().FontSize(size + 3);
                    foreach (var line in doc.Info)
                        col.Item().Text(line);

                    foreach (var section in doc.Sections)
                    {
                        col.Item().PaddingVertical(4).LineHorizontal(0.5f);
                        if (!string.IsNullOrWhiteSpace(section.Heading))
                            col.Item().Text(section.Heading).Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c => { c.RelativeColumn(); c.ConstantColumn(60); });
                            foreach (var row in section.Rows)
                            {
                                var label = table.Cell().PaddingVertical(1).Text(row.Label);
                                var value = table.Cell().PaddingVertical(1).AlignRight().Text(row.Value);
                                if (row.Bold) { label.Bold(); value.Bold(); }
                            }
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(doc.Footer))
                        col.Item().PaddingTop(8).AlignCenter().Text(doc.Footer);
                });
            });
        }).GeneratePdf();
    }
}
