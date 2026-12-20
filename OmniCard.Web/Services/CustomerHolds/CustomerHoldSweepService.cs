namespace OmniCard.Web.Services.CustomerHolds;

/// <summary>Every few minutes: cancels holds whose copies left stock and, when the store lets OmniCard do it, releases
/// expired holds (offering the copies to the next customer waiting). See <see cref="CustomerHoldService.Sweep"/>.</summary>
public sealed class CustomerHoldSweepService(CustomerHoldService holds, ILogger<CustomerHoldSweepService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
