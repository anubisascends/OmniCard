using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Sales;

namespace OmniCard.Audit.Exporters;

public sealed class ReceiptPdfExporter : IReceiptPdfExporter
{
    public void Export(ReceiptDocument doc, string filePath)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.FontDiscoveryPaths.Clear();

        Document.Create(container =>
        {
            container.Page(page =>
            {
                // Continuous roll sized to the configured thermal width.
                page.ContinuousSize((float)doc.WidthMm, Unit.Millimetre);
                page.Margin((float)doc.MarginMm, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontSize((float)doc.FontPointSize));

                page.Content().Column(col =>
                {
                    // Header: logo + company
                    if (doc.CompanyLogoAbsolutePath is not null && File.Exists(doc.CompanyLogoAbsolutePath))
                        col.Item().AlignCenter().MaxHeight(60).Image(doc.CompanyLogoAbsolutePath).FitHeight();

                    if (!string.IsNullOrWhiteSpace(doc.CompanyName))
                        col.Item().AlignCenter().Text(doc.CompanyName).Bold().FontSize((float)doc.FontPointSize + 3);
                    if (!string.IsNullOrWhiteSpace(doc.CompanyAddressBlock))
                        col.Item().AlignCenter().Text(doc.CompanyAddressBlock);
                    if (!string.IsNullOrWhiteSpace(doc.CompanyPhone))
                        col.Item().AlignCenter().Text(doc.CompanyPhone);
                    if (!string.IsNullOrWhiteSpace(doc.CompanyEmail))
                        col.Item().AlignCenter().Text(doc.CompanyEmail);

                    col.Item().PaddingVertical(4).LineHorizontal(0.5f);

                    if (!string.IsNullOrWhiteSpace(doc.Title))
                        col.Item().AlignCenter().Text(doc.Title).Bold().FontSize((float)doc.FontPointSize + 3);

                    // Order info
                    if (!string.IsNullOrWhiteSpace(doc.OrderNumber))
                        col.Item().Text($"Order: {doc.OrderNumber}").Bold();
                    if (!string.IsNullOrWhiteSpace(doc.Channel))
                        col.Item().Text($"Channel: {doc.Channel}");
                    col.Item().Text($"Date: {doc.OrderDate:yyyy-MM-dd}");
                    if (!string.IsNullOrWhiteSpace(doc.TrackingNumber))
                        col.Item().Text($"Tracking No.: {doc.TrackingNumber}"
                            + (string.IsNullOrWhiteSpace(doc.Carrier) ? "" : $" ({doc.Carrier})"));

                    if (doc.IsCounterSale)
                    {
                        // A counter receipt: who bought (unless walk-in) and who rang it up; nothing ships.
                        if (!string.IsNullOrWhiteSpace(doc.CustomerName) && doc.CustomerName != "Walk-in")
                            col.Item().Text($"Customer: {doc.CustomerName}");
                        if (!string.IsNullOrWhiteSpace(doc.CashierName))
                            col.Item().Text($"Cashier: {doc.CashierName}");
                    }
                    else
                    {
                        // Customer
                        col.Item().PaddingTop(4).Text("Ship to:").Bold();
                        col.Item().Text(doc.CustomerName);
                        if (!string.IsNullOrWhiteSpace(doc.CustomerAddressBlock))
                            col.Item().Text(doc.CustomerAddressBlock);
                    }

                    if (!string.IsNullOrWhiteSpace(doc.ReturnReason))
                        col.Item().Text($"Reason: {doc.ReturnReason}");

                    col.Item().PaddingVertical(4).LineHorizontal(0.5f);

                    // Line items
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(4);      // name/set/cond
                            columns.ConstantColumn(24);     // qty
                            if (doc.ShowPrices)
                                columns.ConstantColumn(48); // line total
                        });

                        foreach (var line in doc.Lines)
                        {
                            var label = line.Name
                                        + (string.IsNullOrWhiteSpace(line.Set) ? "" : $" ({line.Set})")
                                        + (string.IsNullOrWhiteSpace(line.Condition) ? "" : $" {line.Condition}")
                                        + (line.IsFoil ? " *foil" : "");
                            table.Cell().PaddingVertical(1).Text(label);
                            table.Cell().PaddingVertical(1).AlignRight().Text($"x{line.Quantity}");
                            if (doc.ShowPrices)
                                table.Cell().PaddingVertical(1).AlignRight().Text($"${line.LineTotal:N2}");
                        }
                    });

                    // Totals
                    if (doc.ShowPrices)
                    {
                        col.Item().PaddingVertical(4).LineHorizontal(0.5f);
                        foreach (var (label, amount, bold) in OmniCard.Collection.Sales.ReceiptTotals.Rows(doc))
                        {
                            var text = col.Item().AlignRight().Text($"{label}: {amount}");
                            if (bold) text.Bold();
                        }
                    }

                    // Footer
                    if (!string.IsNullOrWhiteSpace(doc.FooterText))
                        col.Item().PaddingTop(8).AlignCenter().Text(doc.FooterText);
                });
            });
        }).GeneratePdf(filePath);
    }
}
