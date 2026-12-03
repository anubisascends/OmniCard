using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;

namespace OmniCard.CardMatching.Search;

/// <summary>
/// Opt-in capability of a game service: the values a game-specific search field takes in its catalog
/// (One Piece attributes, Lorcana franchises, Pokémon stages…), offered as suggestions by the query
/// builder's value box. Suggestions only — the search itself never reads them.
/// </summary>
public interface ISearchValueSource
{
    /// <summary>Distinct values of <paramref name="canonicalField"/>, alphabetical. Empty when the field
    /// isn't one of this game's, is numeric, has fixed choices, or is free text (too many distinct values).</summary>
    IReadOnlyList<string> SearchFieldValues(string canonicalField);
}

/// <summary>Helpers for <see cref="ISearchValueSource"/> implementations.</summary>
public static class CatalogFieldValues
{
    /// <summary>At most this many suggestions per field.</summary>
    public const int MaxValues = 500;

    /// <summary>More distinct values than this means free text (rules text, flavor): no suggestions.</summary>
    public const int FreeTextThreshold = 1500;

    private static readonly char[] Separators = ['/', ';', ','];

    /// <summary>Whether <paramref name="def"/> can have catalog suggestions at all.</summary>
    public static bool Suggestable(SearchFieldDefinition? def) =>
        def is { Kind: SearchFieldKind.GameSpecific, Choices.Count: 0 }
        && def.EffectiveValueKind is SearchValueKind.Text or SearchValueKind.Choice;

    /// <summary>The distinct values in <paramref name="raw"/> (multi-value cells such as "Straw Hat Crew/Supernovas"
    /// split into their parts), the most common <see cref="MaxValues"/>, alphabetical. Empty when the field looks
    /// like free text.</summary>
    public static IReadOnlyList<string> Distinct(IEnumerable<string?> raw)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in raw)
        {
            if (string.IsNullOrWhiteSpace(cell)) continue;
            foreach (var part in cell.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (part.Length > 60) continue; // a sentence, not a value
                counts[part] = counts.GetValueOrDefault(part) + 1;
                if (counts.Count > FreeTextThreshold) return [];
            }
        }
        return counts
            .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(MaxValues)
            .Select(kv => kv.Key)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The distinct values of a string column <paramref name="property"/> of <typeparamref name="TEntity"/>.
    /// Empty when the column doesn't exist or isn't text.</summary>
    public static IReadOnlyList<string> FromColumn<TEntity>(DbContext ctx, string property) where TEntity : class
    {
        var column = ctx.Model.FindEntityType(typeof(TEntity))?.FindProperty(property);
        if (column is null || column.ClrType != typeof(string)) return [];
        return Distinct(ctx.Set<TEntity>().AsNoTracking().Select(e => EF.Property<string?>(e, property)).ToList());
    }
}

/// <summary>A small time-limited cache of field values (the catalog only changes on a refresh).</summary>
public sealed class SearchValueCache
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    private readonly ConcurrentDictionary<string, (DateTime At, IReadOnlyList<string> Values)> _entries = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> Get(string key, Func<IReadOnlyList<string>> load)
    {
        if (_entries.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < Lifetime)
            return hit.Values;
        var values = load();
        _entries[key] = (DateTime.UtcNow, values);
        return values;
    }
}
