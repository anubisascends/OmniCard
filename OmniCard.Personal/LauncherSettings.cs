using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OmniCard.Personal;

/// <summary>Where things are: the data folder (the web app's, <c>%LOCALAPPDATA%\OmniCard Personal</c>
/// unless <c>--db</c> says otherwise) and the folder holding the launcher and OmniCard.Web.exe.</summary>
internal sealed record LauncherPaths(string DataDirectory, string AppDirectory)
{
    /// <summary>Must match <c>AppEdition.LocalAppDataFolder</c> for Personal in OmniCard.Web.</summary>
    public static string DefaultDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniCard Personal");

    public string ServerExe => Path.Combine(AppDirectory, "OmniCard.Web.exe");
    public string LogsDirectory => Path.Combine(DataDirectory, "logs");
    /// <summary>The server's console output (start-up failures land here before its own log starts).</summary>
    public string ConsoleLog => Path.Combine(LogsDirectory, "server-console.log");
    public string SettingsFile => Path.Combine(DataDirectory, "launcher.json");
}

/// <summary>What the launcher remembers between runs (<c>launcher.json</c> in the data folder).</summary>
internal sealed class LauncherSettings
{
    /// <summary>The port OmniCard last ran on. Kept so the browser's address (and with it anything the
    /// browser stores for the site: the scan list, an installed app) stays the same between runs.</summary>
    public int? Port { get; set; }

    public static LauncherSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize(File.ReadAllText(path), LauncherJson.Default.LauncherSettings) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged file only costs the remembered port.
        }
        return new();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, LauncherJson.Default.LauncherSettings));
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LauncherSettings))]
internal sealed partial class LauncherJson : JsonSerializerContext;

/// <summary>Picks the port OmniCard listens on (<c>http://localhost:port</c>, IPv4 and IPv6 loopback).</summary>
internal static class PortChooser
{
    /// <summary>The first-run port: high, unregistered, and the same on every install.</summary>
    public const int DefaultPort = 47180;

    /// <summary>The remembered port if it's free, else <see cref="DefaultPort"/>, else any free port.</summary>
    public static int Choose(int? remembered, Func<int, bool> isFree, Func<int> anyFreePort)
    {
        if (remembered is >= 1024 and <= 65535 && isFree(remembered.Value))
            return remembered.Value;
        if (remembered != DefaultPort && isFree(DefaultPort))
            return DefaultPort;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var port = anyFreePort();
            if (isFree(port))
                return port;
        }
        throw new InvalidOperationException("No free port on this computer.");
    }

    /// <summary>Whether both loopback addresses can take <paramref name="port"/> (Kestrel's
    /// <c>localhost</c> binds both, and fails if either is taken).</summary>
    public static bool IsFree(int port) =>
        CanBind(IPAddress.Loopback, port) && (!Socket.OSSupportsIPv6 || CanBind(IPAddress.IPv6Loopback, port));

    public static int AnyFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static bool CanBind(IPAddress address, int port)
    {
        try
        {
            var listener = new TcpListener(address, port) { ExclusiveAddressUse = true };
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressFamilyNotSupported)
        {
            return true; // No IPv6 loopback here: Kestrel won't use it either.
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
