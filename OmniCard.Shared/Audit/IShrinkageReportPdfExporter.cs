namespace OmniCard.Shared.Audit;

/// <summary>One line of the shrinkage PDF's summary: a reason (or the total) with its copies and money.</summary>
public sealed record ShrinkagePdfTotal(string Label, int Records, int Units, decimal Cost, decimal Market);

/// <summary>One period of the shrinkage PDF's trend table.</summary>
public sealed record ShrinkagePdfPeriod(string Label, int Units, decimal Cost, decimal Stolen, decimal Lost, decimal Damaged);

/// <summary>One shrinkage record in the PDF's ledger. <see cref="Voided"/> rows are listed but never totalled.</summary>
public sealed record ShrinkagePdfRow(
    DateTime OccurredAt, string Reason, string Item, string? SetCode, string Game, string? Location, int Quantity,
    decimal Cost, decimal? Market, bool MissingCost, string? Note, string RecordedBy, bool Voided);

/// <summary>Reports ▸ Shrinkage as a document for the accountant or an insurer: what was stolen, lost and damaged over
/// a range, per reason and per period, then every record.</summary>
public sealed record ShrinkageReportPdf(
    string Title,
    string Range,
    string? Scope,
    DateTime GeneratedAt,
    IReadOnlyList<ShrinkagePdfTotal> Totals,
    IReadOnlyList<ShrinkagePdfPeriod> Periods,
    IReadOnlyList<ShrinkagePdfRow> Rows);

public interface IShrinkageReportPdfExporter
{
    byte[] Export(ShrinkageReportPdf report);
}
