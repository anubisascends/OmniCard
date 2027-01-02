using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Data;

namespace OmniCard.Tests.Web.Personal;

/// <summary>The edition gate (CLAUDE.md): the API of a store-only feature is closed in OmniCard Personal, also where an
/// endpoint takes a permission Personal does offer.</summary>
public class EditionGatingTests
{
    /// <summary>Endpoints shared by both editions that take a store-only permission as an alternative to one Personal
    /// offers. Add one here only when Personal really needs it; otherwise mark it <c>[ServerEditionOnly]</c>.</summary>
    private static readonly HashSet<string> SharedEndpoints =
    [
        // Scanning, sets and customers: Intake and the counter use them too.
        "CardScanController.BuyList",
        "CardScanController.FoilTypesFor",
        "CardScanController.LaneSuggestions",
        "CardScanController.Match",
        "CardScanController.Prices",
        "CardScanController.Search",
        "CardScanController.TagRules",
        "CustomersController.Create",
        "CustomersController.Get",
        "CustomersController.GetOne",
        "ScanValidationController.List",
        "ScanValidationController.Validate",
        "SetsController.Get",
    ];

    public static TheoryData<string> StoreOnlyPermissions =>
    [
        Permissions.PurchasingView, Permissions.PurchasingManage, Permissions.PurchasingReceive,
        Permissions.SalesHoldsView, Permissions.SalesHoldsManage, Permissions.InventoryWriteOff,
        Permissions.EventsView, Permissions.EventsCheckIn, Permissions.EventsManage,
        Permissions.TransfersView, Permissions.TransfersManage, Permissions.TransfersReceive, Permissions.TransfersCancel,
        Permissions.ReportsFinancials, Permissions.SalesListingsOffers,
    ];

    [Theory]
    [MemberData(nameof(StoreOnlyPermissions))]
    public void StorePermissions_AreDroppedInPersonal_AndKeptOnServer(string permission)
    {
        Assert.False(new AppEdition(Edition.Personal).Offers(permission));
        Assert.True(new AppEdition(Edition.Server).Offers(permission));
    }

    [Theory]
    [InlineData(Permissions.CollectionView)]
    [InlineData(Permissions.InventoryView)]
    [InlineData(Permissions.InventoryOpen)]
    [InlineData(Permissions.TradesView)]
    [InlineData(Permissions.SalesOrdersView)]
    [InlineData(Permissions.SalesListingsView)]
    [InlineData(Permissions.SalesCustomersView)]
    [InlineData(Permissions.ReportsRead)]
    [InlineData(Permissions.EbayView)]
    public void Personal_KeepsCollectingAndSelling(string permission) =>
        Assert.True(new AppEdition(Edition.Personal).Offers(permission));

    [Theory]
    [InlineData(typeof(PurchasingController))]
    [InlineData(typeof(CustomerHoldsController))]
    [InlineData(typeof(EventsController))]
    [InlineData(typeof(GoogleCalendarController))]
    [InlineData(typeof(StockTransfersController))]
    [InlineData(typeof(AccountingController))]
    [InlineData(typeof(CardNexusController))]
    [InlineData(typeof(CardNexusOrdersController))]
    [InlineData(typeof(CardNexusListingsController))]
    [InlineData(typeof(CardNexusWebhooksController))]
    [InlineData(typeof(CardNexusFinanceController))]
    [InlineData(typeof(CardNexusOffersController))]
    public void StoreControllers_AreServerEditionOnly(Type controller) =>
        Assert.NotNull(controller.GetCustomAttribute<ServerEditionOnlyAttribute>());

    [Fact]
    public void AnEndpointTakingAStorePermission_IsClosedInPersonal_OrListedAsShared()
    {
        var personal = new AppEdition(Edition.Personal);
        var open = typeof(PurchasingController).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
                .Select(m => (Controller: t, Action: m)))
            .Where(x => !Has<ServerEditionOnlyAttribute>(x.Controller, x.Action))
            .Where(x =>
            {
                var perms = Permission(x.Controller).Concat(Permission(x.Action)).ToList();
                // All store-only: RequirePermission itself answers 404.
                return perms.Any(p => !personal.Offers(p)) && perms.Any(personal.Offers);
            })
            .Select(x => $"{x.Controller.Name}.{x.Action.Name}")
            .Distinct().Order(StringComparer.Ordinal).ToList();

        Assert.Equal(SharedEndpoints.Order(StringComparer.Ordinal), open);
    }

    private static bool Has<T>(Type controller, MethodInfo action) where T : Attribute =>
        controller.GetCustomAttribute<T>() is not null || action.GetCustomAttribute<T>() is not null;

    private static IEnumerable<string> Permission(MemberInfo member) =>
        member.GetCustomAttribute<RequirePermissionAttribute>()?.AnyOf ?? [];
}
