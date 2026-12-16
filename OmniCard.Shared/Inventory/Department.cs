namespace OmniCard.Shared.Inventory;

/// <summary>
/// A store department (TCG Singles, TCG Sealed, Accessories…): how products, sold lines and the Sales by Department
/// report are grouped, and optionally a tax rate of its own. Seeded departments carry an immutable
/// <see cref="SystemKey"/> so renaming one never breaks the code that looks it up; user-made ones have none.
/// A department in use is archived (<see cref="IsActive"/> false), never deleted, so past sales keep it.
/// </summary>
public class Department
{
    public const int MaxNameLength = 100;
    public const int MaxDescriptionLength = 500;
    public const decimal MaxTaxRatePercent = 50m;

    public int Id { get; set; }
    /// <summary>The seeded department's fixed key (<see cref="Departments"/>); null for user-made ones.</summary>
    public string? SystemKey { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>The department's own tax rate in percent (e.g. 8.25), used at every site; null = the site's rate;
    /// 0 = tax-exempt.</summary>
    public decimal? TaxRatePercent { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>The seeded departments' system keys and ids, and which one a product belongs to when it names none.</summary>
public static class Departments
{
    public const string TcgSingles = "tcg_singles";
    public const string TcgSealed = "tcg_sealed";
    public const string Accessories = "accessories";
    public const string Graded = "graded";
    public const string Events = "events";
    public const string Tabletop = "tabletop";
    public const string Concessions = "concessions";
    public const string Bulk = "bulk";
    public const string Misc = "misc";

    public const int TcgSinglesId = 1;
    public const int TcgSealedId = 2;

    /// <summary>The seeded departments (fixed ids 1–9, in their default order).</summary>
    public static IReadOnlyList<Department> Seeds { get; } = Build();

    /// <summary>System keys that can be renamed but not archived: products without a department fall back to them.</summary>
    public static readonly IReadOnlySet<string> Fallbacks = new HashSet<string> { TcgSingles, TcgSealed };

    /// <summary>The department of a product that names none: singles are TCG Singles, everything else TCG Sealed.</summary>
    public static int DefaultIdFor(ProductCategory category) =>
        category == ProductCategory.Single ? TcgSinglesId : TcgSealedId;

    /// <summary>The department a product belongs to.</summary>
    public static int IdOf(Product product) => product.DepartmentId ?? DefaultIdFor(product.Category);

    private static List<Department> Build()
    {
        var at = new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);
        (string Key, string Name, string Description)[] rows =
        [
            (TcgSingles, "TCG Singles", "Individual cards pulled from inventory and collections."),
            (TcgSealed, "TCG Sealed", "Booster boxes, packs, bundles, starter decks, cases."),
            (Accessories, "Accessories & Supplies", "Sleeves, binders, deck boxes, playmats, toploaders."),
            (Graded, "Graded / Slabs", "PSA, BGS, CGC and other graded cards."),
            (Events, "Events & Tournaments", "Prerelease entries, FNM, local tournament fees."),
            (Tabletop, "Board Games & Tabletop", "Board games, RPGs, miniatures, dice."),
            (Concessions, "Snacks & Drinks", "Concessions and refreshments."),
            (Bulk, "Bulk & Lots", "Unsorted bulk, mystery boxes, curated lots."),
            (Misc, "Other / Miscellaneous", "Fallback for uncategorized items."),
        ];
        return rows.Select((r, i) => new Department
        {
            Id = i + 1, SystemKey = r.Key, Name = r.Name, Description = r.Description, IsActive = true,
            SortOrder = i, CreatedAt = at, UpdatedAt = at,
        }).ToList();
    }
}
