namespace OmniCard.Shared.Slabs;

/// <summary>Who graded a slab. Stored by name; PSA is the only one certs can be checked with today.</summary>
public enum GradingCompany
{
    Psa,
    Bgs,
    Cgc,
    Sgc,
    Tag,
    Other,
}

public static class GradingCompanies
{
    /// <summary>The label printed on the slab ("PSA"), as shown and typed in searches.</summary>
    public static string Label(GradingCompany company) =>
        company == GradingCompany.Other ? "Other" : company.ToString().ToUpperInvariant();

    /// <summary>Reads a company from its label or name, ignoring case ("beckett" counts as BGS). Null when unknown.</summary>
    public static GradingCompany? Parse(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Equals("beckett", StringComparison.OrdinalIgnoreCase)) return GradingCompany.Bgs;
        return Enum.GetValues<GradingCompany>().Cast<GradingCompany?>()
            .FirstOrDefault(c => c.ToString()!.Equals(text, StringComparison.OrdinalIgnoreCase));
    }
}
