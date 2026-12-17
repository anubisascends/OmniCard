namespace OmniCard.Shared.Audit;

/// <summary>One column of a printed custom report: its header and whether its values are numbers (right-aligned).</summary>
public sealed record CustomReportPdfColumn(string Name, bool Numeric);

/// <summary>
/// A custom SQL report's result, ready to print: every value already turned into text (null as "—"). The
/// columns' widths follow their contents; <see cref="Landscape"/> turns the page sideways.
/// <see cref="Truncated"/> = more rows matched than the <see cref="MaxRows"/> printed.
/// </summary>
public sealed record CustomReportPdf(
    string Title,
    string? Description,
    DateTime GeneratedAt,
    IReadOnlyList<CustomReportPdfColumn> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    bool Truncated,
    int MaxRows,
    bool Landscape,
    string? Source = null);

/// <summary>Prints a <see cref="CustomReportPdf"/> (Reports ▸ Custom SQL reports ▸ Download PDF).</summary>
public interface ICustomReportPdfExporter
{
    byte[] Export(CustomReportPdf report);
}
