namespace OmniCard.Personal;

/// <summary>Every piece of text the launcher shows, in one place (the web app's own UI is localized
/// through the SPA; the launcher is English for now).</summary>
internal static class Text
{
    public const string AppName = "OmniCard Personal";

    public const string TooltipStarting = "OmniCard Personal: starting…";
    public const string TooltipRunning = "OmniCard Personal";
    public const string TooltipRestarting = "OmniCard Personal: restarting…";

    public const string MenuOpen = "Open OmniCard";
    public const string MenuBackUp = "Back up now";
    public const string MenuTransfer = "Create transfer file (move to OmniCard Server)";
    public const string MenuDataFolder = "Open data folder";
    public const string MenuCheckUpdates = "Check for updates";
    public const string MenuRestartToUpdate = "Restart to update to {0}";
    public const string MenuStartWithWindows = "Start with Windows";
    public const string MenuQuit = "Quit";

    public const string StillStarting = "OmniCard is still starting. It opens in your browser as soon as it's ready.";
    public const string BackedUp = "Backed up to {0}.";
    public const string BackUpFailed = "The backup failed: {0}";
    public const string NotReadyForBackup = "OmniCard isn't running yet, so there is nothing to back up.";

    public const string TransferStarted = "Creating a transfer file of your collection. You'll be told when it's ready.";
    public const string TransferDone = "Transfer file {0} is ready. Import it on OmniCard Server (Settings ▸ Import from OmniCard Personal).";
    public const string TransferFailed = "The transfer file couldn't be created: {0}";

    public const string UpToDate = "You have the latest version ({0}).";
    public const string UpdateDownloading = "Downloading version {0}…";
    public const string UpdateReady = "Version {0} is ready. It installs the next time you quit OmniCard, or choose \"Restart to update\" from this icon's menu.";
    public const string UpdateCheckFailed = "Couldn't check for updates: {0}";
    public const string UpdatesNotInstalled = "This copy of OmniCard Personal wasn't installed from a release download, so it can't update itself. Get the newest version from the download page.";

    public const string PortChanged = "Port {0} was in use, so OmniCard is on port {1} this time. Pages saved to your browser under the old address won't find it.";

    public const string ServerMissing = "OmniCard.Web.exe is missing from {0}. Reinstall OmniCard Personal.";
    public const string ServerFailed =
        "OmniCard stopped unexpectedly (exit code {0}).\n\nThe details are in the log files in:\n{1}\n\nTry starting it again?";
    public const string ServerFailedToStart =
        "OmniCard couldn't start: {0}\n\nThe details are in the log files in:\n{1}\n\nTry again?";
    public const string StartTimedOut = "OmniCard is taking a long time to start. It keeps trying; the log files are in:\n{0}";
}
