using Velopack;
using Velopack.Sources;

namespace OmniCard.Personal;

/// <summary>
/// Updates through Velopack from the GitHub releases (the <c>releases.win.json</c> feed the release job
/// uploads next to the Setup). Installed and portable (Velopack) copies update; a development build reports
/// <see cref="CanUpdate"/> false. An update is downloaded in the background and installed when OmniCard
/// quits, or at once with <see cref="RestartToUpdate"/>. The web app takes a safety backup before it
/// migrates the database, so the first start of a new version is covered.
/// </summary>
internal sealed class Updater
{
    public const string RepositoryUrl = "https://github.com/anubisascends/OmniCard";
    public const string ReleasesPage = RepositoryUrl + "/releases/latest";

    private readonly UpdateManager? _manager;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public Updater()
    {
        try
        {
            _manager = new UpdateManager(new GithubSource(RepositoryUrl, null, false));
        }
        catch (Exception)
        {
            _manager = null; // Not installed by Velopack (development run).
        }
    }

    public bool CanUpdate => _manager is { IsInstalled: true };
    public string? CurrentVersion => _manager?.CurrentVersion?.ToString();

    /// <summary>The downloaded update waiting to be installed, if any.</summary>
    public UpdateInfo? Ready { get; private set; }
    public string? ReadyVersion => Ready?.TargetFullRelease.Version.ToString();

    /// <summary>Checks GitHub and downloads a newer version. Returns null when up to date. Throws on
    /// network/feed errors (the caller decides whether to say so).</summary>
    public async Task<UpdateInfo?> CheckAndDownloadAsync(Action<string>? downloading = null)
    {
        if (!CanUpdate)
            return null;
        await _gate.WaitAsync();
        try
        {
            if (Ready is not null)
                return Ready;
            var update = await _manager!.CheckForUpdatesAsync();
            if (update is null)
                return null;
            downloading?.Invoke(update.TargetFullRelease.Version.ToString());
            await _manager.DownloadUpdatesAsync(update);
            Ready = update;
            return update;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Hands a downloaded update to Velopack's updater, which installs it once this process has
    /// exited. Call just before exiting, after the server has stopped.</summary>
    public void InstallOnExit()
    {
        if (Ready is not null && _manager is not null)
            _manager.WaitExitThenApplyUpdates(Ready.TargetFullRelease, silent: true, restart: false);
    }

    /// <summary>Like <see cref="InstallOnExit"/>, then starts OmniCard again on the new version.</summary>
    public void RestartToUpdate()
    {
        if (Ready is not null && _manager is not null)
            _manager.WaitExitThenApplyUpdates(Ready.TargetFullRelease, silent: false, restart: true);
    }
}
