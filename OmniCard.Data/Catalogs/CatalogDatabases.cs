using OmniCard.Shared.Cards;

namespace OmniCard.Data.Catalogs;

/// <summary>One per-game catalog database: its game, the name suffix of its database (SQL Server
/// <c>OmniCard_&lt;Suffix&gt;</c>, SQLite <c>catalog-&lt;suffix&gt;.db</c>) and its context type.</summary>
public sealed record CatalogDatabase(CardGame Game, string Suffix, Type ContextType);

/// <summary>Every per-game catalog database. A new game's catalog is added here once; startup,
/// the dashboard's SQL targets and the data transfer all read this list.</summary>
public static class CatalogDatabases
{
    public static readonly IReadOnlyList<CatalogDatabase> All =
    [
        new(CardGame.Mtg, "Scryfall", typeof(ScryfallDbContext)),
        new(CardGame.OnePiece, "Optcg", typeof(OptcgDbContext)),
        new(CardGame.Riftbound, "Riftbound", typeof(RiftboundDbContext)),
        new(CardGame.Pokemon, "Pokemon", typeof(PokemonDbContext)),
        new(CardGame.YuGiOh, "Yugioh", typeof(YugiohDbContext)),
        new(CardGame.FinalFantasy, "FinalFantasy", typeof(FinalFantasyDbContext)),
        new(CardGame.Cyberpunk, "Cyberpunk", typeof(CyberpunkDbContext)),
        new(CardGame.Lorcana, "Lorcana", typeof(LorcanaDbContext)),
        new(CardGame.StarWarsUnlimited, "StarWarsUnlimited", typeof(StarWarsUnlimitedDbContext)),
        new(CardGame.UnionArena, "UnionArena", typeof(UnionArenaDbContext)),
        new(CardGame.FleshAndBlood, "FleshAndBlood", typeof(FleshAndBloodDbContext)),
        new(CardGame.Gundam, "Gundam", typeof(GundamDbContext)),
        new(CardGame.Sorcery, "Sorcery", typeof(SorceryDbContext)),
        new(CardGame.Digimon, "Digimon", typeof(DigimonDbContext)),
        new(CardGame.DragonBallSuper, "DragonBallSuper", typeof(DragonBallSuperDbContext)),
    ];

    public static CatalogDatabase For<TContext>() =>
        All.SingleOrDefault(c => c.ContextType == typeof(TContext))
        ?? throw new InvalidOperationException($"{typeof(TContext).Name} is not a catalog context.");

    /// <summary>Creates <paramref name="catalog"/>'s context with the provider <paramref name="configure"/>
    /// sets up (its type is only known at run time).</summary>
    public static Microsoft.EntityFrameworkCore.DbContext CreateContext(CatalogDatabase catalog,
        Action<Microsoft.EntityFrameworkCore.DbContextOptionsBuilder> configure)
    {
        var builderType = typeof(Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<>).MakeGenericType(catalog.ContextType);
        var builder = (Microsoft.EntityFrameworkCore.DbContextOptionsBuilder)Activator.CreateInstance(builderType)!;
        configure(builder);
        return (Microsoft.EntityFrameworkCore.DbContext)Activator.CreateInstance(catalog.ContextType, builder.Options)!;
    }

    /// <summary>Applies the additive column upgrades of a catalog context (EnsureCreated never alters an
    /// existing database).</summary>
    public static void ApplySchemaUpgrades(Microsoft.EntityFrameworkCore.DbContext context)
    {
        switch (context)
        {
            case ScryfallDbContext scryfall: scryfall.ApplySchemaUpgrades(); break;
            case OptcgDbContext optcg: optcg.ApplySchemaUpgrades(); break;
            case RiftboundDbContext riftbound: riftbound.ApplySchemaUpgrades(); break;
            case TcgCsvDbContext tcgcsv: tcgcsv.ApplySchemaUpgrades(); break;
        }
    }
}
