using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Games;
using OmniCard.Shared.Security;
using OmniCard.CardMatching.Search;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.Search;

namespace OmniCard.Web.Api.Controllers;

/// <summary>App metadata for the SPA shell: the list of supported games (for the game selector) and
/// the third-party software inventory (Administration ▸ Components).</summary>
[CounterSurface]
public sealed class MetaController(IEnumerable<ICardGameService> gameServices) : ApiControllerBase
{
    [HttpGet("games")]
    public ActionResult<IReadOnlyList<GameDto>> Games() =>
        gameServices.Select(g => DtoMapping.ToDto(g.Game)).ToList();

    /// <summary>The searchable-field schema for a game (its aliases, operators, value kinds and choices,
    /// value shorthands, and help text), driving the search box's placeholder, syntax help and query
    /// builder. <paramref name="context"/> names the bar (collection, listings, tagRule, laneRule,
    /// scanValidation, catalog) and leaves out the fields it can't use. With no/unknown
    /// <paramref name="game"/>, returns the game-agnostic core schema (the "All Games" view).</summary>
    [HttpGet("search-fields")]
    public ActionResult<SearchSchemaDto> SearchFields([FromQuery] string? game, [FromQuery] string? context = null)
    {
        var parsed = LocationsController.ParseGame(game);
        if (parsed is { } g && !gameServices.Any(s => s.Game == g && s is IGameFieldResolver))
            parsed = null;
        var ctx = SearchContexts.Parse(context);
        return SearchContexts.Describe(SearchContexts.SchemaFor(parsed, ctx, gameServices), parsed, ctx);
    }

    /// <summary>The languages an owned copy of each game can be tagged with (CardLanguages codes, English
    /// first) — drives the language pickers on the scan page, card editor and bulk editor. Keyed by game
    /// id. Reference data; any signed-in user may fetch it.</summary>
    [HttpGet("card-languages")]
    public ActionResult<IReadOnlyDictionary<string, IReadOnlyList<string>>> CardLanguagesByGame() =>
        Enum.GetValues<OmniCard.Shared.Cards.CardGame>()
            .ToDictionary(DtoMapping.GameId, g => CardLanguages.ForGame(g));

    /// <summary>The languages each game's catalog can hold rows in (English first) — what a catalog search
    /// can filter by (the Add card dialog's language filter). English-only catalogs list just "en".</summary>
    [HttpGet("catalog-languages")]
    public ActionResult<IReadOnlyDictionary<string, IReadOnlyList<string>>> CatalogLanguagesByGame() =>
        gameServices.ToDictionary(
            s => DtoMapping.GameId(s.Game),
            s => s is ICatalogLanguageAware aware ? aware.SearchableLanguages : (IReadOnlyList<string>)[CardLanguages.English]);

    /// <summary>The granular permission catalog grouped by feature section — drives the role/user
    /// permission checklists in Administration. Read-only reference data; any signed-in user may fetch it.</summary>
    [HttpGet("permissions")]
    public ActionResult<PermissionCatalogDto> PermissionCatalog()
    {
        var groups = Permissions.Catalog
            .Select(g => new PermissionGroupDto(g.Key, g.Label,
                g.Permissions.Select(p => new PermissionItemDto(p.Key, p.Action, p.Label)).ToList()))
            .ToList();
        return new PermissionCatalogDto(groups);
    }

