namespace OmniCard.Shared.Views;

/// <summary>Whether a <see cref="SavedSearch"/> was named and kept, or is one of the last searches used.</summary>
public enum SavedSearchKind
{
    /// <summary>Named by its owner (or an administrator, for a shared one).</summary>
    Saved = 0,

    /// <summary>One of the user's last applied searches in the query builder (unnamed, pruned).</summary>
    Recent = 1,
}

/// <summary>
/// A search query kept for the query builder: a named one (personal, or shared by an administrator with
/// everyone) or one of a user's recent ones. Each belongs to one search box kind (<see cref="Context"/>:
/// collection, listings, tagRule, …) and one game key (a <see cref="Cards.CardGame"/> name, or
/// <see cref="SavedView.AllGames"/>). Personal rows go with their user (cascade).
/// </summary>
public class SavedSearch
{
    public const int MaxNameLength = 100;
    public const int MaxQueryLength = 1000;
    public const int MaxContextLength = 32;

    /// <summary>Recent searches kept per user, box kind and game.</summary>
    public const int RecentLimit = 10;

    public int Id { get; set; }

    /// <summary>Owner; null = a shared search every user can pick (never for recent ones).</summary>
    public int? UserId { get; set; }

    public SavedSearchKind Kind { get; set; }

    /// <summary>The search box kind it was made for (the web layer's context id, e.g. "collection").</summary>
    public string Context { get; set; } = "collection";

    /// <summary>A <see cref="Cards.CardGame"/> name or <see cref="SavedView.AllGames"/>.</summary>
    public string GameKey { get; set; } = SavedView.AllGames;

    /// <summary>The name shown in the list ("" for recent searches).</summary>
    public string Name { get; set; } = "";

    public string Query { get; set; } = "";

    public DateTime CreatedAt { get; set; }

    /// <summary>Last change — for a recent search, the last time it was used.</summary>
    public DateTime UpdatedAt { get; set; }

    public bool IsShared => UserId is null;
}
