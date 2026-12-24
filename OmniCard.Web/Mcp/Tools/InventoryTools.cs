using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;

namespace OmniCard.Web.Mcp.Tools;

/// <summary>Read-only MCP tools over sealed-product inventory (boxes, cases, packs — non-single
/// product), mirroring the read paths of <c>InventoryController</c>.</summary>
[McpServerToolType]
public sealed class InventoryTools(
    IInventoryService inventory,
    SiteService sites)
{
    [McpServerTool(Name = "list_inventory_products")]
    [Description("List sealed-product inventory (boxes, cases, packs, bundles) with total owned quantity. " +
        "Singles live in the collection and are excluded unless category=Single is passed. Pass 'site' to " +
        "count only one site's stock (products held only elsewhere are left out).")]
    public IReadOnlyList<ProductDto> ListInventoryProducts(
        [Description("Optional game filter: mtg, pokemon, optcg, riftbound, yugioh, finalfantasy, cyberpunk, lorcana, starwarsunlimited, unionarena, fleshandblood, gundam, sorcery, digimon, dragonballsuper.")]
        string? game = null,
        [Description("Optional category: Single, Case, Box, Pack, Deck, Bundle, Other.")]
        string? category = null,
        [Description("Optional site id or name (see list_sites).")]
        string? site = null) =>
        inventory.GetProductsWithQuantity(McpGameParsing.ParseGame(game), ParseCategory(category), Scope(site))
            .Select(x => DtoMapping.ToDto(x.Product, x.Quantity))
            .ToList();

    private IReadOnlyCollection<int>? Scope(string? site) =>
        McpSiteParsing.ResolveSite(sites, site) is int id ? [id] : null;

    [McpServerTool(Name = "list_inventory_lots")]
    [Description("List the individual inventory lots (acquisitions) for one product, with quantity, " +
        "unit cost, source, and location.")]
    public IReadOnlyList<InventoryLotDto> ListInventoryLots(
        [Description("The product id.")] int productId,
        [Description("Optional site id or name (see list_sites) — only lots in that site.")] string? site = null) =>
        inventory.GetLots(productId, Scope(site)).Select(DtoMapping.ToDto).ToList();

    [McpServerTool(Name = "inventory_valuation")]
    [Description("Total sealed-product inventory valuation: unit count, total cost, and current market value.")]
    public InventoryValuationDto InventoryValuation(
        [Description("Optional game filter: mtg, pokemon, optcg, riftbound, yugioh, finalfantasy, cyberpunk, lorcana, starwarsunlimited, unionarena, fleshandblood, gundam, sorcery, digimon, dragonballsuper.")]
        string? game = null,
        [Description("Optional category: Single, Case, Box, Pack, Deck, Bundle, Other.")]
        string? category = null,
        [Description("Optional site id or name (see list_sites) — only that site's lots.")] string? site = null) =>
        DtoMapping.ToDto(inventory.GetValuation(McpGameParsing.ParseGame(game), ParseCategory(category), Scope(site)));

    private static ProductCategory? ParseCategory(string? c) =>
        Enum.TryParse<ProductCategory>(c, ignoreCase: true, out var cat) ? cat : null;
}
