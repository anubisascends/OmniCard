using System.Globalization;
using System.Text.Json;

namespace OmniCard.eBay;

/// <summary>Small readers for eBay's JSON: every field may be missing, money is <c>{ value: "1.23", currency }</c>.</summary>
internal static class EbayJson
{
    public static JsonElement? Prop(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    public static JsonElement? Path(this JsonElement e, params string[] names)
    {
        JsonElement? current = e;
        foreach (var name in names)
        {
            if (current is not { } c) return null;
            current = c.Prop(name);
        }
        return current;
    }

    public static string? Str(this JsonElement e, params string[] path) =>
        e.Path(path) is { } v
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => null,
            }
            : null;

    public static int Int(this JsonElement e, params string[] path) =>
        int.TryParse(e.Str(path), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0;

    public static bool Bool(this JsonElement e, params string[] path) =>
        string.Equals(e.Str(path), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>A money amount (<c>{ value }</c>) at <paramref name="path"/>; 0 when missing.</summary>
    public static decimal Money(this JsonElement e, params string[] path) =>
        e.Path(path) is { } m ? ParseDecimal(m.Str("value")) : 0m;

    public static string? Currency(this JsonElement e, params string[] path) =>
        e.Path(path) is { } m ? m.Str("currency") : null;

    public static decimal ParseDecimal(string? s) =>
        decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0m;

    public static DateTime? Date(this JsonElement e, params string[] path) =>
        DateTime.TryParse(e.Str(path), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
            ? DateTime.SpecifyKind(d, DateTimeKind.Utc)
            : null;

    public static IEnumerable<JsonElement> Array(this JsonElement e, params string[] path) =>
        e.Path(path) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : [];
}
