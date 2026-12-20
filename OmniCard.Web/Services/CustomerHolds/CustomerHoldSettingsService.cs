using System.Text.Json;
using System.Text.Json.Serialization;
using OmniCard.Shared.CustomerHolds;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services.CustomerHolds;

/// <summary>File-backed <see cref="ICustomerHoldSettingsService"/>, persisting to <c>customer-hold-settings.json</c> in the
/// data directory.</summary>
public sealed class CustomerHoldSettingsService : ICustomerHoldSettingsService
{
    public const string FileName = "customer-hold-settings.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath;
    private readonly object _lock = new();

    public CustomerHoldSettingsService(IDataPathService dataPathService)
    {
        _filePath = Path.Combine(dataPathService.DataDirectory, FileName);
    }

    public CustomerHoldSettings Get()
    {
        lock (_lock)
        {
            try
            {
                return File.Exists(_filePath)
                    ? JsonSerializer.Deserialize<CustomerHoldSettings>(File.ReadAllText(_filePath), JsonOptions) ?? new()
                    : new CustomerHoldSettings();
            }
            catch (JsonException)
            {
                return new CustomerHoldSettings();
            }
        }
    }

    public void Save(CustomerHoldSettings settings)
    {
        lock (_lock)
            File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
