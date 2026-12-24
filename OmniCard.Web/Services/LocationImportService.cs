using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardMatching;
using OmniCard.Collection.Lists;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.ImportExport;
using OmniCard.Shared.Lists;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;

namespace OmniCard.Web.Services;

/// <summary>All-or-nothing import of a CSV file or Moxfield/Archidekt deck URL into one location (the
/// Location view's Import). Unlike the lenient Import page there's no location choice and no duplicate
/// skipping: every line is validated first — parsed cleanly, resolved to a real catalog printing,
/// allowed into the location — and if any line fails, nothing is written and every problem is returned
/// so the user can fix them in one pass. The write itself is a single <c>SaveChanges</c>, so it's atomic too.
/// These are physical cards, so a line with quantity N becomes N separate lots of one copy each.</summary>
public sealed class LocationImportService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ICsvExportImportService csv,
    WebBinderCardService binderCards,
    IDecklistService decklists,
    ICardService cardService,
    TagRules.TagRuleService tagRules,
    ILogger<LocationImportService> logger,
    CustomerHolds.CustomerHoldService? holds = null)
{
    /// <summary>Exactly one of <see cref="Result"/> / <see cref="Failure"/> is set, unless the location
    /// doesn't exist (<see cref="LocationNotFound"/>).</summary>
    public sealed record Outcome(LocationImportResultDto? Result, LocationImportFailureDto? Failure, bool LocationNotFound = false);

    private sealed record Target(int Id, string Name, ContainerType Type, CardGame? Game, IReadOnlyList<StorageLane> Lanes)
    {
        /// <summary>A multi-lane box / display case: every copy is filed in one of its lanes.</summary>
        public bool HasLanes => Lanes.Count >= 2;

        /// <summary>Why a copy of <paramref name="game"/> with the file's <paramref name="section"/> can't go into
        /// this location's lanes, or null when it can (a blank section picks the lane automatically).</summary>
        public string? LaneError(CardGame game, string? section)
        {
            if (!HasLanes) return null;
            if (string.IsNullOrWhiteSpace(section))
                return Lanes.Any(l => l.Accepts(game))
                    ? null
                    : $"No lane of \"{Name}\" takes {GameName(game)} cards.";
            var key = StorageLane.NameKey(section);
            if (Lanes.FirstOrDefault(l => StorageLane.NameKey(l.Name) == key) is not { } lane)
                return $"\"{Name}\" has no lane named \"{section.Trim()}\". Its lanes are {string.Join(", ", Lanes.Select(l => l.Name))} (or leave Section blank).";
            return lane.Accepts(game)
                ? null
                : $"This is a {GameName(game)} card, but lane \"{lane.Name}\" of \"{Name}\" holds only {GameName(lane.Game!.Value)} cards.";
        }

        /// <summary>A location fixed to a game (a deck box, or a binder/box given one) only accepts that
        /// game's cards.</summary>
        public CardGame? LockedGame => Game;

        /// <summary>"a Magic: The Gathering deck box" / "for Magic: The Gathering cards only", for errors.</summary>
        public string LockedLabel(CardGame game) =>
            Type == ContainerType.DeckBox ? $"is a {GameName(game)} deck box" : $"holds only {GameName(game)} cards";
    }

    /// <summary>The app's condition codes, plus the spellings people type in hand-edited files.</summary>
    private static readonly Dictionary<string, string> Conditions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NM"] = "NM", ["LP"] = "LP", ["MP"] = "MP", ["HP"] = "HP", ["DMG"] = "DMG", ["D"] = "DMG",
        ["Near Mint"] = "NM", ["Lightly Played"] = "LP", ["Moderately Played"] = "MP",
        ["Heavily Played"] = "HP", ["Damaged"] = "DMG",
    };

    private const string RefreshCatalogHint = "If it's from a new set, refresh the catalog under Settings ▸ Catalog data.";

    /// <summary>Imports a CSV into the location, all or nothing. In a multi-lane location a row's Section names
    /// its lane; a blank one takes <paramref name="lane"/>, else the automatic lane.</summary>
    public Outcome ImportCsv(int locationId, string filePath, string fileName, string? lane = null)
    {
        if (LoadTarget(locationId) is not { } target)
            return new Outcome(null, null, LocationNotFound: true);

        CsvImportPreview preview;
        try
        {
            preview = csv.PreviewImport(filePath);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Location import: couldn't read {File}", fileName);
            return Fail("Nothing was imported. The file couldn't be read as a CSV — make sure it's saved as comma-separated values with a header row.",
                [new LocationImportIssueDto(null, null, ex.Message)]);
        }

        if (!preview.FormatRecognized)
        {
            var found = preview.Headers.Count > 0 ? string.Join(", ", preview.Headers) : "(none)";
            return Fail("Nothing was imported. The file isn't in a recognized card CSV format.",
            [
                new LocationImportIssueDto(1, null,
                    $"The header row doesn't match a supported format. Found columns: {found}. Supported: an OmniCard export " +
                    "(has a GameCardId column), TCGplayer (Printing column), Moxfield (Edition column), or ManaBox " +
                    "(Foil, Scryfall ID and Purchase price currency columns)."),
            ]);
        }

        if (preview.TotalRows == 0)
            return Fail("Nothing was imported. The file has a header row but no cards below it.", []);

        var errors = preview.Issues.Select(i => new LocationImportIssueDto(i.Row, i.CardName, i.Message)).ToList();
        var substitutions = new List<LocationImportIssueDto>();
        var certs = new HashSet<(GradingCompany?, string)>();

        for (var i = 0; i < preview.Cards.Count; i++)
        {
            var card = preview.Cards[i];
            var row = preview.CardRows[i];
            var name = string.IsNullOrWhiteSpace(card.Name) ? null : card.Name.Trim();
            void Error(string message) => errors.Add(new LocationImportIssueDto(row, name, message));

            if (NormalizeCondition(card.Condition) is { } condition)
                card.Condition = condition;
            else
                Error($"Unrecognized condition '{card.Condition}'. Use NM, LP, MP, HP or DMG.");

            if (target.LockedGame is { } lockedGame && card.Game != lockedGame)
            {
                Error($"This is a {GameName(card.Game)} card, but \"{target.Name}\" {target.LockedLabel(lockedGame)}.");
                continue;
            }

            if (target.HasLanes && string.IsNullOrWhiteSpace(card.Section) && !string.IsNullOrWhiteSpace(lane))
                card.Section = lane.Trim();
            if (target.LaneError(card.Game, card.Section) is { } laneError)
                Error(laneError);

            if (GameService(card.Game) is not { } gs)
            {
                Error($"{GameName(card.Game)} cards can't be imported: that game's catalog isn't available.");
                continue;
            }

            if (card.IsSlab() && card.CertNumber is { } cert && (!certs.Add((card.GradingCompany, cert)) || CertHeld(card)))
                Error($"{card.SlabLabel()} is already in the collection or twice in the file.");

            if (!string.IsNullOrWhiteSpace(card.GameCardId))
            {
                // A slab saved without a catalog card has an id of its own.
                if (card.IsSlab() && card.GameCardId.StartsWith(SlabRules.UnlinkedIdPrefix, StringComparison.Ordinal))
                    continue;
                if (!HydrateFromCatalogId(gs, card))
                    Error($"Card ID '{card.GameCardId}' isn't in the {GameName(card.Game)} catalog. Check the ID column, or {LowerFirst(RefreshCatalogHint)}");
                continue;
            }

            if (name is null)
            {
                Error("The card name is blank. Every row needs a card name (or a GameCardId).");
                continue;
            }

            var exact = ResolveCsvPrinting(gs, card);
            var hasPrinting = !string.IsNullOrWhiteSpace(card.SetCode) || !string.IsNullOrWhiteSpace(card.SetName)
                || !string.IsNullOrWhiteSpace(card.Number);
            var printing = exact
                ?? (hasPrinting ? DecklistPrintingResolver.Resolve(gs, new DecklistEntry(card.Quantity, name, null, null)) : null);
            if (printing is null)
            {
                Error($"\"{name}\"{DescribeCsvPrinting(card)} wasn't found in the {GameName(card.Game)} catalog. Check the spelling, set and collector number. {RefreshCatalogHint}");
                continue;
            }

            if (exact is null)
                substitutions.Add(new LocationImportIssueDto(row, name,
                    $"{DescribeCsvPrinting(card).Trim()} isn't in the catalog, so it was imported as {printing.SetCode} #{printing.CollectorNumber}."));
            ApplyPrinting(card, printing);
        }

        if (errors.Count > 0)
        {
            var badRows = errors.Where(e => e.Row is not null).Select(e => e.Row).Distinct().Count();
            return Fail(
                $"Nothing was imported. {Plural(errors.Count, "problem")} found in {Plural(badRows, "row")} of {preview.TotalRows} — fix them and import the file again.",
                errors.OrderBy(e => e.Row ?? 0).ToList());
        }

        foreach (var card in preview.Cards)
            PlaceInTarget(card, target);

        return Write(preview.Cards, target, fileName, FormatName(preview.DetectedFormat), substitutions);
    }

    public async Task<Outcome> ImportUrlAsync(int locationId, LocationUrlImportRequest request)
    {
        if (LoadTarget(locationId) is not { } target)
            return new Outcome(null, null, LocationNotFound: true);

        // Moxfield and Archidekt are MTG-only.
        const CardGame game = CardGame.Mtg;
        var url = request.Url?.Trim() ?? "";
        if (url.Length == 0)
            return Fail("Paste a Moxfield or Archidekt deck URL to import.", []);
        if (DecklistService.ParseUrl(url).Source is null)
            return Fail("Nothing was imported. That isn't a Moxfield or Archidekt deck URL — it should look like https://moxfield.com/decks/… or https://archidekt.com/decks/….", []);
        if (NormalizeCondition(request.Condition ?? "NM") is not { } condition)
            return Fail($"Unrecognized condition '{request.Condition}'. Use NM, LP, MP, HP or DMG.", []);
        if (target.LockedGame is { } lockedGame && lockedGame != game)
            return Fail($"Nothing was imported. \"{target.Name}\" {target.LockedLabel(lockedGame)}, but Moxfield and Archidekt decks are {GameName(game)}.", []);
        var lane = target.HasLanes && !string.IsNullOrWhiteSpace(request.Lane) ? request.Lane.Trim() : null;
        if (target.LaneError(game, lane) is { } laneError)
            return Fail($"Nothing was imported. {laneError}", []);
        if (GameService(game) is not { } gs)
            return Fail($"Nothing was imported. The {GameName(game)} catalog isn't available.", []);

        var fetched = await decklists.FetchDecklistAsync(url);
        if (fetched is null)
            return Fail("Nothing was imported. Couldn't download that deck — check the link, make sure the deck is public (private decks can't be read), and try again.", []);

        var (deckName, entries) = fetched.Value;
        if (entries.Count == 0)
            return Fail($"Nothing was imported. \"{deckName}\" has no cards.", []);

        var errors = new List<LocationImportIssueDto>();
        var substitutions = new List<LocationImportIssueDto>();
        var cards = new List<CollectionCard>();

        foreach (var entry in entries)
        {
            var exact = DecklistPrintingResolver.Resolve(gs, entry);
            var printing = exact ?? DecklistPrintingResolver.Resolve(gs, entry with { SetCode = null, CollectorNumber = null });
            if (printing is null)
            {
                errors.Add(new LocationImportIssueDto(null, entry.CardName,
                    $"Not found in the {GameName(game)} catalog{DescribeDeckPrinting(entry)}. Check the card on the deck site. {RefreshCatalogHint}"));
                continue;
            }
            if (exact is null)
                substitutions.Add(new LocationImportIssueDto(null, entry.CardName,
                    $"{DescribeDeckPrinting(entry).Trim(' ', '(', ')')} isn't in the catalog, so it was imported as {printing.SetCode} #{printing.CollectorNumber}."));

            var card = new CollectionCard
            {
                Game = game,
                IsFoil = entry.Finish is not null,
                FoilType = entry.Finish,
                Quantity = Math.Max(1, entry.Quantity),
                Condition = condition,
                DateAdded = DateTime.UtcNow,
                Section = lane,
            };
            ApplyPrinting(card, printing);
            PlaceInTarget(card, target);
            cards.Add(card);
        }

        if (errors.Count > 0)
            return Fail(
                $"Nothing was imported. {Plural(errors.Count, "card")} in \"{deckName}\" couldn't be found — fix {(errors.Count == 1 ? "it" : "them")} on the deck site (or refresh the catalog) and import again.",
                errors);

        return Write(cards, target, deckName, null, substitutions);
    }

    private Target? LoadTarget(int locationId)
    {
        using var context = dbFactory.CreateDbContext();
        var container = context.StorageContainers.AsNoTracking()
            .Where(c => c.Id == locationId)
            .Select(c => new { c.Id, c.Name, c.ContainerType, c.Game })
            .FirstOrDefault();
        if (container is null)
            return null;
        var lanes = context.StorageLanes.AsNoTracking()
            .Where(l => l.ContainerId == locationId)
            .OrderBy(l => l.Position).ThenBy(l => l.Id)
            .ToList();
        return new Target(container.Id, container.Name, container.ContainerType, container.Game,
            lanes.Count >= 2 ? lanes : []);
    }

    private ICardGameService? GameService(CardGame game)
    {
        try { return cardService.GetGameService(game); }
        catch (Exception) { return null; }
    }

    /// <summary>Writes the validated <paramref name="lines"/>, one lot per physical copy.</summary>
    private Outcome Write(List<CollectionCard> lines, Target target, string source, string? format,
        List<LocationImportIssueDto> substitutions)
    {
        var singles = lines.SelectMany(ToSingleCopies).ToList();
        IReadOnlyList<int> lotIds;
        try
        {
            lotIds = binderCards.ImportCollectionCardLots(singles, skipDuplicates: false);
        }
        catch (LocationRuleException ex)
        {
            return Fail($"Nothing was imported. {ex.Message}", []);
        }
        catch (DbUpdateException ex)
        {
            logger.LogError(ex, "Location import into {Location} failed to save", target.Name);
            return Fail("Nothing was imported. The database rejected the import, so no cards were added — try again, and check the server log if it keeps happening.",
                [new LocationImportIssueDto(null, null, ex.GetBaseException().Message)]);
        }

        logger.LogInformation("Imported {Lines} lines ({Copies} copies) from {Source} into location {Location}",
            lines.Count, singles.Count, source, target.Name);
        var ruleTagged = tagRules.ApplyToNewLots(lotIds);
        return new Outcome(new LocationImportResultDto(source, format, lines.Count, singles.Count, substitutions, ruleTagged,
            CustomerHolds: holds?.MatchNewLots(lotIds) ?? []), null);
    }

    private bool CertHeld(CollectionCard card)
    {
        using var ctx = dbFactory.CreateDbContext();
        return Slabs.SlabService.CertHeld(ctx, card);
    }

    /// <summary>One card per physical copy: a line of quantity N becomes N cards of quantity 1, each
    /// written as its own lot. A slab is one copy already, and keeps its grading details.</summary>
    private static IEnumerable<CollectionCard> ToSingleCopies(CollectionCard line) =>
        line.IsSlab() ? [SlabCopy(line)] : Copies(line, Math.Max(1, line.Quantity));

    private static CollectionCard SlabCopy(CollectionCard line)
    {
        var copy = Copies(line, 1).Single();
        copy.CopySlabFrom(line);
        return copy;
    }

    private static IEnumerable<CollectionCard> Copies(CollectionCard line, int count) =>
        Enumerable.Range(0, count).Select(_ => new CollectionCard
        {
            Game = line.Game,
            GameCardId = line.GameCardId,
            Name = line.Name,
            SetName = line.SetName,
            SetCode = line.SetCode,
            Number = line.Number,
            Rarity = line.Rarity,
            ImageUri = line.ImageUri,
            Color = line.Color,
            CardType = line.CardType,
            Condition = line.Condition,
            Language = line.Language,
            IsFoil = line.IsFoil,
            FoilType = line.FoilType,
            PurchasePrice = line.PurchasePrice,
            Note = line.Note,
            DateAdded = line.DateAdded,
            ContainerId = line.ContainerId,
            Section = line.Section,
            Quantity = 1,
        });

    /// <summary>Confirms a row's catalog id is real and backfills what the file doesn't carry (art,
    /// color, type). False when the id isn't in the catalog.</summary>
    private static bool HydrateFromCatalogId(ICardGameService gs, CollectionCard card)
    {
        object? source;
        try { source = gs.FindCardById(card.GameCardId.Trim()); }
        catch (Exception) { source = null; }
        if (source is null)
            return false;

        card.GameCardId = card.GameCardId.Trim();
        var match = new CardMatch { Source = source };
        card.ImageUri ??= CardImageUriResolver.From(source);
        if (string.IsNullOrEmpty(card.Color)) card.Color = CardAttributeExtractor.ExtractColor(match, card.Game);
        if (string.IsNullOrEmpty(card.CardType)) card.CardType = CardAttributeExtractor.ExtractCardType(match, card.Game);
        return true;
    }

    /// <summary>The exact printing a no-id row describes. TCGplayer rows name the set rather than giving
    /// its code, so match on set name (and number) across the card's printings; otherwise use the
    /// decklist ladder (set + collector, set only, collector only, name only).</summary>
    private static CardMatch? ResolveCsvPrinting(ICardGameService gs, CollectionCard card)
    {
        var name = card.Name.Trim();
        var cn = string.IsNullOrWhiteSpace(card.Number) ? null : card.Number.Trim();
        if (string.IsNullOrWhiteSpace(card.SetCode) && !string.IsNullOrWhiteSpace(card.SetName))
        {
            var setName = card.SetName.Trim();
            return DecklistPrintingResolver.GetPrintingsFuzzy(gs, name).FirstOrDefault(p =>
                string.Equals(p.SetName, setName, StringComparison.OrdinalIgnoreCase)
                && (cn is null || string.Equals(p.CollectorNumber, cn, StringComparison.OrdinalIgnoreCase)));
        }
        return DecklistPrintingResolver.Resolve(gs, new DecklistEntry(card.Quantity, name, card.SetCode, cn));
    }

    private static void ApplyPrinting(CollectionCard card, CardMatch printing)
    {
        card.GameCardId = printing.GameSpecificId;
        card.Name = printing.Name;
        card.SetCode = printing.SetCode;
        card.SetName = printing.SetName;
        card.Number = printing.CollectorNumber;
        card.Rarity = printing.Rarity;
        card.ImageUri = printing.ImageUri;
        card.Color = CardAttributeExtractor.ExtractColor(printing, card.Game);
        card.CardType = CardAttributeExtractor.ExtractCardType(printing, card.Game);
    }

    /// <summary>Every card lands in the target, whatever location the file names. Binder page/slot
    /// positions belong to the source location, so they're dropped (the cards arrive unplaced); a
    /// section is kept only when importing into a deck box (its section) or a multi-lane location (the lane,
    /// already validated — blank picks the lane automatically).</summary>
    private static void PlaceInTarget(CollectionCard card, Target target)
    {
        card.ContainerId = target.Id;
        card.Container = null;
        card.Page = null;
        card.Slot = null;
        if (target.Type != ContainerType.DeckBox && !target.HasLanes) card.Section = null;

        // Foil finish default (mirrors CsvExportImportService.ImportCards).
        if (!card.IsFoil) card.FoilType = null;
        else if (string.IsNullOrEmpty(card.FoilType)) card.FoilType = FoilTypes.BasicFoilType(card.Game);
    }

    private static string? NormalizeCondition(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? "NM" : Conditions.GetValueOrDefault(raw.Trim());

    private static string DescribeCsvPrinting(CollectionCard card)
    {
        var set = !string.IsNullOrWhiteSpace(card.SetCode) ? card.SetCode.Trim()
            : !string.IsNullOrWhiteSpace(card.SetName) ? card.SetName.Trim() : null;
        var cn = string.IsNullOrWhiteSpace(card.Number) ? null : card.Number.Trim();
        return (set, cn) switch
        {
            (not null, not null) => $" ({set} #{cn})",
            (not null, null) => $" ({set})",
            (null, not null) => $" (#{cn})",
            _ => "",
        };
    }

    private static string DescribeDeckPrinting(DecklistEntry entry) =>
        (entry.SetCode, entry.CollectorNumber) switch
        {
            ({ Length: > 0 } set, { Length: > 0 } cn) => $" ({set.ToUpperInvariant()} #{cn})",
            ({ Length: > 0 } set, _) => $" ({set.ToUpperInvariant()})",
            _ => "",
        };

    private static string FormatName(CsvFormat format) => format switch
    {
        CsvFormat.AppNative => "OmniCard",
        CsvFormat.TcgPlayer => "TCGplayer",
        CsvFormat.Moxfield => "Moxfield",
        CsvFormat.Manabox => "ManaBox",
        _ => format.ToString(),
    };

    private static string GameName(CardGame game) => game switch
    {
        CardGame.Mtg => "Magic: The Gathering",
        CardGame.OnePiece => "One Piece",
        CardGame.Riftbound => "Riftbound",
        CardGame.Pokemon => "Pokémon",
        CardGame.YuGiOh => "Yu-Gi-Oh!",
        CardGame.FinalFantasy => "Final Fantasy TCG",
        CardGame.Cyberpunk => "Cyberpunk TCG",
        CardGame.Lorcana => "Disney Lorcana",
        CardGame.StarWarsUnlimited => "Star Wars: Unlimited",
        CardGame.UnionArena => "Union Arena",
        CardGame.FleshAndBlood => "Flesh and Blood",
        CardGame.Gundam => "Gundam Card Game",
        CardGame.Sorcery => "Sorcery: Contested Realm",
        CardGame.Digimon => "Digimon Card Game",
        CardGame.DragonBallSuper => "Dragon Ball Super CCG",
        _ => game.ToString(),
    };

    private static string Plural(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    private static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    private static Outcome Fail(string error, List<LocationImportIssueDto> errors) =>
        new(null, new LocationImportFailureDto(error, errors));
}
