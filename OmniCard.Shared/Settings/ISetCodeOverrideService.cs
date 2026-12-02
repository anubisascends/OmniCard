using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;

namespace OmniCard.Shared.Settings;

/// <summary>
/// The admin's catalog set-code corrections (<see cref="SetCodeOverride"/>), one per game + source set.
/// Applied by the catalog refresh job; see <see cref="ISetCodeAware"/>.
/// </summary>
public interface ISetCodeOverrideService
{
    IReadOnlyList<SetCodeOverride> Get(CardGame game);

    /// <summary>Adds or replaces the override for <c>override.Game</c> + <c>override.GroupId</c>.</summary>
    void Save(SetCodeOverride setCodeOverride);

    /// <summary>Removes the override, if any. Returns whether one was removed.</summary>
    bool Remove(CardGame game, int groupId);
}
