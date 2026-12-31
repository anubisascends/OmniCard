using System.Net;
using System.Text.Json.Nodes;
using System.Web;
using OmniCard.CardNexus;
using static OmniCard.Tests.Services.CardNexus.CardNexusFixture;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>CardNexus's inventory and sales, kept in memory with the rules OmniCard relies on: idempotency keys, adjustments
/// that may not empty a line, unique customIds, a lock while an import runs.</summary>
internal sealed class PretendCardNexus(Script http, Func<DateTime> now)
{
    public sealed class Line
    {
        public required string Id { get; init; }
        public string? CustomId { get; init; }
        public required JsonObject Data { get; init; }
        public int Quantity { get; set; }
        public decimal? Price { get; set; }
    }

    private int _nextId = 1;
    private readonly Dictionary<string, (HttpStatusCode, string)> _answers = [];
    public List<Line> Lines { get; } = [];
    public Dictionary<string, JsonObject> Sales { get; } = [];
    public string Currency { get; set; } = "EUR";
    /// <summary>TCGplayer id → finishes.</summary>
    public Dictionary<int, string[]> Products { get; } = new() { [1001] = ["Standard", "Foil"], [1002] = ["Standard"], [1003] = ["Standard"] };
    /// <summary>Carries the call out, then answers this instead.</summary>
    public Func<HttpRequestMessage, (HttpStatusCode, string)?>? LoseAnswer { get; set; }
    public Func<HttpRequestMessage, (HttpStatusCode, string)?>? Refuse { get; set; }
    /// <summary>The code a create is refused with, by customId.</summary>
    public Dictionary<string, string> RefuseLine { get; } = [];
    public JsonArray? Import { get; private set; }
    public string JobStatus { get; set; } = "processing";
    public JsonArray RowErrors { get; } = [];
    /// <summary>Runs before a call is carried out.</summary>
    public Action<string>? Before { get; set; }

    public Line? this[string customId] => Lines.FirstOrDefault(l => l.CustomId == customId);

    /// <summary>The changes sent, without repeats of one key.</summary>
    public List<JsonNode> Writes => http.Sent.Where(s => s.Method == HttpMethod.Post && s.Url.Contains("/inventory") && !s.Url.Contains("import"))
        .DistinctBy(s => s.IdempotencyKey).Select(s => JsonNode.Parse(s.Body!)!).ToList();

