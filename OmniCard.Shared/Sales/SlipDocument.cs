namespace OmniCard.Shared.Sales;

/// <summary>
/// A plain roll-printer slip (a register's X/Z report): the receipt's company header and paper settings, a title,
/// a few information lines and sections of label/value rows. Rendered by <c>SlipHtmlRenderer</c> and
/// <see cref="Audit.ISlipPdfExporter"/>; the header comes from <see cref="IReceiptService.NewSlip"/>.
/// </summary>
public class SlipDocument
{
    public string? CompanyName { get; set; }
    public string? CompanyAddressBlock { get; set; }
    public string? CompanyLogoAbsolutePath { get; set; }
    public string? CompanyLogoUrl { get; set; }
    public string? CompanyEmail { get; set; }
    public string? CompanyPhone { get; set; }

    public string Title { get; set; } = "";
    /// <summary>Lines under the title (site, opened/closed, by whom).</summary>
    public List<string> Info { get; set; } = [];
    public List<SlipSection> Sections { get; set; } = [];
    public string? Footer { get; set; }

    public double WidthMm { get; set; }
    public double MarginMm { get; set; }
    public double FontPointSize { get; set; }
}

public class SlipSection
{
    public string Heading { get; set; } = "";
    public List<SlipRow> Rows { get; set; } = [];
}

public record SlipRow(string Label, string Value, bool Bold = false);
