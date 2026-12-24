namespace OmniCard.Web.Services.CustomerHolds;

/// <summary>Every few minutes: cancels holds whose copies left stock and, when the store lets OmniCard do it, releases
/// expired holds (offering the copies to the next customer waiting). See <see cref="CustomerHoldService.Sweep"/>. OmniCard
/// Personal has no holds: it releases any it finds once (<see cref="CustomerHoldService.ReleaseAll"/>) and stops.</summary>
public sealed class CustomerHoldSweepService(CustomerHoldService holds, OmniCard.Web.Data.AppEdition edition,
    ILogger<CustomerHoldSweepService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (edition.IsPersonal)
        {
            try
            {
                holds.ReleaseAll();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Releasing customer holds failed");
            }
            return;
        }
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    holds.Sweep();
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Customer hold sweep failed");
                }
                await Task.Delay(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
