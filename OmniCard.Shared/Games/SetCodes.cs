using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Games;

/// <summary>
/// An admin's correction of one catalog set's code, for when the source has it wrong (TCGplayer gave
/// FFTCG "Journey of Discovery", Opus 27, the code <c>28</c> — the same as Opus 28). Keyed by the
/// source's permanent set id (TCGCSV <c>groupId</c>), never by name or code.
/// <para>
/// It remembers the wrong code it was written against (<see cref="UpstreamCode"/>) so it retires on its
/// own: while the source still says that, the override applies; once the source says
/// <see cref="SetCode"/> it's no longer needed; and if the source changes to anything else, the
/// source's new value is followed and the override is flagged for review (see
/// <see cref="SetCodeOverrideStatus"/>).
/// </para>
/// </summary>
public sealed class SetCodeOverride
{
    public const int MaxCodeLength = 32;
    public const int MaxNoteLength = 500;

    public CardGame Game { get; set; }
    /// <summary>The source's set id (TCGCSV groupId).</summary>
    public int GroupId { get; set; }
    /// <summary>The set's name when the override was saved (display only).</summary>
    public string SetName { get; set; } = "";
    /// <summary>The source's code when the override was saved — the wrong one.</summary>
    public string UpstreamCode { get; set; } = "";
    /// <summary>The code to use instead.</summary>
    public string SetCode { get; set; } = "";
    public string? Note { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Where a catalog set's code comes from.</summary>
public enum SetCodeSource
{
    /// <summary>The source's own code.</summary>
    Upstream,
    /// <summary>An admin's <see cref="SetCodeOverride"/>.</summary>
    Override,
    /// <summary>The game's built-in correction (FFTCG: the opus its card numbers print).</summary>
    Automatic,
}

/// <summary>How a <see cref="SetCodeOverride"/> stands against the source's current code.</summary>
public enum SetCodeOverrideStatus
{
    /// <summary>The source still has the wrong code; the override applies.</summary>
    Active,
    /// <summary>The source now has the override's code; the override no longer does anything.</summary>
    FixedUpstream,
    /// <summary>The source changed to some other code. Its new value is used; worth a look.</summary>
    UpstreamChanged,
}

/// <summary>One catalog set (source group) and the code it ends up with.</summary>
/// <param name="UpstreamCode">The source's code (TCGCSV abbreviation, or groupId when it has none).</param>
/// <param name="SetCode">The code OmniCard uses.</param>
/// <param name="OverrideStatus">Set when an override exists for the group, applied or not.</param>
/// <param name="AutomaticCode">The automatic correction the game would make (even when an override
/// wins), else null.</param>
/// <param name="SharedWith">Names of the other sets that end up with the same code.</param>
public sealed record CatalogSetCodeInfo(
    int GroupId,
    string SetName,
    string Lang,
    string UpstreamCode,
    string SetCode,
    SetCodeSource Source,
    SetCodeOverrideStatus? OverrideStatus,
    string? AutomaticCode,
    int CardCount,
    IReadOnlyList<string> SharedWith);

/// <summary>A catalog card in a set whose code changed (its id + printed number).</summary>
public sealed record SetCodeChangeCard(string GameCardId, string CollectorNumber);

/// <summary>A set whose code changed in the catalog — by a refresh, an override or an automatic fix.
/// Everything that stored the old code is moved to the new one (see the collection's
/// <c>SetCodeChangeService</c>).</summary>
/// <param name="OldCodeStillUsed">Another set still has <paramref name="OldCode"/>: the change split one
/// code into two, so stored lists and searches widen to both codes instead of being renamed.</param>
public sealed record SetCodeChange(
    int GroupId,
    string SetName,
    string OldCode,
    string NewCode,
    bool OldCodeStillUsed,
    IReadOnlyList<SetCodeChangeCard> Cards);

/// <summary>
/// Implemented by game services whose set codes can be corrected (every TCGCSV game). The catalog-refresh
/// job sets <see cref="SetCodeOverrides"/> from the saved overrides before a bulk download or a
/// set-code pass, then hands <see cref="LastSetCodeChanges"/> to the collection so owned cards, location
/// default sets and saved searches follow.
/// </summary>
public interface ISetCodeAware
{
    /// <summary>The overrides the next download / <see cref="ApplySetCodesAsync"/> applies.</summary>
    IReadOnlyList<SetCodeOverride> SetCodeOverrides { get; set; }

    /// <summary>Sets whose code changed during the last bulk download.</summary>
    IReadOnlyList<SetCodeChange> LastSetCodeChanges { get; }

    /// <summary>Every set in the catalog with its source code, the code in use and why.</summary>
    IReadOnlyList<CatalogSetCodeInfo> GetSetCodes(IReadOnlyList<SetCodeOverride> overrides);

    /// <summary>Re-applies <see cref="SetCodeOverrides"/> and the automatic fixes to the stored catalog
    /// without downloading anything. Returns the sets whose code changed.</summary>
    Task<IReadOnlyList<SetCodeChange>> ApplySetCodesAsync(CancellationToken ct = default);
}
