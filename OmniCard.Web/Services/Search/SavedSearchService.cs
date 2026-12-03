using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Views;

namespace OmniCard.Web.Services.Search;

public enum SavedSearchErrorKind { NotFound, Forbidden, BadRequest }

/// <summary>A saved-search rule was broken; the controller maps <see cref="Kind"/> to an HTTP status.</summary>
public sealed class SavedSearchException(SavedSearchErrorKind kind, string message) : Exception(message)
{
    public SavedSearchErrorKind Kind { get; } = kind;
}

/// <summary>
/// The query builder's kept searches (<see cref="SavedSearch"/>): named ones — personal, or shared with
/// everyone by an administrator — and each user's last <see cref="SavedSearch.RecentLimit"/> applied
/// searches per search box kind + game. Anyone signed in may keep their own; only administrators may
/// create, change or delete shared ones. Searches hold no card data, so there's no site scoping.
/// </summary>
public sealed class SavedSearchService(IDbContextFactory<OmniCardDbContext> factory, TimeProvider time)
{
    /// <summary>The named searches (the user's, then shared) and the user's recent ones for a box kind + game.</summary>
    public SavedSearchListDto List(int userId, bool isAdmin, string? context, string? game)
    {
        var ctx = ParseContext(context);
        var gameKey = SavedViewService.ParseSelectedGame(game);
        using var db = factory.CreateDbContext();
        var rows = db.SavedSearches.AsNoTracking()
            .Where(s => s.Context == ctx && s.GameKey == gameKey && (s.UserId == userId || s.UserId == null))
            .ToList();
        var saved = rows
            .Where(s => s.Kind == SavedSearchKind.Saved)
            .OrderBy(s => s.IsShared)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(s => ToDto(s, userId, isAdmin))
            .ToList();
        var recent = rows
            .Where(s => s.Kind == SavedSearchKind.Recent && s.UserId == userId)
            .OrderByDescending(s => s.UpdatedAt).ThenByDescending(s => s.Id)
            .Select(s => new RecentSearchDto(s.Id, s.Query, s.UpdatedAt))
            .ToList();
        return new SavedSearchListDto(saved, recent);
    }

    /// <summary>Save a search by name; an existing one of the same name (same owner, box kind and game) is
    /// replaced.</summary>
    public SavedSearchDto Save(int userId, bool isAdmin, SaveSearchRequest request)
    {
        if (request.Shared && !isAdmin)
            throw new SavedSearchException(SavedSearchErrorKind.Forbidden, "Only administrators can share searches.");
        var ctx = ParseContext(request.Context);
        var gameKey = SavedViewService.ParseSelectedGame(request.Game);
        var name = CleanName(request.Name);
        var query = CleanQuery(request.Query);
        int? owner = request.Shared ? null : userId;
        var now = time.GetUtcNow().UtcDateTime;

        using var db = factory.CreateDbContext();
        var row = db.SavedSearches
            .Where(s => s.Kind == SavedSearchKind.Saved && s.UserId == owner && s.Context == ctx && s.GameKey == gameKey)
            .AsEnumerable()
            .FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        if (row is null)
        {
            row = new SavedSearch
            {
                UserId = owner, Kind = SavedSearchKind.Saved, Context = ctx, GameKey = gameKey, CreatedAt = now,
            };
            db.SavedSearches.Add(row);
        }
        row.Name = name;
        row.Query = query;
        row.UpdatedAt = now;
        db.SaveChanges();
        return ToDto(row, userId, isAdmin);
    }

    /// <summary>Rename a saved search or change its query.</summary>
    public SavedSearchDto Update(int id, int userId, bool isAdmin, UpdateSavedSearchRequest request)
    {
        using var db = factory.CreateDbContext();
        var row = Editable(db, id, userId, isAdmin);
        if (request.Name is not null)
        {
            var name = CleanName(request.Name);
            var taken = db.SavedSearches
                .Where(s => s.Id != id && s.Kind == SavedSearchKind.Saved && s.UserId == row.UserId
                            && s.Context == row.Context && s.GameKey == row.GameKey)
                .AsEnumerable()
                .Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (taken)
                throw new SavedSearchException(SavedSearchErrorKind.BadRequest, $"There's already a search named '{name}'.");
            row.Name = name;
        }
        if (request.Query is not null) row.Query = CleanQuery(request.Query);
        row.UpdatedAt = time.GetUtcNow().UtcDateTime;
        db.SaveChanges();
        return ToDto(row, userId, isAdmin);
    }

