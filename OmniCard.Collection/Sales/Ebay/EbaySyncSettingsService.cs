using System.Security.Cryptography;
using System.Text.Json;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Settings;

namespace OmniCard.Collection.Sales.Ebay;

/// <summary>The eBay sync's settings (<c>ebay-sync-settings.json</c>) and run state (<c>ebay-sync-state.json</c>) in the
/// data directory. A missing verification token is made (and saved) on first read.</summary>
public sealed class EbaySyncSettingsService : IEbaySyncSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;
    private readonly string _statePath;
    private readonly Lock _lock = new();

    public EbaySyncSettingsService(IDataPathService dataPathService)
    {
        _settingsPath = Path.Combine(dataPathService.DataDirectory, "ebay-sync-settings.json");
        _statePath = Path.Combine(dataPathService.DataDirectory, "ebay-sync-state.json");
    }

    public EbaySyncSettings Get()
    {
        lock (_lock)
        {
            var settings = Read<EbaySyncSettings>(_settingsPath) ?? new EbaySyncSettings();
            if (!IsValidToken(settings.VerificationToken))
            {
                settings.VerificationToken = NewToken();
                Write(_settingsPath, settings);
            }
            return settings;
        }
    }

    public void Save(EbaySyncSettings settings)
    {
        lock (_lock)
        {
            if (!IsValidToken(settings.VerificationToken))
                settings.VerificationToken = NewToken();
            Write(_settingsPath, settings);
        }
    }

    public EbaySyncState GetState()
    {
        lock (_lock)
            return Read<EbaySyncState>(_statePath) ?? new EbaySyncState();
    }

    public void UpdateState(Action<EbaySyncState> change)
    {
        lock (_lock)
        {
            var state = Read<EbaySyncState>(_statePath) ?? new EbaySyncState();
            change(state);
            Write(_statePath, state);
        }
    }

    /// <summary>eBay's rule for a verification token: 32–80 characters of letters, digits, <c>_</c> and <c>-</c>.</summary>
    public static bool IsValidToken(string? token) =>
        token is { Length: >= 32 and <= 80 } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    /// <summary>A fresh random verification token (48 characters).</summary>
    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(36)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static T? Read<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Write<T>(string path, T value)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, JsonOptions));
        File.Move(temp, path, overwrite: true);
    }
}
