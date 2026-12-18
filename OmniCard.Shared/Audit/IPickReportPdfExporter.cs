using OmniCard.Shared.Inventory;

namespace OmniCard.Shared.Audit;

/// <summary>Renders a pick report (copies to move, a tick-box each, the report's code as text and as a barcode) to PDF.</summary>
public interface IPickReportPdfExporter
{
    /// <param name="report">The report with its <see cref="PickReport.Lines"/>.</param>
    /// <param name="siteName">The site it was made for, or null for every site.</param>
    /// <param name="filePath">Where to write the PDF.</param>
    void Export(PickReport report, string? siteName, string filePath);
}
