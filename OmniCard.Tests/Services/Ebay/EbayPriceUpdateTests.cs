using OmniCard.eBay;

namespace OmniCard.Tests.Services.Ebay;

/// <summary>Reading eBay's bulkUpdatePriceQuantity answer: it is 200 with a status per offer.</summary>
public class EbayPriceUpdateTests
{
    [Fact]
    public void OfferUpdateError_IsNullWhenEveryOfferTookThePrice() =>
        Assert.Null(EbayListingService.OfferUpdateError(
            """{"responses":[{"offerId":"1","sku":"omnicard-5","statusCode":200}]}"""));

    [Fact]
    public void OfferUpdateError_GivesTheFirstMessage() =>
        Assert.Equal("Price is too low.", EbayListingService.OfferUpdateError(
            """{"responses":[{"offerId":"1","statusCode":400,"errors":[{"errorId":25001,"message":"Price is too low."}]}]}"""));

    [Fact]
    public void OfferUpdateError_FallsBackToTheStatus() =>
        Assert.Equal("eBay refused the price (500).", EbayListingService.OfferUpdateError(
            """{"responses":[{"offerId":"1","statusCode":500}]}"""));

    [Fact]
    public void OfferUpdateError_IgnoresAnswersItCantRead() =>
        Assert.Null(EbayListingService.OfferUpdateError("not json"));
}
