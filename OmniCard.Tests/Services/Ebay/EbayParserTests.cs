using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OmniCard.eBay;
using OmniCard.Shared.Ebay;

namespace OmniCard.Tests.Services.Ebay;

/// <summary>The pure readers of eBay's answers (issue #308): orders, finances, the selling list, traffic, topics,
/// and the notification signature + challenge.</summary>
public sealed class EbayParserTests
{
    private const string OrderJson = """
    {
      "orderId": "12-34567-89012",
      "creationDate": "2026-12-20T15:04:05.000Z",
      "lastModifiedDate": "2026-12-20T16:00:00.000Z",
      "orderFulfillmentStatus": "NOT_STARTED",
      "orderPaymentStatus": "PAID",
      "buyer": {
        "username": "card_fan_99",
        "buyerRegistrationAddress": { "fullName": "Reg Name", "email": "reg@example.test" }
      },
      "pricingSummary": {
        "priceSubtotal": { "value": "20.00", "currency": "USD" },
        "deliveryCost": { "value": "4.50", "currency": "USD" },
        "deliveryDiscount": { "value": "-0.50", "currency": "USD" },
        "tax": { "value": "1.60", "currency": "USD" },
        "total": { "value": "25.60", "currency": "USD" }
      },
      "totalFeeBasisAmount": { "value": "25.60", "currency": "USD" },
      "totalMarketplaceFee": { "value": "3.41", "currency": "USD" },
      "paymentSummary": {
        "totalDueSeller": { "value": "20.59", "currency": "USD" },
        "payments": [ { "paymentMethod": "EBAY", "paymentReferenceId": "P1", "paymentDate": "2026-12-20T15:05:00.000Z",
                        "amount": { "value": "25.60", "currency": "USD" }, "paymentStatus": "PAID" } ],
        "refunds": [
          { "refundStatus": "REFUNDED", "amount": { "value": "2.00", "currency": "USD" } },
          { "refundStatus": "FAILED", "amount": { "value": "9.00", "currency": "USD" } }
        ]
      },
      "fulfillmentStartInstructions": [ {
        "fulfillmentInstructionsType": "SHIP_TO",
        "maxEstimatedDeliveryDate": "2026-12-27T08:00:00.000Z",
        "shippingStep": { "shipTo": {
          "fullName": "Pat Buyer", "email": "pat@example.test", "primaryPhone": { "phoneNumber": "5551234567" },
          "contactAddress": { "addressLine1": "1 Main St", "city": "Springfield", "stateOrProvince": "IL",
                              "postalCode": "62701", "countryCode": "US" } } }
      } ],
      "lineItems": [ {
        "lineItemId": "10001", "legacyItemId": "2200", "sku": "omnicard-7", "title": "Sol Ring", "quantity": 2,
        "lineItemCost": { "value": "22.00", "currency": "USD" },
        "discountedLineItemCost": { "value": "20.00", "currency": "USD" },
        "total": { "value": "21.60", "currency": "USD" },
        "taxes": [ { "amount": { "value": "1.60", "currency": "USD" } } ],
        "ebayCollectAndRemitTaxes": [ { "amount": { "value": "1.60", "currency": "USD" } } ],
        "lineItemFulfillmentInstructions": { "shipByDate": "2026-12-23T07:59:59.000Z" },
        "properties": { "fromBestOffer": true, "soldViaAdCampaign": false }
      } ]
    }
    """;

