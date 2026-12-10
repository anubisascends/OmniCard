using System.Diagnostics;
using System.Runtime.Versioning;

namespace OmniCard.Personal;

/// <summary>
/// Runs OmniCard.Web.exe as OmniCard Personal on <c>http://localhost:port</c>, as a child process inside a
/// job object, so it can never outlive the launcher (even if the launcher crashes or is killed).
/// <list type="bullet">
/// <item><see cref="StopAsync"/> asks it to stop by closing its standard input (the web app's
/// <c>PersonalLauncherLink</c> watches it) and only kills it if it doesn't stop in time.</item>
/// <item>Its console output goes to <see cref="LauncherPaths.ConsoleLog"/>: anything that goes wrong before
/// the web app's own log starts is there.</item>
/// <item><see cref="Exited"/> reports every exit with its code; exit code <see cref="RestartExitCode"/>
/// means "start me again" (restoring a backup).</item>
/// </list>
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class ServerProcess : IDisposable
{
    /// <summary>Must match <c>PersonalBackupService.RestartExitCode</c> in OmniCard.Web.</summary>
    public const int RestartExitCode = 75;

    private readonly LauncherPaths _paths;
    private readonly JobObject _job = new();
    private readonly object _logLock = new();
    private StreamWriter? _log;
    private Process? _process;

    public ServerProcess(LauncherPaths paths, int port)
    {
        _paths = paths;
        Port = port;
    }

    public int Port { get; }
    public string BaseUrl => $"http://localhost:{Port}";
    public bool IsRunning => _process is { HasExited: false };

    /// <summary>Raised on a thread-pool thread with the exit code.</summary>
    public event Action<int>? Exited;

    /// <summary>The web app's command line. Its console logger is kept to warnings: the full log goes to
    /// <c>{data}/logs/omnicard-*.log</c>.</summary>
    public static IReadOnlyList<string> Arguments(string dataDirectory, int port) =>
    [
        "--edition", "personal",
        "--db", dataDirectory,
        "--urls", $"http://localhost:{port}",
        "--Personal:Launcher=true",
        "--Logging:File:Enabled=true",
        "--Logging:Console:LogLevel:Default=Warning",
    ];

    public void Start()
    {
        if (IsRunning)
            throw new InvalidOperationException("The server is already running.");
        if (!File.Exists(_paths.ServerExe))
            throw new FileNotFoundException(string.Format(Text.ServerMissing, _paths.AppDirectory), _paths.ServerExe);

        _process?.Dispose();
        OpenLog();
        var info = new ProcessStartInfo(_paths.ServerExe)
        {
            WorkingDirectory = _paths.AppDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in Arguments(_paths.DataDirectory, Port))
            info.ArgumentList.Add(argument);
        // A developer's machine may have these set for other projects; Personal always runs as Production.
        info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        info.Environment["DOTNET_ENVIRONMENT"] = "Production";

        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => WriteLog(e.Data);
        process.ErrorDataReceived += (_, e) => WriteLog(e.Data);
        process.Exited += (_, _) =>
        {
            int code;
            try
            {
                code = process.ExitCode;
            }
            catch (InvalidOperationException)
            {
                code = -1;
            }
            WriteLog($"[launcher] OmniCard.Web exited with code {code}.");
            Exited?.Invoke(code);
        };
        WriteLog($"[launcher] Starting OmniCard.Web on {BaseUrl} at {DateTime.Now:yyyy-MM-dd HH:mm:ss}.");
        process.Start();
        _job.Add(process);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _process = process;
    }

    /// <summary>Waits until the web app answers (or exits, or <paramref name="cancellation"/> fires).</summary>
    public async Task<bool> WaitUntilReadyAsync(HttpClient http, CancellationToken cancellation)
    {
        var process = _process;
        while (!cancellation.IsCancellationRequested && process is { HasExited: false })
        {
            try
            {
                using var response = await http.GetAsync($"{BaseUrl}/api/auth/status", cancellation);
                if (response.IsSuccessStatusCode)
                    return true;
            }
            catch (HttpRequestException)
            {
                // Not listening yet.
            }
            catch (TaskCanceledException) when (!cancellation.IsCancellationRequested)
            {
                // One slow request (a migration holding the database); ask again.
            }
            try
            {
                await Task.Delay(500, cancellation);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
        return false;
    }

    /// <summary>Asks the web app to stop and waits for it; kills it after <paramref name="timeout"/>.</summary>
    public async Task StopAsync(TimeSpan timeout)
    {
        var process = _process;
        if (process is null || process.HasExited)
            return;
        try
        {
            await process.StandardInput.WriteLineAsync("stop");
            process.StandardInput.Close();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // Its input is already closed: it is stopping anyway.
        }
        using var wait = new CancellationTokenSource(timeout);
        try
        {
            await process.WaitForExitAsync(wait.Token);
        }
        catch (OperationCanceledException)
        {
            WriteLog("[launcher] OmniCard.Web didn't stop in time; ending it.");
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Exited meanwhile.
            }
            await process.WaitForExitAsync(CancellationToken.None);
        }
    }

    public void Dispose()
    {
        _process?.Dispose();
        _job.Dispose(); // Kills anything still in the job.
        lock (_logLock)
        {
            _log?.Dispose();
            _log = null;
        }
    }

    private void OpenLog()
    {
        lock (_logLock)
        {
            if (_log is not null)
                return; // A restart in the same session keeps appending.
            try
            {
                Directory.CreateDirectory(_paths.LogsDirectory);
                var previous = Path.ChangeExtension(_paths.ConsoleLog, ".previous.log");
                if (File.Exists(_paths.ConsoleLog))
                    File.Move(_paths.ConsoleLog, previous, overwrite: true);
                _log = new StreamWriter(new FileStream(_paths.ConsoleLog, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    AutoFlush = true,
                };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log = null; // Logging is a convenience; never let it stop OmniCard starting.
            }
        }
    }

    private void WriteLog(string? line)
    {
        if (line is null)
            return;
        lock (_logLock)
        {
            try
            {
                _log?.WriteLine(line);
            }
            catch (IOException)
            {
            }
        }
    }
}

/// <summary>A job object that kills its processes when the launcher's handle to it closes.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class JobObject : IDisposable
{
    private nint _handle;

    public JobObject()
    {
        _handle = Native.CreateJobObjectW(0, null);
        if (_handle == 0)
            return; // Without a job the server still stops with the launcher's Quit; only a crash leaves it.
        var info = new Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = Native.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        Native.SetInformationJobObject(_handle, Native.JobObjectExtendedLimitInformation, &info,
            (uint)sizeof(Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
    }

    public void Add(Process process)
    {
        if (_handle != 0)
            Native.AssignProcessToJobObject(_handle, process.Handle);
    }

    public void Dispose()
    {
        if (_handle != 0)
        {
            Native.CloseHandle(_handle);
            _handle = 0;
        }
    }
}
