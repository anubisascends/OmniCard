namespace OmniCard.Web.Services.CardNexus;

/// <summary>Runs <see cref="CardNexusOrderSync"/> when an account is due and as soon as a webhook comes in. OmniCard Server
/// only.</summary>
public sealed class CardNexusOrderPollingService(
    CardNexusOrderSync sync, OmniCard.Web.Data.AppEdition edition, ILogger<CardNexusOrderPollingService> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(15);
    private readonly SemaphoreSlim _wake = new(0, 1);

    /// <summary>A webhook is waiting.</summary>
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
                await _wake.WaitAsync(Tick, stoppingToken);
                try
                {
                    await sync.RunDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "The CardNexus order sync failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
