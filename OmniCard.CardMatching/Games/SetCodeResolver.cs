using OmniCard.Shared.Games;

namespace OmniCard.CardMatching.Games;

/// <summary>One catalog row as the set-code rules see it.</summary>
public sealed record SetCodeRow(int ProductId, int GroupId, string Lang, string SetName, string UpstreamCode, string CollectorNumber);

/// <summary>
/// Decides each catalog set's code. In order: an admin <see cref="SetCodeOverride"/> while the source
/// still has the code it was written against; else the game's automatic fix (FFTCG: the opus its card
/// numbers print); else the source's own code. An override the source has since fixed — or changed to
/// anything else — stops applying, so a correction never outlives the source being corrected.
/// </summary>
public static class SetCodeResolver
{
    /// <summary>How <paramref name="o"/> stands against the source's current code.</summary>
    public static SetCodeOverrideStatus StatusOf(SetCodeOverride o, string upstreamCode)
    {
        if (Same(upstreamCode, o.UpstreamCode)) return SetCodeOverrideStatus.Active;
        if (Same(upstreamCode, o.SetCode)) return SetCodeOverrideStatus.FixedUpstream;
        return SetCodeOverrideStatus.UpstreamChanged;
    }

    /// <summary>Each set (group) in <paramref name="rows"/> with the code it should have.</summary>
    /// <param name="automatic">The game's automatic fix: given the source code and the set's card
    /// numbers, the code to use instead, or null to keep it. Null for games without one.</param>
    public static IReadOnlyList<CatalogSetCodeInfo> Resolve(
        IEnumerable<SetCodeRow> rows,
        IReadOnlyList<SetCodeOverride> overrides,
        Func<string, IReadOnlyList<string>, string?>? automatic) =>
        Resolve(rows, overrides, automatic is null ? null : (upstream, _, numbers) => automatic(upstream, numbers));

    /// <summary>Each set (group) in <paramref name="rows"/> with the code it should have.</summary>
    /// <param name="automatic">The game's automatic fix: given the source code, the set's name and its card
    /// numbers, the code to use instead, or null to keep it. Null for games without one.</param>
    public static IReadOnlyList<CatalogSetCodeInfo> Resolve(
        IEnumerable<SetCodeRow> rows,
        IReadOnlyList<SetCodeOverride> overrides,
        Func<string, string, IReadOnlyList<string>, string?>? automatic)
    {
        var byGroup = overrides
            .GroupBy(o => o.GroupId)
            .ToDictionary(g => g.Key, g => g.Last());

        var resolved = new List<(int GroupId, string SetName, string Lang, string Upstream, string Code,
            SetCodeSource Source, SetCodeOverrideStatus? Status, string? Auto, int Count)>();
        foreach (var group in rows.GroupBy(r => r.GroupId))
        {
            var first = group.First();
            // A group's rows share one code; if a stale mix ever exists, the common one wins.
            var upstream = group.GroupBy(r => r.UpstreamCode, StringComparer.Ordinal)
                .OrderByDescending(g => g.Count()).First().Key;
            var numbers = group.Select(r => r.CollectorNumber).ToList();

            var auto = automatic?.Invoke(upstream, first.SetName, numbers);
            if (string.IsNullOrWhiteSpace(auto) || Same(auto, upstream)) auto = null;

            var code = upstream;
            var source = SetCodeSource.Upstream;
            SetCodeOverrideStatus? status = null;
            if (byGroup.TryGetValue(group.Key, out var o))
                status = StatusOf(o, upstream);

            if (status == SetCodeOverrideStatus.Active)
            {
                code = o!.SetCode.Trim();
                source = Same(code, upstream) ? SetCodeSource.Upstream : SetCodeSource.Override;
            }
            else if (auto is not null)
            {
                code = auto;
                source = SetCodeSource.Automatic;
            }

            resolved.Add((group.Key, first.SetName, first.Lang, upstream, code, source, status, auto, group.Count()));
        }

        var namesByCode = resolved
            .GroupBy(r => r.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        return resolved
            .Select(r => new CatalogSetCodeInfo(
                r.GroupId, r.SetName, r.Lang, r.Upstream, r.Code, r.Source, r.Status, r.Auto, r.Count,
                namesByCode[r.Code].Where(x => x.GroupId != r.GroupId).Select(x => x.SetName).Distinct().ToList()))
            .ToList();
    }

    /// <summary>The sets whose code differs from what was stored.</summary>
    /// <param name="before">Each group's stored code before this pass.</param>
    /// <param name="after">The resolved codes (may cover only some groups — a download that skipped a
    /// set leaves its stored code, which still counts as "in use").</param>
    /// <param name="rows">The rows <paramref name="after"/> came from (for each set's cards).</param>
    public static IReadOnlyList<SetCodeChange> Changes(
        IReadOnlyDictionary<int, string> before,
        IReadOnlyList<CatalogSetCodeInfo> after,
        IEnumerable<SetCodeRow> rows)
    {
        var codeInUse = after.ToDictionary(a => a.GroupId, a => a.SetCode);
        foreach (var (groupId, code) in before)
            codeInUse.TryAdd(groupId, code);

        var cardsByGroup = rows.ToLookup(r => r.GroupId);
        var changes = new List<SetCodeChange>();
        foreach (var info in after)
        {
            if (!before.TryGetValue(info.GroupId, out var old) || string.Equals(old, info.SetCode, StringComparison.Ordinal))
                continue;
            var stillUsed = codeInUse.Any(kv => kv.Key != info.GroupId && Same(kv.Value, old));
            changes.Add(new SetCodeChange(info.GroupId, info.SetName, old, info.SetCode, stillUsed,
                cardsByGroup[info.GroupId]
                    .Select(r => new SetCodeChangeCard(r.ProductId.ToString(), r.CollectorNumber))
                    .ToList()));
        }
        return changes;
    }

    /// <summary>Each group's stored code (the most common one, should rows ever disagree).</summary>
    public static Dictionary<int, string> StoredCodes(IEnumerable<(int GroupId, string SetCode)> rows) =>
        rows.GroupBy(r => r.GroupId)
            .ToDictionary(g => g.Key, g => g.GroupBy(r => r.SetCode, StringComparer.Ordinal)
                .OrderByDescending(x => x.Count()).First().Key);

    private static bool Same(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
