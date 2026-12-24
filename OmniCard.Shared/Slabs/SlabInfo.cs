using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OmniCard.Shared.Slabs;

/// <summary>The grading details of a copy sealed in a grading company's holder. A copy with a
/// <see cref="GradingCompany"/> is a slab: one physical item, so its lot always holds exactly one copy and is
/// never merged with another.</summary>
public interface ISlabbed
{
    GradingCompany? GradingCompany { get; set; }
    /// <summary>The certification number printed on the label.</summary>
    string? CertNumber { get; set; }
    /// <summary>The grade as text: "10", "9.5", or a word such as "Authentic".</summary>
    string? Grade { get; set; }
    /// <summary>The number in <see cref="Grade"/> (for ordering and <c>grade&gt;=9</c>); null when it has none.</summary>
    double? GradeValue { get; set; }
    /// <summary>The label's wording, e.g. "GEM MT 10".</summary>
    string? GradeDescription { get; set; }
    string? AutographGrade { get; set; }
    /// <summary>The grading company's id for this card (PSA's spec number).</summary>
    int? SlabSpecId { get; set; }
    /// <summary>Copies given this grade, and copies graded higher, when last verified.</summary>
    int? TotalPopulation { get; set; }
    int? PopulationHigher { get; set; }
    /// <summary>When the grading company last confirmed the certificate; null = typed in by hand.</summary>
    DateTime? SlabVerifiedAt { get; set; }
}

/// <summary>A copy of a lot's grading details that outlives the lot: kept on the order line and write-off that took
/// it out, so a return or a void brings the slab back rather than a raw card.</summary>
public sealed class SlabInfo : ISlabbed
{
    public const int MaxCertLength = 32;
    public const int MaxGradeLength = 16;
    public const int MaxDescriptionLength = 100;
    public const int MaxAutographLength = 20;

    public GradingCompany? GradingCompany { get; set; }
    public string? CertNumber { get; set; }
    public string? Grade { get; set; }
    public double? GradeValue { get; set; }
    public string? GradeDescription { get; set; }
    public string? AutographGrade { get; set; }
    public int? SlabSpecId { get; set; }
    public int? TotalPopulation { get; set; }
    public int? PopulationHigher { get; set; }
    public DateTime? SlabVerifiedAt { get; set; }
    public string? MetadataJson { get; set; }

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Reads <see cref="ToJson"/>; null for null or unreadable text.</summary>
    public static SlabInfo? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<SlabInfo>(json, Json); }
        catch (JsonException) { return null; }
    }
}

public static class SlabRules
{
    /// <summary>Starts the card id of a slab saved without a catalog card.</summary>
    public const string UnlinkedIdPrefix = "slab:";
    public const string OneCopyMessage = "A slab is a single copy. Add another slab for another graded card.";
}

public static class SlabExtensions
{
    public static bool IsSlab(this ISlabbed copy) => copy.GradingCompany is not null;

    /// <summary>Copies the grading details (not a lot's raw metadata, see <c>InventoryLot.Slab</c>).</summary>
    public static void CopySlabFrom(this ISlabbed target, ISlabbed source)
    {
        target.GradingCompany = source.GradingCompany;
        target.CertNumber = source.CertNumber;
        target.Grade = source.Grade;
        target.GradeValue = source.GradeValue;
        target.GradeDescription = source.GradeDescription;
        target.AutographGrade = source.AutographGrade;
        target.SlabSpecId = source.SlabSpecId;
        target.TotalPopulation = source.TotalPopulation;
        target.PopulationHigher = source.PopulationHigher;
        target.SlabVerifiedAt = source.SlabVerifiedAt;
    }

    /// <summary>"PSA 10": the grade without the certificate, for customers to see; empty for a raw card.</summary>
    public static string GradeLabel(this ISlabbed copy) => copy.GradingCompany is not { } company
        ? ""
        : string.IsNullOrWhiteSpace(copy.Grade) ? GradingCompanies.Label(company) : $"{GradingCompanies.Label(company)} {copy.Grade}";

    /// <summary>"PSA 10 #12345678", as added to a sold slab's name; null for a raw card.</summary>
    public static string? SlabLabel(this ISlabbed copy) => copy.GradingCompany is not { } company
        ? null
        : string.Join(' ', new[] { GradingCompanies.Label(company), copy.Grade, copy.CertNumber is null ? null : $"#{copy.CertNumber}" }
            .Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>The number in a grade ("9.5", "GEM MT 10"): its last number between 0 and 10, else null.</summary>
    public static double? ParseGradeValue(string? grade)
    {
        if (string.IsNullOrWhiteSpace(grade)) return null;
        foreach (var part in grade.Split((char[])[' ', '/', '(', ')', ','], StringSplitOptions.RemoveEmptyEntries).Reverse())
            if (double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 10)
                return Math.Round(value, 1);
        return null;
    }
}