    public (HttpStatusCode, string) Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath["/v1/".Length..];
        if (Refuse?.Invoke(request) is { } refusal) return refusal;
        Before?.Invoke(path);
        var key = http.Sent[^1].IdempotencyKey;
        if (key is null || !_answers.TryGetValue(key, out var answer))
        {
            answer = Carry(request, path);
            if (key is not null && answer.Item1 == HttpStatusCode.OK) _answers[key] = answer;
        }
        return LoseAnswer?.Invoke(request) ?? answer;
    }

    private (HttpStatusCode, string) Carry(HttpRequestMessage request, string path)
    {
        var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
        JsonNode Body() => JsonNode.Parse(http.Sent[^1].Body!)!;
        (HttpStatusCode, string) Ok(JsonNode node) => (HttpStatusCode.OK, node.ToJsonString());
        if (path.StartsWith("inventory") && request.Method == HttpMethod.Post && Import is not null && JobStatus == "processing")
            return (HttpStatusCode.Conflict, Error("INVENTORY_BUSY", 409));
        switch (path)
        {
            case "account/me":
                return (HttpStatusCode.OK, Account.Replace("\"EUR\"", $"\"{Currency}\""));
            case "products/search":
                var ids = Body()["tcgplayerId"]!.AsArray().Select(i => (int)i!).Where(Products.ContainsKey);
                return Ok(new JsonObject
                {
                    ["data"] = new JsonArray([.. ids.Select(i => (JsonNode)new JsonObject
                    {
                        ["id"] = i + 50000, ["name"] = "P", ["languages"] = new JsonArray("en", "ja"),
                        ["finishes"] = new JsonArray([.. Products[i].Select(f => (JsonNode)f)]),
                        ["externalIds"] = new JsonObject { ["tcgplayer"] = new JsonArray(new JsonObject { ["id"] = i }) },
                    })]),
                    ["pagination"] = new JsonObject { ["hasMore"] = false },
                });
            case "inventory" when request.Method == HttpMethod.Get:
            case "listings":
                return Ok(new JsonObject
                {
                    ["data"] = new JsonArray([.. Lines
                        .Where(l => query["customId"] is { } id ? l.CustomId == id : l.CustomId?.StartsWith(query["customIdPrefix"]!) == true)
                        .Where(l => path == "inventory" || (l.Price is not null && l.Quantity > 0)).Select(l => (JsonNode)ToJson(l))]),
                    ["pagination"] = new JsonObject { ["nextCursor"] = null },
                });
            case "inventory":
                JsonArray created = [], errors = [];
                var index = 0;
                foreach (var line in Body()["lines"]!.AsArray().Select(l => l!.AsObject()))
                {
                    var id = (string)line["customId"]!;
                    var code = RefuseLine.GetValueOrDefault(id) ?? (this[id] is not null ? "CUSTOM_ID_CONFLICT" : null);
                    if ((string)line["listing"]!["price"]!["currency"]! != Currency)
                        return (HttpStatusCode.UnprocessableEntity, Error("CURRENCY_MISMATCH", 422, data: $$"""{"provided":"EUR","expected":"{{Currency}}"}"""));
                    if (code is not null) errors.Add(new JsonObject { ["index"] = index, ["code"] = code, ["data"] = new JsonObject() });
                    else created.Add(ToJson(Add(id, (int)line["quantity"]!, (decimal)line["listing"]!["price"]!["amount"]!, line)));
                    index++;
                }
                return Ok(new JsonObject { ["created"] = created, ["errors"] = errors });
            case "inventory/bulk/update":
            case "inventory/bulk/delete":
                JsonArray results = [];
                foreach (var item in Body()["items"]!.AsArray().Select(i => i!.AsObject()))
                    results.Add(Change(results.Count, item, path.EndsWith("delete")));
                return Ok(new JsonObject { ["results"] = results });
            case "inventory/bulk/import":
                var body = http.Sent[^1].Body!;
                Import = JsonNode.Parse(body[body.IndexOf('[')..(body.LastIndexOf(']') + 1)])!.AsArray();
                return (HttpStatusCode.Accepted, new JsonObject { ["job"] = Job() }.ToJsonString());
            case "report":
                return Ok(new JsonObject { ["jobId"] = "job-1", ["errors"] = RowErrors.DeepClone() });
        }
        if (path == "inventory/bulk/jobs/job-1") return Ok(new JsonObject { ["job"] = Job() });
        if (path.StartsWith("sales/"))
            return Sales.TryGetValue(path.Split('/')[1], out var sale) ? Ok(sale) : (HttpStatusCode.NotFound, Error("NOT_FOUND", 404));
        if (path == "sales")
            return Ok(new JsonObject
            {
                ["data"] = new JsonArray([.. Sales.Values.Select(s => s.DeepClone())]), ["pagination"] = new JsonObject { ["nextCursor"] = null },
            });
        return (HttpStatusCode.NotFound, Error("NOT_FOUND", 404, path));
    }

    private JsonObject Change(int index, JsonObject item, bool delete)
    {
        JsonObject Ok(string? id) => new() { ["index"] = index, ["status"] = "ok", ["inventoryId"] = id };
        JsonObject Refused(string code) => new() { ["index"] = index, ["status"] = "error", ["code"] = code, ["data"] = new JsonObject() };
        var line = this[(string)item["customId"]!];
        if (delete)
        {
            if (line is not null) Lines.Remove(line);
            return Ok(line?.Id);
        }
        if (line is null) return Refused("NOT_FOUND");
        if ((int?)item["quantity"]?["adjust"] is int adjust)
        {
            if (line.Quantity + adjust <= 0) return Refused("INSUFFICIENT_QUANTITY");
            line.Quantity += adjust;
        }
        if ((decimal?)item["listing"]?["price"]?["amount"] is decimal price) line.Price = price;
        return Ok(line.Id);
    }

    public Line Add(string? customId, int quantity, decimal? price, JsonObject? data = null)
    {
        var line = new Line { Id = $"inv{_nextId++}", CustomId = customId, Quantity = quantity, Price = price, Data = (JsonObject)(data ?? []).DeepClone() };
        Lines.Add(line);
        return line;
    }

    private JsonObject ToJson(Line l) => new()
    {
        ["id"] = l.Id, ["customId"] = l.CustomId, ["quantity"] = l.Quantity, ["forSale"] = l.Price is not null,
        ["listing"] = l.Price is decimal p ? new JsonObject { ["price"] = new JsonObject { ["amount"] = p, ["currency"] = Currency } } : null,
    };

    private JsonObject Job() => new()
    {
        ["id"] = "job-1", ["status"] = JobStatus, ["errorMessage"] = JobStatus == "failed" ? "The file is broken." : null,
        ["counts"] = new JsonObject { ["total"] = Import!.Count, ["succeeded"] = Import.Count - RowErrors.Count, ["failed"] = RowErrors.Count },
        ["errorReportUrl"] = RowErrors.Count > 0 ? "https://cardnexus.test/v1/report" : null,
    };

    /// <summary>Carries the import out: every line it doesn't name goes to 0.</summary>
    public void FinishImport()
    {
        var refused = RowErrors.Select(e => (int)e!["row"]!).ToHashSet();
        foreach (var line in Lines) line.Quantity = 0;
        for (var i = 0; i < Import!.Count; i++)
        {
            if (refused.Contains(i)) continue;
            var row = Import[i]!.AsObject();
            var line = this[(string)row["customId"]!] ?? Add((string)row["customId"]!, 0, null, row);
            line.Quantity = (int)row["quantity"]!;
            line.Price = (decimal)row["listingPrice"]!;
        }
        JobStatus = "completed";
    }

    /// <summary>Somebody buys copies: they leave the line at once.</summary>
    public JsonObject Sell(string number, string customId, int quantity = 1, string status = "pending_shipment")
    {
        this[customId]!.Quantity -= quantity;
        JsonObject Money(decimal amount) => new() { ["amount"] = amount, ["currency"] = Currency };
        var at = now();
        return Sales[number] = new JsonObject
        {
            ["orderNumber"] = number, ["status"] = status, ["placedAt"] = at, ["updatedAt"] = at, ["webUrl"] = "https://cardnexus.com/orders/x",
            ["currency"] = Currency,
            ["items"] = new JsonArray(new JsonObject
            {
                ["productId"] = 1, ["productName"] = "Box", ["quantity"] = quantity, ["unitPrice"] = Money(5m), ["lineTotal"] = Money(5m * quantity),
                ["inventoryId"] = "inv1", ["customId"] = customId,
            }),
            ["subtotal"] = Money(5m * quantity), ["shippingAmount"] = Money(0m), ["shippingManagedByCardNexus"] = false,
            ["sellerFee"] = new JsonObject { ["percentage"] = 5, ["amount"] = Money(0.25m) }, ["refunded"] = Money(0m),
            ["buyer"] = new JsonObject { ["id"] = "b1", ["username"] = "bella", ["country"] = "FR" }, ["metadata"] = new JsonObject(),
        };
    }
}
