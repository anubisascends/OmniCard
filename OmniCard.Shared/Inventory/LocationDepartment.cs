namespace OmniCard.Shared.Inventory;

/// <summary>
/// What a location type can be told to take or refuse: singles, or one of the store-product categories
/// (<see cref="RetailCategory"/>, same names). Not the sales <see cref="Department"/>s, which are about tax and
/// reporting and which the user can rename or archive. Stored as its name.
/// </summary>
public enum LocationDepartment
{
    Singles,
    SealedTcg,
    Supplies,
    BoardGames,
    MiniaturesAndRpg,
    SnacksAndBeverages,
    ApparelAndMerch,
    Other,
}

public static class LocationDepartments
{
    public static readonly IReadOnlyList<LocationDepartment> All = Enum.GetValues<LocationDepartment>();

    public static LocationDepartment Of(Product product) => Of(product.Category, product.RetailCategory);

    public static LocationDepartment Of(ProductCategory category, RetailCategory retail) =>
        category == ProductCategory.Single ? LocationDepartment.Singles : retail switch
        {
            RetailCategory.SealedTcg => LocationDepartment.SealedTcg,
            RetailCategory.Supplies => LocationDepartment.Supplies,
            RetailCategory.BoardGames => LocationDepartment.BoardGames,
            RetailCategory.MiniaturesAndRpg => LocationDepartment.MiniaturesAndRpg,
            RetailCategory.SnacksAndBeverages => LocationDepartment.SnacksAndBeverages,
            RetailCategory.ApparelAndMerch => LocationDepartment.ApparelAndMerch,
            _ => LocationDepartment.Other,
        };

    /// <summary>English name, for messages.</summary>
    public static string Label(LocationDepartment department) => department switch
    {
        LocationDepartment.SealedTcg => "Sealed TCG",
        LocationDepartment.BoardGames => "Board Games",
        LocationDepartment.MiniaturesAndRpg => "Miniatures & RPG",
        LocationDepartment.SnacksAndBeverages => "Snacks & Beverages",
        LocationDepartment.ApparelAndMerch => "Apparel & Merch",
        _ => department.ToString(),
    };

    /// <summary>"Singles", "Singles and Supplies", "Singles, Supplies and Other".</summary>
    public static string List(IEnumerable<LocationDepartment> departments)
    {
        var names = departments.Distinct().OrderBy(d => d).Select(Label).ToList();
        return names.Count <= 1 ? names.FirstOrDefault() ?? "" : $"{string.Join(", ", names[..^1])} and {names[^1]}";
    }
}
