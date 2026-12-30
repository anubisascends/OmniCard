using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using OmniCard.Data.Locations;
using OmniCard.Shared.Inventory;
using OmniCard.Web.Services;

namespace OmniCard.Web.Api.Infrastructure;

/// <summary>Opens a <see cref="LocationMoveScope"/> around every API action that isn't a read, so the location movements
/// the store records carry the signed-in user and what they were doing. Registered globally in <c>Program.cs</c>.
/// A new controller that moves stock gets a line in <see cref="SourceOf"/> (without one: "Other").</summary>
public sealed class LocationMoveFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method))
        {
            await next();
            return;
        }
        var action = context.ActionDescriptor as ControllerActionDescriptor;
        using var scope = LocationMoveScope.Begin(AppAuthGate.CurrentUserId(http), AppAuthGate.CurrentUsername(http),
            SourceOf(action?.ControllerName, action?.ActionName));
        await next();
    }

    internal static LocationMoveSource SourceOf(string? controller, string? action) => controller switch
    {
        "Collection" => LocationMoveSource.ManualMove,
        "CardScan" when action == "AuditCommit" => LocationMoveSource.Audit,
        "CardScan" or "Scan" or "ScanBatches" or "Slabs" => LocationMoveSource.ScanCommit,
        "Import" => LocationMoveSource.Import,
        "TradeSession" or "Trades" => LocationMoveSource.Trade,
        "Lists" => LocationMoveSource.ListMove,
        "Decklist" => LocationMoveSource.DeckBoxMove,
        "BinderEdit" => LocationMoveSource.BinderEdit,
        "Intake" => LocationMoveSource.Intake,
        "Inventory" or "InventoryActions" => LocationMoveSource.Inventory,
        "Purchasing" => LocationMoveSource.Receiving,
        "Listings" => LocationMoveSource.Listing,
        "StockTransfers" => LocationMoveSource.SiteTransfer,
        "PickReports" => LocationMoveSource.PickReport,
        "CustomerHolds" => LocationMoveSource.CustomerHold,
        "OrderReturns" => LocationMoveSource.Return,
        "Locations" => action switch
        {
            "MergeApply" => LocationMoveSource.LocationMerged,
            "SplitLane" => LocationMoveSource.LaneSplit,
            { } a when a.Contains("Deck", StringComparison.Ordinal) => LocationMoveSource.DeckBoxMove,
            { } a when a.Contains("Delete", StringComparison.Ordinal) => LocationMoveSource.LocationDeleted,
            _ => LocationMoveSource.ManualMove,
        },
        _ => LocationMoveSource.Other,
    };
}
