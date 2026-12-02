using System.Text.Json;
using System.Text.Json.Serialization;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Settings;

namespace OmniCard.Collection.Settings;

/// <summary>
/// File-backed <see cref="ISetCodeOverrideService"/>, persisting to <c>set-code-overrides.json</c> in
/// the data directory: a flat list of overrides. A missing or unreadable file means none.
/// </summary>
public sealed class SetCodeOverrideService : ISetCodeOverrideService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath;
    private readonly object _lock = new();

    public SetCodeOverrideService(IDataPathService dataPathService)
    {
        _filePath = Path.Combine(dataPathService.DataDirectory, "set-code-overrides.json");
    }

    public IReadOnlyList<SetCodeOverride> Get(CardGame game)
    {
        lock (_lock)
            return Load().Where(o => o.Game == game).OrderBy(o => o.SetName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void Save(SetCodeOverride setCodeOverride)
    {
        ArgumentNullException.ThrowIfNull(setCodeOverride);
        lock (_lock)
        {
            var all = Load();
            all.RemoveAll(o => o.Game == setCodeOverride.Game && o.GroupId == setCodeOverride.GroupId);
            all.Add(setCodeOverride);
            Write(all);
        }
    }

    public bool Remove(CardGame game, int groupId)
    {
        lock (_lock)
        {
            var all = Load();
            if (all.RemoveAll(o => o.Game == game && o.GroupId == groupId) == 0) return false;
            Write(all);
            return true;
        }
    }

    private List<SetCodeOverride> Load()
    {
        if (!File.Exists(_filePath)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<SetCodeOverride>>(File.ReadAllText(_filePath), JsonOptions)?
                .Where(o => o.GroupId > 0 && !string.IsNullOrWhiteSpace(o.SetCode))
                .ToList() ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return [];
        }
    }

    private void Write(List<SetCodeOverride> all) =>
        File.WriteAllText(_filePath, JsonSerializer.Serialize(
            all.OrderBy(o => o.Game).ThenBy(o => o.GroupId).ToList(), JsonOptions));
}
