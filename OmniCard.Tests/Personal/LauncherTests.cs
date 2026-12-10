using System.Net;
using System.Net.Sockets;
using OmniCard.Personal;
using OmniCard.Web.Services.Backup;
using Xunit;

namespace OmniCard.Tests.Personal;

/// <summary>The tray launcher's pure parts: port choice, the web app's command line, settings, names.</summary>
public class LauncherTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-launcher-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Choose_KeepsTheRememberedPortWhenFree() =>
        Assert.Equal(51234, PortChooser.Choose(51234, _ => true, () => throw new InvalidOperationException()));

    [Fact]
    public void Choose_FallsBackToTheDefaultPort() =>
        Assert.Equal(PortChooser.DefaultPort, PortChooser.Choose(51234, p => p != 51234, () => 1));

    [Fact]
    public void Choose_FirstRunUsesTheDefaultPort() =>
        Assert.Equal(PortChooser.DefaultPort, PortChooser.Choose(null, _ => true, () => 1));

    [Fact]
    public void Choose_TakesAnyFreePortWhenBothAreBusy()
    {
        var offered = new Queue<int>([40001, 40002]);
        var port = PortChooser.Choose(51234, p => p == 40002, offered.Dequeue);
        Assert.Equal(40002, port);
    }

    [Fact]
    public void Choose_IgnoresARememberedPortOutOfRange() =>
        Assert.Equal(PortChooser.DefaultPort, PortChooser.Choose(80, _ => true, () => 1));

    [Fact]
    public void IsFree_SeesAPortInUse()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            Assert.False(PortChooser.IsFree(((IPEndPoint)listener.LocalEndpoint).Port));
        }
        finally
        {
            listener.Stop();
        }
        Assert.True(PortChooser.IsFree(PortChooser.AnyFreePort()));
    }

    [Fact]
    public void Arguments_RunPersonalOnLocalhostWithFileLogs()
    {
        var args = ServerProcess.Arguments(@"C:\Data\OmniCard Personal", 47180);
        Assert.Equal(
            ["--edition", "personal", "--db", @"C:\Data\OmniCard Personal", "--urls", "http://localhost:47180",
             "--Personal:Launcher=true", "--Logging:File:Enabled=true", "--Logging:Console:LogLevel:Default=Warning"],
            args);
        Assert.Contains($"--{OmniCard.Web.Services.PersonalLauncherLink.ConfigKey}=true", args);
    }

    [Fact]
    public void RestartExitCode_MatchesTheWebApp() =>
        Assert.Equal(PersonalBackupService.RestartExitCode, ServerProcess.RestartExitCode);

    [Fact]
    public void DefaultDataDirectory_MatchesTheWebApp() =>
        Assert.Equal(
            new OmniCard.Web.Data.AppEdition(OmniCard.Web.Data.Edition.Personal).LocalAppDataFolder,
            LauncherPaths.DefaultDataDirectory);

    [Fact]
    public void Settings_RoundTripAndSurviveADamagedFile()
    {
        var file = Path.Combine(_dir, "launcher.json");
        Assert.Null(LauncherSettings.Load(file).Port);

        new LauncherSettings { Port = 50123 }.Save(file);
        Assert.Equal(50123, LauncherSettings.Load(file).Port);
        Assert.Contains("\"port\"", File.ReadAllText(file));

        File.WriteAllText(file, "{ not json");
        Assert.Null(LauncherSettings.Load(file).Port);
    }

    [Fact]
    public void InstanceName_IsPerDataFolderIgnoringCaseAndTrailingSlash()
    {
        var folder = Path.Combine(_dir, "Users", "x", "OmniCard Personal");
        var a = OmniCard.Personal.Program.InstanceName(folder);
        Assert.Equal(a, OmniCard.Personal.Program.InstanceName(folder.ToLowerInvariant() + Path.DirectorySeparatorChar));
        Assert.NotEqual(a, OmniCard.Personal.Program.InstanceName(Path.Combine(_dir, "Test")));
        Assert.StartsWith("OmniCardPersonal.", a);
    }

    [Fact]
    public void ValueOf_ReadsAnArgumentsValue()
    {
        string[] args = ["--background", "--db", @"D:\x"];
        Assert.Equal(@"D:\x", OmniCard.Personal.Program.ValueOf(args, "--DB"));
        Assert.Null(OmniCard.Personal.Program.ValueOf(args, "--app-dir"));
        Assert.Null(OmniCard.Personal.Program.ValueOf(["--db"], "--db"));
    }

    [Fact]
    public void StartWithWindows_CommandQuotesThePathAndStartsInTheTray() =>
        Assert.Equal("\"C:\\Program Files\\OmniCard.Personal.exe\" --background",
            StartWithWindows.Command(@"C:\Program Files\OmniCard.Personal.exe"));
}
