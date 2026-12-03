using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardMatching.Search;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.Search;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// The query builder's helpers: turn search text into a tree (with the same parser and game schema the
/// search uses, so the builder never reads a query differently from the search), and suggest values for a
/// field. Reference data only — no cards are returned, so any signed-in user may call them.
/// </summary>
public sealed class SearchController(
    IEnumerable<ICardGameService> gameServices,
    IDbContextFactory<OmniCardDbContext> dbFactory) : ApiControllerBase
{
    /// <summary>Longest query the builder parses.</summary>
    public const int MaxQueryLength = 4000;

    /// <summary>Parse <see cref="SearchParseRequest.Query"/> for a game + bar. Rule bars also return their
    /// validator's complaints.</summary>
    [HttpPost("parse")]
    public ActionResult<SearchParseResultDto> Parse([FromBody] SearchParseRequest request)
    {
        var query = request.Query ?? "";
        if (query.Length > MaxQueryLength)
            return BadRequest(new { error = $"The query is too long (max {MaxQueryLength} characters)." });

        var game = LocationsController.ParseGame(request.Game);
        var context = SearchContexts.Parse(request.Context);
        var schema = SearchContexts.SchemaFor(game, context, gameServices);
        var tree = SearchContexts.ToDto(ScryfallQueryParser.ParseFilter(query, schema));
        return new SearchParseResultDto(tree, SearchContexts.Validate(game, context, query, schema));
    }

    /// <summary>Suggested values for <paramref name="field"/>: the rarities owned (rarity), lane names (lane),
    /// or what a game-specific field takes in the game's catalog. Empty when there's nothing to suggest — the
    /// builder then offers a plain text box.</summary>
    [HttpGet("values")]
    public ActionResult<IReadOnlyList<string>> Values([FromQuery] string? game, [FromQuery] string? field)
    {
        if (string.IsNullOrWhiteSpace(field)) return Array.Empty<string>();
        var parsed = LocationsController.ParseGame(game);
        var schema = SearchContexts.SchemaFor(parsed, SearchContext.Collection, gameServices);
        var canonical = schema.ResolveField(field.Trim());

        switch (canonical)
        {
            case "rarity":
            {
                using var ctx = dbFactory.CreateDbContext();
                var rarities = ctx.Products.AsNoTracking()
                    .Where(p => p.Category == ProductCategory.Single && p.Rarity != null && p.Rarity != "")
                    .Where(p => parsed == null || p.Game == parsed)
                    .Select(p => p.Rarity!)
                    .Distinct()
                    .ToList();
                // A game with its own ladder offers all of it (r<hero needs Hero listed even before one is owned).
                if (parsed is { } rg && RarityScale.GamesWithOwnLadder.Contains(rg))
                    rarities.AddRange(RarityScale.OrderFor(rg));
                return RarityOrder(rarities, parsed);
            }
            case "lane":
            {
                using var ctx = dbFactory.CreateDbContext();
                return ctx.StorageLanes.AsNoTracking()
                    .Where(l => parsed == null || l.Game == null || l.Game == parsed)
                    .Select(l => l.Name)
                    .Distinct()
                    .AsEnumerable()
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }

        if (parsed is { } g && gameServices.FirstOrDefault(s => s.Game == g) is ISearchValueSource source)
            return source.SearchFieldValues(canonical).ToList();
        return Array.Empty<string>();
    }

    /// <summary>The game's rarity ladder first (MTG's common → mythic → special → bonus when it has none of its
    /// own, or no game), then any others alphabetically.</summary>
    private static List<string> RarityOrder(IEnumerable<string> rarities, CardGame? game)
    {
        string[] ladder = game is { } g && RarityScale.GamesWithOwnLadder.Contains(g)
            ? RarityScale.OrderFor(g).Select(r => r.ToLowerInvariant()).ToArray()
            : ["common", "uncommon", "rare", "mythic", "special", "bonus"];
        return rarities
            .DistinctBy(r => r.ToLowerInvariant())
            .OrderBy(r => Array.IndexOf(ladder, r.ToLowerInvariant()) is var i && i >= 0 ? i : int.MaxValue)
            .ThenBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