    /// <summary>Delete a saved search, or remove one of the user's recent ones.</summary>
    public void Delete(int id, int userId, bool isAdmin)
    {
        using var db = factory.CreateDbContext();
        db.SavedSearches.Remove(Editable(db, id, userId, isAdmin));
        db.SaveChanges();
    }

    /// <summary>Remember <paramref name="query"/> as the user's newest recent search for the box kind + game,
    /// moving it to the top if it's already there and dropping the oldest past <see cref="SavedSearch.RecentLimit"/>.
    /// A blank query is ignored.</summary>
    public void RecordRecent(int userId, RecentSearchRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Query)) return;
        var ctx = ParseContext(request.Context);
        var gameKey = SavedViewService.ParseSelectedGame(request.Game);
        var query = CleanQuery(request.Query);
        var now = time.GetUtcNow().UtcDateTime;

        using var db = factory.CreateDbContext();
        var recent = db.SavedSearches
            .Where(s => s.Kind == SavedSearchKind.Recent && s.UserId == userId && s.Context == ctx && s.GameKey == gameKey)
            .ToList();
        var row = recent.FirstOrDefault(s => s.Query == query);
        if (row is null)
        {
            row = new SavedSearch
            {
                UserId = userId, Kind = SavedSearchKind.Recent, Context = ctx, GameKey = gameKey, Query = query, CreatedAt = now,
            };
            db.SavedSearches.Add(row);
            recent.Add(row);
        }
        row.UpdatedAt = now;
        foreach (var old in recent.OrderByDescending(s => s.UpdatedAt).ThenByDescending(s => s.Id).Skip(SavedSearch.RecentLimit))
            db.SavedSearches.Remove(old);
        db.SaveChanges();
    }

    /// <summary>Forget all of the user's recent searches for a box kind + game.</summary>
    public void ClearRecent(int userId, string? context, string? game)
    {
        var ctx = ParseContext(context);
        var gameKey = SavedViewService.ParseSelectedGame(game);
        using var db = factory.CreateDbContext();
        db.SavedSearches.RemoveRange(db.SavedSearches
            .Where(s => s.Kind == SavedSearchKind.Recent && s.UserId == userId && s.Context == ctx && s.GameKey == gameKey));
        db.SaveChanges();
    }

    private static SavedSearch Editable(OmniCardDbContext db, int id, int userId, bool isAdmin)
    {
        var row = db.SavedSearches.FirstOrDefault(s => s.Id == id);
        // Someone else's personal search doesn't exist as far as this user can tell.
        if (row is null || (row.UserId is { } owner && owner != userId))
            throw new SavedSearchException(SavedSearchErrorKind.NotFound, "That search no longer exists.");
        if (row.IsShared && !isAdmin)
            throw new SavedSearchException(SavedSearchErrorKind.Forbidden, "Only administrators can change shared searches.");
        return row;
    }

    private static SavedSearchDto ToDto(SavedSearch s, int userId, bool isAdmin) =>
        new(s.Id, s.Name, s.Query, s.Context, s.GameKey, s.IsShared, s.IsShared ? isAdmin : s.UserId == userId, s.UpdatedAt);

    /// <summary>The context id a search is kept under (unknown names are refused, not defaulted).</summary>
    internal static string ParseContext(string? context)
    {
        var parsed = SearchContexts.Parse(context);
        var id = SearchContexts.Id(parsed);
        if (!string.Equals(id, context?.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new SavedSearchException(SavedSearchErrorKind.BadRequest, $"Unknown search box '{context}'.");
        return id;
    }

    private static string CleanName(string? name)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0) throw new SavedSearchException(SavedSearchErrorKind.BadRequest, "Enter a name.");
        if (n.Length > SavedSearch.MaxNameLength)
            throw new SavedSearchException(SavedSearchErrorKind.BadRequest, $"A name can be at most {SavedSearch.MaxNameLength} characters.");
        return n;
    }

    private static string CleanQuery(string? query)
    {
        var q = (query ?? "").Trim();
        if (q.Length == 0) throw new SavedSearchException(SavedSearchErrorKind.BadRequest, "There's no search to save.");
        if (q.Length > SavedSearch.MaxQueryLength)
            throw new SavedSearchException(SavedSearchErrorKind.BadRequest, $"A search can be at most {SavedSearch.MaxQueryLength} characters.");
        return q;
    }
}