    /// <summary>
    /// The software/components inventory shown in Administration ▸ Components: name, version, license,
    /// and links. Keep this in sync with <c>THIRD-PARTY-NOTICES.txt</c> and the project
    /// <c>PackageReference</c>s / <c>package.json</c> when packages are added, removed, or upgraded.
    /// </summary>
    [HttpGet("components")]
    public ActionResult<IReadOnlyList<ComponentDto>> Components()
    {
        const string mit = "https://opensource.org/license/mit";
        const string apache2 = "https://www.apache.org/licenses/LICENSE-2.0";

        var appVersion =
            Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion
            ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString()
            ?? "—";
        // Strip any build metadata suffix (e.g. "1.2.3+abc123") for display.
        var plusIndex = appVersion.IndexOf('+');
        if (plusIndex >= 0) appVersion = appVersion[..plusIndex];

        var components = new List<ComponentDto>
        {
            // ── Platform / runtime ──────────────────────────────────────────────
            new("Application", "OmniCard", appVersion, "Proprietary", "https://github.com/anubisascends/OmniCard", null),
            new("Platform", ".NET", Environment.Version.ToString(), "MIT", "https://dotnet.microsoft.com", mit),
            new("Platform", "ASP.NET Core", "10.0", "MIT", "https://learn.microsoft.com/aspnet/core", mit),
            new("Platform", "Microsoft.AspNetCore.OpenApi", "10.0.0", "MIT", "https://github.com/dotnet/aspnetcore", mit),
            new("Platform", "ModelContextProtocol.AspNetCore (MCP server)", "2.2.0", "MIT", "https://github.com/modelcontextprotocol/csharp-sdk", mit),
            new("Platform", "Microsoft.AspNetCore.Authentication.JwtBearer (MCP OAuth)", "10.0.0", "MIT", "https://github.com/dotnet/aspnetcore", mit),

            // ── Backend libraries ───────────────────────────────────────────────
            new("Backend", "Entity Framework Core (SQL Server + SQLite)", "10.0.9", "MIT", "https://github.com/dotnet/efcore", mit),
            new("Backend", "Microsoft.Data.Sqlite", "10.0.9", "MIT", "https://github.com/dotnet/efcore", mit),
            new("Backend", "SQLitePCLRaw", "2.1.13", "Apache-2.0", "https://github.com/ericsink/SQLitePCL.raw", apache2),
            new("Backend", "Microsoft.Extensions.* (Hosting, Hosting.WindowsServices, Http, Logging, Options)", "10.0.9", "MIT", "https://github.com/dotnet/runtime", mit),
            new("Backend", "Serilog", "4.3.0", "Apache-2.0", "https://serilog.net", apache2),
            new("Backend", "Serilog.Sinks.Console", "6.1.1", "Apache-2.0", "https://github.com/serilog/serilog-sinks-console", apache2),
            new("Backend", "Serilog.Sinks.File", "6.0.0", "Apache-2.0", "https://github.com/serilog/serilog-sinks-file", apache2),
            new("Backend", "Serilog.Extensions.Logging", "10.0.0", "Apache-2.0", "https://github.com/serilog/serilog-extensions-logging", apache2),
            new("Backend", "CommunityToolkit.Mvvm", "8.4.2", "MIT", "https://github.com/CommunityToolkit/dotnet", mit),
            new("Backend", "Microsoft.SqlServer.TransactSql.ScriptDom (SQL widget checks)", "180.140.0", "MIT", "https://github.com/microsoft/SqlScriptDOM", mit),
            new("Backend", "CsvHelper", "33.1.0", "MS-PL OR Apache-2.0", "https://github.com/JoshClose/CsvHelper", apache2),
            new("Backend", "AdysTech.CredentialManager", "3.1.0", "Apache-2.0", "https://github.com/mnottale/AdysTech.CredentialManager", apache2),

            // ── Imaging / OCR / documents ───────────────────────────────────────
            new("Imaging & OCR", "SkiaSharp", "4.150.1", "MIT", "https://github.com/mono/SkiaSharp", mit),
            new("Imaging & OCR", "Tesseract (.NET wrapper)", "5.2.0", "Apache-2.0", "https://github.com/charlesw/tesseract", apache2),
            new("Imaging & OCR", "Tesseract OCR engine (tesseract, leptonica)", "5.x", "Apache-2.0", "https://github.com/tesseract-ocr/tesseract", apache2),
            new("Imaging & OCR", "Svg.Skia", "5.2.2", "MIT", "https://github.com/wieslawsoltes/Svg.Skia", mit),
            new("Imaging & OCR", "BitMiracle.LibTiff.NET", "2.4.660", "BSD-3-Clause", "https://bitmiracle.com/libtiff/", "https://github.com/BitMiracle/libtiff.net/blob/master/license.txt"),
            new("Documents", "QuestPDF", "2026.7.0", "MIT (Community) / dual-licensed", "https://www.questpdf.com", "https://www.questpdf.com/license/"),

            // ── Frontend (SPA) ──────────────────────────────────────────────────
            new("Frontend", "React", "18.3.1", "MIT", "https://react.dev", mit),
            new("Frontend", "React DOM", "18.3.1", "MIT", "https://react.dev", mit),
            new("Frontend", "React Router", "6.27.0", "MIT", "https://reactrouter.com", mit),
            new("Frontend", "MUI (Material UI)", "6.1.6", "MIT", "https://mui.com", mit),
            new("Frontend", "MUI X Data Grid", "7.22.2", "MIT", "https://mui.com/x/react-data-grid", mit),
            new("Frontend", "MUI X Charts (dashboard charts)", "7.29.1", "MIT", "https://mui.com/x/react-charts", mit),
            new("Frontend", "React-Grid-Layout (dashboard grid)", "1.5.4", "MIT", "https://github.com/react-grid-layout/react-grid-layout", mit),
            new("Frontend", "react-resizable", "3.2.0", "MIT", "https://github.com/react-grid-layout/react-resizable", mit),
            new("Frontend", "Emotion", "11.x", "MIT", "https://emotion.sh", mit),
            new("Frontend", "TanStack Query", "5.59.16", "MIT", "https://tanstack.com/query", mit),
            new("Frontend", "ZXing (@zxing/library)", "0.23.0", "Apache-2.0", "https://github.com/zxing-js/library", apache2),
            new("Frontend", "ZXing browser (@zxing/browser)", "0.2.1", "MIT", "https://github.com/zxing-js/browser", mit),
            new("Frontend", "pdfme (label designer & PDF generator)", "6.2.6", "MIT", "https://pdfme.com", mit),
            new("Frontend", "bwip-js (label barcodes & QR codes)", "4.11.4", "MIT", "https://github.com/metafloor/bwip-js", mit),
            new("Frontend", "Ant Design (used by the pdfme designer)", "6.6.7", "MIT", "https://ant.design", mit),
            new("Frontend", "TypeScript", "5.6.3", "Apache-2.0", "https://www.typescriptlang.org", apache2),
            new("Frontend", "Vite", "5.4.10", "MIT", "https://vitejs.dev", mit),

            // ── OmniCard Personal (the single-user download) ────────────────────
            new("OmniCard Personal", "Velopack (installer & updates)", "1.2.161", "MIT", "https://velopack.io", mit),

            // ── Build tooling ───────────────────────────────────────────────────
            new("Build tooling", "MinVer", "7.0.0", "MIT", "https://github.com/adamralph/minver", mit),

            // ── Card data & imagery providers ───────────────────────────────────
            new("Data providers", "Scryfall (Magic: The Gathering data & images)", "API", "See provider terms", "https://scryfall.com", "https://scryfall.com/docs/api"),
            new("Data providers", "TCGCSV (Pokémon, Yu-Gi-Oh!, Final Fantasy TCG, Cyberpunk TCG, Disney Lorcana, Star Wars: Unlimited, Union Arena, Flesh and Blood, Gundam Card Game, Sorcery: Contested Realm, Digimon Card Game, Dragon Ball Super CCG data)", "API", "See provider terms", "https://tcgcsv.com", "https://tcgcsv.com"),
            new("Data providers", "PSA Public API (graded card certificates)", "API", "See provider terms", "https://www.psacard.com", "https://www.psacard.com/publicapi"),
        };

        return components;
    }
}
