namespace OmniCard.Web.Services.CardNexus;

/// <summary>Runs <see cref="CardNexusOrderSync"/> when an account is due and as soon as a webhook comes in, then
/// <see cref="CardNexusFulfillment.RunAsync"/>, the offers and the money (<see cref="CardNexusOffers"/>,
/// <see cref="CardNexusFinance"/>). OmniCard Server only.</summary>
public sealed class CardNexusOrderPollingService(
    CardNexusOrderSync sync, OmniCard.Web.Data.AppEdition edition, ILogger<CardNexusOrderPollingService> logger,
    CardNexusFulfillment? fulfillment = null, CardNexusOffers? offers = null, CardNexusFinance? finance = null) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(15);
    /// <summary>While somebody watches a ship batch.</summary>
    private static readonly TimeSpan BatchTick = TimeSpan.FromSeconds(4);
    private readonly SemaphoreSlim _wake = new(0, 1);

    /// <summary>A webhook is waiting, or an order shipped here.</summary>
    public void Wake()
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { } // already awake
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (edition.IsPersonal) return;
        try
        {
            while (true)
            {
                await _wake.WaitAsync(fulfillment?.HasOpenBatches == true ? BatchTick : Tick, stoppingToken);
                try
                {
                    await sync.RunDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "The CardNexus order sync failed");
                }
                try
                {
                    if (fulfillment is not null) await fulfillment.RunAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Telling CardNexus what shipped failed");
                }
                try
                {
                    if (offers is not null) await offers.RunDueAsync(stoppingToken);
                    if (finance is not null) await finance.RunDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Reading CardNexus's offers and money failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
