using OmniCard.Data;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Rewards;

/// <summary>Keeps reward points in step with an order's status (see <c>RewardService</c> in OmniCard.Web).</summary>
public interface IOrderRewards
{
    /// <summary>Runs <paramref name="write"/> under the points ledger's lock.</summary>
    T Locked<T>(Func<T> write);

    /// <summary>After <paramref name="order"/> (tracked in <paramref name="ctx"/>) got its new status and its stock went
    /// out: earns its points when it's shipped or completed, takes them back when it no longer is, and gives redeemed
    /// points back when it's cancelled. Nothing is saved. Call inside <see cref="Locked"/>, which must span the save.</summary>
    void StatusChanged(OmniCardDbContext ctx, Order order);
}
