namespace OmniCard.Web.Data;

/// <summary>Which OmniCard this process is: the multi-user server (SQL Server) or the single-user
/// desktop app (SQLite files in the data directory). Plan: docs/superpowers/plans/2026-12-09-personal-edition.md.</summary>
public enum Edition
{
    /// <summary>OmniCard Server: SQL Server, users, sites, IIS / Windows service.</summary>
    Server,

    /// <summary>OmniCard Personal: one user on one PC, SQLite.</summary>
    Personal,
}

/// <summary>The running edition, from the <c>Edition</c> setting (<c>--edition personal</c>). Server
/// when unset.</summary>
public sealed record AppEdition(Edition Edition)
{
    public const string ConfigKey = "Edition";

    public bool IsPersonal => Edition == Edition.Personal;

    /// <summary>Permissions of store features OmniCard Personal doesn't offer: the customer kiosk, buying over
    /// the counter (Intake) with its store credit, selling at the counter, purchasing (purchase orders, low stock,
    /// suppliers), customer buy lists and holds, write-offs and shrinkage, events, accounting exports and the sales tax report, and SQL dashboard widgets (T-SQL only). Users,
    /// roles and sites admin are admin-only endpoints instead, closed by <c>[ServerEditionOnly]</c>; so is an endpoint of a
    /// store feature that also takes a permission Personal does offer (<c>EditionGatingTests</c>).</summary>
    public static readonly IReadOnlySet<string> ServerOnlyPermissions = new HashSet<string>(StringComparer.Ordinal)
    {
        OmniCard.Shared.Security.Permissions.DashboardSql,
        OmniCard.Shared.Security.Permissions.SalesKioskView,
        OmniCard.Shared.Security.Permissions.SalesKioskFulfill,
        OmniCard.Shared.Security.Permissions.IntakeQuote,
        OmniCard.Shared.Security.Permissions.IntakeBuy,
        OmniCard.Shared.Security.Permissions.IntakeHistory,
        OmniCard.Shared.Security.Permissions.SalesCustomersCredit,
        OmniCard.Shared.Security.Permissions.SalesCounterSell,
        OmniCard.Shared.Security.Permissions.SalesCounterDiscount,
        OmniCard.Shared.Security.Permissions.SalesCounterPrice,
        OmniCard.Shared.Security.Permissions.SalesCounterRefund,
        OmniCard.Shared.Security.Permissions.SalesCounterShift,
        OmniCard.Shared.Security.Permissions.SalesCounterLargeDiscount,
        OmniCard.Shared.Security.Permissions.AuditRead,
        OmniCard.Shared.Security.Permissions.SalesPreOrdersView,
        OmniCard.Shared.Security.Permissions.SalesPreOrdersManage,
        OmniCard.Shared.Security.Permissions.PurchasingView,
        OmniCard.Shared.Security.Permissions.PurchasingManage,
        OmniCard.Shared.Security.Permissions.PurchasingReceive,
        OmniCard.Shared.Security.Permissions.SalesHoldsView,
        OmniCard.Shared.Security.Permissions.SalesHoldsManage,
        OmniCard.Shared.Security.Permissions.InventoryWriteOff,
        OmniCard.Shared.Security.Permissions.EventsView,
        OmniCard.Shared.Security.Permissions.EventsCheckIn,
        OmniCard.Shared.Security.Permissions.EventsManage,
        OmniCard.Shared.Security.Permissions.ReportsFinancials,
        OmniCard.Shared.Security.Permissions.TransfersView,
        OmniCard.Shared.Security.Permissions.TransfersManage,
        OmniCard.Shared.Security.Permissions.TransfersReceive,
        OmniCard.Shared.Security.Permissions.TransfersCancel,
        OmniCard.Shared.Security.Permissions.SalesListingsOffers,
    };

    /// <summary>Whether this edition offers the feature behind <paramref name="permission"/>.</summary>
    public bool Offers(string permission) => !IsPersonal || !ServerOnlyPermissions.Contains(permission);

    /// <summary>Reads the edition from configuration; an unknown value is an error rather than a silent
    /// fall-back to Server, which would point a Personal install at SQL Server.</summary>
    public static AppEdition From(IConfiguration configuration)
    {
        var value = configuration[ConfigKey];
        if (string.IsNullOrWhiteSpace(value))
            return new AppEdition(Edition.Server);
        if (Enum.TryParse<Edition>(value.Trim(), ignoreCase: true, out var edition) && Enum.IsDefined(edition))
            return new AppEdition(edition);
        throw new InvalidOperationException(
            $"Unknown {ConfigKey} '{value}'. Use '{Edition.Server}' or '{Edition.Personal}'.");
    }

    /// <summary>Folder under the user's local app data that holds the edition's settings and, for
    /// Personal, its data. Personal never shares Server's folder, so a PC that runs both keeps them apart.</summary>
    public string LocalAppDataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        IsPersonal ? "OmniCard Personal" : "OmniCard");
}
