using OmniCard.Shared.Sales;

namespace OmniCard.Shared.Audit;

public interface ISlipPdfExporter
{
    byte[] Export(SlipDocument document);
}
