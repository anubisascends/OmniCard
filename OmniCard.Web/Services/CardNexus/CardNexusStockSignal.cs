using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using OmniCard.Shared.CustomerHolds;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Sales;

namespace OmniCard.Web.Services.CardNexus;

/// <summary>
/// Tells the CardNexus stock sync that something it depends on was saved, whoever saved it (the register, an eBay order, a
/// write-off, a hold…). Only speeds it up: the sync compares everything anyway, so a change made in SQL is found at its
/// next look.
/// </summary>
public sealed class CardNexusStockSignal : SaveChangesInterceptor
{
    private readonly SemaphoreSlim _wake = new(0, 1);
    private volatile bool _pricesChanged;

    public void Wake()
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { } // already awake
    }

    public Task WaitAsync(TimeSpan longest, CancellationToken ct) => _wake.WaitAsync(longest, ct);

    /// <summary>Whether a listing or product changed since this was last asked.</summary>
    public bool TakePricesChanged()
    {
        var changed = _pricesChanged;
        _pricesChanged = false;
        return changed;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Look(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Look(eventData.Context);
        return new(result);
    }

    private void Look(DbContext? ctx)
    {
        if (ctx is null) return;
        var wake = false;
        foreach (var entry in ctx.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (entry.Entity is Listing or Product) _pricesChanged = wake = true;
            else if (entry.Entity is InventoryLot or Order or OrderLine or CustomerBuyListMatch or KioskHold) wake = true;
        }
        if (wake) Wake();
    }
}

/// <summary>Runs <see cref="CardNexusStockSync"/> soon after stock changed, and now and then anyway. OmniCard Server only.</summary>
public sealed class CardNexusStockWorker(
    CardNexusStockSync sync, CardNexusEbayGuard ebay, CardNexusStockSignal signal, OmniCard.Web.Data.AppEdition edition, ILogger<CardNexusStockWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Busy = TimeSpan.FromSeconds(10);
    /// <summary>A sale is several saves: they are sent together, and after they are committed.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(1.5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (edition.IsPersonal) return;
        try
        {
            var wait = Busy;
            while (true)
            {
                await signal.WaitAsync(wait, stoppingToken);
                await Task.Delay(Settle, stoppingToken);
                wait = Idle;
                try
                {
                    await ebay.RunAsync(stoppingToken);
                    if (await sync.RunAsync(stoppingToken)) wait = Busy;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "The CardNexus stock sync failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
