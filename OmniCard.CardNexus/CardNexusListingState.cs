using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;

namespace OmniCard.CardNexus;

/// <summary>What happens to the listings when their connection changes under them.</summary>
public static class CardNexusListingState
{
    /// <summary>The connection has another key, maybe of another account: what is there has to be read again.</summary>
    public static void AccountChanged(OmniCardDbContext ctx, int settingsId)
    {
        DropCalls(ctx, settingsId, "The API key was changed.");
        ctx.CardNexusListings.Where(l => l.SettingsId == settingsId).ExecuteUpdate(s => s
            .SetProperty(l => l.NeedsCheck, true).SetProperty(l => l.LastSyncedQuantity, 0)
            .SetProperty(l => l.SettleUntil, (DateTime?)null).SetProperty(l => l.NextAttemptAt, (DateTime?)null));
    }

    /// <summary>The connection is gone. Its lines stay on CardNexus; connecting again finds them by their <c>customId</c>.</summary>
    public static void AccountRemoved(OmniCardDbContext ctx, int settingsId)
    {
        DropCalls(ctx, settingsId, "The connection was removed.");
        ctx.CardNexusListings.Where(l => l.SettingsId == settingsId && !l.IsListed).ExecuteDelete();
        ctx.CardNexusListings.Where(l => l.SettingsId == settingsId).ExecuteUpdate(s => s
            .SetProperty(l => l.SettingsId, (int?)null).SetProperty(l => l.InventoryLineId, (string?)null)
            .SetProperty(l => l.LastSyncedQuantity, 0).SetProperty(l => l.ListedPrice, (decimal?)null)
            .SetProperty(l => l.NeedsCheck, false).SetProperty(l => l.SettleUntil, (DateTime?)null));
    }

    private static void DropCalls(OmniCardDbContext ctx, int settingsId, string why)
    {
        ctx.CardNexusPushes.Where(p => p.SettingsId == settingsId).ExecuteDelete();
        ctx.CardNexusBulkJobs
            .Where(j => j.SettingsId == settingsId && (j.Status == CardNexusBulkJobStatus.Pending || j.Status == CardNexusBulkJobStatus.Processing))
            .ExecuteUpdate(s => s.SetProperty(j => j.Status, CardNexusBulkJobStatus.Failed).SetProperty(j => j.Error, why)
                .SetProperty(j => j.CompletedAt, DateTime.UtcNow).SetProperty(j => j.RowsJson, (string?)null));
    }
}
