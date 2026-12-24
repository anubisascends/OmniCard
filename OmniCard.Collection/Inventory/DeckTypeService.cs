using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Storage;

namespace OmniCard.Collection.Inventory;

/// <summary>Per-game deck formats. Built-ins are seeded from <see cref="BuiltIns"/> (idempotent,
/// keyed on <see cref="DeckType.BuiltInKey"/>); users can add/rename/edit their own. Writes are
/// load-then-patch through the writable factory so the SQL Server rowversion path is respected.</summary>
public sealed class DeckTypeService(IDbContextFactory<OmniCardDbContext> dbContextFactory)
    : IDeckTypeService
{
    public void EnsureSeeded()
    {
        using var context = dbContextFactory.CreateDbContext();
        var existingKeys = context.DeckTypes
            .Where(d => d.BuiltInKey != null)
            .Select(d => d.BuiltInKey!)
            .ToHashSet();

        var toAdd = BuiltIns.Where(b => !existingKeys.Contains(b.BuiltInKey!)).ToList();
        if (toAdd.Count == 0)
            return;

        // Clone so the shared static definitions never get EF-tracked identities attached.
        foreach (var def in toAdd)
            context.DeckTypes.Add(Clone(def));
        context.SaveChanges();
    }

    public List<DeckType> GetForGame(CardGame game)
    {
        using var context = dbContextFactory.CreateDbContext();
        return context.DeckTypes.AsNoTracking()
            .Where(d => d.Game == game)
            .OrderBy(d => d.SortOrder)
            .ThenBy(d => d.Name)
            .ToList();
    }

    public DeckType? GetById(int id)
    {
        using var context = dbContextFactory.CreateDbContext();
        return context.DeckTypes.AsNoTracking().FirstOrDefault(d => d.Id == id);
    }

    public DeckType Create(DeckType deckType)
    {
        var name = (deckType.Name ?? "").Trim();
        if (name.Length == 0)
            throw new InvalidOperationException("Deck type name is required.");

        using var context = dbContextFactory.CreateDbContext();
        if (NameExists(context, deckType.Game, name, excludeId: null))
            throw new InvalidOperationException(
                $"A deck type named \"{name}\" already exists for this game.");

        var maxSort = context.DeckTypes.Where(d => d.Game == deckType.Game)
            .Select(d => (int?)d.SortOrder).Max() ?? 0;

        var created = Clone(deckType);
        created.Id = 0;
        created.Name = name;
        created.IsBuiltIn = false;   // user-created types are never built-ins
        created.BuiltInKey = null;
        created.SortOrder = maxSort + 1;

        context.DeckTypes.Add(created);
        context.SaveChanges();
        return created;
    }

    public void Update(int id, DeckType changes)
    {
        var name = (changes.Name ?? "").Trim();
        if (name.Length == 0)
            throw new InvalidOperationException("Deck type name is required.");

        using var context = dbContextFactory.CreateDbContext();
        var existing = context.DeckTypes.Find(id)
            ?? throw new InvalidOperationException($"Deck type {id} not found.");
        if (NameExists(context, existing.Game, name, excludeId: id))
            throw new InvalidOperationException(
                $"A deck type named \"{name}\" already exists for this game.");

        // Game is fixed for the life of the row; everything else (incl. rules) is editable.
        existing.Name = name;
        existing.DeckSizeMin = changes.DeckSizeMin;
        existing.DeckSizeMax = changes.DeckSizeMax;
        existing.MaxCopiesPerCard = changes.MaxCopiesPerCard;
        existing.Singleton = changes.Singleton;
        existing.BasicLandsExempt = changes.BasicLandsExempt;
        existing.CopiesCountByCollectorNumber = changes.CopiesCountByCollectorNumber;
        existing.CommanderSlots = changes.CommanderSlots;
        context.SaveChanges();
    }

    public void Delete(int id)
    {
        using var context = dbContextFactory.CreateDbContext();
        var existing = context.DeckTypes.Find(id)
            ?? throw new InvalidOperationException($"Deck type {id} not found.");
        // Deck boxes pointing at this type have DeckTypeId cleared by the FK's SetNull rule.
        context.DeckTypes.Remove(existing);
        context.SaveChanges();
    }

    private static bool NameExists(OmniCardDbContext context, CardGame game, string name, int? excludeId) =>
        context.DeckTypes.AsNoTracking()
            .Where(d => d.Game == game && (excludeId == null || d.Id != excludeId))
            .AsEnumerable()
            .Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));

    private static DeckType Clone(DeckType d) => new()
    {
        Game = d.Game,
        Name = d.Name,
        IsBuiltIn = d.IsBuiltIn,
        BuiltInKey = d.BuiltInKey,
        SortOrder = d.SortOrder,
        DeckSizeMin = d.DeckSizeMin,
        DeckSizeMax = d.DeckSizeMax,
        MaxCopiesPerCard = d.MaxCopiesPerCard,
        Singleton = d.Singleton,
        BasicLandsExempt = d.BasicLandsExempt,
        CopiesCountByCollectorNumber = d.CopiesCountByCollectorNumber,
        CommanderSlots = d.CommanderSlots,
    };

    /// <summary>Built-in deck formats seeded per game. Magic is the varied one (Commander is the
    /// singleton-with-commander outlier); the other games get their handful of real formats. Rule
    /// fields are best-effort defaults the user can edit — they drive warnings only, never blocks.</summary>
    internal static readonly IReadOnlyList<DeckType> BuiltIns = BuildBuiltIns();

    private static List<DeckType> BuildBuiltIns()
    {
        var list = new List<DeckType>();
        int sort;

        DeckType Def(CardGame game, string key, string name, int s,
            int? sizeMin = null, int? sizeMax = null, int? maxCopies = null,
            bool singleton = false, bool basicsExempt = false, int commanderSlots = 0,
            bool copiesByNumber = false) => new()
        {
            Game = game, BuiltInKey = key, Name = name, IsBuiltIn = true, SortOrder = s,
            DeckSizeMin = sizeMin, DeckSizeMax = sizeMax, MaxCopiesPerCard = maxCopies,
            Singleton = singleton, BasicLandsExempt = basicsExempt, CommanderSlots = commanderSlots,
            CopiesCountByCollectorNumber = copiesByNumber,
        };

        // --- Magic: The Gathering ---
        sort = 0;
        list.Add(Def(CardGame.Mtg, "mtg.commander", "Commander", sort++, 100, 100, 1, singleton: true, basicsExempt: true, commanderSlots: 1));
        list.Add(Def(CardGame.Mtg, "mtg.standard", "Standard", sort++, 60, null, 4));
        list.Add(Def(CardGame.Mtg, "mtg.pioneer", "Pioneer", sort++, 60, null, 4));
        list.Add(Def(CardGame.Mtg, "mtg.modern", "Modern", sort++, 60, null, 4));
        list.Add(Def(CardGame.Mtg, "mtg.legacy", "Legacy", sort++, 60, null, 4));
        list.Add(Def(CardGame.Mtg, "mtg.vintage", "Vintage", sort++, 60, null, 4));
        list.Add(Def(CardGame.Mtg, "mtg.pauper", "Pauper", sort++, 60, null, 4));
        list.Add(Def(CardGame.Mtg, "mtg.brawl", "Brawl", sort++, 60, 60, 1, singleton: true, basicsExempt: true, commanderSlots: 1));
        list.Add(Def(CardGame.Mtg, "mtg.oathbreaker", "Oathbreaker", sort++, 60, 60, 1, singleton: true, basicsExempt: true, commanderSlots: 2));
        list.Add(Def(CardGame.Mtg, "mtg.limited", "Limited / Draft", sort++, 40, null, null));
        list.Add(Def(CardGame.Mtg, "mtg.cube", "Cube", sort++));

        // --- One Piece TCG (Leader + 50-card deck, max 4 per card number) ---
        // Copies count by card number (set code), so alternate arts of the same card don't stack.
        sort = 0;
        list.Add(Def(CardGame.OnePiece, "optcg.constructed", "Constructed", sort++, 50, 50, 4, commanderSlots: 1, copiesByNumber: true));

        // --- Riftbound (Legend/Champion-based) ---
        sort = 0;
        list.Add(Def(CardGame.Riftbound, "riftbound.constructed", "Constructed", sort++, null, null, 3, commanderSlots: 1));

        // --- Pokémon (60-card, max 4) ---
        sort = 0;
        list.Add(Def(CardGame.Pokemon, "pokemon.standard", "Standard", sort++, 60, 60, 4));
        list.Add(Def(CardGame.Pokemon, "pokemon.expanded", "Expanded", sort++, 60, 60, 4));
        list.Add(Def(CardGame.Pokemon, "pokemon.unlimited", "Unlimited", sort++, 60, 60, 4));

        // --- Yu-Gi-Oh! (40–60 main deck, max 3) ---
        sort = 0;
        list.Add(Def(CardGame.YuGiOh, "yugioh.advanced", "Advanced", sort++, 40, 60, 3));
        list.Add(Def(CardGame.YuGiOh, "yugioh.traditional", "Traditional", sort++, 40, 60, 3));

        // --- Final Fantasy TCG (50-card, max 3) ---
        sort = 0;
        list.Add(Def(CardGame.FinalFantasy, "fftcg.standard", "Standard", sort++, 50, 50, 3));
        list.Add(Def(CardGame.FinalFantasy, "fftcg.classic", "Classic", sort++, 50, 50, 3));

        // --- Cyberpunk TCG (3 Legends + 40–50 cards, max 3) ---
        // The Legends are tagged "commander" and count toward the size, hence 43–53.
        sort = 0;
        list.Add(Def(CardGame.Cyberpunk, "cyberpunk.constructed", "Constructed", sort++, 43, 53, 3, commanderSlots: 3));
        list.Add(Def(CardGame.Cyberpunk, "cyberpunk.sealed", "Sealed", sort++));

        // --- Disney Lorcana (60+ cards, max 4 copies of a full name, at most two inks: not checked) ---
        // Copies count by full name, so an Enchanted printing ("... (Enchanted)") counts apart.
        sort = 0;
        list.Add(Def(CardGame.Lorcana, "lorcana.core", "Core Constructed", sort++, 60, null, 4));
        list.Add(Def(CardGame.Lorcana, "lorcana.infinity", "Infinity Constructed", sort++, 60, null, 4));
        list.Add(Def(CardGame.Lorcana, "lorcana.sealed", "Sealed", sort++, 40, null, null));

        // --- Star Wars: Unlimited (a Leader + a Base + the deck; copies count by full name) ---
        // The Leader(s) are tagged "commander"; the Base counts toward the size, hence 50 + 2 = 52, Twin Suns
        // 80 + 3 = 83, Limited 30 + 2 = 32. Variants ("… (Hyperspace)") count apart, as with Lorcana.
        sort = 0;
        list.Add(Def(CardGame.StarWarsUnlimited, "swu.premier", "Premier", sort++, 52, null, 3, commanderSlots: 1));
        list.Add(Def(CardGame.StarWarsUnlimited, "swu.twinsuns", "Twin Suns", sort++, 83, null, 1, singleton: true, commanderSlots: 2));
        list.Add(Def(CardGame.StarWarsUnlimited, "swu.limited", "Limited", sort++, 32, null, null, commanderSlots: 1));

        // --- Union Arena (exactly 50 cards, max 4 per card number; the 3 Action Point cards sit outside it) ---
        // Copies count by card number ("BLC-1-001"), so star parallels and promo reprints share the limit.
        // The cap of 4 cards each with the Special and Final triggers is not checked.
        sort = 0;
        list.Add(Def(CardGame.UnionArena, "unionarena.standard", "Standard", sort++, 50, 50, 4, copiesByNumber: true));

        // --- Flesh and Blood (a hero + the card-pool: deck and arena cards — equipment and weapons) ---
        // The hero is tagged "commander" and counts toward the size, as do the equipment and weapons, which the
        // rules cap together with the deck: Classic Constructed / Living Legend 60-card deck, 80-card pool → 61–81;
        // Blitz exactly 40, pool 52 → 41–53, one of each; Silver Age exactly 40, pool 55 → 41–56, two of each.
        // Copies count by full name, which carries the pitch ("Snatch (Red)"), as the rules count them; a Marvel or
        // Extended Art ("… (Marvel)") counts apart, as with Lorcana. Not checked: young vs adult heroes, the
        // Living Legend list, Silver Age's common/rare-only rule and the exact deck size behind the equipment.
        sort = 0;
        list.Add(Def(CardGame.FleshAndBlood, "fab.classic", "Classic Constructed", sort++, 61, 81, 3, commanderSlots: 1));
        list.Add(Def(CardGame.FleshAndBlood, "fab.blitz", "Blitz", sort++, 41, 53, 1, singleton: true, commanderSlots: 1));
        list.Add(Def(CardGame.FleshAndBlood, "fab.silverage", "Silver Age", sort++, 41, 56, 2, commanderSlots: 1));
        list.Add(Def(CardGame.FleshAndBlood, "fab.livinglegend", "Living Legend", sort++, 61, 81, 3, commanderSlots: 1));

        // --- Gundam Card Game (a 50-card deck + a separate 10-card resource deck) ---
        // Copies count by card number ("GD01-070"), so a parallel (R+, LR+ …) or a promo version of the same number
        // counts as the same card. The resource deck is kept out of the deck box (it would count toward the 50); the
        // two-colour limit is not checked.
        sort = 0;
        list.Add(Def(CardGame.Gundam, "gundam.standard", "Standard", sort++, 50, 50, 4, copiesByNumber: true));

        // --- Sorcery: Contested Realm (an Avatar + a spellbook of 60+ spells + an atlas of 30+ sites) ---
        // The Avatar takes the commander slot and, like every commander, counts toward the size; the spellbook and
        // atlas share the deck box, so the minimum is 1 + 60 + 30. Copies are limited by rarity (Ordinary 4,
        // Exceptional 3, Elite 2, Unique 1): only the Ordinary limit is checked.
        sort = 0;
        list.Add(Def(CardGame.Sorcery, "sorcery.constructed", "Constructed", sort++, 91, null, 4, commanderSlots: 1));

        // --- Digimon Card Game (a 50-card main deck + a Digi-Egg deck of up to 5) ---
        // Both decks share the deck box, so 50–55. Copies count by card number ("BT1-010"), so an alternate art or an
        // event version of the same number counts as the same card, up to four. The split between the two decks
        // (Digi-Eggs only in the egg deck, at most five) is not checked.
        sort = 0;
        list.Add(Def(CardGame.Digimon, "digimon.standard", "Standard", sort++, 50, 55, 4, copiesByNumber: true));

        // --- Dragon Ball Super CCG (a Leader + a main deck of 50 to 60) ---
        // The Leader takes the commander slot and, like every commander, counts toward the size: 51 to 61. Copies
        // count by card number, so alternate arts, pre-release stamps and reprints share the limit of four. The
        // Z-Deck (at most 7 Z-Cards) and the side deck are kept out of the deck box and not checked.
        sort = 0;
        list.Add(Def(CardGame.DragonBallSuper, "dbs.standard", "Standard", sort++, 51, 61, 4, commanderSlots: 1, copiesByNumber: true));

        return list;
    }
}
