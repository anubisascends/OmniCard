using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using OmniCard.Api.Contracts;
using OmniCard.Data.Transfer;

namespace OmniCard.Web.Services.Transfer;

/// <summary>
/// OmniCard Personal's Settings ▸ Move to OmniCard Server (and the tray's "Create transfer file"): writes a
/// transfer file (<see cref="TransferPackage"/>) of the data folder into <c>{dataDir}/transfer</c> in the
/// background, one at a time, keeping the newest <see cref="Keep"/>.
/// </summary>
public sealed partial class TransferExportService(string dataDirectory, TimeProvider clock, ILogger<TransferExportService> logger)
{
    public const string FolderName = "transfer";
    public const int Keep = 3;

    private readonly Lock _lock = new();
    private Task? _running;
    private TransferProgressDto? _progress;
    private string? _error;
    private string _state = "Idle";

    public string Folder => Path.Combine(dataDirectory, FolderName);

    [GeneratedRegex(@"^OmniCard-transfer-(\d{8}-\d{6})\.omnicard$")]
    private static partial Regex NamePattern();

    public TransferExportStatusDto Status()
    {
        lock (_lock)
            return new TransferExportStatusDto(_state, _progress, _error, Files(), Folder);
    }

    /// <summary>Starts writing a transfer file unless one is already being written.</summary>
    public TransferExportStatusDto Start()
    {
        lock (_lock)
        {
            if (_running is { IsCompleted: false })
                return Status();
            _state = "Running";
            _error = null;
            _progress = new TransferProgressDto("database", 0);
            _running = Task.Run(Write);
            return Status();
        }
    }

    /// <summary>Waits for the transfer file being written, if any (tests).</summary>
    internal Task WaitAsync()
    {
        lock (_lock)
            return _running ?? Task.CompletedTask;
    }

    private void Write()
    {
        Directory.CreateDirectory(Folder);
        var now = clock.GetUtcNow().UtcDateTime;
        var name = $"OmniCard-transfer-{now:yyyyMMdd-HHmmss}{TransferPackage.Extension}";
        try
        {
            TransferPackageWriter.Write(dataDirectory, Path.Combine(Folder, name), AppVersion(),
                p => { lock (_lock) _progress = new TransferProgressDto(p.Step, p.Fraction); });
            foreach (var old in Files().Skip(Keep))
                File.Delete(Path.Combine(Folder, old.Name));
            logger.LogInformation("Transfer file {Name} written", name);
            lock (_lock)
                _state = "Done";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Writing the transfer file failed");
            lock (_lock)
            {
                _state = "Failed";
                _error = ex is TransferException ? ex.Message : $"The transfer file couldn't be written: {ex.Message}";
            }
        }
    }

    /// <summary>The transfer files written, newest first.</summary>
    public IReadOnlyList<TransferFileDto> Files() =>
        Directory.Exists(Folder)
            ? Directory.EnumerateFiles(Folder, "*" + TransferPackage.Extension)
                .Select(Describe).OfType<TransferFileDto>()
                .OrderByDescending(f => f.CreatedUtc).ToList()
            : [];

    /// <summary>Full path of the transfer file called <paramref name="name"/>, or null (anything that isn't
    /// one's own name, such as a path, is never resolved).</summary>
    public string? PathOf(string name)
    {
        if (!NamePattern().IsMatch(name))
            return null;
        var path = Path.Combine(Folder, name);
        return File.Exists(path) ? path : null;
    }

    public bool Delete(string name)
    {
        var path = PathOf(name);
        if (path is null)
            return false;
        File.Delete(path);
        return true;
    }

    private TransferFileDto? Describe(string path)
    {
        var match = NamePattern().Match(Path.GetFileName(path));
        if (!match.Success)
            return null;
        var created = DateTime.ParseExact(match.Groups[1].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        return new TransferFileDto(Path.GetFileName(path), created, new FileInfo(path).Length);
    }

    internal static string AppVersion() =>
        (Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown")
        .Split('+')[0];
}