    [Fact]
    public void Order_ReadsFinancialsShipToAndLines()
    {
        var o = EbayOrderParser.Parse(OrderJson);

        Assert.Equal("12-34567-89012", o.OrderId);
        Assert.Equal(DateTimeKind.Utc, o.CreationDate.Kind);
        Assert.Equal(new DateTime(2026, 12, 20, 15, 4, 5, DateTimeKind.Utc), o.CreationDate);
        Assert.Equal(20m, o.PriceSubtotal);
        Assert.Equal(4m, o.DeliveryCost); // cost less the delivery discount
        Assert.Equal(25.60m, o.Total);
        Assert.Equal(3.41m, o.TotalMarketplaceFee);
        Assert.Equal(20.59m, o.TotalDueSeller);
        Assert.Equal(1.60m, o.CollectAndRemitTax);
        Assert.Equal(2m, o.RefundTotal); // the failed refund doesn't count
        Assert.Single(o.Payments);
        Assert.Equal("SHIP_TO", o.FulfillmentInstructionsType);
        Assert.Equal(new DateTime(2026, 12, 23, 7, 59, 59, DateTimeKind.Utc), o.ShipByDate);
        Assert.Equal("Pat Buyer", o.ShipToName);
        Assert.Equal("1 Main St\nSpringfield, IL 62701\nUS", o.ShipToAddress);
        Assert.True(o.FromBestOffer);
        Assert.False(o.SoldViaAdCampaign);

        Assert.Equal("card_fan_99", o.Buyer.Username);
        Assert.Equal("Pat Buyer", o.Buyer.FullName); // the ship-to name over the registration one
        Assert.Equal("5551234567", o.Buyer.Phone);
        Assert.Equal("62701", o.Buyer.PostalCode);

        var line = Assert.Single(o.Lines);
        Assert.Equal("omnicard-7", line.Sku);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(20m, line.LineItemCost); // the discounted cost
        Assert.Equal(1.60m, line.Tax);
    }

    [Fact]
    public void OrderPage_ReadsNextAndSkipsOrdersWithoutAnId()
    {
        var json = $$"""{ "total": 2, "next": "https://api.ebay.com/next", "orders": [ {{OrderJson}}, { "creationDate": "2026-12-20T15:04:05Z" } ] }""";
        var orders = EbayOrderParser.ParsePage(json, out var next, out var total);

        Assert.Single(orders);
        Assert.Equal("https://api.ebay.com/next", next);
        Assert.Equal(2, total);
    }

    [Fact]
    public void Order_MissingEverything_StillParses()
    {
        var o = EbayOrderParser.Parse("""{ "orderId": "1" }""");
        Assert.Equal("1", o.OrderId);
        Assert.Empty(o.Lines);
        Assert.Equal(0m, o.Total);
        Assert.Null(o.Buyer.Username);
    }

    [Fact]
    public void Payouts_ReadStatusBankReferenceAndInstrument()
    {
        var json = """
        { "payouts": [ {
            "payoutId": "6000000001", "payoutStatus": "SUCCEEDED", "payoutDate": "2026-12-19T00:00:00.000Z",
            "amount": { "value": "123.45", "currency": "USD" }, "transactionCount": 4, "bankReference": "BR123",
            "payoutInstrument": { "instrumentType": "BANK", "nickname": "Checking", "accountLastFourDigits": "6789" } } ] }
        """;
        var p = Assert.Single(EbayFinanceParser.ParsePayouts(json, out var next));

        Assert.Null(next);
        Assert.Equal("SUCCEEDED", p.Status);
        Assert.Equal(123.45m, p.Amount);
        Assert.Equal(4, p.TransactionCount);
        Assert.Equal("BR123", p.BankReference);
        Assert.Equal("BANK · Checking · ••6789", p.Instrument);
    }

    [Fact]
    public void Transactions_SignDebitsAndFindTheOrderInReferences()
    {
        var json = """
        { "transactions": [
            { "transactionId": "T1", "transactionType": "SALE", "transactionStatus": "PAYOUT", "bookingEntry": "CREDIT",
              "transactionDate": "2026-12-20T15:10:00Z", "amount": { "value": "20.59", "currency": "USD" },
              "totalFeeAmount": { "value": "3.41", "currency": "USD" }, "orderId": "12-1", "payoutId": "6000000001" },
            { "transactionId": "T2", "transactionType": "NON_SALE_CHARGE", "bookingEntry": "DEBIT",
              "transactionDate": "2026-12-21T00:00:00Z", "amount": { "value": "1.10", "currency": "USD" },
              "feeType": "AD_FEE", "references": [ { "referenceType": "ORDER_ID", "referenceId": "12-1" } ] }
        ] }
        """;
        var txs = EbayFinanceParser.ParseTransactions(json, out _);

        Assert.Equal(2, txs.Count);
        Assert.Equal(20.59m, txs[0].Amount);
        Assert.Equal(3.41m, txs[0].FeeAmount);
        Assert.Equal(-1.10m, txs[1].Amount);
        Assert.Equal("12-1", txs[1].OrderId);
        Assert.Equal("AD_FEE", txs[1].Memo);
    }

