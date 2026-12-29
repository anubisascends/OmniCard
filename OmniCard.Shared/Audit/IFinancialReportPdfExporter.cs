namespace OmniCard.Shared.Audit;

public sealed record FinancialPdfColumn(string Title, bool Right = false, float Width = 1f);

/// <summary>A table of the report. <see cref="TotalRow"/> prints its last row in bold.</summary>
public sealed record FinancialPdfSection(
    string Heading, IReadOnlyList<FinancialPdfColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, bool TotalRow = false,
    string? Note = null);

/// <summary>A report for the bookkeeper as a document: the sales tax summary, or an accounting journal.</summary>
public sealed record FinancialReportPdf(
    string Title, string Range, string? Scope, DateTime GeneratedAt, IReadOnlyList<FinancialPdfSection> Sections, bool Landscape = false);

public interface IFinancialReportPdfExporter
{
    byte[] Export(FinancialReportPdf report);
}
