namespace OmniCard.Web.Services.Events;

/// <summary>Every minute: unpaid event seats whose time is over go to the waitlist (<see cref="EventService.Sweep"/>).
/// OmniCard Personal has no events.</summary>
public sealed class EventSweepService(EventService events, OmniCard.Web.Data.AppEdition edition, ILogger<EventSweepService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (edition.IsPersonal) return;
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    events.Sweep();
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Event sweep failed");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
