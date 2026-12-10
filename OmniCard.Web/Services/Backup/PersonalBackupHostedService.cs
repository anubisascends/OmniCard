namespace OmniCard.Web.Services.Backup;

/// <summary>OmniCard Personal: makes a daily backup (checked every hour, and shortly after start) and
/// keeps the newest <see cref="PersonalBackupService.AutomaticToKeep"/> of them.</summary>
public sealed class PersonalBackupHostedService(PersonalBackupService backups, TimeProvider clock,
    ILogger<PersonalBackupHostedService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);
    private static readonly TimeSpan FirstCheckAfter = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstCheckAfter, clock, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                RunIfDue();
                await Task.Delay(CheckEvery, clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Makes the daily backup when the last one is a day old (or there is none). Returns whether
    /// it made one.</summary>
    public bool RunIfDue()
    {
        try
        {
            var last = backups.LastDaily();
            if (last is not null && clock.GetUtcNow().UtcDateTime - last.Value < Interval)
                return false;
            backups.Create(BackupKind.Daily);
            backups.Prune();
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Daily backup failed");
            return false;
        }
    }
}
