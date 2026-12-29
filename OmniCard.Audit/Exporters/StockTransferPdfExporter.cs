using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Inventory;

namespace OmniCard.Audit.Exporters;

/// <summary>Renders a stock transfer's packing slip and its receiving discrepancy summary. Table styling mirrors
/// <see cref="PickReportPdfExporter"/>, whose barcode it prints.</summary>
public sealed class StockTransferPdfExporter : IStockTransferPdfExporter
{
    private static readonly Color HeaderFill = Colors.Grey.Lighten2;
    private static readonly Color RowStripe = Colors.Grey.Lighten4;
    private static readonly Color GridLine = Colors.Grey.Lighten2;

    public void ExportPackingSlip(StockTransfer transfer, string fromSite, string toSite, string filePath)
    {
        var sent = transfer.DispatchedAt is not null;
        // Before dispatch this is what was asked for (to pull the stock by); after, what went.
        var items = transfer.Items.OrderBy(i => i.Position).Where(i => !sent || i.QuantityDispatched > 0).ToList();
        int Copies(StockTransferItem i) => sent ? i.QuantityDispatched : i.QuantityRequested;

        Render(transfer, fromSite, toSite, "Transfer Packing Slip", filePath, column =>
        {
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(32);   // packed
                    columns.ConstantColumn(32);   // received
                    columns.ConstantColumn(36);   // qty
                    columns.RelativeColumn(3.4f); // item
                    columns.RelativeColumn(1.6f); // SKU / UPC
                    columns.RelativeColumn(2.2f); // from location
                });
                table.Header(header =>
                {
                    HeaderCell(header, "Out");
                    HeaderCell(header, "In");
                    HeaderCell(header, "Qty", right: true);
                    HeaderCell(header, "Item");
                    HeaderCell(header, "SKU / UPC");
                    HeaderCell(header, "From location");
                });
                var row = 0;
                foreach (var item in items)
                {
                    Color fill = row++ % 2 == 0 ? Colors.White : RowStripe;
                    CheckboxCell(table, fill);
                    CheckboxCell(table, fill);
                    BodyCell(table, fill).AlignRight().Text(Copies(item).ToString()).Bold();
                    ItemCell(table, fill, item);
                    BodyCell(table, fill).Text(item.Code ?? "").FontSize(9);
                    BodyCell(table, fill).Text(Place(item.FromLocationName, item.FromSection));
                }
            });
            column.Item().PaddingTop(6).AlignRight()
                .Text($"{items.Count} {(items.Count == 1 ? "item" : "items")}, {items.Sum(Copies)} {(items.Sum(Copies) == 1 ? "copy" : "copies")}").Bold();
            if (!string.IsNullOrWhiteSpace(transfer.Notes))
                column.Item().PaddingTop(8).Text($"Notes: {transfer.Notes}").FontSize(9).Italic();
            column.Item().PaddingTop(36).ShowEntire().Row(row =>
            {
                row.Spacing(30);
                foreach (var who in new[] { "Packed by", "Driver", "Received by" })
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().LineHorizontal(0.75f).LineColor(Colors.Grey.Darken1);
                        c.Item().PaddingTop(2).Text($"{who} (signature, date)").FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
            });
        });
    }

    public void ExportDiscrepancies(StockTransfer transfer, string fromSite, string toSite, string filePath)
    {
        var items = transfer.Items.OrderBy(i => i.Position).Where(i => i.Difference != 0).ToList();
        var loss = items.Where(i => i.Difference < 0).Sum(i => -i.Difference * (i.UnitCostSnapshot ?? 0m));
        Render(transfer, fromSite, toSite, "Receiving Discrepancy Summary", filePath, column =>
        {
            column.Item().PaddingBottom(6).Text(
                $"{transfer.Items.Sum(i => i.QuantityDispatched)} dispatched, {transfer.Items.Sum(i => i.QuantityReceived)} received"
                + (transfer.ReceivedAt is DateTime at ? $" on {at.ToLocalTime():yyyy-MM-dd HH:mm}" : "")
                + (transfer.ReceivedByName is { Length: > 0 } by ? $" by {by}" : "") + ".");
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(3f);
                    columns.ConstantColumn(38);
                    columns.ConstantColumn(38);
                    columns.ConstantColumn(38);
                    columns.RelativeColumn(1.4f);
                    columns.RelativeColumn(2.6f);
                    columns.RelativeColumn(1.1f);
                });
                table.Header(header =>
                {
                    HeaderCell(header, "Item");
                    HeaderCell(header, "Sent", right: true);
                    HeaderCell(header, "In", right: true);
                    HeaderCell(header, "+/−", right: true);
                    HeaderCell(header, "Reason");
                    HeaderCell(header, "Notes");
                    HeaderCell(header, "Lost cost", right: true);
                });
                var row = 0;
                foreach (var item in items)
                {
                    Color fill = row++ % 2 == 0 ? Colors.White : RowStripe;
                    ItemCell(table, fill, item);
                    BodyCell(table, fill).AlignRight().Text(item.QuantityDispatched.ToString());
                    BodyCell(table, fill).AlignRight().Text(item.QuantityReceived.ToString());
                    BodyCell(table, fill).AlignRight().Text(item.Difference.ToString("+0;-0")).Bold();
                    BodyCell(table, fill).Text(Reason(item.DiscrepancyReason));
                    BodyCell(table, fill).Text(item.DiscrepancyNotes ?? "").FontSize(9);
                    BodyCell(table, fill).AlignRight().Text(item.Difference >= 0 ? ""
                        : item.UnitCostSnapshot is decimal cost ? (cost * -item.Difference).ToString("0.00") : "no cost");
                }
            });
            column.Item().PaddingTop(6).AlignRight().Text($"Written off as shrinkage: {loss:0.00}").Bold();
        });
    }

    private static string Reason(StockTransferDiscrepancy reason) => reason switch
    {
        StockTransferDiscrepancy.ShortShipped => "Short shipped",
        StockTransferDiscrepancy.DamagedInTransit => "Damaged in transit",
        StockTransferDiscrepancy.FoundExtra => "Found extra",
        _ => "",
    };

    private static void Render(StockTransfer transfer, string fromSite, string toSite, string title, string filePath, Action<ColumnDescriptor> body)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.FontDiscoveryPaths.Clear();
        Document.Create(container => container.Page(page =>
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
                        left.Item().Text(title).FontSize(18).Bold();
                        left.Item().Text(transfer.TransferNumber).FontSize(14).Bold().LetterSpacing(0.05f);
                        left.Item().PaddingTop(4).Text($"{fromSite}  →  {toSite}").FontSize(12);
                        var shipping = string.Join("  ·  ", new[]
                        {
                            transfer.CarrierOrCourier is { Length: > 0 } carrier ? $"Carrier: {carrier}" : null,
                            transfer.TrackingNumber is { Length: > 0 } tracking ? $"Tracking: {tracking}" : null,
                        }.Where(s => s is not null));
                        if (shipping.Length > 0) left.Item().Text(shipping);
                        left.Item().Text(transfer.DispatchedAt is DateTime at
                                ? $"Dispatched {at.ToLocalTime():yyyy-MM-dd HH:mm} by {transfer.DispatchedByName}"
                                : "Not dispatched yet")
                            .FontSize(9).FontColor(Colors.Grey.Darken1);
                    });
                    row.AutoItem().AlignRight().AlignMiddle().Element(c => PickReportPdfExporter.Barcode(c, transfer.TransferNumber));
                });
                col.Item().PaddingVertical(8).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
            });
            page.Content().PaddingTop(4).Column(body);
            page.Footer().Row(row =>
            {
                row.RelativeItem().Text(transfer.TransferNumber).FontSize(8).FontColor(Colors.Grey.Medium);
                row.RelativeItem().AlignCenter().Text(t =>
                {
                    t.Span("Page ");
                    t.CurrentPageNumber();
                    t.Span(" of ");
                    t.TotalPages();
                });
                row.RelativeItem();
            });
        })).GeneratePdf(filePath);
    }

    private static void ItemCell(TableDescriptor table, Color fill, StockTransferItem item) => BodyCell(table, fill).Column(c =>
    {
        c.Item().Text(item.ProductName);
        if (Details(item) is { Length: > 0 } details) c.Item().Text(details).FontSize(8).FontColor(Colors.Grey.Darken1);
    });

    /// <summary>"SET #number · Foil · NM", skipping absent parts.</summary>
    public static string Details(StockTransferItem item)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(item.SetCode))
            parts.Add($"{item.SetCode.ToUpperInvariant()}{(string.IsNullOrWhiteSpace(item.CollectorNumber) ? "" : $" #{item.CollectorNumber}")}");
        if (item.Foil) parts.Add("Foil");
        if (item.SlabLabel is { Length: > 0 } slab) parts.Add(slab);
        else if (!string.IsNullOrWhiteSpace(item.Condition)) parts.Add(item.Condition);
        if (!string.IsNullOrWhiteSpace(item.Language)) parts.Add(item.Language.ToUpperInvariant());
        return string.Join("  ·  ", parts);
    }

    private static string Place(string? location, string? section) =>
        location is null ? "No location" : section is { Length: > 0 } ? $"{location} ▸ {section}" : location;

    private static void HeaderCell(TableCellDescriptor header, string text, bool right = false)
    {
        var cell = header.Cell().Background(HeaderFill).Padding(4);
        (right ? cell.AlignRight() : cell).Text(text).Bold();
    }

    private static IContainer BodyCell(TableDescriptor table, Color fill) =>
        table.Cell().Background(fill).BorderBottom(1).BorderColor(GridLine).Padding(4);

    private static void CheckboxCell(TableDescriptor table, Color fill) =>
        table.Cell().Background(fill).BorderBottom(1).BorderColor(GridLine).Padding(4).AlignCenter().AlignMiddle()
            .Width(12).Height(12).Border(1).BorderColor(Colors.Grey.Darken1);
}