    [Fact]
    public void Funds_ReadTheSummary()
    {
        var at = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
        var f = EbayFinanceParser.ParseFunds("""
            { "totalFunds": { "value": "50.00", "currency": "USD" }, "availableFunds": { "value": "30.00", "currency": "USD" },
              "processingFunds": { "value": "15.00", "currency": "USD" }, "fundsOnHold": { "value": "5.00", "currency": "USD" } }
            """, at);
        Assert.Equal(50m, f.TotalFunds);
        Assert.Equal(30m, f.AvailableFunds);
        Assert.Equal(15m, f.ProcessingFunds);
        Assert.Equal(5m, f.FundsOnHold);
        Assert.Equal(at, f.At);
    }

    [Fact]
    public void ActiveList_ReadsWatchersAndCopiesLeft()
    {
        var xml = """
        <?xml version="1.0" encoding="utf-8"?>
        <GetMyeBaySellingResponse xmlns="urn:ebay:apis:eBLBaseComponents">
          <Ack>Success</Ack>
          <ActiveList>
            <ItemArray>
              <Item><ItemID>2200</ItemID><Quantity>3</Quantity><SellingStatus><QuantitySold>1</QuantitySold></SellingStatus><WatchCount>4</WatchCount></Item>
              <Item><ItemID>2201</ItemID><Quantity>1</Quantity><QuantityAvailable>1</QuantityAvailable></Item>
            </ItemArray>
            <PaginationResult><TotalNumberOfPages>2</TotalNumberOfPages></PaginationResult>
          </ActiveList>
        </GetMyeBaySellingResponse>
        """;
        var items = EbayEngagementParser.ParseActiveList(xml, out var pages, out var error);

        Assert.Null(error);
        Assert.Equal(2, pages);
        Assert.Equal(new EbayActiveItem("2200", 4, 2), items[0]);
        Assert.Equal(new EbayActiveItem("2201", 0, 1), items[1]);
    }

    [Fact]
    public void ActiveList_Failure_GivesEbaysMessage()
    {
        var xml = """
        <GetMyeBaySellingResponse xmlns="urn:ebay:apis:eBLBaseComponents"><Ack>Failure</Ack>
          <Errors><ShortMessage>Bad</ShortMessage><LongMessage>Token expired.</LongMessage></Errors></GetMyeBaySellingResponse>
        """;
        Assert.Empty(EbayEngagementParser.ParseActiveList(xml, out _, out var error));
        Assert.Equal("Token expired.", error);
    }

    [Fact]
    public void Traffic_ReadsMetricsByKey_AndKeepsConversionAFraction()
    {
        var json = """
        { "header": { "metrics": [ { "key": "LISTING_VIEWS_TOTAL" }, { "key": "TOTAL_IMPRESSION_TOTAL" },
                                   { "key": "SALES_CONVERSION_RATE" }, { "key": "LISTING_VIEWS_SOURCE_DIRECT" } ] },
          "records": [ { "dimensionValues": [ { "value": "2200" } ],
                         "metricValues": [ { "value": "17" }, { "value": "340" }, { "value": "2.5" }, { "value": "3" } ] } ] }
        """;
        var t = Assert.Single(EbayEngagementParser.ParseTraffic(json));

        Assert.Equal("2200", t.ItemId);
        Assert.Equal(17, t.Views);
        Assert.Equal(340, t.Impressions);
        Assert.Equal(0.025m, t.ConversionRate);
        Assert.Equal(3, t.ViewsDirect);
        Assert.Equal(0, t.ViewsSearch);
    }

