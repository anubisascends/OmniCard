using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Velopack;

namespace OmniCard.Personal;

/// <summary>
/// <c>OmniCard.Personal.exe [--background] [--db &lt;data folder&gt;] [--app-dir &lt;folder with OmniCard.Web.exe&gt;]</c>
/// <list type="bullet">
/// <item>One launcher per data folder: starting it again just opens OmniCard in the browser.</item>
/// <item><c>--background</c> (Start with Windows) starts in the tray without opening the browser.</item>
/// <item><c>--db</c> / <c>--app-dir</c> are for development and testing; an install needs neither.</item>
/// </list>
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Program
{
    public const string BackgroundArgument = "--background";

    [STAThread]
    private static int Main(string[] args)
    {
        // Velopack's install/update/uninstall hooks run here and exit; a normal start returns at once.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                try
                {
                    if (Environment.ProcessPath is { } exe)
                        StartWithWindows.Set(false, exe);
                }
                catch (Exception)
                {
                    // Uninstalling must not fail over a registry value.
                }
            })
            .Run();

        var paths = new LauncherPaths(
            Path.GetFullPath(ValueOf(args, "--db") ?? LauncherPaths.DefaultDataDirectory),
            Path.GetFullPath(ValueOf(args, "--app-dir") ?? AppContext.BaseDirectory));
        var background = args.Contains(BackgroundArgument, StringComparer.OrdinalIgnoreCase);

        var name = InstanceName(paths.DataDirectory);
        using var instance = new Mutex(initiallyOwned: true, $@"Local\{name}", out var first);
        using var openRequest = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Open");
        if (!first)
        {
            if (!background)
                openRequest.Set();
            return 0;
        }

        using var app = new LauncherApp(paths, openBrowserWhenReady: !background);
        var listener = new Thread(() =>
        {
            while (openRequest.WaitOne())
                app.RequestOpen();
        })
        {
            IsBackground = true,
            Name = "Open requests",
        };
        listener.Start();
        return app.Run();
    }

    /// <summary>Per data folder, so a test copy on another folder doesn't hand over to the real one.</summary>
    internal static string InstanceName(string dataDirectory)
    {
        var key = Path.TrimEndingDirectorySeparator(dataDirectory).ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16];
        return $"OmniCardPersonal.{hash}";
    }

    internal static string? ValueOf(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }
}
