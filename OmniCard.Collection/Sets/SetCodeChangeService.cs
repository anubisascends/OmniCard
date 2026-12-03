using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.CardMatching.Search;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Storage;

namespace OmniCard.Collection.Sets;

/// <summary>What <see cref="SetCodeChangeService.Apply"/> updated.</summary>
public sealed record SetCodeFixupReport(
    int Products, int BuyListEntries, int ListItems, int DeckBoxMissingCards,
    int Locations, int Lanes, int Rules, int SavedViews, int ScanFolders, int DashboardLayouts = 0, int SavedSearches = 0)
{
    public static readonly SetCodeFixupReport Empty = new(0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>A short English summary for the catalog job log, e.g. "updated 12 owned cards, 2 locations".</summary>
    public string Describe()
    {
        var parts = new List<string>();
        void Add(int n, string one, string many) { if (n > 0) parts.Add($"{n} {(n == 1 ? one : many)}"); }
        Add(Products, "owned card", "owned cards");
        Add(BuyListEntries, "buy list entry", "buy list entries");
        Add(ListItems, "list card", "list cards");
        Add(DeckBoxMissingCards, "deck box missing card", "deck box missing cards");
        Add(Locations, "location's default sets", "locations' default sets");
        Add(Lanes, "lane", "lanes");
        Add(Rules, "rule", "rules");
        Add(SavedViews, "saved view", "saved views");
        Add(ScanFolders, "scan folder", "scan folders");
        Add(DashboardLayouts, "dashboard", "dashboards");
        Add(SavedSearches, "saved search", "saved searches");
        return parts.Count == 0 ? "nothing stored needed updating" : "updated " + string.Join(", ", parts);
    }
}

/// <summary>
/// Moves everything stored with a set's old code to its new one after the catalog changed it (a
/// set-code override, an automatic fix, or the source correcting itself). See <see cref="SetCodeChange"/>.
/// <list type="bullet">
/// <item>Records that point at a printing (owned products, buy list entries, list items; deck box
/// "not in collection" rows by set + number) take the printing's new code.</item>
/// <item>Location / lane <b>default sets</b>: a rename swaps the code. A split (the old code still names
/// another set) looks at what the location holds: only cards of the moved set → swap; only cards of the
/// set that kept the code → leave; both or empty → keep the old code and add the new one.</item>
/// <item>Searches (tag rules, lane rules, scan validation rules, saved views, the query builder's saved and
/// recent searches, dashboard search widgets set to the game) are rewritten by
/// <see cref="SetCodeQueryRewriter"/> — a split widens them to both codes, so they match what they did.</item>
/// <item>Watched scan folders' "Sets (art fallback)": swapped on a rename, the new code added on a split.</item>
/// </list>
/// History (trades, intake, orders, deck-return reports) keeps the code it was written with.
/// </summary>
public sealed class SetCodeChangeService(
    IDbContextFactory<OmniCardDbContext> dbContextFactory,
    IScanFolderSettingsService? scanFolders = null,
    ILogger<SetCodeChangeService>? logger = null)
{
    public SetCodeFixupReport Apply(CardGame game, IReadOnlyList<SetCodeChange> changes)
    {
        if (changes.Count == 0) return SetCodeFixupReport.Empty;

        int products = 0, buyList = 0, listItems = 0, missing = 0, locations = 0, lanes = 0, rules = 0, views = 0, dashboards = 0, searches = 0;
        using var db = dbContextFactory.CreateDbContext();
        var gameKey = game.ToString();

        foreach (var change in changes)
        {
            var ids = change.Cards.Select(c => c.GameCardId).Distinct().ToList();
            var newCode = change.NewCode;

            // Printings: take the catalog's code (and name).
            foreach (var chunk in ids.Chunk(500))
            {
                foreach (var p in db.Products.Where(p => p.Game == game && p.GameCardId != null && chunk.Contains(p.GameCardId)).ToList())
                {
                    if (p.SetCode == newCode && p.SetName == change.SetName) continue;
                    p.SetCode = newCode;
                    p.SetName = change.SetName;
                    products++;
                }
                foreach (var e in db.BuyListEntries.Where(e => e.Game == game && chunk.Contains(e.GameCardId)).ToList())
                {
                    if (e.SetCode == newCode && e.SetName == change.SetName) continue;
                    e.SetCode = newCode;
                    e.SetName = change.SetName;
                    buyList++;
                }
                foreach (var item in db.CardListItems
                             .Where(i => chunk.Contains(i.GameCardId) && i.SetCode != null
                                 && db.CardLists.Any(l => l.Id == i.CardListId && l.Game == game))
                             .ToList())
                {
                    if (item.SetCode == newCode) continue;
                    item.SetCode = newCode;
                    listItems++;
                }
            }

            // Deck box "not in collection" rows only know set + number.
            var numbers = change.Cards.Select(c => c.CollectorNumber).Where(n => n.Length > 0)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var m in db.DeckBoxMissingCards
                         .Where(m => m.SetCode != null && db.StorageContainers.Any(c => c.Id == m.ContainerId && c.Game == game))
                         .ToList())
            {
                if (!Same(m.SetCode, change.OldCode) || m.CollectorNumber is null || !numbers.Contains(m.CollectorNumber)) continue;
                m.SetCode = newCode;
                missing++;
            }

            // Saved first: the default-sets rule below reads the locations' cards by their new codes.
            db.SaveChanges();

            foreach (var c in db.StorageContainers.Where(c => c.Game == game && c.DefaultSets != null).ToList())
            {
                var recoded = RecodeSetList(c.DefaultSets, change, () => HeldCodes(db, c.Id, section: null));
                if (recoded is null) continue;
                c.DefaultSets = recoded;
                locations++;
            }

            foreach (var lane in db.StorageLanes.Where(l => l.Game == game && (l.DefaultSets != null || l.RuleQuery != null)).ToList())
            {
                var touched = false;
                var recoded = RecodeSetList(lane.DefaultSets, change, () => HeldCodes(db, lane.ContainerId, lane.Name));
                if (recoded is not null) { lane.DefaultSets = recoded; touched = true; }
                if (Rewrite(lane.RuleQuery, change) is { } q && q.Length <= StorageLane.MaxRuleQueryLength)
                {
                    lane.RuleQuery = q;
                    rules++;
                }
                if (touched) lanes++;
            }

            // A widened search that would no longer fit is left as it was (it still matches both sets).
            foreach (var rule in db.TagRules.Where(r => r.Game == game).ToList())
                if (Rewrite(rule.Query, change) is { } q && q.Length <= Shared.Tags.TagRule.MaxQueryLength) { rule.Query = q; rules++; }
            foreach (var rule in db.ScanValidationRules.Where(r => r.Game == game).ToList())
                if (Rewrite(rule.Query, change) is { } q && q.Length <= Shared.Scanning.ScanValidationRule.MaxQueryLength) { rule.Query = q; rules++; }

            var gameContainers = db.StorageContainers.Where(c => c.Game == game).Select(c => (int?)c.Id);
            foreach (var view in db.SavedViews.Where(v => v.GameKey == gameKey || gameContainers.Contains(v.ContainerId)).ToList())
                if (RewriteViewState(view.StateJson, change) is { } json) { view.StateJson = json; views++; }

            foreach (var search in db.SavedSearches.Where(q => q.GameKey == gameKey).ToList())
                if (Rewrite(search.Query, change) is { } q && q.Length <= Shared.Views.SavedSearch.MaxQueryLength) { search.Query = q; searches++; }

            foreach (var layout in db.DashboardLayouts.ToList())
                if (RewriteDashboard(layout.LayoutJson, gameKey, change) is { } json) { layout.LayoutJson = json; dashboards++; }

            db.SaveChanges();
        }

        var folders = RecodeScanFolders(game, changes);
        var report = new SetCodeFixupReport(products, buyList, listItems, missing, locations, lanes, rules, views, folders, dashboards, searches);
        logger?.LogInformation("{Game} set code changes ({Changes}): {Report}", game,
            string.Join(", ", changes.Select(c => $"{c.SetName} {c.OldCode}->{c.NewCode}")), report.Describe());
        return report;
    }

    /// <summary>A stored default-sets list moved to the change; null when it doesn't change.</summary>
    internal static string? RecodeSetList(string? stored, SetCodeChange change, Func<IReadOnlyCollection<string>> heldCodes)
    {
        var codes = StorageContainer.ParseSetCodes(stored).ToList();
        var at = codes.FindIndex(c => Same(c, change.OldCode));
        if (at < 0) return null;
        if (codes.Any(c => Same(c, change.NewCode)))
        {
            if (change.OldCodeStillUsed) return null;
            codes.RemoveAt(at);  // rename onto a code already listed: just drop the old one
        }
        else if (!change.OldCodeStillUsed)
        {
            codes[at] = change.NewCode;
        }
        else
        {
            var held = heldCodes();
            var holdsOld = held.Any(c => Same(c, change.OldCode));
            var holdsNew = held.Any(c => Same(c, change.NewCode));
            if (holdsNew && !holdsOld) codes[at] = change.NewCode;
            else if (holdsOld && !holdsNew) return null;
            else codes.Insert(at + 1, change.NewCode);
        }
        var joined = StorageContainer.JoinSetCodes(codes);
        return joined is null || joined.Length > StorageContainer.MaxDefaultSetsLength ? null : joined;
    }

    private static List<string> HeldCodes(OmniCardDbContext db, int containerId, string? section) =>
        db.Lots.Where(l => l.LocationId == containerId && (section == null || l.Section == section) && l.Product.SetCode != null)
            .Select(l => l.Product.SetCode!).Distinct().ToList();

    private static string? Rewrite(string? query, SetCodeChange change) =>
        SetCodeQueryRewriter.Rewrite(query, change.OldCode, change.NewCode, change.OldCodeStillUsed);

    /// <summary>A saved view's state with its search (<c>q</c>) rewritten; null when unchanged.</summary>
    internal static string? RewriteViewState(string? stateJson, SetCodeChange change)
    {
        if (string.IsNullOrWhiteSpace(stateJson)) return null;
        try
        {
            if (JsonNode.Parse(stateJson) is not JsonObject obj) return null;
            if (obj["q"] is not JsonValue qValue || !qValue.TryGetValue<string>(out var q)) return null;
            if (Rewrite(q, change) is not { } rewritten) return null;
            obj["q"] = rewritten;
            return obj.ToJsonString();
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>A dashboard layout with its search widgets for <paramref name="gameKey"/> rewritten; null when
    /// unchanged. Widgets on every game are left alone (the old code may be another game's set).</summary>
    internal static string? RewriteDashboard(string? layoutJson, string gameKey, SetCodeChange change)
    {
        if (string.IsNullOrWhiteSpace(layoutJson)) return null;
        try
        {
            if (JsonNode.Parse(layoutJson) is not JsonObject root || Prop(root, "widgets") is not JsonArray widgets) return null;
            var changed = false;
            foreach (var widget in widgets.OfType<JsonObject>())
            {
                if (!string.Equals(Str(widget, "type"), "search", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(Str(widget, "game"), gameKey, StringComparison.OrdinalIgnoreCase)) continue;
                var key = widget.Select(p => p.Key).FirstOrDefault(k => k.Equals("query", StringComparison.OrdinalIgnoreCase));
                if (key is null || Rewrite(Str(widget, key), change) is not { } rewritten) continue;
                widget[key] = rewritten;
                changed = true;
            }
            return changed ? root.ToJsonString() : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        static JsonNode? Prop(JsonObject o, string name) =>
            o.FirstOrDefault(p => p.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
        static string? Str(JsonObject o, string name) =>
            Prop(o, name) is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    }

    private int RecodeScanFolders(CardGame game, IReadOnlyList<SetCodeChange> changes)
    {
        if (scanFolders is null) return 0;
        var settings = scanFolders.Get();
        var touched = 0;
        foreach (var folder in settings.Folders.Where(f => f.Game == game))
        {
            var before = string.Join(",", folder.SetCodes);
            foreach (var change in changes)
            {
                var at = folder.SetCodes.FindIndex(c => Same(c, change.OldCode));
                if (at < 0) continue;
                var hasNew = folder.SetCodes.Any(c => Same(c, change.NewCode));
                if (change.OldCodeStillUsed) { if (!hasNew) folder.SetCodes.Insert(at + 1, change.NewCode); }
                else if (hasNew) folder.SetCodes.RemoveAt(at);
                else folder.SetCodes[at] = change.NewCode;
            }
            if (before != string.Join(",", folder.SetCodes)) touched++;
        }
        if (touched == 0) return 0;
        var errors = scanFolders.Save(settings);
        if (errors.Count == 0) return touched;
        logger?.LogWarning("Couldn't update the {Game} scan folders' sets for a set code change: {Errors}",
            game, string.Join(" ", errors));
        return 0;
    }

    private static bool Same(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
