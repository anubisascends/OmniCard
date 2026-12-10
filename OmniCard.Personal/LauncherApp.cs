using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using static OmniCard.Personal.Native;

namespace OmniCard.Personal;

/// <summary>
/// The launcher itself: starts the web app on the remembered port, keeps the tray icon and its menu,
/// opens the browser, restarts the web app when it asks to (restoring a backup), reports a crash with
/// the log folder, checks for updates (shortly after start, then daily) and stops everything on Quit.
/// All state is touched on the tray's UI thread; background work comes back through
/// <see cref="TrayIcon.Post"/>.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class LauncherApp : IDisposable
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SlowStartWarning = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan FirstUpdateCheck = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(24);

    private readonly LauncherPaths _paths;
    private readonly TrayIcon _tray;
    private readonly Updater _updater = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly CancellationTokenSource _lifetime = new();
    private ServerProcess? _server;
    private Timer? _updateTimer;
    private bool _ready;
    private bool _openWhenReady;
    private bool _quitting;
    private volatile bool _transferring;
    private int _starts;

    public LauncherApp(LauncherPaths paths, bool openBrowserWhenReady)
    {
        _paths = paths;
        _openWhenReady = openBrowserWhenReady;
        _tray = new TrayIcon(Text.TooltipStarting) { BuildMenu = Menu };
        _tray.Clicked += Open;
    }

    /// <summary>Starts the web app and runs the tray until Quit.</summary>
    public int Run()
    {
        if (Environment.ProcessPath is { } exe)
            StartWithWindows.Refresh(exe);
        _tray.Post(StartServer);
        _updateTimer = new Timer(_ => _ = CheckForUpdatesAsync(manual: false), null, FirstUpdateCheck, UpdateCheckInterval);
        _tray.Run();
        return 0;
    }

    /// <summary>Opens OmniCard in the browser, or as soon as it's ready. Safe from any thread.</summary>
    public void RequestOpen() => _tray.Post(Open);

    public void Dispose()
    {
        _updateTimer?.Dispose();
        _lifetime.Cancel();
        _server?.Dispose();
        _tray.Dispose();
        _http.Dispose();
    }

    private IReadOnlyList<TrayMenuItem> Menu() =>
    [
        new(Text.MenuOpen, Open),
        TrayMenuItem.Separator,
        new(Text.MenuBackUp, () => _ = BackUpAsync(), Enabled: _ready),
        new(Text.MenuTransfer, () => _ = CreateTransferFileAsync(), Enabled: _ready && !_transferring),
        new(Text.MenuDataFolder, OpenDataFolder),
        TrayMenuItem.Separator,
        _updater.ReadyVersion is { } version
            ? new(string.Format(Text.MenuRestartToUpdate, version), () => _ = QuitAsync(restartToUpdate: true))
            : new(Text.MenuCheckUpdates, () => _ = CheckForUpdatesAsync(manual: true)),
        new(Text.MenuStartWithWindows, ToggleStartWithWindows, Checked: StartWithWindows.IsEnabled,
            Enabled: Environment.ProcessPath is not null),
        TrayMenuItem.Separator,
        new(Text.MenuQuit, () => _ = QuitAsync(restartToUpdate: false), Enabled: !_quitting),
    ];

    private void StartServer()
    {
        var settings = LauncherSettings.Load(_paths.SettingsFile);
        int port;
        try
        {
            port = PortChooser.Choose(settings.Port, PortChooser.IsFree, PortChooser.AnyFreePort);
        }
        catch (InvalidOperationException ex)
        {
            Fail(string.Format(Text.ServerFailedToStart, ex.Message, _paths.LogsDirectory), StartServer);
            return;
        }
        if (settings.Port is { } previous && previous != port)
            _tray.ShowNotification(Text.AppName, string.Format(Text.PortChanged, previous, port));
        if (settings.Port != port)
        {
            settings.Port = port;
            try
            {
                settings.Save(_paths.SettingsFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Next time it may pick another port; nothing else depends on it.
            }
        }

        _server = new ServerProcess(_paths, port);
        _server.Exited += code => _tray.Post(() => OnServerExited(code));
        LaunchServer();
    }

    private void LaunchServer()
    {
        var server = _server!;
        _ready = false;
        _tray.SetTooltip(_starts++ == 0 ? Text.TooltipStarting : Text.TooltipRestarting);
        try
        {
            server.Start();
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Fail(string.Format(Text.ServerFailedToStart, ex.Message, _paths.LogsDirectory), LaunchServer);
            return;
        }
        _ = WatchStartAsync(server);
    }

    private async Task WatchStartAsync(ServerProcess server)
    {
        using var slow = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var warning = Task.Delay(SlowStartWarning, slow.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled)
                _tray.Post(() => _tray.ShowNotification(Text.AppName, string.Format(Text.StartTimedOut, _paths.LogsDirectory)));
        }, TaskScheduler.Default);
        var ready = await server.WaitUntilReadyAsync(_http, _lifetime.Token);
        slow.Cancel();
        if (ready)
            _tray.Post(OnReady);
    }

    private void OnReady()
    {
        if (_quitting || _server is null)
            return;
        _ready = true;
        _tray.SetTooltip($"{Text.TooltipRunning} ({_server.BaseUrl})");
        if (_openWhenReady)
        {
            _openWhenReady = false;
            OpenBrowser();
        }
    }

    private void OnServerExited(int code)
    {
        if (_quitting)
            return;
        _ready = false;
        if (code == ServerProcess.RestartExitCode)
        {
            LaunchServer();
            return;
        }
        Fail(string.Format(Text.ServerFailed, code, _paths.LogsDirectory), LaunchServer);
    }

    /// <summary>Shows <paramref name="message"/> with Retry / Cancel: Retry runs <paramref name="retry"/>,
    /// Cancel quits the launcher.</summary>
    private void Fail(string message, Action retry)
    {
        _tray.SetTooltip(Text.AppName);
        if (_tray.MessageBox(message, MB_RETRYCANCEL | MB_ICONERROR) == IDRETRY)
            retry();
        else
            _ = QuitAsync(restartToUpdate: false);
    }

    private void Open()
    {
        if (_ready)
        {
            OpenBrowser();
            return;
        }
        _openWhenReady = true;
        _tray.ShowNotification(Text.AppName, Text.StillStarting);
    }

    private void OpenBrowser()
    {
        if (_server is not null)
            Shell($"{_server.BaseUrl}/");
    }

    private void OpenDataFolder()
    {
        Directory.CreateDirectory(_paths.DataDirectory);
        Shell(_paths.DataDirectory);
    }

    private static void Shell(string target) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    private void ToggleStartWithWindows()
    {
        if (Environment.ProcessPath is { } exe)
            StartWithWindows.Set(!StartWithWindows.IsEnabled, exe);
    }

    private async Task BackUpAsync()
    {
        var server = _server;
        if (server is null || !_ready)
        {
            _tray.Post(() => _tray.ShowNotification(Text.AppName, Text.NotReadyForBackup));
            return;
        }
        string message;
        var failed = false;
        try
        {
            // No Origin header: the web app takes a request without one from this PC as its own.
            using var response = await _http.PostAsync($"{server.BaseUrl}/api/backups", content: null, _lifetime.Token);
            var body = await response.Content.ReadAsStringAsync(_lifetime.Token);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(string.IsNullOrWhiteSpace(body) ? response.ReasonPhrase : body);
            using var json = JsonDocument.Parse(body);
            message = string.Format(Text.BackedUp, json.RootElement.GetProperty("name").GetString());
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or TaskCanceledException)
        {
            message = string.Format(Text.BackUpFailed, ex.Message);
            failed = true;
        }
        _tray.Post(() => _tray.ShowNotification(Text.AppName, message, failed));
    }

    /// <summary>Tray ▸ Create transfer file: has the web app write one (Settings ▸ Move to OmniCard Server
    /// does the same), waits for it, then shows it in Explorer.</summary>
    private async Task CreateTransferFileAsync()
    {
        var server = _server;
        if (server is null || !_ready || _transferring)
            return;
        _transferring = true;
        string message;
        var failed = false;
        string? file = null;
        try
        {
            _tray.Post(() => _tray.ShowNotification(Text.AppName, Text.TransferStarted));
            // No Origin header: the web app takes a request without one from this PC as its own.
            using (var start = await _http.PostAsync($"{server.BaseUrl}/api/transfer/export", content: null, _lifetime.Token))
                await EnsureOk(start);
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), _lifetime.Token);
                using var response = await _http.GetAsync($"{server.BaseUrl}/api/transfer/export", _lifetime.Token);
                var body = await EnsureOk(response);
                using var json = JsonDocument.Parse(body);
                var state = json.RootElement.GetProperty("state").GetString();
                if (state == "Running")
                    continue;
                if (state != "Done")
                    throw new HttpRequestException(json.RootElement.TryGetProperty("error", out var error) ? error.GetString() : state);
                var name = json.RootElement.GetProperty("files")[0].GetProperty("name").GetString();
                var folder = json.RootElement.GetProperty("folder").GetString();
                file = name is null || folder is null ? null : Path.Combine(folder, name);
                message = string.Format(Text.TransferDone, name);
                break;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or TaskCanceledException
                                       or IndexOutOfRangeException or InvalidOperationException)
        {
            message = string.Format(Text.TransferFailed, ex.Message);
            failed = true;
        }
        finally
        {
            _transferring = false;
        }
        _tray.Post(() => _tray.ShowNotification(Text.AppName, message, failed));
        if (file is not null && File.Exists(file))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = false })?.Dispose();
    }

    private async Task<string> EnsureOk(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(_lifetime.Token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(string.IsNullOrWhiteSpace(body) ? response.ReasonPhrase : body);
        return body;
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (!_updater.CanUpdate)
        {
            if (manual)
                _tray.Post(() =>
                {
                    if (_tray.MessageBox(Text.UpdatesNotInstalled, MB_OKCANCEL | MB_ICONINFORMATION) == IDOK)
                        Shell(Updater.ReleasesPage);
                });
            return;
        }
        try
        {
            var update = await _updater.CheckAndDownloadAsync(version =>
            {
                if (manual)
                    _tray.Post(() => _tray.ShowNotification(Text.AppName, string.Format(Text.UpdateDownloading, version)));
            });
            _tray.Post(() =>
            {
                if (update is not null)
                    _tray.ShowNotification(Text.AppName, string.Format(Text.UpdateReady, _updater.ReadyVersion));
                else if (manual)
                    _tray.ShowNotification(Text.AppName, string.Format(Text.UpToDate, _updater.CurrentVersion));
            });
        }
        catch (Exception ex)
        {
            if (manual)
                _tray.Post(() => _tray.ShowNotification(Text.AppName, string.Format(Text.UpdateCheckFailed, ex.Message), isError: true));
        }
    }

    /// <summary>Stops the web app, then ends the tray loop; a downloaded update is installed once the
    /// launcher has exited (and OmniCard started again on it, for <paramref name="restartToUpdate"/>).</summary>
    private async Task QuitAsync(bool restartToUpdate)
    {
        if (_quitting)
            return;
        _quitting = true;
        _ready = false;
        _tray.SetTooltip(Text.AppName);
        _updateTimer?.Dispose();
        if (_server is not null)
            await _server.StopAsync(StopTimeout);
        _tray.Post(() =>
        {
            try
            {
                if (restartToUpdate)
                    _updater.RestartToUpdate();
                else
                    _updater.InstallOnExit();
            }
            finally
            {
                _tray.Quit();
            }
        });
    }
}