    [Fact]
    public void Topics_PickTheNewestJsonPayload()
    {
        var json = """
        { "topics": [ { "topicId": "ORDER_CONFIRMATION", "scope": "USER", "status": "ENABLED",
            "authorizationScopes": [ "https://api.ebay.com/oauth/api_scope/sell.fulfillment" ],
            "supportedPayloads": [
              { "schemaVersion": "1.0", "format": "JSON", "deliveryProtocol": "HTTPS", "deprecated": true },
              { "schemaVersion": "1.1", "format": "JSON", "deliveryProtocol": "HTTPS" },
              { "schemaVersion": "2.0", "format": "XML", "deliveryProtocol": "HTTPS" } ] } ] }
        """;
        var topic = Assert.Single(EbayNotificationClient.ParseTopics(json, out _));
        Assert.Equal("1.1", topic.SchemaVersion);
        Assert.Single(topic.AuthorizationScopes);
    }

    [Fact]
    public void ChallengeResponse_IsSha256OfCodeTokenEndpoint()
    {
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("abc" + "token" + "https://x.test/api/ebay/notifications")));
        Assert.Equal(expected, EbayNotificationVerifier.ChallengeResponse("abc", "token", "https://x.test/api/ebay/notifications"));
    }

    [Fact]
    public void Signature_VerifiesTheBody_AndRejectsATamperedOne()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = key.ExportSubjectPublicKeyInfoPem().Replace("\n", ""); // eBay's PEM may come without line breaks
        var body = Encoding.UTF8.GetBytes("""{"metadata":{"topic":"ORDER_CONFIRMATION"},"notification":{"notificationId":"n1"}}""");
        var signature = key.SignData(body, HashAlgorithmName.SHA1, DSASignatureFormat.Rfc3279DerSequence);
        var header = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            alg = "ECDSA", kid = "key-1", signature = Convert.ToBase64String(signature), digest = "SHA1",
        })));

        var parsed = EbayNotificationVerifier.ParseHeader(header);
        Assert.NotNull(parsed);
        Assert.Equal("key-1", parsed.KeyId);
        var publicKey = new EbayPublicKey("ECDSA", "SHA1", pem);
        Assert.True(EbayNotificationVerifier.Verify(body, parsed, publicKey));

        var tampered = Encoding.UTF8.GetBytes("""{"metadata":{"topic":"ORDER_CONFIRMATION"},"notification":{"notificationId":"n2"}}""");
        Assert.False(EbayNotificationVerifier.Verify(tampered, parsed, publicKey));

        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.False(EbayNotificationVerifier.Verify(body, parsed, new EbayPublicKey("ECDSA", "SHA1", other.ExportSubjectPublicKeyInfoPem())));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("e30=")] // {}
    public void SignatureHeader_Garbage_IsNull(string? header) =>
        Assert.Null(EbayNotificationVerifier.ParseHeader(header));

    [Fact]
    public async Task VerifyAsync_CachesTheKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var client = new KeyClient(new EbayPublicKey("ECDSA", "SHA1", key.ExportSubjectPublicKeyInfoPem()));
        var verifier = new EbayNotificationVerifier(client, TimeProvider.System);
        var body = "{}"u8.ToArray();
        var header = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            kid = "k", signature = Convert.ToBase64String(key.SignData(body, HashAlgorithmName.SHA1, DSASignatureFormat.Rfc3279DerSequence)),
        })));

        Assert.True(await verifier.VerifyAsync(body, header));
        Assert.True(await verifier.VerifyAsync(body, header));
        Assert.Equal(1, client.KeyCalls);
        Assert.False(await verifier.VerifyAsync(body, null));
    }

    private sealed class KeyClient(EbayPublicKey key) : IEbayNotificationClient
    {
        public int KeyCalls { get; private set; }

        public Task<EbayResult<EbayPublicKey>> GetPublicKeyAsync(string keyId, CancellationToken ct = default)
        {
            KeyCalls++;
            return Task.FromResult(EbayResult<EbayPublicKey>.Of(key));
        }

        public Task<EbayResult<List<EbayTopic>>> GetTopicsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<string>> EnsureDestinationAsync(string endpoint, string verificationToken, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<Dictionary<string, (string SubscriptionId, string DestinationId, string Status)>>> GetSubscriptionsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<string>> SubscribeAsync(string topicId, string destinationId, string schemaVersion, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<bool>> EnableSubscriptionAsync(string subscriptionId, string topicId, string destinationId, string schemaVersion, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<EbayResult<bool>> TestSubscriptionAsync(string subscriptionId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
