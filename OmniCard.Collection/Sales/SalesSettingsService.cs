using System.Text.Json;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;

namespace OmniCard.Collection.Sales;

public class SalesSettingsService : ISalesSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly IDataPathService _dataPath;
    private readonly string _filePath;

    public SalesSettingsService(IDataPathService dataPathService)
    {
        _dataPath = dataPathService;
        _filePath = Path.Combine(dataPathService.DataDirectory, "sales-settings.json");
    }

    public int? ForSaleLocationId => Load().ForSaleLocationId;

    public void SetForSaleLocationId(int? id)
    {
        var settings = Load();
        settings.ForSaleLocationId = id;
        Save(settings);
    }

    public IReadOnlyDictionary<int, int> SiteForSaleLocationIds => Load().SiteForSaleLocationIds;

    public void SetSiteForSaleLocation(int siteId, int? locationId)
    {
        var settings = Load();
        if (locationId is int id)
            settings.SiteForSaleLocationIds[siteId] = id;
        else
            settings.SiteForSaleLocationIds.Remove(siteId);
        Save(settings);
    }

    public bool RepointForSaleLocation(int fromId, int toId)
    {
        var settings = Load();
        var changed = false;
        if (settings.ForSaleLocationId == fromId)
        {
            settings.ForSaleLocationId = toId;
            changed = true;
        }
        foreach (var site in settings.SiteForSaleLocationIds.Where(kv => kv.Value == fromId).Select(kv => kv.Key).ToList())
        {
            settings.SiteForSaleLocationIds[site] = toId;
            changed = true;
        }
        if (changed) Save(settings);
        return changed;
    }

    public void MoveSiteForSaleLocation(int fromSiteId, int toSiteId)
    {
        var settings = Load();
        if (!settings.SiteForSaleLocationIds.Remove(fromSiteId, out var locationId)) return;
        settings.SiteForSaleLocationIds.TryAdd(toSiteId, locationId);
        Save(settings);
    }

    public bool MovePickedToForSaleLocation => Load().MovePickedToForSaleLocation;

    public void SetMovePickedToForSaleLocation(bool move)
    {
        var settings = Load();
        settings.MovePickedToForSaleLocation = move;
        Save(settings);
    }

    public bool OrderSearchAllGames => Load().OrderSearchAllGames;

    public void SetOrderSearchAllGames(bool allGames)
    {
        var settings = Load();
        settings.OrderSearchAllGames = allGames;
        Save(settings);
    }

    public CompanyProfile GetCompany() => Load().Company;

    public void SaveCompany(CompanyProfile company)
    {
        var settings = Load();
        settings.Company = company;
        Save(settings);
    }

    public ReceiptSettings GetReceipt() => Load().Receipt;

    public void SaveReceipt(ReceiptSettings receipt)
    {
        var settings = Load();
        settings.Receipt = receipt;
        Save(settings);
    }

    public string SetLogo(string sourcePath)
    {
        var ext = Path.GetExtension(sourcePath);
        var destName = "company-logo" + ext;
        var dest = Path.Combine(_dataPath.DataDirectory, destName);
        File.Copy(sourcePath, dest, overwrite: true);
        return destName;
    }

    public double? OrdersEditorWidth => Load().OrdersEditorWidth;

    public void SetOrdersEditorWidth(double width)
    {
        var settings = Load();
        settings.OrdersEditorWidth = width;
        Save(settings);
    }

    public bool OrdersEditorCollapsed => Load().OrdersEditorCollapsed;

    public void SetOrdersEditorCollapsed(bool collapsed)
    {
        var settings = Load();
        settings.OrdersEditorCollapsed = collapsed;
        Save(settings);
    }

    public IReadOnlyList<WorkflowLane> GetWorkflowLanes()
    {
        var lanes = Load().WorkflowLanes;
        return lanes is { Count: > 0 } ? lanes : WorkflowLane.Defaults();
    }

    public void SaveWorkflowLanes(IEnumerable<WorkflowLane> lanes)
    {
        var settings = Load();
        settings.WorkflowLanes = [.. lanes];
        Save(settings);
    }

    private SalesSettings Load()
    {
        SalesSettings settings;
        if (!File.Exists(_filePath))
            settings = new SalesSettings();
        else
        {
            try
            {
                settings = JsonSerializer.Deserialize<SalesSettings>(File.ReadAllText(_filePath), JsonOptions)
                           ?? new SalesSettings();
            }
            catch (JsonException)
            {
                settings = new SalesSettings();
            }
        }

        // Guard against old files (or explicit nulls) lacking the phase-3 sections.
        settings.Company ??= new CompanyProfile();
        settings.Receipt ??= new ReceiptSettings();
        settings.SiteForSaleLocationIds ??= [];
        return settings;
    }

    private void Save(SalesSettings settings)
        => File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, JsonOptions));
}
