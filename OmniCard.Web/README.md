# OmniCard Web

OmniCard is a React/TypeScript single-page app (Vite + MUI) served by the ASP.NET Core backend in
this project. It is LAN-accessible and IIS-hostable, and a full **read/write** app: browse and edit
the collection, manage locations and binders, scan cards with a phone camera (matching runs
server-side), track store inventory (sealed product and general retail such as sleeves, board games and snacks, received by scanning barcodes), run the sales/orders workflow, and list on eBay. This is the
whole app — the original WPF desktop app has been retired.

## Which download do I want?

Each [GitHub release](https://github.com/anubisascends/OmniCard/releases) carries two editions of the
same app:

| Download | For | Needs |
| --- | --- | --- |
| `OmniCard-Personal-v{VERSION}-win-x64-Setup.exe` | One person on one Windows PC. Installs per user (no admin rights), keeps the collection in files on that PC, updates itself. | Windows 10/11 x64. Nothing else. |
| `OmniCard-Personal-v{VERSION}-win-x64-portable.zip` | The same, without installing: unzip and run `OmniCard.Personal.exe`. | Windows 10/11 x64. |
| `OmniCard-Web-v{VERSION}-win-x64.zip` | **OmniCard Server**: a shop or group, several users, phones on the network, sites, kiosk, intake. | SQL Server 2019+, the ASP.NET Core 10 runtime, IIS or a Windows service (see below). |

Personal leaves out users/roles, sites, SQL dashboard widgets and the store tools (register and counter, kiosk,
intake/store credit, pre-orders, events, purchasing, customer buy lists, transfers between sites, shrinkage and
write-offs), and only
answers on the PC it runs on. See [OmniCard Personal](#omnicard-personal-single-user-no-sql-server). A Personal
collection moves to a new OmniCard Server with a transfer file: see [Upgrading from OmniCard Personal](#upgrading-from-omnicard-personal).

## Architecture

- **SPA** — `ClientApp/` (React + TS + Vite + MUI). Built to `wwwroot/app/` and served at **`/app`**
  with a client-side-routing fallback. The API lives under `/api/*`.
- **Unified store on SQL Server** — collection, inventory, sales (`OmniCardDbContext`) live in SQL
  Server for true multi-user concurrency (shadow `rowversion` tokens on the edited entities). EF
  migrations under `Migrations/` are applied automatically at startup.
- **Per-game catalogs on SQL Server** — one database per game (`OmniCard_Scryfall`, `OmniCard_Optcg`,
  `OmniCard_Riftbound`, `OmniCard_Pokemon`, `OmniCard_Yugioh`, `OmniCard_FinalFantasy`, `OmniCard_Cyberpunk`, `OmniCard_Lorcana`, `OmniCard_StarWarsUnlimited`, `OmniCard_UnionArena`, `OmniCard_FleshAndBlood`, `OmniCard_Gundam`, `OmniCard_Sorcery`, `OmniCard_Digimon`, `OmniCard_DragonBallSuper`), plus
  `OmniCard_Sealed`, every game's TCGplayer sealed products for the Inventory page's catalog links. They're
  disposable reference caches (refresh wipes + reloads), so they use `EnsureCreated` at startup, not
  migrations. Refreshed in-place via the catalog "refresh" operations (Settings → Catalog data).
- **Per-user accounts + granular permissions** — two-step sign-in (username **or email**, then
  password; passwords and setup keys stored as salted PBKDF2 hashes). A built-in `Admin` account
  (default password `admin`) is seeded on first run — change it after signing in. Admins never set
  other users' passwords: creating an account or **Require password reset** issues a one-time
  alphanumeric **setup key** the admin hands over; the user enters it at sign-in to choose a password
  (the old password stops working immediately; 5 wrong keys void it). No email is sent. "Remember me" issues a persistent, encrypted auth cookie.
  Every user edits their own email + password on the **Account** page (`/account`, account menu ▸
  **My account**; `/api/account`). Manage accounts under **Administration → Users** and permission bundles under
  **Administration → Roles** (both admin-only). Each app section has granular permissions
  (view/create/edit/delete plus a few special actions); access is granted via a **role** plus
  optional per-user **grant/deny overrides**. Admin accounts (and the built-in `Admin`) hold every
  permission. New non-admin users default to the seeded **Viewer** role (view-only). The API
  enforces each permission per request (`RequirePermission` filter → `PermissionService`), so an
  admin's change takes effect on the affected user's **next request — no re-login**. The permission
  catalog is defined in `OmniCard.Shared/Security/Permissions.cs` (exposed at `GET /api/meta/permissions`).
- **Sites** — a site is a **major physical location** (a home, a shop, a storage unit) that holds many
  storage locations; locations live inside a site (`Site ▸ Location ▸ Card`). Sites let several people
  share one collection while each sees only the places they're allowed to (see [Sites](#sites)).
- **Location types + movements** — name your own location types and choose the departments each one takes
  (**Administration → Location types**, admin-only); every move between locations is recorded with who, when,
  from, to and what (**Location movements**, admin-only; OmniCard Server can correct one and stock follows).
- **Server-side scanning** — image upload → perceptual hash + OCR matching via the per-game
  `ICardGameService` pipeline; no TWAIN, no desktop agent. Modern MTG frames are identified by the
  printed set code + collector number; pre-2015 ("old") frames, which print neither, are identified by
  title OCR and their printing picked from border colour, the copyright line/year, any printed collector
  number and flavor text (`OmniCard.CardMatching/OldFrame`), since same-art reprints hash identically.
  Cyberpunk TCG cards are read from the lower-left corner (`OmniCard.Imaging/CyberpunkCodeReader`): the
  vertical product code (`MS01 - WNC [A]`, set code `WNC`) and the diagonal number in the yellow box (`120`;
  Beta prints `β120`, stored as `B120`). The set code is matched to the initials of TCGplayer's set name.
  Disney Lorcana cards are read from the bottom-left line under the artist (`OmniCard.Imaging/LorcanaCodeReader`):
  `54/204 • EN • 1` is the number (stored as TCGplayer has it, `54/204`), the printed language and the set
  number, which is TCGplayer's set abbreviation and so the catalog set code; it picks the set, since every
  204-card set repeats the numbers.
  Star Wars: Unlimited cards are read from the bottom-right line (`OmniCard.Imaging/StarWarsUnlimitedCodeReader`):
  `TWI • EN [rarity] 080/257` is the set code (TCGplayer's abbreviation), the language and the number over
  the set size. The line's runs (set + language, rarity icon, number) are found on the scan and read
  separately; every number the passes read is looked up and the image picks, since TCGplayer stores some
  numbers padded (`033/262`) and others not, and a pass can drop a digit. The line is tried upright, then
  turned (landscape leader fronts and bases fed sideways, upside-down feeds). A leader's unit side prints
  no line: it matches by the hash of TCGplayer's second product image (`TcgCsvCard.BackImageHash`).
  Union Arena has no OCR yet: cards are matched by image alone. The catalog stores the card number without
  the printed product prefix (`UE01BT/BLC-1-001` → `BLC-1-001`, `UnionArenaService.CardNumber`), so star
  parallels and release-event reprints (`UEPR/BLC-1-001`) share it; the full printed code stays in the
  card's attributes.
  Flesh and Blood reads the bottom line's number (`CRU038`, from 2025 `EN | PEN210`; `FleshAndBloodCodeReader`):
  the line is found in the bottom band, read in a few passes, and the number's last three glyphs are read again
  as digits only (the letter pass turns this font's 8 and 9 into S or 0). `FleshAndBloodService` snaps prefix
  look-alikes (`1AR` → `IAR`) and, when the read's art is far from the scan, takes a digit look-alike whose art is
  close. When nothing is read the image decides, moved to the pitch of the scan's colour strip
  (`FleshAndBloodService.WithPitch`). Tuned on 1,133 fi-8170 scans (all matched; image alone got 539); local
  end-to-end test `FleshAndBloodEndToEndTests` (`OMNICARD_FAB_E2E_SCANS` + `OMNICARD_FAB_E2E_CATALOG`).
  Its set codes come from the printed numbers:
  TCGplayer leaves many groups without an abbreviation (The Hunted, High Seas, the Blitz decks), so a set
  whose numbers are at least 80% one prefix takes it (`FleshAndBloodService.SetCodeFromNumbers`, the
  `AutomaticSetCode` hook); mixed products such as the Silver Age chapters keep TCGplayer's code, or the
  group id when it has none (fix those under Settings ▸ Catalog data ▸ Set codes). The pitch colour is added
  to the attributes as `Pitch Color`. Prices: Normal, then Rainbow Foil as the foil price, Cold Foil only
  when a printing has no rainbow foil; the 1st/Unlimited edition prices of the early sets fold in, Unlimited
  first.
  Gundam Card Game is image-only as well (its printed number, e.g. `GD01-070`, is next to read once there are
  sample scans). Its set codes are TCGplayer's abbreviations, which match the cards (`GD01`, `ST02`, promos
  `GCG-PR`); parallels (C+, R+, LR+ …) and promo versions are their own products sharing the card number, so
  the deck type counts copies by number. Traits arrive as `(Zeon) (Newtype)` and are stored as `Zeon;Newtype`
  (`GundamService.NormalizeTraits`) so `trait:zeon` doesn't find Neo Zeon. Prices: Normal and Holofoil.
  Sorcery: Contested Realm (TCGCSV category 77) prints no set code or collector number, so it is matched by
  **reading the card name** (`SorceryNameReader`: the title bar of portrait cards, the bottom bar of Sites,
  both ways up): the name picks the card and the image picks its printing (`SorceryService.MatchByName`).
  Whole-card pHash alone is weak for Sorcery — every card shares the same frame, so on fi-8170 scans the
  right art lands a median 10-12 bits away and another card's often as close — so the image overrules the
  read only when another card's art is all but identical to the scan. 220 Arthurian Legends scans: 220
  right. Alpha and Beta print the same art (only a tiny α/β in the credit differs), as do precon reprints,
  so such a scan is flagged for review (confidence 40) with the other printings offered on the Scan page;
  the cheaper printing is the default pick. Catalog rows have no number; a foil is its own
  TCGplayer product (`X (Foil)`), folded into the base row (`TcgCsvCard.FoilProductId` prices the foil);
  landscape art (Arthurian Legends Sites) is turned upright before hashing. Prices: Normal and Foil.
  Digimon Card Game (TCGCSV category 63) reads the card number at the right end of the name bar (`BT1-065`;
  `DigimonNumberReader` + `OcrMatchingService.ReadDigimonNumbersAsync`: a block and a band over the lower right,
  grey / min-channel / Otsu passes, reads voted). `DigimonService.FindOcrNumberCandidates` takes the first voted
  read the catalog holds, else one whose letters are a letter off a catalog prefix (`BI13-030` → `BT13-030`), and
  drops it when its art is nothing like the scan; the image picks among the printings of the number (alternate
  arts, box toppers and event versions share it, so the deck type counts copies by number). TCGplayer's `Number`
  carries the rarity (`BT26-052 C`), which is dropped (`DigimonService.PrintedNumber`). Set codes become the
  printed ones when a set's numbers agree with its abbreviation (`BT-04` → `BT4`, `BT-25_PR` → `BT25_PR`), and a
  release-event set TCGplayer files under its main set's code gets `_PR` (`BT-26` Timeless Bonds Release Event
  Cards → `BT26_PR`); mixed sets (`D-PR`, `LM-09`, `BT01-03A`) keep TCGplayer's (`DigimonService.SetCodeFromNumbers`,
  the `AutomaticSetCode` hook, which also receives the set name). Traits arrive as `Fairy/DATA SQUAD` and are
  stored as `Fairy;DATA SQUAD`. Prices: Normal and Foil.
  Dragon Ball Super CCG (TCGCSV category 27, "Masters" since 2025; not Fusion World, category 80) reads the card
  number on the coloured tab at the bottom right (`BT14-041`; `DragonBallSuperNumberReader`, by glyph shape rather than
  Tesseract, turning the scan for sideways Z-Extras), printed on both faces of a Leader; both faces are hashed
  (TCGplayer's product image is the awakened one). The image picks among the printings of the number, and the regular
  printing wins over pre-release, second-edition and reprint rows with the same art
  (`DragonBallSuperService.PickPrinting`); choose the set to scan those. Set codes become the printed ones
  (`DBS-B14` → `BT14`, `DBS-BE03` → `EX03`, `DBS-B14PRE` → `BT14_PR`, `DBS-B10-RE` → `BT10_RE`). Sealed product is
  left out of the card catalog. Prices: Normal and Foil.
- **Server-hosted artwork** — card images cached under `{dataDir}/card-images`, served at
  `/card-images` (see [Catalog data](#catalog-data)).
- **Localized UI** — every SPA string runs through `react-i18next`; the display language follows the
  visitor's browser culture with **en-US** as the fallback, and numbers/currency/dates are formatted
  per that culture (see [Localization](#localization)).

## Prerequisites

- **.NET 10 SDK** (build) / **.NET 10 Hosting Bundle** (IIS host) or **ASP.NET Core 10 Runtime**
  ([Windows service](#run-as-a-windows-service-instead-of-iis) host).
- **Node 18+ / npm** for the SPA build (developed on Node 24 / npm 9).
- **SQL Server 2019+** (Express is fine). Default connection targets `localhost` with Windows auth.
- A **data directory** (default `%LOCALAPPDATA%\OmniCard` — `~/.local/share/OmniCard` on Linux — or `--db <path>`) for `scans/`,
  `card-images/`, `symbols/`, and `dataprotection-keys/`. A fresh server builds the SQL Server DBs
  itself; to bring existing data over, run the one-time migration below.
- **Windows or Linux (x64).** For Linux, the Docker setup in the root [README ▸ Docker / Linux](../README.md#docker--linux)
  bundles everything (SQL Server, OCR libraries, fonts, backups, reverse proxy notes).

### Keep SQL Server's memory in check

SQL Server takes all the memory it is allowed and keeps it. On a box that also runs the app, cap it and
stop it caching a full plan for every one-off statement (run once in SSMS / `sqlcmd` as an admin; no restart):

```sql
EXEC sp_configure 'show advanced options', 1; RECONFIGURE;
EXEC sp_configure 'max server memory (MB)', 1024;      -- 1-1.5 GB is plenty for OmniCard
EXEC sp_configure 'optimize for ad hoc workloads', 1;  -- one-off statements cache a stub until reused
RECONFIGURE;
```

The app itself runs with workstation GC (`<ServerGarbageCollection>false` in the csproj), which keeps the
process much smaller than ASP.NET Core's default server GC; set the environment variable `DOTNET_gcServer=1`
to go back to server GC on a busy, many-core host. Search values are sent as SQL parameters
(`CardMatching/Search/QueryValue`), so searches reuse cached plans. Keep it that way: a hand-built search
expression must never put a typed value in with `Expression.Constant`.

## Configuration

Settings come from `appsettings.json` (and the shared `%LOCALAPPDATA%\OmniCard\appsettings.json`,
loaded automatically if present). Key settings:

| Key | Purpose |
|-----|---------|
| `DataDirectory` (or `--db <path>` CLI arg) | Folder holding `scans/`, `card-images/`, `symbols/`, `dataprotection-keys/`. |
| `ConnectionStrings:OmniCard` | SQL Server unified store. Default: `Server=localhost;Database=OmniCard;Trusted_Connection=True;TrustServerCertificate=True;` The per-game catalog DBs reuse this with the database name swapped (or set `ConnectionStrings:OmniCard_<Game>` explicitly). |
| `CatalogDatabasePrefix` | Optional. Names the per-game catalog DBs `<prefix>_<Game>` instead of `OmniCard_<Game>`, so a second instance on the same SQL Server keeps its own catalogs (the Playwright suite uses it). |
| `CatalogSources:TcgCsv` | Test use only. Sends every `https://tcgcsv.com/…` request the server makes to this address instead (same path), and logs a warning at startup. The Playwright suite points it at its local TCGCSV stub. Leave unset. |
| `CatalogSources:Psa` | Test use only. The same for `https://api.psacard.com/…` ([slab verification](#slab-verification-psa)). |
| `CatalogSources:GoogleApi` / `CatalogSources:GoogleToken` | Test use only. The same for `https://www.googleapis.com/…` and `https://oauth2.googleapis.com/…` ([store events](#store-events-and-google-calendar)). |
| `SettingsDirectory` (or `--SettingsDirectory <path>`) | Optional. Folder whose `appsettings.json` is loaded instead of `%LOCALAPPDATA%\OmniCard` (Personal: `%LOCALAPPDATA%\OmniCard Personal`). That file is read last, so it overrides the command line and environment; the Playwright suite points this at an empty folder. |
| `Binder:EditPassphrase` | Legacy binder-editor gate (separate from the per-user sign-in). |
| `Logging:File:Enabled` | `true` adds daily rolling log files under `<DataDirectory>/logs` (`Logging:File:RetainedFileCount`, default 14). Off by default; on in the Docker image. |
| `ConnectionStrings:OmniCardDashboard` | Optional. A login the Dashboard's SQL widgets run under instead of the app's own (the database name is swapped per catalog, as above). See [Dashboard widgets](#dashboard-widgets). |
| `ConnectionStrings:OmniCardReports` | Optional. A login Reports ▸ Custom SQL reports run under; falls back to `OmniCardDashboard`, then the app's own. See [Custom SQL reports](#custom-sql-reports). |
| `CustomReports:MaxRows` / `CustomReports:TimeoutSeconds` | Custom SQL reports' row cap (default 5000, at most 50000) and timeout (default 15 s, at most 300). |
| `eBay` section | eBay app credentials — see [eBay](#ebay-setup). |
| `CardNexus:BaseUrl` | Optional. Where [CardNexus](#cardnexus)'s API is called; default `https://public-api.cardnexus.com/v1`. Set it only for a mock or test server: the API key is sent there. |
| `ExchangeRates:BaseUrl` | Optional. Where exchange rates are read; default `https://api.frankfurter.dev/v2`. |

DataProtection keys (used to encrypt stored eBay tokens, the PSA API token and the CardNexus secrets) are persisted to
`<DataDirectory>/dataprotection-keys` so they survive app-pool recycles.

## First-time data migration (SQLite → SQL Server)

If you have existing data from the old SQLite files (`inventory.db` + the per-game catalogs
`scryfall.db`, `optcg.db`, …) in a data directory, copy it all into SQL Server once with the bundled
migrator. It's idempotent (clears each target first, preserves ids), copies the unified store **and**
every per-game catalog (creating the `OmniCard` + `OmniCard_<Game>` databases as needed), and streams
in batches so large catalogs (Scryfall is 100k+ cards) don't blow memory. Expect it to take a while.

```bash
dotnet run --project OmniCard.DbMigrator -c Release -- "<dataDir>" ["<sqlserver-connstring>"]
# e.g.
dotnet run --project OmniCard.DbMigrator -c Release -- "X:\TCG Card Scanner"
```

A fresh install with no prior data can skip this — the web app creates the databases on startup, and
you populate the catalogs via **Settings → Catalog data** (Download catalog / Update prices).

On startup the web app applies any pending EF migrations (creating the `OmniCard` database if
absent). To add a schema migration later (local `dotnet-ef` tool 10.0.9 is pinned in
`dotnet-tools.json`):

```bash
dotnet dotnet-ef migrations add <Name> -p OmniCard.Web -s OmniCard.Web -c OmniCardDbContext -o Migrations
```

## Build

```bash
# 1. Build the SPA into wwwroot/app
cd OmniCard.Web/ClientApp
npm install
npm run build

# 2. Build (or publish) the backend
cd ../..
dotnet build OmniCard.Web/OmniCard.Web.csproj
```

`ClientApp/**` is excluded from the .NET globs, so `node_modules` never ends up in a publish; the
built `wwwroot/app` output does. `wwwroot/app` is build output and is git-ignored, so a fresh clone
has no SPA until you run `npm run build` (the release/nightly workflows do this before publishing).

## Run (development)

Two terminals — the backend serves the API, Vite serves the SPA with HMR and proxies `/api`, `/hubs`,
`/scans`, `/openapi` to the backend:

```bash
# terminal 1 — backend on :5000
dotnet run --project OmniCard.Web/OmniCard.Web.csproj -- --db "X:\TCG Card Scanner"

# terminal 2 — Vite dev server on :5173
cd OmniCard.Web/ClientApp && npm run dev
```

Open http://localhost:5173. For a production-like check, `npm run build` then browse
http://localhost:5000/app/.

> Gotcha: `dotnet run` spawns `OmniCard.Web.exe`, which lingers and locks the DLLs. Run
> `taskkill /F /IM OmniCard.Web.exe` before rebuilding.

### OmniCard Personal (single user, no SQL Server)

The same app runs as **OmniCard Personal** with `--edition personal` (or `"Edition": "Personal"`):

```bash
dotnet run --project OmniCard.Web/OmniCard.Web.csproj -- --edition personal --db "<data folder>"
```

- Data lives in SQLite files under `<data folder>/db` (`omnicard.db` + `catalog-<game>.db` + `catalog-sealed.db`); the default
  data folder is `%LOCALAPPDATA%\OmniCard Personal`, which holds its own `appsettings.json` (Personal never
  reads Server's `%LOCALAPPDATA%\OmniCard`). No connection string is needed.
- No sign-in: only requests from this PC (loopback address, loopback `Host`, the app's own `Origin`) are
  answered, each as the owner. With the Vite dev server, `http://localhost:5173` is allowed in
  Development; other origins go in `Personal:AllowedOrigins`.
- Users, roles, sites admin, the register and counter, the kiosk, intake/store credit, pre-orders, events, rewards, purchasing
  (purchase orders, low stock, suppliers), customer buy lists and holds, transfers between sites, shrinkage, write-offs and SQL dashboard widgets are
  Server-only (404 in Personal). Their tables exist in both editions, so a transfer to Server carries every row.
- Backups go to `<data folder>/backups` (daily, before every migration, and on demand from
  Settings ▸ Backup). Restoring from Settings stops the app with exit code **75**; the restore is applied
  at the next start. `--restore <zip>` restores a backup file at startup.
- An empty install shows a welcome screen that downloads the chosen games' catalogs.

**The download** (`OmniCard.Personal/`, built by `OmniCard.Personal/publish-personal.ps1`, released by
the `publish-personal` job in `release.yml`):

- `OmniCard.Personal.exe` is a small tray launcher (NativeAOT, plain Win32, no runtime files) next to a
  **self-contained** `OmniCard.Web.exe`. It starts the web app on `http://localhost:47180` (the port is
  remembered in `<data folder>\launcher.json`; another free port if it's taken), opens the browser, and
  offers Open OmniCard / Back up now / Create transfer file / Open data folder / Check for updates /
  Start with Windows / Quit.
  The web app runs inside a job object, so it never outlives the launcher; Quit stops it cleanly through
  its standard input (`--Personal:Launcher=true`, `PersonalLauncherLink`). Exit code 75 (restore) makes the
  launcher start it again.
- Its console output goes to `<data folder>\logs\server-console.log` (start-up failures), the full log to
  `<data folder>\logs\omnicard-*.log`.
- **Velopack** installs it per user under `%LOCALAPPDATA%\OmniCardPersonal` with Start-menu and desktop
  shortcuts, and updates it from the GitHub releases (`releases.win.json` + `.nupkg` assets): checked a
  minute after start and daily, downloaded in the background, installed on Quit (or *Restart to update*).
  Uninstalling (Windows Settings ▸ Apps) removes the program but **keeps the data folder**.
- The installer isn't code-signed yet, so Windows SmartScreen warns on first run (*More info* ▸
  *Run anyway*).
- Build it locally: `./OmniCard.Personal/publish-personal.ps1 [-Version x.y.z] [-Pack]` (needs the Visual
  Studio C++ build tools for NativeAOT, and `vpk` for `-Pack`). `--app-dir <folder>` and `--db <folder>` let
  a development launcher run another build or data folder; `--background` starts it in the tray only.

### Upgrading from OmniCard Personal

A Personal collection moves to a **new, empty** OmniCard Server through a transfer file (`.omnicard`):

1. In OmniCard Personal: Settings ▸ **Move to OmniCard Server** ▸ *Create transfer file* (or the tray's
   *Create transfer file*). It is written to `<data folder>\transfer` (newest three kept).
2. On the server, as an admin: Settings ▸ **Import from OmniCard Personal** (a brand-new server also offers it
   on the Dashboard). The file uploads in 16 MB resumable pieces (up to 32 GB) to
   `<DataDirectory>/transfer-uploads`, then imports in the background; the report says what came across.
3. Download the catalogs of the imported games (Settings ▸ Catalog data) and connect eBay again.

Or headless, on the server (any size; start OmniCard Server once first so its database exists):

```bash
dotnet OmniCard.DbMigrator.dll import-package "<file.omnicard>" --data "<server DataDirectory>" \
  [--connection "<ConnectionStrings:OmniCard>"] [--user <name>]
```

What happens (`OmniCard.Data/Transfer`, shared by both):

- The file is a zip of a `VACUUM INTO` snapshot of the store, each game's match corrections, the settings
  files marked *carry* in `DataDirectoryFiles` and the picture folders (`scans`, `scan-batches`, `trades`,
  `branding`), with a manifest of row counts and SHA-256 per entry (checked on import). Catalogs, cached
  card art, watched-folder settings, the catalog schedule, `appsettings.json` and `dataprotection-keys`
  (so the eBay connection) stay behind.
- The import refuses a server that already has a collection (anything but users, roles, user preferences
  and a fresh server's seed rows) and a file from a newer OmniCard; an older file's database is brought up
  to date with the SQLite migrations first. Pictures are copied (existing files kept), then **every table is
  copied in one transaction keeping its ids** (`IDENTITY_INSERT`, constraints checked at the end), so a
  failure leaves nothing. The server keeps its own users and roles; whatever the Personal owner had (views,
  searches, dashboards, preferences) becomes the importing admin's. Corrections are merged into the
  catalogs; carried settings files are written only where the server has none.

## Publish & IIS

```bash
# Build the SPA first (populates wwwroot/app), then publish with an explicit RID:
dotnet publish OmniCard.Web/OmniCard.Web.csproj -c Release -r win-x64 --self-contained false
```

> **Always pass `-r win-x64 --self-contained false`.** A RID-less framework-dependent publish copies
> the native assets for *every* platform (win-x64/x86/arm64 + a dozen linux/osx/… RIDs) into a
> `runtimes/` folder — ~500 MB of dead weight for a single-target IIS box. Pinning the RID emits only
> win-x64. The project also strips the large native debug-symbol files (`libSkiaSharp.pdb` ~89 MB,
> `libHarfBuzzSharp.pdb` ~23 MB) that the SkiaSharp/HarfBuzz packages ship — see
> `CopyDebugSymbolFilesFromPackages` and the `StripNativePdbsFromPublish` target in
> `OmniCard.Web.csproj`. Together these keep a publish around **~125 MB** instead of ~700 MB.

Releases attach this output as `OmniCard-Web-v{VERSION}-win-x64.zip`. The same zip serves IIS (below) or
a [Windows service](#run-as-a-windows-service-instead-of-iis).

Deploy the published output to IIS:

1. Install the **.NET 10 Hosting Bundle** on the server (provides the ASP.NET Core Module V2).
2. Create an **Application Pool** with **No Managed Code**.
3. Create a **Site/Application** pointing at the published folder, using that app pool.
4. Set config via `web.config` `environmentVariables` (or `appsettings.json`): `DataDirectory`,
   `ConnectionStrings__OmniCard`, and the `eBay__*` keys as needed.
5. Grant the app-pool identity (`IIS AppPool\<name>`):
   - **read/write** on the data directory (`scans/`, `scan-batches/`, `scan-uploads/`, `card-images/`, `dataprotection-keys/`),
   - **Modify** on each [watched scan folder](#watched-scan-folders) (picked-up files are moved to `_processed`),
   - access to SQL Server (or use a SQL login in the connection string instead of Windows auth).
6. If you use watched scan folders, keep the app running (see [Keep the app running](#keep-the-app-running-iis)).

> **Wipe the target folder before copying a new build over it.** Neither `dotnet publish`/xcopy nor
> Web Deploy with `SkipExtraFilesOnServer` (this project's publish profiles) delete files that no
> longer exist in the source, so republishing into the same site folder accumulates stale,
> content-hashed SPA chunks (each build adds a fresh ~10 MB `opencv` asset the old `index.html` no
> longer references). The `.vscode/deploy.ps1` script (VS Code **Publish** task) automates this: it
> stops the app pool to release the DLL locks, clears the site folder, publishes, then restarts the
> pool. If you deploy by hand, do the same. The source `wwwroot/app` stays clean on its own — Vite's
> `emptyOutDir` rebuilds it from scratch each time.
>
> The publish profiles under `OmniCard.Web/Properties/PublishProfiles/` pin `RuntimeIdentifier` to
> `win-x64`, so the Web Deploy path produces the same slim, single-RID output as the command above.

### Publish to a remote server (VS Code task)

This task is for a Windows server. For a Linux server with Docker, use **Publish to Docker Server**
([README ▸ Publish from VS Code](../README.md#publish-from-vs-code)).

The VS Code task **Publish to Remote Server** (`Ctrl+Shift+P` ▸ *Tasks: Run Task*) runs
`.vscode/deploy-remote.ps1`. It builds the SPA, publishes to a local staging folder
(`-r win-x64 --self-contained false`) and replaces the remote site's files with the build. It
deletes stale files, keeps the ASP.NET Core Module `logs\` folder, and takes the app offline while
copying.

Settings: `.vscode/deploy-remote.json` holds the tracked defaults. The first run copies it to
`.vscode/deploy-remote.local.json`, which is git-ignored, then stops so you can fill in your server.
Any key you leave out of the local file falls back to the default.

| Key | Meaning |
| --- | --- |
| `Server`, `SiteName`, `SiteUrl` | Server host/IP, IIS site name, URL printed at the end. `{Server}`/`{SiteName}` expand in URLs and paths. |
| `Method` | `Share` mirrors the build into a network share of the site folder (`SharePath`). `WebDeploy` syncs through msdeploy (`WebDeployUrl`, `WebDeployAuthType`, `MsDeployPath`). |
| `UserName` | Server account. Leave it blank to use your Windows login. The password is prompted for; with `RememberPassword` it is saved DPAPI-encrypted (your Windows account on this PC only) in `.vscode/deploy-remote.local.secret`. Delete that file if the password changes. |
| `PreserveSettings` | Top-level `appsettings.json` sections the server keeps between deploys (default `DataDirectory`, `ConnectionStrings`, `eBay`, `Mcp`). New repo keys still flow through. If the server's copy can't be read, it is left untouched. |
| `BuildSpa` | Set to `false` to skip `npm install` + `npm run build`. |
| `ServiceAdminUserName`, `ServiceName`, `ServerAppPath` | Only for `deploy-remote.ps1 -InstallService`, below: an administrator account on the server (blank = `UserName`; its remembered password goes in `.vscode/deploy-remote.local.admin.secret` when the names differ), the service name (default `OmniCard`), and the app folder as the server sees it (blank = the folder behind `SharePath`'s share). |

One-time server setup is the same as above (Hosting Bundle, app pool, site, SQL Server, data-directory
grants). In addition:

- **Share:** share the site's physical folder and give the deploy account **Change** permission on
  both the share and the NTFS folder. As a safety check, the script refuses to mirror into a folder
  that is not empty and has no `web.config`. `web.config` is replaced on every deploy, so put
  server-specific config in `appsettings.json`.
- **WebDeploy:** Windows Server uses the Web Management Service (`https://<server>:8172/msdeploy.axd`,
  Basic auth). Install the **IIS Management Service** feature, enable remote connections, start
  `WMSVC`, install Web Deploy with the **IIS Deployment Handler**, and open TCP 8172. On a Windows
  client OS, the Web Deploy **Remote Agent Service** is the alternative:
  `http://<server>/MSDEPLOYAGENTSERVICE`, NTLM, with an admin account on the server.

### Run as a Windows service (instead of IIS)

IIS on a Windows **client** OS (Windows 10/11 Pro) runs at most 10 requests at once, so a page full of
card images queues behind itself and every open tab's scan-hub connection holds a slot. Windows
Server's IIS has no such cap. On a client OS, run the app as a Windows service on its own web server
(Kestrel) instead. Every publish ships `install-service.ps1` for this, including the release zip
(`OmniCard-Web-v{VERSION}-win-x64.zip`, the same package IIS uses). The service needs the **ASP.NET
Core 10 Runtime** (or the Hosting Bundle). On the server, in an elevated PowerShell in the deployed app
folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\install-service.ps1            # switch from IIS to the service
powershell -ExecutionPolicy Bypass -File .\install-service.ps1 -Uninstall # back to IIS
```

It finds the IIS site whose root folder is the one the script runs from (or `-IisSiteName`), reuses
that site's ports and HTTPS certificate (or pass `-HttpPort`, `-HttpsPort`, `-CertificateThumbprint`),
then stops the site and its app pool and turns off their auto-start. If IIS is installed but no site
serves the folder, it lists the sites and stops rather than guessing; it also stops if a port is still
taken after IIS is stopped. It creates the service (`-ServiceName`, default `OmniCard`; delayed auto-start,
restarts after a crash, depends on a local SQL Server instance) under the virtual account
`NT SERVICE\<name>`. It grants that account read on the app folder, modify on `DataDirectory` and the
watched scan folders, read on the certificate's private key, and `db_owner` on the OmniCard databases
plus `dbcreator`, for a local SQL Server using Windows auth. It opens the ports in Windows Firewall for
the local subnet, then starts the service and checks it answers. Re-run it to change ports or the
certificate; it updates the existing service.

**Fresh install (no IIS site).** The script doesn't need IIS. Extract the release zip to a permanent
folder and set `DataDirectory` and `ConnectionStrings:OmniCard` in that folder's `appsettings.json`.
The script reads both from there to grant access, and the service never reads `web.config`. Point
`DataDirectory` at a real folder: the default (`%LOCALAPPDATA%\OmniCard`) would resolve inside the
service account's profile. Then pass the ports yourself:

```powershell
powershell -ExecutionPolicy Bypass -File .\install-service.ps1 -HttpPort 5000
powershell -ExecutionPolicy Bypass -File .\install-service.ps1 -HttpPort 80 -HttpsPort 443 -CertificateThumbprint <thumbprint>
```

With IIS not installed and no ports given, it listens on http port 5000. With IIS installed but no
site serving the folder, it needs `-HttpPort`/`-HttpsPort` (it won't take over another site's ports
unasked). `-HttpsPort` needs a certificate with a private key in `LocalMachine\My`. To upgrade a
service installed from a release zip: `Stop-Service OmniCard`, save `appsettings.json`, empty the folder
(keep the folder: it holds the service account's permissions), extract the new zip, restore
`appsettings.json`, `Start-Service OmniCard`. You don't need to run the script again.

- The endpoints live with the service, not in `appsettings.json`, so deploys don't touch them. They're
  in the service's registry `Environment` value: `Kestrel__Endpoints__Http__Url`,
  `Kestrel__Endpoints__Https__Url`, `HttpsCertificateThumbprint` (a `LocalMachine\My` certificate, loaded
  by `WindowsServiceHosting`) and `WindowsService__Name`. That value is also the place for the app's other
  environment variables, one `NAME=value` per line, e.g. `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` behind a tunnel;
  restart the service after a change. Running `install-service.ps1` again rewrites its own four and keeps the rest
  (`-Uninstall` removes them all).
- **Deploys work unchanged** with the `Share` method. The service honors `app_offline.htm` like the
  ASP.NET Core Module does (`AppOfflineWatcher`): the app exits with a failure code so its DLLs can be
  replaced, and the service's recovery actions (restart after 10 s, every time) bring it back. A restart
  that still finds the file exits again before touching the database. Windows doesn't always retry
  after such a restart (a long copy can leave the service stopped), so once the copy is done the deploy
  task starts the service itself if it's stopped (`sc.exe \\server start`, over the share's connection).
  The deploy task then waits for the site to answer and fails if it doesn't within 2 minutes. Each of these exits is logged as an expected "terminated
  unexpectedly" (event 7034) in the System log. `WebDeploy` needs IIS, so use `Share`.
- To (re)install the service from this PC without logging in on the server — e.g. to change its ports or
  certificate — run `powershell -NoProfile -ExecutionPolicy Bypass -File .vscode\deploy-remote.ps1 -InstallService`
  from the repo root. Use the plain **Publish to Remote Server** task for everyday deploys. It connects first over PowerShell remoting as `ServiceAdminUserName`, so a
  bad setting fails before the build. Then it stops the service, mirrors the build over the share, and
  runs `install-service.ps1` from the app folder on the server, elevated, printing its output in the
  task terminal. The first run also switches an IIS site over to the service. Share method only.
  One-time setup:
  - On the server, in an admin PowerShell: `Enable-PSRemoting -Force -SkipNetworkProfileCheck`. On a
    workgroup PC this also lets local admin accounts keep their admin rights over the network.
  - On this PC, in an admin PowerShell, if the server is an IP address or isn't in your domain:
    `Start-Service WinRM; Set-Item WSMan:\localhost\Client\TrustedHosts -Value '<server>' -Concatenate -Force`.
- The app is always running, so [Keep the app running](#keep-the-app-running-iis) doesn't apply.
  Errors go to the Windows **Application** event log rather than `logs\stdout`.

### Reach it from the internet (Cloudflare Tunnel)

Don't forward a router port to the server. Some ISP gateways (an AT&T/Arris one did) then drop LAN
connections to the forwarded host port, so the site stops loading inside the house, and it exposes the
self-signed certificate. A **Cloudflare Tunnel** needs no open port: the `cloudflared` service on the
server dials out to Cloudflare, which serves your hostname with a real certificate.

1. Put a domain on Cloudflare (buy one in **Domain Registration ▸ Register Domains**, or move an existing
   domain's nameservers to Cloudflare).
2. **Zero Trust ▸ Networks ▸ Tunnels ▸ Create a tunnel ▸ Cloudflared**, name it, choose **Windows**, and run
   the `cloudflared.exe service install <token>` command it shows in an elevated PowerShell on the server
   (install `cloudflared` first: `winget install --id Cloudflare.cloudflared`).
3. Add a **public hostname** (e.g. `omnicard.example.com`, path empty) with service type **HTTPS** and URL
   `localhost:8081` (the app's https port). Under **Additional application settings ▸ TLS** turn on
   **No TLS Verify** (the origin's certificate is self-signed; the hop is local).
4. Open `https://omnicard.example.com/app`. OmniCard's own sign-in is the gate; for an extra login in
   front, add a Cloudflare Access application for the hostname.

The LAN address keeps working. `/mcp` stays local-only through the tunnel unless MCP OAuth is configured
with `Mcp:PublicBaseUrl` set to the tunnel hostname.

**Caching + compression (any host):** API responses and the SPA are Brotli/gzip-compressed (the ~1.6 MB
bundle goes out as ~450 KB). Content-hashed `/app/assets/*` files are cached for a year
(`immutable`), `index.html` is always revalidated so a deploy shows up on the next load, and
`/card-images` are cached for a day. SignalR (`/hubs`) and `/mcp` are not compressed.

## Catalog data

The per-game card catalogs, prices, and image hashes are refreshed **server-side** — the web app no
longer needs the desktop to keep them current. In **Settings → Catalog data**, pick a game and run:

- **Update prices** — refresh market prices (and TCGplayer low prices, used by [Intake](#intake-buying-singles)).
- **Download catalog** — pull the latest card data (bulk).
- **Recompute hashes** — rebuild perceptual hashes used for scan matching.

- **Download artwork** — cache every printing's image to `{dataDir}/card-images` (served locally).

One job runs at a time; progress is shown live. The per-game catalog databases (and their schemas)
are created on first run, so a fresh server with an empty SQL Server instance can build them from
scratch. Columns added in later versions (e.g. the catalog `Lang` column) are added to existing
catalog DBs automatically at startup.

**Sources.** MTG comes from Scryfall. Every other game — One Piece, Riftbound, Pokémon, Yu-Gi-Oh!,
Final Fantasy TCG, Cyberpunk TCG, Disney Lorcana, Star Wars: Unlimited, Union Arena, Flesh and Blood, Gundam Card Game, Sorcery: Contested Realm, Digimon Card Game, Dragon Ball Super CCG — comes from [TCGCSV](https://tcgcsv.com) (TCGplayer data, republished daily).
One Piece and Riftbound used to come from poneglyph / Riftcodex. Their existing catalog rows are matched
by TCGplayer product id and keep their ids (so owned copies are unaffected) and their own card data, which
is more accurate than TCGplayer's listing; TCGCSV only gives them prices and fills fields they lack. Rows
TCGCSV created are fully refreshed on every run. Printings TCGCSV doesn't list are kept, never deleted. The first One Piece refresh after upgrading links the existing rows to
TCGplayer once, using poneglyph's `tcgplayer_url` (if poneglyph is unreachable the refresh fails without
changing anything — retry later). New One Piece printings get `{number}` / `{number}_t{productId}` ids;
new Riftbound ones `tcgcsv-{productId}`.

### Automatic updates

**Settings → Catalog data → Automatic updates** schedules the refresh: times of day (server local
time), weekdays, games, and whether to update card data (**Download catalog**), prices, or both. At
each time the app runs each game's jobs one after another through the same job runner (queued behind a
manual job if one is running). Anyone with the catalog view permission sees the schedule and the last
run's result; only **admins** can save it or click **Run now**. A slot missed while the app was down
runs once at the next start (within a week). The schedule is stored in
`{dataDir}/catalog-schedule.json`, the last run in `catalog-schedule-state.json`.
API: `GET /api/catalog/schedule`, `PUT /api/catalog/schedule` and `POST /api/catalog/schedule/run`
(admin). Under IIS the app must stay running for the schedule to fire — see
[Keep the app running](#keep-the-app-running-iis).

### Set codes

TCGplayer occasionally gives a set the wrong abbreviation, so two sets share one code (FFTCG Journey of
Discovery, Opus 27, came as `28`). **Settings → Catalog data → Set codes** lists each TCGCSV game's sets
with TCGplayer's code and the code in use, and lets **admins** save an override keyed by TCGCSV
`groupId`. Overrides are stored in `{dataDir}/set-code-overrides.json`. Each one remembers TCGplayer's
code at the time and only applies while TCGplayer still sends it, so it retires on its own once TCGplayer
corrects the set (a different new code is followed and flagged). Final Fantasy also corrects itself from
the opus printed in its card numbers. The catalog keeps TCGplayer's code in `Cards.UpstreamSetCode`,
added automatically at startup. Corrections are applied at startup, after each **Download catalog**,
when an override is saved/removed, and by the `setcodes` catalog job (**Apply now**). Owned products,
buy list and list items, deck box rows, location/lane default sets, tag/lane/scan-validation rules,
saved views, the game's dashboard search widgets and watched scan folders move to the new code. API: `GET /api/catalog/set-codes/{game}`,
`PUT|DELETE /api/catalog/set-codes/{game}/{groupId}` (admin).

### Card languages

Every owned copy carries a **language** (`InventoryLot.Language`; null = English). It's set on the
Scan page (a session **Card language** picker plus per-card/bulk overrides), editable in the card
editor and collection bulk edit, shown as a `JA`-style chip in the collection grid, searchable with
`lang:ja`, round-tripped through native/ManaBox CSV (Moxfield/TCGplayer `Language` columns are read on
import), and sent to eBay as the *Language* item specific.

**Languages to download** (Settings → Catalog data, per game) controls which non-English printings
the catalog holds. English is always included; changes apply on the next **Download catalog**, which
also prunes rows for languages that were un-ticked. The selection is stored in
`{dataDir}/catalog-languages.json`.

New languages are picked up automatically. Every MTG bulk/price refresh notes each `lang` in the file it
streams, and it also runs one Scryfall search that excludes every known language (`-lang:en -lang:ja …`,
usually a 404). Any language not in `CardLanguages`' built-in list (which already has Scryfall's one-off
`ph`, `he`, `la`, `grc`, `ar`, `sa`, `qya`, `dw` and `tlh`) is saved to
`{dataDir}/catalog-languages-discovered.json` and registered at startup. It then becomes downloadable,
taggable and searchable. The SPA shows its translated name if there is one, else the browser's name for
the code (`Intl.DisplayNames`), else the code itself. Add a translation to `common.languages` in
`locales/en-US/common.json` to give it a proper name.

| Game | Downloadable | Source | Notes |
|---|---|---|---|
| MTG | all Scryfall languages | Scryfall `all_cards` (~400 MB gz) instead of `default_cards` once any non-English language is ticked | Same set + collector number as English; prices fall back to the English printing; placeholder scans borrow English art |
| One Piece | English only | TCGCSV (English) | Japanese/French rows downloaded earlier from poneglyph (`OP01-001@ja`) are kept, with an English price fallback |
| Pokémon | en, ja | TCGCSV category 85 "Pokemon Japan" | Separate sets (codes prefixed `JP-`), Japanese art, **real prices** |
| Yu-Gi-Oh!, FFTCG, Riftbound, Cyberpunk, Lorcana, Star Wars: Unlimited, Union Arena, Flesh and Blood, Gundam Card Game, Sorcery, Digimon, Dragon Ball Super | English only | — | Copies can still be tagged with any printed language |

When scanning, a copy's language is: the language **printed on the card** where OCR can read it (MTG's
`• JP` marker next to the set code; Yu-Gi-Oh!'s `-DE`/`-JP` region code, which is also swapped to `-EN`
so the English catalog matches), else the session's **Card language**, else the matched printing's own
language. With a language chosen, the match is remapped to that language's printing when the catalog
holds it.

## Slab verification (PSA)

Graded cards (slabs) keep their grading company, grade and certification number on their lot, in both editions.
Certification numbers are checked with [PSA's public API](https://www.psacard.com/publicapi) using the store's own
token: **Settings → Slab Verification (PSA)** links to PSA's page, saves the pasted token and tests it. No
`appsettings.json` key is needed.

- The token is kept in `<DataDirectory>/web-credentials.dat`, encrypted with DataProtection like the eBay tokens. The
  API only ever returns its last four characters. It isn't carried from Personal to Server: save it again there.
- The server needs outbound HTTPS to `api.psacard.com`. PSA's photos load in the browser from the address PSA gives.
- PSA limits calls per day, so answers are kept in the store (`SlabCertCaches`) for **Keep answers for (days)**
  (`slab-settings.json`, default 30) and "not found" for 12 hours. **Re-verify** asks again.
- Endpoints: `/api/slabs` (`settings`, `token`, `test`, `verify`, `images`, `lots/{id}`).
- Another grading company plugs in as one more `ISlabVerificationProvider`.

## eBay setup

The full eBay stack runs server-side. There are two ways a server gets eBay access:

**Built-in (default, no setup).** Releases ship `eBay:AppId`, `RuName`, `Environment` and `BrokerUrl`
in `appsettings.json`, with `CertId` blank. The keyset's secret lives only in the OmniCard eBay token
broker, a Cloudflare Worker in [`tools/ebay-broker`](../tools/ebay-broker/README.md) that the
maintainer runs. In **Settings → eBay → Connect to eBay**, the browser goes to eBay, then to the
broker's `/callback`, then back to this server's `GET /api/ebay/callback`. The broker reads that
address from the OAuth `state`, so a LAN-only server works too. Token exchange and refresh POST to
`{BrokerUrl}/token`. **Paste a code instead** (`POST /api/ebay/connect/code`) covers the case where the
redirect back fails. `GET /api/ebay/status` reports `usesBroker`.

**Own keyset (optional).** Set `CertId`; a `CertId` always disables the broker:

1. At [developer.ebay.com](https://developer.ebay.com), create a keyset (Sandbox or Production) and,
   under **User Tokens → Get a Token from eBay via Your Application**, add an eBay Redirect URL (RuName).
   Its **Auth accepted URL** can stay eBay's default page.
2. Fill the `eBay` section (override the shipped values, for example in `appsettings.Production.json`):
   ```json
   "eBay": {
     "AppId": "…", "CertId": "…", "DevId": "…",
     "RuName": "…",
     "Environment": "sandbox"
   }
   ```
   `Environment` must match the keyset (sandbox vs production hosts differ). `DevId` is optional.
3. In **Settings → eBay → Connect to eBay**, click **Open eBay sign-in**, approve consent in the new
   tab, copy the address eBay lands on (it holds `?code=…`, even if the page fails to load), paste it
   and click **Finish connecting**. Codes expire after ~5 minutes.
   *Optional automatic return:* if the server has an HTTPS address the admin's browser can open, set the
   RuName's **Auth accepted URL** to `https://<host>/api/ebay/callback` (the Connect dialog shows and
   copies it). The dialog then closes on its own once connected.

Then click **Run seller setup**. Every sign-in carries a single-use `state` nonce
(`EbayOAuthStateStore`, 15 minutes, in memory), and the callback rejects sign-ins this server didn't
start. A restart mid-sign-in just means clicking Connect again.

Until configured, `GET /api/ebay/status` reports what's missing and all listing operations no-op
(so order status changes keep working without a live connection). Tokens are stored encrypted in
`<DataDirectory>/web-credentials.dat`.

### eBay order sync (orders, payouts, watchers, notifications)

Once connected, `EbaySyncCoordinator` (a `BackgroundService`) polls eBay on its own:

| Part | API | How often |
|---|---|---|
| Orders | Fulfillment `getOrders` filtered by `lastmodifieddate` (+ `TAX_BREAKDOWN`) | every `PollMinutes` (default 5; the first run looks back 14 days) |
| Payouts, funds, transactions | Finances API (`apiz` host) | hourly |
| Watchers, views, offers | Trading `GetMyeBaySelling` + Analytics `traffic_report` | every 6 hours |
| Tracking push | Fulfillment `shipping_fulfillment` | after an eBay order ships here |

Settings are in **Settings → eBay → Order sync** (`ebay-sync-settings.json` in the data directory;
what the last runs did in `ebay-sync-state.json`). Polling is the source of truth, so a LAN-only server
loses nothing but a few minutes. OmniCard Personal only polls.

**New permissions.** The sync needs the scopes `sell.finances`, `sell.analytics.readonly` and
`commerce.notification.subscription` on top of the listing ones. A connection made before this version
lacks them: the Order sync card says so, and **Disconnect** → **Connect to eBay** grants them. A token
refresh asks only for the scopes the seller granted.

**Webhooks (optional, Server only).** eBay can push `ORDER_CONFIRMATION`, item and payout notifications
to `POST /api/ebay/notifications` (anonymous). It needs an `https://` address eBay can reach (for
example the Cloudflare Tunnel's): enter it as **Public notification address**, **Save**, then **Turn on
notifications** (creates the destination and subscriptions through the Notification API). eBay's
endpoint challenge (`GET ?challenge_code=`) is answered with `SHA-256(code + token + endpoint)`; every
POST's `X-EBAY-SIGNATURE` is checked against the public key eBay serves for its `kid` (cached an hour),
and a bad signature gets 412. A notification only wakes the poller, which reads the order from eBay
itself. With no address saved, both verbs answer 404.

**Built-in broker.** Checking notification signatures needs an *application* token
(`grant_type=client_credentials`). Servers on the built-in broker need the broker redeployed with that
grant ([`tools/ebay-broker`](../tools/ebay-broker/README.md)); servers with their own `CertId` need nothing.

## CardNexus

OmniCard Server only. **Settings → CardNexus** saves the store's CardNexus API key (`cnk_live_…`) and Svix webhook signing
secret and tests the key with `GET /account/me`. Once connected and enabled, sales come into **Sales → Orders** and their
buyers into **Customers** (issue #345), and copies listed there follow OmniCard's stock and prices (issue #346).
Orders ship from OmniCard: CardNexus labels, tracking numbers, cancellations and postponed pre-orders (issue #347).
**Sales → CardNexus financials** shows the balance, totals, fees, statements and net proceeds per order, and **Sales → CardNexus
offers** answers buyers' offers (issue #348).

- **Polling** needs no inbound access, so it works on a LAN-only server. The interval is on the settings page (0 = off);
  **Sync CardNexus orders** on the Orders board reads them at once.
- **Webhooks** (optional) need this server reachable from the internet over https. In CardNexus add the endpoint
  `https://<your host>/api/webhooks/cardnexus` with the events `order.created`, `order.status.changed`,
  `order.ship_by.changed`, `inventory.quantity.changed`, `inventory.import.completed`, `offer.created`, `offer.updated` and `balance.updated`, and save its signing secret (`whsec_…`) in OmniCard. The endpoint is reachable without signing in;
  it answers 404 until a secret is saved and 400 to a delivery whose signature is wrong or more than 5 minutes off, so
  the server's clock has to be right.
- The API key needs `sales:read`, `sales:write` to ship and cancel orders and write OmniCard's order number onto them, and the inventory and
  listing scopes the settings page names to list copies. `financial:read` is for the balance and statements, `offers:read` and
  `offers:write` for offers; without them only those pages stay empty.
- **Money** is read every 6 hours while polling is on. Refunds CardNexus gave come off the realized profit, the reports and the
  accounting export.
- **Other currencies:** a sale not in USD counts at the exchange rate of the day it was made, read from
  [Frankfurter](https://frankfurter.dev) (free, no key; only the currency and the day are sent). That needs outbound HTTPS to
  `api.frankfurter.dev`; without it sales still come in, unconverted until a rate can be read. OmniCard's prices are
  converted at today's rate (read once a day) before they go to CardNexus; a price typed for CardNexus is in the account's currency.
- Answering offers takes `sales.listings.offers`; only the Administrator role gets it by itself.
- **Stock** is sent in the background a few seconds after a change. **Replace the whole CardNexus stock every night** (off by
  default) sends everything as one file between 3:00 and 6:00 server time; lines that didn't come from OmniCard go to 0.

- Both secrets are in the store's `CardNexusSettings` table, encrypted with the DataProtection keys in
  `<DataDirectory>/dataprotection-keys`. Restoring the database without that folder means entering them again. The API only
  returns them masked, and SQL widgets and reports can't read the table.
- One row without a site is the whole store's; a site with its own CardNexus account has its own row.
- The server needs outbound HTTPS to `public-api.cardnexus.com`. CardNexus allows 60 requests a minute per account.
- Endpoints: `/api/cardnexus/settings` (`GET`, `PUT`, `DELETE`) and `POST /api/cardnexus/test-connection`, each with an
  optional `?siteId=`; `/api/cardnexus/orders` (`GET status`, `POST sync`, `GET {orderId}`, `POST {orderId}/refresh`,
  `GET {orderId}/shipping-options`, `POST {orderId}/label`, `GET {orderId}/label/{label|qr|customs}`, `GET {orderId}/packing-slip`,
  `POST {orderId}/mark-shipped`, `POST {orderId}/tracking`, `POST {orderId}/accept-cancellation`, `POST`/`GET ship-batch`, `POST postpone`);
  `/api/cardnexus/listings` (`GET`, `POST`, `PUT`, and `accounts`, `preview`, `delist`, `sync`, `link`, `reconcile`, `jobs`);
  `/api/cardnexus/financials` (`GET`, `POST sync`, `GET orders`, `GET {settingsId}/report`, `GET statements/{id}/{invoice|csv}`);
  `/api/cardnexus/offers` (`GET`, `POST sync`, `POST {id}/answer`).

## Deck URL import (Moxfield / Archidekt)

**Import / Export → Import from Moxfield / Archidekt** takes a *public* deck URL
(`moxfield.com/decks/{id}` or `archidekt.com/decks/{id}`, MTG only) and adds every card to the chosen
location as owned lots in the chosen condition. Each line keeps its exact set + collector printing and its
foil / etched finish. A printing that isn't in the catalog falls back to the cheapest printing of the name,
and the result lists those cards along with any that couldn't be found. Moxfield maybeboards and Archidekt
categories marked "not in deck" are skipped. "Skip duplicates" skips printings you already own in that
condition.

- API: `POST /api/import/url` (`ImportRun` permission).
- Moxfield's API sits behind Cloudflare, which blocks .NET's `HttpClient`, so the server fetches it by
  running Windows' built-in **`curl.exe`**. It must be on the server's `PATH` (it is by default on Windows
  10 1803+ / Server 2019+). On Linux the app runs `curl` (included in the Docker image); Cloudflare may
  still block it there, since Linux curl presents a different TLS fingerprint. The server needs outbound
  HTTPS to `api2.moxfield.com` and `archidekt.com`.

## Export scans without adding them

On **Scan** (and a location's **Audit**), **Export** downloads the checked, matched scans without
writing anything to the collection. The scans stay in the list so they can still be added later.
Confirming isn't required. Every collection format is offered: OmniCard, TCGplayer, Moxfield, ManaBox,
Archidekt, Deckbox, Dragon Shield, Card Price Ticker and a plain text list. The Moxfield, ManaBox,
Archidekt and Deckbox formats are MTG-only. The menu can also **copy the text list** to the clipboard
("4 Lightning Bolt (2X2) 117 *F*"), or **export several formats** as one `.zip`. Each copy is written as
its own row, and prices are live market prices.

- API: `POST /api/scan/export` (`ExportRun` permission). One format returns that file; several return a zip.
- The staged scan list (images included) is mirrored to the browser's IndexedDB, so a refresh or crash
  restores it with a "Restored N scans" banner. Scan and each location's audit keep separate sessions. The
  data stays in that browser and is cleared as scans are added, removed or discarded.

## Scanner profiles (other scanners)

OCR reads each card's printed code from fixed fractions of the image, measured on the **Ricoh fi-8170**
(PaperStream, 1 mm margin): the *reference layout*. Every scan is reshaped into that layout on the server
before matching (`ScanNormalizer`, `OmniCard.Imaging/Scanning`), using the scanner profile it came from:
the image's DPI (from the file, else 300) places the card at its true size, the profile's offsets and
stretch line it up, a cut-off edge is filled from the card's own border, and a per-channel tone curve
matches the reference scanner's colours.

- **Built-in profiles** (`ScannerCalibrationProfiles`): `fi-8170` (the reference: images used as they are)
  and `rs40` (Canon RS40, CaptureOnTouch, which crops into the card). Both are **Verified**:
  `ScannerProfileVerificationTests` reads the paired samples in `OmniCard.Tests/TestData/ScannerMargins`
  (RS40 normalized: 65/67 card codes read as on the Ricoh; raw RS40: 12/67).
- **Which profile a scan uses** (`ScanNormalizationService.Resolve`): the scan's own choice (the Scan page's
  **Scanner** picker, remembered per user as the `scan.scanner` preference; a watched folder's **Scanner**,
  snapshotted on `ScanBatch.ScannerProfileId`; a Save-as-batch image's `ScanBatchItem.ScannerProfileId`) →
  the default of the site of the destination location (`locationId` on `/api/scan/match`, the batch's default
  location) → the overall default → `fi-8170`. All of it lives in `scanner-calibration.json` in the data
  directory (`DefaultProfileId`, `SiteDefaults`, `CustomProfiles`); deleting a site or a custom profile drops
  the defaults that named it.
- **Detection** (`ScannerDetection`, `OmniCard.Imaging/Scanning`): from the file header only (pixel size +
  recorded dpi, else the profile's default), each profile whose coverage window holds the scan's coverage of
  the card fits it (the reference's window is 0.985–1.08; RS40 0.92–1.00; the 75 sample pairs never overlap).
  The pseudo-profile `auto` (**Detect from the image**, `ScannerCalibrationProfiles.Auto`) reads each scan
  as the best fit, else as it is; it can be chosen anywhere a profile can. Under any other profile, a scan
  that fits another profile but not its own comes back with `ScanMatchDto.Scanner.SuggestedProfileId`, which
  the Scan page shows as a warning chip + banner offering to match again as that scanner (batches:
  `POST /api/scan/batches/{id}/items/rematch` with `scanner`).
- **Custom profiles** (admin): copied from another profile and edited (framing numbers, colour correction
  from a profile that has one, scanner settings). Never Verified; validated on save and on load.
- **Pass-through:** webcam and phone captures send `scanner=reference` and are never reshaped: the SPA cuts
  them into exactly the reference layout itself (`ClientApp/src/utils/cardDetect.ts` mirrors `ScanLayout`). A profile
  also leaves alone an image whose size isn't the card cropped the way that scanner crops (a Ricoh scan
  under the RS40 profile, a landscape or whole-page image).
- **Settings files:** served from `wwwroot/downloads/scanner-settings` at `/downloads/scanner-settings/`
  (`.pav` = PaperStream IP profile for the fi-8170; `.cot` = CaptureOnTouch backup for the RS40, the only
  export it has: restoring it replaces all CaptureOnTouch settings). Never ship a scanner-software backup
  as-is: they carry user names, network paths and cached scans. The `.cot` is a zip of XML with only the
  job's save folder changed (to the Pictures folder); keep its backslash entry names if you re-make it.
- API: `GET /api/scan/scanner-profiles`; admin: `PUT …/default`, `PUT …/sites/{siteId}`, `POST …`,
  `PUT …/{id}`, `DELETE …/{id}`. `POST /api/scan/match` takes optional `scanner` (a profile id, or
  `reference`) and `locationId` form fields.
- Adding a scanner: scan the same cards on both scanners, fit its calibration, add it to
  `ScannerCalibrationProfiles.BuiltIn` and give it a verification test. See
  `docs/superpowers/plans/2026-12-05-scanner-margin-normalization.md`.

## Watched scan folders

A scanner can save straight into a folder on the server, and OmniCard picks the images up and matches them
in the background. Set it up in **Administration ▸ Scan ▸ Watched scan folders** (admins only): turn on
**Watch folders**, give each game a folder on the server, and optionally set the batch defaults (art-fallback
sets, condition, language, foil, default location).

- **Layout:** `<game folder>\<batch name>\*.jpg|png|tif`. Each top-level subfolder is one batch, named after
  the folder; deeper subfolders belong to it. Images saved directly into the game folder go into a batch
  named after the date. Folders starting with `_` or `.` are ignored.
- **Hands off until it starts:** a batch shows up on the Scan page (*Waiting*, with its file count) as soon as
  files appear, but its files are left untouched in the folder: only directory entries (names, sizes,
  timestamps) are read, never the files, so the scanner software can keep writing, renaming and completing
  its run. The batch **starts** when someone clicks **Run** (`POST /api/scan/batches/run`, status
  `Starting`), or by itself (see below). Only then are its files copied to
  `{DataDirectory}\scan-batches\{batchId}\` and the originals moved to `<game folder>\_processed\<batch name>\`.
  A file that's empty or still held open by another program at that moment is left in place.
- **Quiet period:** with automatic processing on, a batch starts once its files have gone the quiet period
  (default 90 s) without any change: a new, renamed, resized or removed file restarts it. Every batch counts
  down on its own, so several batches can be waiting and starting at once; matching itself is one shared
  queue. After a restart, waiting batches start their quiet period over. Files that land in a batch's folder
  after it has started (or were left behind because they were locked) form a new batch named `Name (2)`.
  If a waiting batch's files are removed before it starts, the batch disappears.
- **Automatic processing:** on by default. Turn off **Process batches automatically** (`AutoProcess` in
  `scan-folder-settings.json`) and each batch waits as *Waiting to run* until someone clicks **Run** on the
  Scan page.
- **Originals:** kept in `_processed` by default; clearing it out is up to you. Turn on **Delete originals
  when a batch is closed** (`DeleteOriginalsOnClose`) to delete a batch's originals (each item's
  `ProcessedPath`) when it's committed or discarded, plus any folders under `_processed` that leaves empty.
- **Duplicates:** every picked-up file is SHA-256 hashed (`ScanBatchItems.ContentHash`). A file byte-for-byte
  identical to an open or committed item of the same game (scanner software re-saving a run) is recorded as
  a `Duplicate` row: no stored image, never matched or committed; the original is still moved to
  `_processed`. The batch page folds them into repeated runs ("0001–1000 repeat 0001–1000"). A batch that
  holds only duplicates closes itself as Discarded as soon as it starts.
- **Review:** the **Scan** menu item shows how many batches nobody has opened yet, and the Scan page lists
  every batch with its progress. **Open** claims a batch for you; anyone else sees "In review by …" and can
  only look. The owner (or an admin) can **Release** it; an admin can **Take over**. Edits are saved on the
  server, so a batch can be continued from another browser. **Add confirmed cards** commits from the
  server's copy (site write access applies, as for normal scans); the batch closes when nothing is left.
- **Retention:** images of committed or discarded batches are deleted after the retention period (default
  14 days).
- **Matching** runs in the background with **Images matched at once** (`MatchWorkers`, default 2, at most the
  server's logical processors) images in flight, for every batch (watched folders, Save as batch, zip
  uploads). Only the matcher's short catalog lookup takes turns, so the OCR runs in parallel. It is
  CPU-bound; each worker adds only ~10 MB. Measured on a 6-core/12-thread Ryzen 5 5600G (150 scans): 1
  worker 43/min, 2 → 62, 4 → 115, 6 → 132. The settings card suggests a third of the logical processors
  (1–4), leaving the rest to SQL Server, web requests and interactive scans. An unfinished batch carries on
  after a restart.
- API: `GET /api/scan/batches` (+ `/count`, `/{id}`, `/{id}/items/{itemId}/image`), `POST /run`, `/{id}/claim`,
  `/release`, `/commit`, `/discard`, `/items/remove`, `/items/rematch`, `PUT /{id}/items`. Settings:
  `GET|PUT /api/settings/scan-folders` (admin).
- Assumes **one** app instance: a web garden or several servers would each watch the folders.

### Zip uploads (Scan ▸ Upload zip)

Scans made away from the server (another shop, a laptop) can be sent as one zip instead of image by image.
Each top-level folder in the zip becomes a batch named `<batch name> / <folder>` (loose files: `<batch name>`,
which defaults to the zip's name); a single folder wrapping everything is looked through. Needs the
**Upload zip batches** permission (`scan.upload`, Administration ▸ Roles).

- **Limits:** a zip of at most **4 GB**, unpacking to at most 16 GB; images over 30 MB are skipped. The
  browser checks the size first; the server checks again and also refuses when the data drive has less free
  than about twice the zip plus 1 GB.
- **In pieces:** the zip is sent as 16 MB pieces (`PUT /api/scan/batches/zip/{id}?offset=`), which fits under
  IIS's default request limit (`maxAllowedContentLength` 30,000,000) and Cloudflare's 100 MB per request, so
  it works through the [Cloudflare Tunnel](#reach-it-from-the-internet-cloudflare-tunnel) and on the LAN with
  no `web.config` change. A piece that starts at or before what the server has overwrites from there (resends
  are harmless); a gap answers 409 with `received`. An upload that stops is kept for a day: choosing the same
  zip again (same name and size) resumes it.
- **On disk:** `{DataDirectory}\scan-uploads\{id}\upload.zip` + `upload.json`. Once all of it has arrived it
  is unpacked in the background, straight into `scan-batches\{batchId}\` (entry names are never used as
  paths); non-images and system files (`__MACOSX`, `._*`, `Thumbs.db`, `_`/`.` folders) are skipped,
  duplicates set aside as above. Each batch is released (Matching, unclaimed) as soon as its folder is in,
  then the zip is deleted. A restart mid-unpack resumes: released batches are kept, the half-made one is
  redone. Upload records are purged a day after their last activity.
- API: `GET /api/scan/batches/zip` (your uploads), `GET /limits`, `POST` (start), `PUT /{id}?offset=`,
  `POST /{id}/finish`, `GET /{id}`, `DELETE /{id}`.

#### Diagnostics file

**Diagnostics** on a batch (Scan batches panel or the batch page, `scan.view`) writes one zip for sending to
the developer: the stored scans, the normalized image the matcher read, catalog art of the matched and
corrected cards, `items.json`/`items.csv` (stored match, correction, outcome, copy edits), `manifest.json`
(version, OS, the batch's match settings and scanner profiles) and a `report.html`. Optionally it matches every
image again and records the matcher's log for each, debug lines included (a `MatchTrace` logger provider that
only writes while a capture is active, so console and file logging are unchanged). Prices, notes and tags are
left out. Written in the background to `{DataDirectory}\scan-diagnostics\` and deleted after a day. API:
`POST /api/scan/batches/{id}/diagnostics`, `GET /api/scan/batches/diagnostics/{job}`, `GET …/{job}/download`.

### Keep the app running (IIS)

Folders are only watched — and scheduled catalog updates only run — while the app is running. By default IIS stops an idle app and starts it on the
next request, so scans would sit unnoticed until someone opens the site. To keep it running:

1. Install the IIS **Application Initialization** feature.
2. On the app pool: **Start Mode** = `AlwaysRunning`, **Idle Time-out** = `0`. Consider turning off the
   periodic recycle, or schedule it for a quiet time.
3. On the site/application: **Preload Enabled** = `True`.

Folders are rescanned when the app starts, so anything saved while it was stopped is still picked up.

## Import into a location (all-or-nothing)

A location's page has an **Import** button that takes a collection CSV (OmniCard, TCGplayer, Moxfield or
ManaBox) or a Moxfield / Archidekt deck URL and adds every line to *that* location. It's stricter than the
Import / Export page:

- **No location choice.** Every card goes into the current location, whatever location the file names.
  Binder page/slot positions from the file are dropped, so the cards arrive unplaced. A deck-box section is
  kept only when importing into a deck box.
- **No duplicate skipping.** Every line is imported, even if you already own that card.
- **One record per physical card.** A line with quantity 4 creates 4 separate lots of 1, so each copy can
  be placed, listed or moved on its own.
- **All or nothing.** Every line has to parse cleanly and match a real catalog card before anything is
  written. Rows with an ID (OmniCard, ManaBox) are checked by ID. Other rows are matched by name plus
  set/collector number (TCGplayer by set name). A location fixed to a game (every deck box, and any binder/box given one) rejects other games. If any line
  fails, including an unrecognized condition or a bad quantity, nothing is imported. The user sees every
  problem, with its CSV row number, card name and a fix.

A printing that isn't in the catalog is imported as another printing of the same card, as the lenient URL
import does, and the success message lists those lines.

- API: `POST /api/import/location/{id}/csv` (multipart `file`) and `POST /api/import/location/{id}/url`
  (`{ url, condition }`), both `ImportRun`. A rejected import returns **422** with
  `{ error, errors: [{ row, card, message }] }`.
- CSV quantities are now read on every import (`Quantity` for TCGplayer/ManaBox, `Count` for Moxfield). The
  OmniCard export writes a `Quantity` column, so a stacked lot round-trips.

## Lists: print and put away

Each list on the Lists page shows how many copies of every line are already **owned**. Owned means the
same printing and finish (foil / non-foil) in a site you can read. With the list's **card language** set
to *Any language* (the default), a copy of that printing in any language counts (MTG matches set +
collector number, One Piece ignores the `@lang` suffix). Set a language to count only copies in it. A copy
that's flagged missing or traded doesn't count. Neither does one that's listed for sale or kept in an
**ignored location**, not even a card added from that very lot. The row shows those copies as "+N
ignored". Otherwise a card added from the collection always counts its own copy.

- **Ignored locations** (a sales binder, a deck in use, a whole site…): lists never count or pull cards
  from them, and decklist checks skip them too. Toggle one from its ⋮ menu on the Locations page
  (*Ignore for lists*). Toggle many at once in **Locations ▸ Ignored locations…**, which is also linked
  from *Put cards away* and *Find in collection*. That dialog groups locations by site and type, with a
  tick-box per site and per type. Ignored locations get an *Ignored* chip on the Locations page. *Find in
  collection* still lists their copies, greyed out with the reason (*Ignored location* / *Listed for
  sale*), and they can't be chosen. Stored as `StorageContainer.ExcludeFromDeckCheck`; bulk API
  `PUT /api/locations/ignore-for-lists` with `{ ids, value }` (`LocationsEdit`, write access to every
  location's site).

- **Card language**: chosen when importing a list and changeable on the list. New cards created when
  putting the list away use it, on that language's catalog row when the catalog has one. With *Any
  language* they're created in English.
- **Update from URL**: imported lists remember their Moxfield / Archidekt URL. Update fetches the deck
  again and lists every change (added, removed, quantity changed) with a tick-box. Nothing changes until
  you apply the ticked rows. Removing a card that wasn't imported from the URL starts unticked. Copies
  already moved off the list by *Put cards away* aren't tracked, so an update offers to add them back.
- **Find in collection**: for cards the collection doesn't have in the exact printing, it lists owned
  copies of other printings with the same name (in the list's language), with suggested amounts. Approved
  copies replace the missing ones on the list as stand-ins (shown with a swap icon). A later update from
  the URL counts a stand-in toward the card it replaces.

- **Print ▾**: the whole **list** (quantities, owned counts, prices, totals), a **pick list** (the owned
  copies to pull, grouped by location in section/page/slot order) or a **buy list** (what's missing, with
  prices). Every print has tick-boxes.
- **Put cards away**: choose where the **owned** cards go and where the **new** cards go (picking one fills
  in the other if it's still empty). Then click **Move owned**, **Add new** (new lots in the chosen
  condition) or **Move & add** to do both at once. Moving splits a larger stack so only the needed copies
  move. Done copies come off the list, and an emptied list is deleted. After a move-only run, any shortfall
  stays on the list as *to buy*, so the copies you just moved aren't counted against it again.
- API: `GET /api/lists/{id}/print.pdf`, `/pick-list.pdf`, `/buy-list.pdf` (`ListsView`), and
  `POST /api/lists/{id}/fulfill` with `{ moveToContainerId?, addToContainerId?, condition }`
  (`ListsCommit`). It needs write access to both targets and to every site an owned copy moves out of.
  Both targets are checked first, including deck-box game locks, so a rejected request changes nothing.
  `PUT /api/lists/{id}/language` (`{ language }`, null = any), `POST /api/lists/{id}/update-preview`
  (`{ url? }`) then `/update-apply` (`{ url, rows }`), and `POST /api/lists/{id}/substitutes` then
  `/substitutes/apply` (`{ substitutions: [{ itemId, lotId, quantity }] }`).

## Sites

A **site** is a MAJOR physical location — a home, a shop, a storage unit — that contains many child
storage locations (binders, boxes, deck boxes). It is *not* a shelf, a binder or a box; it's the place
those things live. The hierarchy is **Site ▸ Location ▸ Card**, and every location belongs to exactly
one site.

Use sites when several people share one OmniCard database. Example: *Andrew's House* and *Partner's
House* are two sites; the children's role can **read** Andrew's House but sees nothing of Partner's
House, and Partner's account doesn't see the children's own site.

- **Default site.** Every database has one Default site (id 1, seeded by the `AddSites` migration). It
  is **always visible and writable for every signed-in user** (normal section permissions still apply),
  holds the system **Bulk** location, and is where new locations land unless another site is chosen.
  It can be renamed but never deleted. The migration assigned every pre-existing location to it.
- **Administration ▸ Sites** (administrators only) creates, renames, describes and deletes sites
  (deleting moves the site's locations — with their cards — to a site you choose), and sets **who can
  see each site**: per **role** and per **user**, `None` / `Read` / `Write`. A user's level is the higher
  of their own grant and their role's grant; administrators always see every site. Changes apply on the
  user's next request (no re-login).
- **Read** = browse and search the site's locations and cards, export them, and add them to lists.
  **Write** = also change them (edit/move/delete cards, scan or import into its locations, edit binders,
  create/rename/delete locations in it, put lists away into it).
- **Site selector (top bar):** next to the game selector once a user can see more than one site —
  *All Sites* (every site you can read, the default), then *Default*, then the other sites. Remembered
  per user (user preference `site`). The Collection (list, grouping, Site column), Sets (owned counts),
  Locations, Inventory (store products, valuation, lots, Receive), Buy List and Sales (Orders, Listings, Kiosk
  queue, pick list), Intake, Lists and the Dashboard (totals, breakdowns and card-search widgets; SQL widgets
  run their own query) follow it. The search language has `site:` (site name;
  `site="…"` exact) too. View-only locations show a lock and their actions are hidden. Locations can be created in, or moved to (*⋮ ▸ Move to site…*), any site you can
  write to.
- **Enforcement** is server-side: collection search/export, set checklists, location lists, binders,
  decklist checks, lists, trades, sealed-product inventory and scan/import commits only see readable
  sites (an unreadable location/card/lot answers **404**), and writes need write access to every site
  involved (**403** otherwise) — `RequireSiteAccessAttribute` + `RequestSiteAccess` → `SiteAccessService`.
  A sealed product with no lots stays visible to everyone; one whose lots are all in unreadable sites is
  hidden.
- **Sales.** A listing belongs to its copy's site. An order has its own `Order.SiteId` (migration
  `AddOrderAndKioskSites`: existing orders take the site most of their copies sit in, else the default
  site); a new or imported order starts at the chosen site (default: the default site) and an order with
  no lines moves to the site of the first copy added. Order list, listings grid, pick list PDF, ship-scan
  matches and the kiosk queue show readable sites only; every per-order endpoint checks the order's site
  (`[RequireSiteAccess(Order = …)]`, `OrderLine`, `Listing`), listing changes check the copy's site, and the
  order editor's sellable search offers only copies in writable sites. Each site has its own **for-sale
  location** (`sales-settings.json` `SiteForSaleLocationIds`; the pre-sites `ForSaleLocationId` counts only
  for its own location's site): picking moves a copy to its own site's, and refuses when that site has
  none. Customers and store credit stay shared across sites. The order editor's search (`GET
  /api/orders/sellable?siteId=&onlySite=`) lists the order's site first and names other sites.
- **Intake, lists, dashboard.** Each site has its own **intake location** (`intake-settings.json`
  `SiteLocationIds`; the pre-sites `LocationId` counts only for its own location's site): the counter buys
  at the picked site (`siteId` on quote/accept) and refuses a site without one. An intake records its
  `SiteId` (migration `AddIntakeSite`, backfilled from its location); the history shows readable sites
  only. Lists count, print, export and put away owned copies at the picked site (`siteId` on every
  `/api/lists/{id}/…` read and on fulfill). Dashboard totals and breakdowns count readable sites only, with
  **Holdings by site** / **Sales by site** breakdowns (`site`, `salesSite`).
- API: `GET /api/sites` (the caller's visible sites + access level); admin-only `POST/PUT/DELETE
  /api/sites[/{id}]` (`DELETE ?moveToSiteId=`), `GET/PUT /api/sites/{id}/grants`;
  `PUT /api/locations/{id}/site`; `siteId` query param on `GET /api/locations`, `GET /api/collection`,
  `GET /api/sets/owned`, `GET /api/sets/{game}/{set}[/wantlist.pdf]`, `GET /api/export/collection`,
  `GET /api/inventory/products`, `GET /api/inventory/valuation`, `GET /api/inventory/products/{id}/lots`,
  `GET /api/buy-list`, `GET /api/orders`, `GET /api/listings[/details]`, `GET /api/listings/picklist.pdf`,
  `GET /api/kiosk-queue[/count]`, `GET /api/settings` (that site's for-sale location),
  `GET /api/intake[/settings]` and the `/api/lists/{id}/…` reads; `siteId` in the body of
  `POST /api/locations`, `POST /api/orders`, `PUT /api/orders/{id}` (moves it),
  `POST /api/orders/import/commit`, `POST /api/listings/search`, `PUT /api/settings`,
  `PUT /api/intake/settings` and `POST /api/intake/quote|accept`.
- Deleting a site moves its locations, orders, kiosks, intakes, Buy List entries, Buy List set-aside
  settings, and for-sale and intake locations to the chosen site.

## Box lanes + merging locations

A **box** or **display case** can be split into named **lanes** (the rows of a long box). Each lane has its
own game (a hard rule) and default sets (a search default), and an optional **rule** — a strict
collection search (tag-rule syntax) that sends matching *new* cards (scans, imports, Add card) to it.
A copy's lane is its `InventoryLot.Section`, so it already appears on pick lists, fulfillment, deck
put-back reports, the kiosk queue and CSV import/export. A location with one lane stores no
`StorageLane` rows and behaves exactly as before. Applied by the `AddStorageLanes` migration.

- **Placement.** Every card-in path asks `LanePlacer.SectionFor` for the copy's lane: a chosen lane must
  exist and take the game (409 otherwise); none = **Automatic** — the first lane whose rule matches, else
  the first rule-less lane that takes the game. A copy of a multi-lane location is never laneless.
- **Location page:** lane chips (`?lane=` narrows the list, Add card and Import), a **Lane** column,
  **Group by ▸ Lane**, **Move to lane**, lane labels (QR → the lane's view), **Audit this lane** and
  **Move to its own location…**. Search: `lane:2` (exact name).
- **Merge** (Locations ▸ Select ▸ **Merge…**): folds 2+ boxes / display cases of one site into one kept
  location, each source (or each lane of a source) becoming a lane. Cards, sealed lots, deck origins,
  listings, intakes, scan batches, saved views and the kiosk / for-sale / intake / Buy List set-aside /
  scan-folder settings are repointed to the kept location; the others are deleted. Needs
  `locations.edit` + `locations.delete`. Irreversible — move a lane out to undo part of it.
- API: `GET|PUT /api/locations/{id}/lanes`, `POST /api/locations/{id}/lanes/{laneId}/split`,
  `POST /api/locations/merge/preview` + `/merge`, `POST /api/scan/lane-suggestions`; `lane` on
  `POST /api/scan/commit`, `/api/scan/batches/{id}/commit`, `/api/scan/audit-commit`, the location CSV
  (form field) and URL imports.

## Saved views

The Collection page, every location page and the **Sales ▸ Listings** grid have a **view button** beside
the search box that saves
the list's layout: search query, sort, rows per page, *Stack duplicates*, hidden columns + column
order (the **Columns** toolbar button; the grid's community edition can't drag-reorder), table row
grouping (`groupColumns`, the **Group by** toolbar button), and on a location page table/stacked
display + the stacks' *Group by*.

**Row grouping** nests the card table by Set / Rarity / Condition / Language / Foil / Game (All Games
only) / Location (Collection page only) / Listing status, outermost first. The grid's community edition
has no row grouping, so the server does it: `POST /api/collection/grouped` (`CollectionGrouping`)
groups the whole filtered set, flattens it to header + card rows and pages that sequence (headers carry
copies + market value; a page starting mid-group repeats its headers as *continued*). It loads and prices
the whole filtered set per request, like a market-price sort. Groups open expanded; collapse state
(*Collapse all*, per-group toggles) is per visit and not saved.

- **Scope:** a view belongs to one page — the Collection page, one location, (admin-shared only) *all
  locations*, or the Listings grid (page `Listings`) — and to a game key: one game, the *All Games* selection (`all`), or any game. Personal
  views are private; administrators can publish **shared** views everyone can pick (read-only to others).
- **Defaults:** a page opens with the user's default for the selected game → their any-game default →
  everyone's default (admin-set, shared views only; a location's own beats an *all locations* one) →
  the built-in layout. Setting an any-game default also clears that page's default for the game on
  screen. `?view=<id>` in the page URL opens a specific view (switching the game if it belongs to another).
- **Copy to other locations…** copies a location's view (overwriting same-named views) and can make it
  the default there.
- Storage: `SavedViews` + `SavedViewDefaults` tables (migration `AddSavedViews`; layout JSON in
  `StateJson`). Views cascade with their user/location; deleting a user or location also drops their
  default rows (`SavedViewService.RemoveUser/RemoveLocation`).
- API (`ViewsController`, needs `collection.view` / `locations.view` / `sales.listings.view` for the
  page + site read access for location views): `GET /api/views?page=&containerId=&game=`, `GET/PUT/DELETE /api/views/{id}`, `POST /api/views`,
  `PUT/DELETE /api/views/{id}/default?page=&containerId=&game=&everyone=`, `POST /api/views/{id}/copy`.

## Listings grid

**Sales ▸ Listings** lists every active (Listed / Picked) listing in a grid that works like the
Collection grid: one search box, server-side sort over the whole result, paging, **Columns**, **Group by**
and saved views. Each row carries the card's current per-copy **market price** (looked up live from the
game's catalog, like the Collection page) and **vs Market** (listed − market, with the percentage;
cards without a market price sort last). A summary above the grid totals listings, copies, listed value
and market value over every match.

- **Search:** the collection search syntax (singles only, as every listing is a single) plus the listing
  tokens `channel:manual|tcgplayer|ebay` and `status:listed|picked` (repeat a field to OR, `-` to
  exclude). The **Channel** / **Status** boxes just write those tokens into the search, so saved views
  keep them. An unknown value matches nothing.
- **Grouping:** Channel / Listing status / Set / Rarity / Condition / Language / Foil / Game (All Games
  only) / Location; headers carry copies + market value.
- **Actions:** row click = edit; per-row pick / edit / eBay / unlist; **Select** mode bulk **Mark picked**
  and **Unlist** (one request per lot, so eBay quantities stay in step); **Mark all picked (N)** picks
  the Listed matches of the current search.
- Listings are few next to the collection, so the endpoint loads and prices every match per request and
  sorts/groups/pages in memory (`ListingGrid`).
- API: `POST /api/listings/search` (`ListingSearchRequest`: `game`, `q`, `skip`, `take`, `sort`, `dir`,
  `groupBy`, `collapsedByDefault`, `toggled` → `ListingSearchResultDto`), needs `sales.listings.view`.
  `GET /api/listings/details` (the old flat list) is still served.

## Pricing rules and reprice

**Settings ▸ Pricing Rules** (permission `sales.pricing.manage`, both editions) holds per-game rules
that turn market / low prices into selling prices: percent, condition and foil adjustments, floor and
ceiling, a price ending. The first matching rule decides. **Reprice** on Sales ▸ Listings and
Inventory previews the changes, then applies the ticked ones:

- **eBay** prices are pushed with the Inventory API's `bulk_update_price_quantity` (price only, no new
  scope needed); auctions are skipped.
- **TCGplayer** listings change in OmniCard only. TCGplayer has no seller API for new apps, so the run
  lists them to type in on TCGplayer by hand.
- A price set by hand is **locked** and left alone unless the reprice is told to include locked prices.
- **Automatic reprice** (`pricing-settings.json`, carried in Personal backups and transfers) runs after
  each scheduled catalog update for the ticked sites: Manual + eBay listings and optionally sealed shelf
  prices, never locked prices, each move capped at the set maximum change (20% by default). Every run
  is logged under **Recent reprices**.
- The counter prices unlisted singles with the rules (falling back to market × condition).
- API: `/api/pricing/rules`, `/rules/order`, `/rules/preview`, `/settings`, `/reprice/preview`,
  `/reprice/apply`, `/runs`.

## Reports and register shifts

**Reports** (`/reports`, permission `reports.read` — not a `*.view` permission, so the Viewer role never
sees costs and margins) reads sales, payments and stock for the top-bar site: net sales before tax, cost,
margin and profit by day/week/month and by channel/site/game/category/department/cashier; sales by
department (`/api/reports/departments`, `departments.csv`); payments by tender;
stock aging (30/90/180/365 days); sealed stock; and a **Daily journal** CSV for the accountant. Days split
at midnight in the server's time zone. A line counts when its stock went out, returns on the day they
came back, and gift cards sold aren't sales. API: `/api/reports/sales`, `aging`, `sealed`, `journal.csv`.

**Customer purchases** (both editions, no migration) answers "who bought what": one row per order line,
searched by customer (name, email, phone, TCGplayer username) and/or product (name, set or a whole UPC),
with optional order dates and an order filter (all but cancelled by default). Open counter carts never show;
voided sales and returned copies are marked; an imported order without lines is one row. Filtered, sorted
and paged in SQL. API: `GET /api/reports/customer-purchases`. On screen only (no PDF/CSV).

**Accounting export and sales tax** (OmniCard Server; permission `reports.financials`, migration
`AddAccountingExports`): Reports ▸ Accounting export turns sales, payments, store credit, gift cards, inventory
and register counts into balanced journal entries per day, month or register shift, as a QuickBooks Online,
Xero or generic CSV. Accounts are mapped on Administration ▸ Accounting (`settings.edit`). Exported dates are
remembered, and exporting them again asks first. Reports ▸ Sales tax sums the tax due by site and rate,
department and exemption, with marketplace-remitted sales apart (CSV and PDF). API: `/api/accounting`
(`chart`, `journal`, `journal.pdf`, `exports`, `sales-tax`, `sales-tax.csv`, `sales-tax.pdf`).

**Pick reports** (both editions, migration `AddPickReports`): items ticked on Stock aging become a saved pick
report with a short code (`PK-7KQ2MX`) and a printable sheet carrying the code as a Code 128 barcode
(`GET /api/pick-reports/{id}.pdf`). Reports ▸ Pick reports opens one by code (typed, or scanned with a
keyboard-wedge scanner) and checks its lines off: move the copies to a location, confirm where they already
are, or skip them (`POST /api/pick-reports`, `GET /api/pick-reports/find?code=`, `POST …/{id}/verify`,
`…/{id}/reset`). Reading and making them needs `reports.read`; moving copies also needs `collection.edit`
(cards) or `inventory.edit` (sealed).

**Register** (OmniCard Server; `/register`, permission `sales.counter.sell`): a touch point-of-sale over the
same server carts as Sales ▸ Counter (a sale started on one carries on on the other in the same browser).
A USB/Bluetooth keyboard-wedge barcode scanner works with nothing focused: a fast burst ending in Enter/Tab
is looked up exactly (`GET /api/counter/barcode?code=&siteId=`: a card label link or a UPC, leading zeros
ignored, never a name search; the oldest lot with a free copy is rung up), while keys typed into a box or a
dialog are left alone. **Ring up by department** sells anything without a stock record: an active
department (`GET /api/counter/departments`), a typed price and quantity, an optional note
(`POST /api/counter/carts/{id}/ad-hoc`). Such a line (`OrderLine.IsAdHoc`, migration `AddAdHocOrderLines`)
has no lot or product, is taxed at its department's rate, takes nothing out of stock, counts under its
department in reports (no cost), and can be refunded but never restocked. OmniCard Personal has no Register:
`sales.counter.*` are Server-only permissions and the API is `[ServerEditionOnly]`.

**Customer tabs** (OmniCard Server; `sales.counter.sell`): a parked ticket can be paid bit by bit, in any tender
(checks included), over any number of visits and register shifts (migration `AddTabPayments`). Each payment
belongs to the shift that's open when it's taken; stock, sales figures and earned reward points wait until
the sale is completed. Tickets with money on them are never purged (others are after a day). Payments are
append-only: voiding one, giving back what's over the total or voiding the ticket writes negative payments
(`sales.counter.refund`, or a manager's approval at a register). API under `/api/counter/carts/{id}`: `park`,
`payments`, `payments/{paymentId}/void`, `refund-excess`, `tab.html|pdf` (the OPEN TAB slip),
`DELETE ?voidPayments=true&reason=`. Cart changes take `?revision=` (the cart's `revision`) and answer 409 when
another register changed the ticket first.

**Register shifts** (OmniCard Server; permission `sales.counter.shift`): Sales ▸ Counter opens a site's
register with a cash float, records payouts, drops and cash paid in, and closes it with a blind count of
the drawer. Every payment taken at the site while it's open (counter sales, manual-order payments,
refunds) belongs to the shift, so the drawer's expected cash is float + cash taken − cash refunds + paid
in − payouts − drops. Closing stores the expected and counted cash; the Z report prints on the receipt
printer (`/api/counter/shifts/{id}/report.html|pdf`, roll width from the Receipts settings). Optional
per site: **Open register to sell** (`counter-settings.json`) refuses counter payments and cash refunds
while the register is closed. Shifts are listed on Reports ▸ Register shifts. API: `/api/counter/shifts`
(`current`, `open`, `{id}/cash`, `{id}/close`, `{id}`).

## Departments

**Administration ▸ Departments** (admins; both editions) lists the store's departments, seeded with TCG
Singles, TCG Sealed, Accessories & Supplies, Graded / Slabs, Events & Tournaments, Board Games & Tabletop,
Snacks & Drinks, Bulk & Lots and Other / Miscellaneous (migration `AddDepartments`). Any can be renamed (the
seeded ones keep an internal key), reordered, archived (not TCG Singles/Sealed) or, if unused and custom,
deleted. A sealed product picks one in its editor; products without one count under TCG Sealed (singles:
TCG Singles). On OmniCard Server a department can charge its own tax rate at every site (0 = exempt) instead
of the site's; completed sales keep each line's department, rate and tax. API: `/api/departments`.

## Reward program

**Administration ▸ Reward Program** (admins; OmniCard Server only; off until turned on) gives named customers
points for what they buy. Each department has its own dollars per point (or the default, or nothing); points
come from the department's total on the sale after discounts and redeemed points and before tax, rounded
down, times the customer's level multiplier. Levels (lifetime or rolling points or spend) are reached
automatically after a sale, with a one-time bonus and an optional bonus per sale. Points are a payment
method (**Reward points**) at the Counter, the Register, pre-order pickups and manual orders: 100 points pay
$1.00 by default, and they never pay tax. Refunds and voids give back points that paid and take back points
that were earned, below zero if they were already spent (**Points can go below zero**, on by default; off, the
rest is let go). A
customer's points, level and history are on **Sales ▸ Customers**; adjusting points (with a reason) or
setting a level needs `sales.customers.credit` and writes an audit event. Counter sales and pickups earn
when paid, manual orders when first shipped or completed; TCGplayer, eBay and walk-in sales never do.

Settings live in `reward-settings.json` in the data directory; department rates, levels and the points ledger
are in the store database (migration `AddRewardProgram`). API: `/api/rewards` (+ `status`, `levels`,
`levels/{id}`, `levels/order`), `/api/customers/{id}/rewards` (+ `adjust`, `level`),
`/api/counter/carts/{id}/points`, `/api/orders/{id}/rewards`.

## Purchasing (suppliers, purchase orders, receiving)

**Purchasing** (`/purchasing`, both editions; permissions `purchasing.view`, `purchasing.manage`,
`purchasing.receive`) orders sealed product from distributors. Suppliers are shared; a purchase order
belongs to a site (top-bar site picker, site grants apply) and goes Draft → Ordered → Partly received →
Received (or Cancelled / closed short). Receiving (by line, or by scanning a UPC; leading zeros ignored)
puts the copies into the order's receiving location or another place at its site as a lot costed at
**landed cost** — unit cost plus shipping and fees shared by ordered value — with an Acquire movement and
tag rules. More than ordered needs a confirmation. **Reorder levels** (per sealed product and site:
reorder at, order up to, optional supplier) feed **Low stock** (suggested = order up to − on hand − on
order) and **Reorder**, which fills one draft per site + supplier at the last price paid. A **Low stock**
dashboard widget shows the same list. API: `/api/purchasing/suppliers`, `orders` (+ `{id}/lines`,
`ordered`, `cancel`, `close`, `receive`), `products`, `products/{id}/reorder/{siteId}`, `low-stock`,
`reorder`.

## Open product and write-offs

**Open product** (`/open-product`, both editions; permission `inventory.open`) records opening sealed
product: pick the copies (barcode or search), say what was inside (products into new lots at chosen
locations, or a count of cards to scan) and the cost is shared among them, evenly or by value, to four
decimal places (lot unit costs are `decimal(18,4)`). Opening a pack gives a per-card cost that the Scan
page fills in as each card's purchase price. What a product holds can be saved for next time, and an
opening can be undone while nothing that came out has changed. **Remove from inventory** (permission
`inventory.writeoff`) takes copies out without a sale: gifts (to a customer or a named person),
giveaways, damage, losses, personal use, packs opened and not kept. Each keeps its cost and market value
for **Reports ▸ Write-offs & gifts** and the Daily journal CSV, and writes an audit event. Listed copies and copies on orders or
holds can be neither opened nor removed. Grant both permissions to existing roles after upgrading (the
Staff preset gets `inventory.open`). API: `/api/inventory/open/find`, `open/products/{id}`, `open`,
`openings` (+ `{id}`, `{id}/undo`), `lots/{id}/write-off`, `write-offs`; `/api/reports/write-offs`.

**Shrinkage** (both editions) is a removal whose reason is Stolen, Lost or Damaged: it records when it
happened and where the copies were, its cost comes off the Dashboard's realized profit (the **Realized
P&L** table lists sales − cost − fees − shrinkage), and **Reports ▸ Shrinkage** follows it by day, week or
month with CSV and PDF export. **Record shrinkage** works on a collection selection, a card, an Inventory
lot or from the report. A removal made by mistake is voided (`write-offs/{id}/void`): the copies come back
and it stops counting, but stays on record. The `AddShrinkageTracking` migration sets existing
write-offs' date to when they were recorded. API: `lots/write-off?ids=`, `write-off-targets?q=`,
`write-offs/batch`, `write-offs/{id}/void`; `/api/reports/shrinkage` (+ `.csv`, `.pdf`).

**Transfers** (`/inventory/transfers`, OmniCard Server only) move stock between two sites. The sending site drafts
and dispatches (or answers a request from the receiving site), the copies are in neither site's stock while in
transit, and the receiving site counts them in, saving progress if needed. Cost and acquired date are kept, and
nothing is booked as a sale or purchase. Copies on orders or holds can't go; listings of copies that go are ended
after a prompt. Missing copies are written off as shrinkage at cost, and managers are notified. PDFs: packing slip,
discrepancy summary. Permissions: `transfers.view`, `transfers.manage`, `transfers.receive`, `transfers.cancel` (call
back one that's on its way). A site with open transfers can't be deleted. The `AddStockTransfers` migration adds the
tables. API: `/api/stock-transfers` (+ `incoming-count`, `in-transit`, `sites`, `stock`, `{id}`, `{id}/submit`,
`/dispatch`, `/cancel`, `/find`, `/receive`, `/packing-slip.pdf`, `/discrepancies.pdf`).

## Pre-orders

**Pre-orders** (`/preorders`, OmniCard Server only; permissions `sales.preorders.view`,
`sales.preorders.manage`) reserve sealed product for a named customer before it arrives. A pre-order is a
counter order kept off the Orders board until it's picked up. Copies are set aside in booking order when a
purchase order delivery is received, when a pre-order is booked or changed, or with **Set aside stock**;
set-aside copies are reserved like any open order's. Deposits are order payments (stamped into the open
register shift). Pickup happens at the Counter (`sales.counter.sell`): tax at the site's rate then, the rest
paid like a counter sale, stock out like checkout; what isn't in yet moves to a new pre-order that keeps
its place. Cancelling can refund part of what was paid (`sales.counter.refund`). Low stock counts
pre-ordered copies as promised. API: `/api/preorders` (+ `products`, `products/search`, `{id}/items/{productId}`,
`{id}/payments`, `allocate`, `{id}/pick-up`, `{id}/cancel`).

## Store events and Google Calendar

**Events** (`/events`, OmniCard Server only; permissions `events.view`, `events.checkin`, `events.manage`) are
tournaments, prereleases and open play at a site. Customers sign up at the kiosk with their own account, or staff add
them; an entry fee goes on a parked counter ticket, and an unpaid seat is released after 24 hours (per event) or when
check-in closes. Full events can have a waitlist that moves up by itself. Published events also show on `/browse`,
read-only. Settings ▸ Events (`event-settings.json`) holds the time zone, the default hold and both switches. API:
`/api/events`, `/api/kiosk/events`, `/api/kiosk/account/events`, `/api/public/browse/events`. Tables `StoreEvents`,
`EventRegistrations` (migration `AddStoreEvents`).

**Google Calendar** (Settings ▸ Google Calendar, administrators; optional, one way):

1. In the Google Cloud console, enable the **Google Calendar API** and create an OAuth client of type **Web
   application** with the redirect URI the settings page shows (`https://<your host>/api/google-calendar/callback`).
   Google takes only `https` addresses, or `http://localhost`. Behind a proxy that ends TLS, set
   `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` and have it send `X-Forwarded-Proto`.
2. Save the client ID and secret there, connect, and pick a calendar.
3. While the consent screen is in **Testing**, Google ends the sign-in after 7 days: publish it to stay connected.

The secret and tokens are encrypted in `<DataDirectory>/web-credentials.dat`; the rest is in `google-calendar.json`. The
server needs outbound HTTPS to `oauth2.googleapis.com` and `www.googleapis.com`. Failed copies are retried.

## Dashboard widgets

The Dashboard is a grid of widgets each user can arrange: **Customize** → add, drag, resize, edit,
duplicate and remove widgets → **Save**. A user sees their own dashboard, else everyone's default
(administrators edit it with the **Everyone's default** switch while customizing), else the built-in
layout: the classic five totals over *By Game* / *By Category*, so an upgrade shows the same Dashboard
as before. Widgets never follow the game picked in the top bar, but totals, breakdowns and card searches
follow the site picked there (`POST /api/dashboard/data?siteId=`); SQL widgets don't.

| Widget | Data |
|---|---|
| **Total** | One holdings or sales total (the classic tiles, plus sales proceeds / cost / fees / items sold / shipping). Every site, as before. |
| **Breakdown** | Holdings by game or category, or sales by game. |
| **Card search** | Owned singles (not traded away) matching a Scryfall-style search in one game or all, as totals, top cards, or totals grouped by set / rarity / condition / language / foil / game / location / listing status. Needs `collection.view`; only the user's readable sites. |
| **SQL query** | One read-only `SELECT` over the main store or one game's catalog. |
| **Low stock** | Products at or below their reorder level (Purchasing). Needs `purchasing.view` or `purchasing.manage`; follows the top-bar site. |
| **Note** | Markdown text (the Help center's subset). |

Every data widget can be drawn as a number, a table or a chart (columns, bars, line, area, pie; MUI X
Charts) with per-column formats. Holdings/sales numbers are cached for 30 s server-side.

**SQL widgets.** Writing them needs the **Dashboard ▸ Write SQL widgets** permission (`dashboard.sql`;
admins hold it). Anyone with `dashboard.view` can still see the SQL widgets on everyone's default, even
in a copy in their own layout, but only while the default still contains that exact query. Each query
is checked before it runs (`DashboardSqlValidator`, Microsoft's ScriptDom T-SQL parser):

- exactly one `SELECT` (CTEs, joins, `UNION`, window functions… are fine), no `SELECT … INTO`;
- only `dbo` tables of the chosen database, with no other databases or linked servers, no `sys` /
  `INFORMATION_SCHEMA` / `sys*` views, no `OPENROWSET` / `OPENQUERY` / `OPENDATASOURCE`, and no
  locking table hints;
- never the `Users` table (password hashes and setup keys).

It then runs in a `READ UNCOMMITTED` transaction that is always rolled back, with a 30 s timeout and at
most 1,000 rows. To harden further, create a SQL login with `db_datareader` on `OmniCard` and the
catalog databases (and `DENY SELECT ON dbo.Users`), then set `ConnectionStrings:OmniCardDashboard` to
it.

- Storage: `DashboardLayouts` table (migration `AddDashboardLayouts`): one row per user plus one
  everyone's-default row (`UserId` null), layout JSON sanitized on every save and load
  (`DashboardLayoutService`). Rows cascade with their user.
- API (`DashboardController`, needs `dashboard.view`): `GET /api/dashboard/layout`,
  `PUT/DELETE /api/dashboard/layout` (own), `PUT/DELETE /api/dashboard/layout/default` (admins),
  `POST /api/dashboard/data` (one widget's data), `GET /api/dashboard/sql/schema?database=` (`dashboard.sql`).
  `GET /api/dashboard` still serves the classic totals (the MCP `collection_dashboard` tool).

## Custom SQL reports

*Reports ▸ Custom SQL reports* (`/reports/custom`, both editions) keeps shared, read-only SQL queries that
anyone with `reports.read` can run, print as a PDF (QuestPDF, `CustomReportPdfExporter`: header repeated on
every page, landscape past 6 columns unless the report says otherwise, page numbers) or save as CSV.
Writing, running your own SQL, the schema browser and saving/changing/deleting reports need the
**Reports ▸ Write custom SQL reports** permission (`reports.sql`; admins hold it).

Queries run through the same runner as SQL widgets (`DashboardSqlRunner`), against the main store or one
catalog, in a transaction that is always rolled back, with this feature's own limits
(`CustomReports:MaxRows`, default 5,000; `CustomReports:TimeoutSeconds`, default 15):

- **OmniCard Server (T-SQL):** `DashboardSqlValidator`, as for SQL widgets (one `SELECT`, `dbo` only, no
  `Users`). Set `ConnectionStrings:OmniCardReports` (or `OmniCardDashboard`) to a `db_datareader` login to
  harden further.
- **OmniCard Personal (SQLite):** `SqliteQueryValidator` (one `SELECT` / `WITH` / `VALUES`, no writing or
  administrative keyword), then the files are opened read-only and SQLite's own authorizer
  (`SqliteReadGuard`) refuses anything but reading columns, built-in functions and a few schema pragma
  functions — and any read of `Users`.

- Storage: `CustomSqlReports` table (migration `AddCustomSqlReports`); the author is kept by id + name
  without a foreign key.
- API (`CustomReportsController`, needs `reports.read`): `GET /api/reports/custom` (reports, limits,
  databases, dialect), `GET /api/reports/custom/{id}`, `POST /api/reports/custom/run`,
  `POST /api/reports/custom/export` (`format`: `pdf` | `csv`); with `reports.sql`: `POST`, `PUT /{id}`,
  `DELETE /{id}`, `GET /api/reports/custom/schema?database=`, and `run`/`export` with SQL of your own.

## Tag rules

Administrators define per-game **tag rules** under *Administration ▸ Tag Rules*: a search query plus
the tags to add. Rules are **additive only** (they never remove a tag).

- **Scans:** the Scan page (and batches/audits, which reuse it) asks `POST /api/scan/tag-rules` for each
  matched card's rule tags and pre-fills them, marked, for review; a removed rule tag stays off that card.
  It re-checks a card when its identity, finish, condition, language or the game changes, and holds the
  commit until every card is checked. *Apply tag rules* in the action bar turns this off (per browser).
  The commit itself doesn't re-apply rules (`ScanCommitRequest.ApplyTagRules` is false), so what was
  reviewed is what's saved.
- **Imports** (CSV, deck URL, location import, list *Add new*, location *Add card*, binder pocket add
  from the catalog) apply the enabled rules to the new lots right after they're saved
  (`TagRuleService.ApplyToNewLots`) and report `ruleTagged`. A rule failure is logged, never fails the
  import.
- **Run now** applies one rule to every owned card it matches, across every site, after a preview
  (`POST /api/tag-rules/preview`).
- **Validation is strict** (`TagRuleQueryValidator`): unknown fields and `is:` flags are errors (the
  search box would treat them as a name search), and rules can't use `loc:`, `tag:`, prices or `date:`.
- Storage: `TagRules` table (migration `AddTagRules`; tags as a JSON array of names, so a rule can name
  a tag that doesn't exist yet). API (`TagRulesController`, admin only): `GET/POST /api/tag-rules`,
  `PUT/DELETE /api/tag-rules/{id}`, `POST /api/tag-rules/validate`, `POST /api/tag-rules/preview`,
  `POST /api/tag-rules/{id}/run`.

## Scan validation

The Scan page (and batches/audits) has a **Validation rule** box: a search query every scanned card should
match. **Validate** checks the whole list (not just the filtered view) with `POST /api/scan/validate`;
cards that don't match — and scans with no identity — get a red frame plus a *Failed validation* chip, and
a *N failed* button filters the list to them. Each run clears the previous results first; nothing re-checks
automatically. Queries use the strict `TagRuleQueryValidator` with `tag:` allowed (no `loc:`, prices or
`date:`), and are matched in memory like tag rules on unsaved scans (`ScanValidationService`).

Saved rules are per game and shared: `ScanValidationRules` table (migration `AddScanValidationRules`,
unique by game + name; saving an existing name replaces it). API (`ScanValidationController`):
`GET /api/scan/validation-rules?game=` and `POST /api/scan/validate` need `scan.view`;
`POST /api/scan/validation-rules` and `DELETE /api/scan/validation-rules/{id}` need `scan.commit`.

Related: collection search now resolves every MTG catalog field (`kw:`, `pow`, `f:`, catalog `is:` flags…)
against the printings you own (`IGameFieldResolver.ResolveFieldCardIds(…, candidateIds)`), and an unknown
`is:` flag matches nothing instead of everything. The matching ids travel as one JSON parameter
(`EF.Parameter`). A catalog field under `or`/negation is evaluated in memory instead
(`CollectionQueryBuilder.ApplyInMemory`): SQL Server re-reads the JSON list per row there, which timed out
on a ~50k-card collection; in memory it takes ~2 s.

## Order CSV import

**Sales → Orders → Import CSV** creates orders from a CSV using a reusable column-mapping **template**.
The built-in **TCGPlayer Shipping Export** template ships pre-mapped to that file's columns and is the
default. You can adjust the mapping per import and **Save as template** to store a custom layout for a
different marketplace's export.

Flow: upload the CSV → the dialog reads its headers → map each order field to a column (Order Number is
required; it's the dedup key) → preview the resolved rows (new vs. matched customer, duplicate orders
already imported) → import the selected rows. Import is **idempotent**: rows whose order number already
exists are skipped, and customers are matched/reused by name + postal code.

Imported orders are **header-only**: they capture the customer, channel, order number/date, shipping fee,
tracking/carrier, and the aggregate item count + product value (`ImportedItemCount` / `ImportedProductValue`).
They are **not** backed by inventory lots, so importing does not decrement stock.

- API: `POST /api/orders/import/{headers,preview,commit}`, template CRUD under
  `/api/orders/import/templates`, field list at `GET /api/orders/import/fields`.
- Custom templates persist to `<DataDirectory>/order-import-templates.json`; built-ins are merged in at
  read time and can't be edited or deleted.

## Ship by scanning labels

The **Ship** page (`/ship`) marks orders shipped by scanning each package's shipping-label barcode (phone
camera, desk webcam, or a keyboard-wedge handheld scanner typing into the tracking box). With **Auto-ship**
on, a single open (Created/Packed) match ships immediately; otherwise each waits for **Mark shipped**.
Shipping goes through the same `OrderService.SetStatusAsync` as a kanban drag, into the first lane whose
behavior is Shipped. The order drawer's **Scan label** button fills **Tracking** the same way.

- Matching (`TrackingNumbers` in `OmniCard.Shared/Sales`) compares normalized values (upper-case
  alphanumerics) by equality or suffix (≥ 10 chars), so USPS IMpb barcodes (`420` + ZIP + tracking) and
  FedEx's 22/34-digit barcodes match the bare tracking number. Done in memory over non-cancelled orders.
- API: `POST /api/orders/ship-scan` `{ code, ship }` → `{ outcome, tracking, orders }`
  (`shipped`/`ready`/`alreadyShipped`/`ambiguous`/`notFound`); `POST /api/orders/{id}/ship`.
- Permission: **Sales · Orders ▸ Ship (scan labels)** (`sales.orders.ship`) — or **Edit**, which also grants it.
- **The live camera needs HTTPS** (browsers only allow `getUserMedia` on a secure origin or `localhost`).
  Over plain HTTP the page says so and falls back to typed / handheld-scanner entry. Barcodes are decoded
  in the browser with ZXing (`@zxing/browser`); nothing is uploaded.

## Navigation and page addresses

The sidebar groups pages (Collection & Inventory, Scan & Import, Sales, Buying, Reports, Administration)
into collapsible groups; the tree and its visibility rules (permission, admin-only, Server-only,
Personal-only) are one file, `ClientApp/src/components/nav/navConfig.tsx`, and groups with nothing visible
are dropped. Which groups are open and whether the desktop sidebar is collapsed to an icon rail are kept in
the browser's `localStorage` (`omnicard.nav.expandedGroups`, `omnicard.nav.miniMode`). Tablets (600–900 px)
always show the rail, with the full sidebar sliding over the page.

Pages that used to have a row of tabs now have one address per section, shown as sidebar items:
`/app/sales/{orders|listings|customers|kiosk}`, `/app/reports/{sales|departments|payments|shifts|aging|sealed|write-offs|shrinkage}`,
`/app/purchasing/{orders|low-stock|suppliers}`, `/app/preorders/{list|products}`,
`/app/inventory/{products|receive|transfers}`, `/app/open-product/{open|history}` and `/app/settings/<section>` (e.g. `/app/settings/catalog`). The bare
page and old `?tab=` links (bookmarks, links in emails or notes) redirect to the matching section, keeping
any other query parameters; a section the user can't see redirects to the first one they can. The eBay
connect callback returns to `/app/settings/ebay`.

## Phones and home-screen install

The SPA is responsive: below MUI's `sm` breakpoint (600 px) the shell swaps the sidebar for a bottom tab
bar (first four of Dashboard / Scan / Collection / Locations the user can see, plus **More**), the card
table becomes a compact row list (`CardRowList`, with a Sort menu and a Select-mode **Actions** menu),
wide dialogs (`maxWidth` md and up) go full screen via the theme, and the Scan page opens a card's review
full screen. Use `useIsPhone()` (`src/lib/responsive.ts`) for new phone-specific layouts; hover-only UI
(the card art preview) needs a touch fallback — spread `useLongPress()` and set `touch: true` on
`CardHover`.

It is installable as a home-screen app: `ClientApp/public/manifest.webmanifest` + `public/icons/` (built
to `/app/manifest.webmanifest`; source art is `icons/icon.svg`) and the `apple-*` meta tags in
`index.html`. There is no service worker (no offline mode). **Android only offers a full-screen install
over HTTPS** — over plain HTTP it adds a browser shortcut — and the webcam / live label camera need HTTPS
too; **Take photo** on the Scan page (a file input with `capture`) works either way.

## Buy List

One list per game of the cards the collection's owner wants to buy (`BuyListEntry` in the unified store;
page at `/buy-list`). Everyone can read it; `POST`/`PUT`/`DELETE /api/buy-list` and
`PUT /api/buy-list/set-aside` are admin-only.

- **Global and site lists.** An entry with no `SiteId` is on the global list and wants cards at every
  site; one with a `SiteId` wants them only at that site, and counts owned copies there only.
  `GET /api/buy-list?siteId=` shows the global list plus that site's (default: every readable site);
  create/update take `siteId`. When both a site entry and a global entry want a card, the site entry is
  claimed first.

- **Matching.** An entry matches any printing by name (printing details in the name are ignored), or one
  printing (`PinPrinting`), optionally one finish, and slabs only when `IncludeSlabs` is on. The printing it was added from always matches.
- **Flag.** The Scan and Intake pages call `POST /api/scan/buy-list` (with the target `LocationId`, so only
  the lists of that location's site flag a card); the Intake quote carries it per line.
  The intake customer view never shows it.
- **Count-down.** Scan-page commits (`ApplyBuyList`), scan batch commits and intake buys subtract the copies
  they bring in; at 0 an entry is fulfilled. Other ways of adding cards leave the list alone.
- **Set-aside location.** Per site and game, in `buy-list-settings.json` in the data directory
  (`PUT /api/buy-list/set-aside` with `siteId`). Wanted copies go to the set-aside of the site they are
  scanned or bought into, never to another site, and stay put if the user can't write to it. A
  pre-sites setting still applies, but only to its own location's site.
- **Buy List rate.** Optional `BuyListCashPercent`/`BuyListTradePercent` in `intake-settings.json`
  (Settings ▸ Intake).
- **Search.** `is:buylist` on the collection and locations.
- **Kiosk.** `GET /api/kiosk/buy-list`, switched by `ShowBuyList` in `kiosk-settings.json`. It carries no
  quantities, prices or notes.

Migrations: `AddBuyList`, `AddBuyListEntrySite`.

## Customer buy lists + holds

Cards each customer is looking for (`CustomerBuyListItem`), and copies held for them (`CustomerBuyListMatch`),
both in the unified store. Both editions. Permissions `sales.holds.view` / `sales.holds.manage` (Administrator
and Staff get both, Viewer view, through `UserService.LaterPermissions`); SPA **Sales ▸ Customer holds**
(`/sales/holds`), **Sales ▸ Customer buy lists** and the bookmark button on **Sales ▸ Customers**.

- **Matching.** Every card-in path (scan and batch commits, imports, Add card, binder add, intake, list
  put-away, product opening outputs, restocked returns) calls `CustomerHoldService.MatchNewLots`. Free
  copies (not on open orders, kiosk holds, listings or other holds) go to open requests by priority, then the
  oldest request; each copy is held for one customer. New holds are `PendingHold` (reserved, time not started)
  and come back on the endpoint's answer as `customerHolds`, which the SPA shows wherever the user is.
- **Reservation.** Held copies count in `SellableStockService.ReservedCopies` (`StockAvailability.CustomerHeldCopies`),
  so orders, the counter, the kiosk and listing skip them.
- **Window.** `customer-hold-settings.json` in the data directory (Administration ▸ Customer holds): hours
  (empty = no expiry), timer start (`OnHold` | `OnContacted`), auto-release, "ending soon" hours, and an
  optional hold location per site (Confirm can move held copies there; repointed by location merge, moved by
  site delete). `CustomerHoldSweepService` checks every 5 minutes: holds on copies that left stock are cancelled,
  and with auto-release on, expired holds are released.
- **Release cascades.** A released copy goes to the next request waiting (never back to the same request), as a
  new `PendingHold`. **Fulfill** can make an open Manual order per customer + site at the held prices.
- **API.** `/api/customer-buy-list[/{id}[/stock|/hold-stock]|/bulk]`, `/api/customers/{id}/buy-list`,
  `/api/customer-holds[/count|/confirm|/contacted|/extend|/release|/fulfill|/settings]`.

Migration: `AddCustomerHolds`.

## Customer kiosk

A **customer-facing kiosk** at `/kiosk`: customers type a name, browse/search the cards in admin-chosen
locations, and put copies on a pick list that staff fulfill from **Sales ▸ Kiosk**. It is a second page of
the same Vite build (`ClientApp/kiosk.html` → `wwwroot/app/kiosk.html`, `src/kiosk/`), served by
`MapFallbackToFile("/kiosk…")` with no staff shell, router or sign-in.

- **Devices.** An administrator opens `/kiosk` on the device and enters their credentials once
  (`POST /api/kiosk/enroll`). The device gets its own cookie scheme (`KioskAuth`, cookie `OmniCard.Kiosk`,
  path `/api/kiosk`, 1-year sliding) naming a `KioskDevice` row — never the staff cookie, so the device
  can't reach `/app` or any staff API. Revoke in **Administration ▸ Kiosk**, or tap the kiosk logo five
  times and enter admin credentials (`/api/kiosk/unenroll`).
- **Sites.** Each device stands in one site (`KioskDevice.SiteId`, default site at enrollment; set in
  **Administration ▸ Kiosk** via `PUT /api/kiosk-settings/devices/{id}`): its customers browse the
  browsable locations of that site, its lists become orders there, and its Buy List is the global list plus
  that site's. `SearchOtherSites` lets its customers include other sites' browsable locations
  (`otherSites=true` on `/api/kiosk/games` and `/api/kiosk/cards`); a card group is then per site (the key
  carries the site) and other-site groups carry `SiteName`. The staff queue shows each list's site and
  each held copy's site, follows the site picker (a list shows where its kiosk is, or where it holds a
  copy), and working a list needs write access to its kiosk's site.
- **Holds.** Cards are grouped by printing + condition + language (+ site); adding one creates `KioskHold` rows on
  specific lots. Available = lot quantity − other open sessions' holds − copies on open (Created/Packed)
  orders − copies actively listed on TCGplayer/eBay (in-store Manual listings stay sellable). All writes go
  through the singleton `KioskService` under one lock, so two kiosks can't hold the same copy (single
  server process). The order editor's sellable search/AddLine also subtracts kiosk holds.
- **Sessions.** One customer per device; the name is unique among open sessions (`ActiveNameKey`, filtered
  unique index). A Browsing session idle past the timeout expires lazily (holds ignored immediately,
  closed on the next write/queue read); Queued/Picking lists never expire.
- **Fulfillment.** `POST /api/kiosk-queue/{id}/order` creates a Manual order (status Created) for a new or
  existing customer, one line per held lot at the price shown to the customer, then closes the list —
  the open order keeps the copies reserved until it ships.
- **Settings** (`kiosk-settings.json`, admin only, `GET|PUT /api/kiosk-settings`): open/closed, browsable
  location ids, idle timeout (2–240 min), show prices, show graded cards (`ShowSlabs`: a separate **Graded cards** list on
  the kiosk and the public page), welcome message, and the public browsing page's switch,
  title and message (below). Devices:
  `GET /api/kiosk-settings/devices`, `POST …/devices/{id}/revoke`, `DELETE …/devices/{id}`.
- **Customer accounts** (`/api/kiosk/account`): a customer signs in on an enrolled kiosk with their email or phone and
  a PIN, and sees their rewards, address and own buy list. New customers create their own account there
  (`POST /api/kiosk/account/sign-up`); someone already on file sets their PIN with an emailed
  code (needs the mail server below), or staff set it in **Sales ▸ Customers**
  (`PUT|DELETE /api/customers/{id}/kiosk-pin`). PIN hashes are in `CustomerKioskPins` (migration `AddKioskCustomerAccounts`), which SQL reports and
  widgets can't read. Sessions are in memory, so a restart signs customers out. Settings in `kiosk-settings.json`:
  `CustomerAccounts` (on), `AllowSignUp` (on), `CustomerTimeoutSeconds` (120), `AllowAddressEdit` (on), `MaxActiveBuyListItems` (50). Serve
  OmniCard over HTTPS so PINs aren't sent in the clear.
- **Email** (`GET|PUT /api/email-settings`, `POST …/test`, admin only; the **Email** card in Administration ▸ Kiosk): the
  SMTP server that sends customers their kiosk PIN codes. STARTTLS (usually port 587); implicit TLS (port 465) isn't
  supported. Settings are in `email-settings.json`; the password is encrypted with the other credentials in
  `web-credentials.dat`. Nothing is sent until it is set up. A code that couldn't be sent is a warning in the server log.
- Tables `KioskDevices`, `KioskSessions`, `KioskHolds` (migration `AddKiosk`). Permissions: **Sales ·
  Kiosk ▸ View pick-list queue** (`sales.kiosk.view`) and **Fulfill pick lists** (`sales.kiosk.fulfill`).
  Not site-scoped (like the rest of Sales): the browsable locations are the admin's explicit choice.
- In dev, open the kiosk at http://localhost:5173/app/kiosk.html.

### Public browsing page (`/browse`)

A **read-only page for anyone, without signing in**: the kiosk's cards, layout and filters, minus everything that
reserves a card. Off until an administrator turns on **Administration ▸ Kiosk ▸ Enable public browsing**
(`PublicBrowsing` in `kiosk-settings.json`); while off, `/api/public/browse/**` answers 404 and the page says the
catalog is unavailable. Server edition only. It is the third page of the Vite build (`ClientApp/browse.html`,
`src/browse/`, sharing `src/kiosk/browseParts.tsx` with the kiosk); `/app/browse` redirects to it.

- **What is on show** is the kiosk's: singles in the browsable locations of every site, minus held, ordered and
  externally listed copies (`KioskService.PublicGroups`). With several sites a card names its site, never its
  storage location.
- **API** (`PublicBrowseController`): `GET|HEAD /api/public/browse/{info|games|filters|cards|events}`. `cards` takes
  `game`, `graded` (`true` = the slabs), `q` (≤ 100 characters), `set`, `condition`, `rarity`, `minPrice`, `maxPrice`, `sortBy` (`name`|`price`),
  `sortDirection` (`asc`|`desc`), `page` and `pageSize` (≤ 60); anything else is a 400. Each game's cards are read
  from the database at most once per 30 seconds and searched in memory, so visitors' input never reaches SQL.
- **Limits:** 120 requests a minute per client address (`PublicBrowse:RequestsPerMinute`), then 429 with
  `Retry-After`. **Behind a reverse proxy or tunnel set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`** (an environment
  variable of the app; the proxy must send `X-Forwarded-For`), or all visitors share one limit. It trusts any proxy,
  so then the app shouldn't be reachable from the internet except through the proxy.
- **Headers:** a Content-Security-Policy (own scripts only, no framing), `nosniff` and a referrer policy on the page
  and its API.
- **Exposing only this page:** the rest of OmniCard needs a sign-in, but static files such as `/scans` don't. If the
  public hostname is only for browsing, let the proxy pass just `/browse`, `/app/assets/*`, `/app/icons/*`,
  `/card-images/*` and `/api/public/*`.
- In dev: http://localhost:5173/app/browse.html.

## Intake (buying singles)

Staff buy singles over the counter at `/intake` (phone-first): the Scan page in intake mode (scan, match,
correct, confirm) → **Complete** → a quote priced on the server → **Customer view** for the seller → **Buy**.

- **Pricing** (`IntakePricing`, re-run on the server at buy time — the client never sends amounts): base =
  staff-entered price, else the chosen basis (Market, or Low falling back to market) → × condition % →
  bulk rule below the threshold (flat rate, or excluded by default) → × cash % / trade %. Offers always
  round **down** to the step (whole cents … $1), per card or on the totals. Equal percentages ⇒ one "Offer".
- **Low prices.** Every catalog stores a TCGplayer low beside market (`ILowPriceSource`): TCGCSV games and
  Riftbound store `LowPrice`/`FoilLowPrice`, One Piece already had it as `InventoryPrice`, and MTG's price
  refresh makes an extra pass over TCGCSV category 1 (~450 small group downloads) to fill
  `Cards.TcgLowPrice`/`TcgFoilLowPrice` by `TcgplayerId` — best-effort, a TCGCSV outage keeps the old lows.
  The new catalog columns are added to existing catalog DBs at startup.
- **Buying** (`POST /api/intake/accept`) refuses with 409 (and the fresh quote) if the totals differ from what
  the seller was shown. It writes an `Intakes` row + `IntakeLines` (who, when, customer, location, basis,
  percentages, each card's prices/condition %/paid amount, and a JSON snapshot of the settings), then adds
  the copies to the intake location through `ScanCommitService` as lots with `UnitCost` = paid per copy and
  `Source` = `Intake #N` (a failure there removes the record again), and last the store credit for trade-paid cards. Tags come from scan review, as with a scan commit.
- **Store credit** (OmniCard Server only) is a ledger (`StoreCreditEntries`, never edited) with the balance on
  `Customers.StoreCreditBalance`. Intake trade credit is added automatically; `GET|POST /api/customers/{id}/credit`
  shows it (`page`, `pageSize`, `search`, `type`) / adjusts it with a reason (no overdraw). It pays counter sales,
  tabs, pre-orders and manual orders, and voids and refunds put it back. Customers signed in at the kiosk see their
  balance and last 20 changes. A customer with a non-zero balance can't be deleted. Migration `AddStoreCreditBalance`
  works out balances, types and running totals for existing ledgers.
- **Settings** (`intake-settings.json`, `GET|PUT /api/intake/settings`, PUT admin-only): cash % (70), trade %
  (80), condition %, bulk threshold/mode/rate, rounding step/scope, intake location (until set, staff can
  quote but not buy; buyers need write access to its site), customer-view fields.
- **History**: `GET /api/intake`, `GET /api/intake/{id}` (Intake ▸ History).
- Tables `Intakes`, `IntakeLines`, `StoreCreditEntries` (migration `AddIntake`). Permissions: **Intake ▸ Scan
  and quote** (`intake.quote`, also opens the scan match/search endpoints), **Buy cards** (`intake.buy`, also
  lists/creates customers), **View history** (`intake.history`), and **Sales · Customers ▸ Adjust store
  credit** (`sales.customers.credit`). Not site-scoped beyond the write check on the intake location.

## Card labels

**Administration ▸ Labels** holds shared, user-designed **label templates** for card-holder labels; the app
defines no layout of its own. A template (`LabelTemplate` in `OmniCardDbContext`, migration
`AddLabelTemplates`) is the sheet the user typed in — page size, margins, columns × rows and the spacing
between them, all in millimetres (the editor shows inches or mm) — plus the design of one label. The label
size is derived from the sheet (`LabelTemplate.LabelWidth/LabelHeight`).

- **Designer and PDFs are client-side, built on [pdfme](https://pdfme.com) (MIT).** The design is a pdfme
  template JSON for one blank label page; the SPA's Label Designer embeds pdfme's WYSIWYG designer, and a
  print run renders one pdfme page per distinct label and tiles them onto sheets with pdfme's pdf-lib
  (`ClientApp/src/lib/labels/`). Barcodes (QR, Code 128/39, UPC-A/E, EAN-13/8, ITF-14, GS1 Data Matrix,
  PDF417) come from bwip-js via pdfme. Both pdfme chunks load on demand, so the main bundle is unaffected.
  `vite.config.ts` aliases `@pdfme/converter` to a stub: the designer only needs it for uploaded background
  PDFs, which labels never use, and the real one adds ~20 MB of wasm/worker to the publish.
- **Card fields:** an element named after a field (`cardName`, `setCode`, `collectorNumber`, `marketPrice`,
  `cardUrl`, `tcgplayerUrl`, `cardId`, … — see `lib/labels/fields.ts`) is filled from the card; "Text with
  fields" elements combine them (`{setCode} #{collectorNumber}`).
- **Card pages:** the `cardUrl` field links to `/app/card/{lotId}`, a read-only card page (with the editor for
  users who may edit). QR codes use the address in the print dialog's **Card links open** box — by default the
  address the browser is using, remembered per browser — so print from (or type) an address phones on the
  LAN can reach, not `localhost`.
- API: `GET|POST /api/labels/templates`, `GET|PUT|DELETE /api/labels/templates/{id}`; `POST /api/labels/data`
  `{ lotIds }` or `{ containerId, game, q }` → the label values per card (site-scoped; max 5,000 cards).
- Permissions: **Labels ▸ Print labels** (`labels.print`) and **Labels ▸ Manage label templates**
  (`labels.edit`). Templates are configuration and survive **Reset collection**.

## Reset collection (admin)

**Administration ▸ Reset Collection** wipes the owned collection to start over while keeping all sales data
(`CollectionResetService`, `GET`/`POST /api/collection-reset`, admin-only; `POST` needs
`{ "confirmation": "RESET COLLECTION" }`). It runs in one transaction with set-based deletes:

- **Removed:** every inventory lot (singles and sealed), storage location, non-default site (+ grants), card
  list, trade/trade session, tag, tag rule, and location saved views. Also removed: movements of lots that never
  sold, and products nothing references any more.
- **Kept:** orders, order lines, edits, customers, listings (all statuses), and the Acquire/Sell movements and
  products of every lot that ever sold (realized profit is computed from them). Lots still for sale (open
  Listed/Picked listing, or any eBay listing record) are kept with their tags, location, return-to location
  and that location's site, as are Bulk, the for-sale location and scan-folder / open-batch default
  locations. Users, roles, settings, deck types, scan batches and the per-game catalog DBs are untouched.
- **No files are deleted** (scan images, trade photos, card art), so restoring a database backup fully
  reverts a reset. Back up first:

```sql
BACKUP DATABASE [OmniCard] TO DISK = N'D:\Backups\OmniCard-pre-reset.bak' WITH COPY_ONLY, INIT, CHECKSUM;
RESTORE VERIFYONLY FROM DISK = N'D:\Backups\OmniCard-pre-reset.bak' WITH CHECKSUM;
```

To revert, stop the site (IIS app pool / `OmniCard.Web.exe`) so nothing holds a connection, then:

```sql
USE master;
ALTER DATABASE [OmniCard] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
RESTORE DATABASE [OmniCard] FROM DISK = N'D:\Backups\OmniCard-pre-reset.bak' WITH REPLACE;
ALTER DATABASE [OmniCard] SET MULTI_USER;
```

## MCP server (Claude, Gemini, etc.)

OmniCard hosts an in-process **Model Context Protocol** server so MCP-capable apps (Claude Desktop,
Claude Code, Gemini CLI, …) can query the collection directly. It's mounted at **`/mcp`** over the
Streamable-HTTP transport, reusing the same services and read paths as the SPA API.

**Scope:** read-only. Tools available:
- `search_collection` (Scryfall-style syntax), `get_card`, `list_locations`, `top_value_cards`,
  `collection_dashboard`
- `list_sites` — sites are major physical locations holding many storage locations; pass a site id or
  name as `site` to `search_collection` / `list_locations` to scope to one place. MCP calls carry no
  OmniCard user identity, so they see **every** site (per-user site visibility applies to the SPA/API).
- `list_inventory_products`, `list_inventory_lots`, `inventory_valuation`
- `list_orders`, `get_order`, `list_customers`
- `lookup_card_catalog`, `set_checklist`, `card_price`

### Security — two modes

The `/mcp` endpoint runs in one of two modes depending on config:

1. **Loopback only (default, no OAuth configured).** Reachable only from the machine the server runs
   on (any non-loopback request gets `403`), with no authentication. Good for local use. A request
   that came through a reverse proxy or tunnel (it carries `Cf-Connecting-IP`, `X-Forwarded-For`,
   `Forwarded`…) is refused even when the proxy connects from `127.0.0.1`, so a
   [Cloudflare Tunnel](#reach-it-from-the-internet-cloudflare-tunnel) never publishes it. To allow
   remote clients *without* OAuth (only if you put your own auth in front), set `Mcp:AllowRemote: true`
   — otherwise leave it `false`.
2. **OAuth resource server (for web/remote access).** When an external identity provider is
   configured, `/mcp` requires a valid **JWT access token** from that IdP and the loopback restriction
   is lifted. OmniCard only *validates* tokens (issuer, audience, signature via the IdP's JWKS) — it
   never issues them. This is the mode to use behind your public HTTPS domain.

### OAuth configuration

Add to the shared `appsettings.json` (`%LocalAppData%\OmniCard\appsettings.json`):

```jsonc
"Mcp": {
  "PublicBaseUrl": "https://omnicard.example.com",       // your public HTTPS origin
  "OAuth": {
    "Enabled": true,
    "Authority": "https://login.example.com/...",         // IdP issuer (OIDC discovery finds the JWKS)
    "Audience": "api://omnicard-mcp",                      // must equal the audience the IdP mints
    "Scopes": [ "mcp:tools" ]
  }
}
```

OAuth activates only when `Enabled` **and** `Authority`, `Audience`, and `PublicBaseUrl` are all set;
otherwise the server stays in loopback mode. Clients discover the IdP automatically via the
**Protected Resource Metadata** document served at `/.well-known/oauth-protected-resource`.

**Per-IdP setup** (set `Authority`/`Audience` to match):

- **Microsoft Entra ID:** register an app, **Expose an API** → add a scope (e.g. `mcp:tools`) and note
  the Application ID URI. `Authority = https://login.microsoftonline.com/<tenant-id>/v2.0`,
  `Audience = <Application ID URI>` (e.g. `api://<client-id>`).
- **Auth0:** create an **API** with an identifier and a permission/scope.
  `Authority = https://<your-tenant>.auth0.com/`, `Audience = <API identifier>`.
- **Keycloak:** a realm + client with an audience mapper.
  `Authority = https://<host>/realms/<realm>`, `Audience = <client/audience id>`.

**HTTPS / IIS:** OAuth requires HTTPS. In-process IIS hosting sees the public host/scheme, so the PRM
document and challenge URLs come out correct. If you host **out-of-process** behind a reverse proxy
(including the Docker setup), enable forwarded headers (`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`) so the
request scheme/host reflect the public URL.

### Connecting a client

**Loopback mode** (on the server host):
- **Claude Code:** `claude mcp add --transport http omnicard http://localhost:5000/mcp`
- **Claude Desktop** (`claude_desktop_config.json`): `"omnicard": { "type": "http", "url": "http://localhost:5000/mcp" }`
- **Gemini CLI** (`~/.gemini/settings.json`): `"omnicard": { "httpUrl": "http://localhost:5000/mcp" }`

**OAuth mode** (from anywhere): point the same client at your public URL, e.g.
`claude mcp add --transport http omnicard https://omnicard.example.com/mcp`. On first connect the
client discovers the IdP and runs the OAuth login in a browser; no token is entered by hand.

Claude.ai *web* custom connectors additionally require Dynamic Client Registration, which this phase
doesn't implement — it targets remote Claude Desktop / Claude Code / Gemini CLI.

## Localization

The SPA is internationalized with **react-i18next** + **i18next-browser-languagedetector**. It picks
the visitor's browser culture automatically and falls back to **en-US** (the only language bundle that
ships today, and the source of truth). A `?lng=<culture>` query-string override is available for
testing (e.g. `http://localhost:5173/?lng=de-DE`).

Value formatting is locale-aware even when the text falls back to en-US: numbers, dates, and currency
are formatted for the visitor's actual culture via the `Intl` APIs (`ClientApp/src/i18n/format.ts`,
`useFormatters()`). Currency amounts stay denominated in **USD** — only their *presentation* (decimal
/ grouping separators, symbol placement) is localized, so a value is never reinterpreted as a
different currency.

- **Init & detection:** `ClientApp/src/i18n/index.ts` (single `translation` bundle, `fallbackLng:
  'en-US'`, detection order query-string → `navigator` → `<html lang>`). Imported once from
  `src/main.tsx`.
- **Strings:** `ClientApp/src/i18n/locales/en-US/*.json`, one file per feature area (namespace):
  `common` (shared actions/labels/conditions/channels/statuses), `nav`, `auth`, `account`, `dashboard`,
  `collection`, `locations`, `binder`, `sets`, `scan`, `sales`, `inventory`, `importing`, `lists`,
  `trades`, `settings`, `deckbox`, `dialogs`, `search`, `help`, `labels`, `kiosk`, `intake`, `buylist`,
  `counter`, `register`, `reports`, `purchasing`, `preorders`, `events`, `staff`, `rewards`. Each file is keyed by its namespace object
  and spread into the bundle in `index.ts`.
- **In-app help:** the **Help** item pinned to the bottom of the sidebar opens `/help`. Topics are
  Markdown files, one per topic per culture, in `ClientApp/src/help/<culture>/<topic-id>.md`; each topic
  falls back to en-US on its own. Screenshots in `ClientApp/src/help/images/` are shared by every
  culture. `ClientApp/src/help/content.ts` sets the topic order and grouping; `help/HelpMarkdown.tsx`
  renders the Markdown subset the topics use: headings, lists, bold/italic/code, links
  (`help:<topic>#anchor`, `/route`), images, `> [!TIP]`/`[!NOTE]`/`[!WARNING]` callouts and pipe tables.

### Adding a language

1. Copy `ClientApp/src/i18n/locales/en-US/` to `ClientApp/src/i18n/locales/<culture>/` (e.g. `de-DE`)
   and translate the string values (keep the keys and `{{placeholders}}` unchanged).
2. Import the new files in `ClientApp/src/i18n/index.ts` and add them under
   `resources['<culture>'].translation`.
3. Optionally translate the help: copy `ClientApp/src/help/en-US/` to `ClientApp/src/help/<culture>/`
   and translate the topics. No registration is needed; untranslated topics stay in English.
4. Rebuild the SPA. No component changes are needed — browsers set to that culture pick it up
   automatically, and any key you leave untranslated falls back to en-US.

### Conventions (when adding or changing UI)

- Never hard-code user-facing text. Use `const { t } = useTranslation();` and `t('<namespace>.<key>')`,
  reusing `common.*` for generic terms rather than duplicating them.
- Format every number/currency/date through `useFormatters()` (`fmt.money` / `fmt.number` /
  `fmt.percent` / `fmt.date` / `fmt.dateTime`) — do not call `toLocaleString`/`toFixed`/`new Date().toLocale*`
  directly for display. Prefer a DTO's numeric field over a server-preformatted string.
- When a change alters what users see or do, update the matching help topic in
  `ClientApp/src/help/en-US/` (and its screenshot if it no longer matches).
- Do **not** translate data returned by the server (card/set/customer names, error messages) or
  identifiers/enum values sent back to the API.

## Tests

Web-facing xUnit tests live under `OmniCard.Tests/Web/` (controllers, services).

```bash
dotnet test OmniCard.Tests/OmniCard.Tests.csproj   # xUnit: services, controllers, imaging/OCR baselines
cd OmniCard.Web/ClientApp && npm test               # the SPA's pure-logic tests (Node's own runner)
cd OmniCard.Web/ClientApp && npm run test:e2e       # Playwright browser tests (below)
```

### Browser tests (Playwright)

`OmniCard.Web/ClientApp/e2e` drives a real OmniCard.Web serving the built SPA in Chromium. Global setup
builds the SPA when a source file is newer than `wwwroot/app`, then builds OmniCard.Web in Release, and
Playwright starts two throwaway servers:

- **OmniCard Server** on `http://127.0.0.1:5055`, on a new SQL Server database `OmniCardE2E_<run>` and its own
  catalog databases (`CatalogDatabasePrefix`), signed in once as the seeded **Admin / admin**. Global
  teardown drops these databases again, along with any more than a day old that a crashed run left.
- **OmniCard Personal** on `http://127.0.0.1:5056`, SQLite files only.
- A **TCGCSV stub** on `http://127.0.0.1:5057` (`e2e/stubs/tcgcsv.ts`), which both servers update their
  catalogs from (`CatalogSources:TcgCsv`). It serves 13 Pokémon cards from two sets (SV: Scarlet & Violet 151,
  Jungle) in `e2e/data/tcgcsv`, without images. The `setup` project loads them on Server through
  `POST /api/catalog/refresh` (card data, then prices); on Personal, `personal-setup` downloads them through the
  first-run Welcome dialog. It also answers for PSA's certificate API (`e2e/stubs/psa.ts`, `CatalogSources:Psa`) and Google
  Calendar (`e2e/stubs/google.ts`) and CardNexus (`e2e/stubs/cardnexus.ts`, `CardNexus:BaseUrl`).
  Rebuild the fixture from the real TCGCSV with
  `node e2e/tools/make-tcgcsv-fixture.ts` (its product list is in the script).

Both get an empty `SettingsDirectory`, so your own `%LOCALAPPDATA%\OmniCard\appsettings.json` never points
a test server at real data. Each run's data folders and server logs are kept under
`ClientApp/test-results/omnicard/` until the next run. The browser can't reach the internet during a test
(no Scryfall, TCGCSV, CDNs, eBay or GitHub), and any page error, console error or 5xx answer fails it.

| Setting | Default |
|---------|---------|
| `OMNICARD_E2E_SQL` | `Server=localhost;Trusted_Connection=True;TrustServerCertificate=True;` (no database name) |
| `OMNICARD_E2E_SERVER_PORT` / `OMNICARD_E2E_PERSONAL_PORT` / `OMNICARD_E2E_TCGCSV_PORT` | `5055` / `5056` / `5057` |
| `OMNICARD_E2E_CONFIGURATION` | `Release` |
| `OMNICARD_E2E_SKIP_BUILD=1` | Use the SPA and server builds already on disk (CI builds them first). |
| `OMNICARD_E2E_KEEP_DATABASES=1` | Keep the run's SQL Server databases, to look at what it left. |
| `OMNICARD_E2E_REUSE=1` | Test a server already running on those ports instead of starting one (never in CI). |

Without SQL Server, `npx playwright test --project=personal` runs the Personal edition only.
`npm run test:e2e:ui` opens Playwright's UI mode and `npm run test:e2e:report` the last HTML report. Firefox
and WebKit runs are opt-in: `--project=server-firefox` / `--project=server-webkit` (after
`npx playwright install firefox webkit`). Once, after `npm install`: `npx playwright install chromium`.

In CI the `e2e` job of `ci.yml` runs the suite on Ubuntu against a SQL Server 2022 service container and
uploads `playwright-report/` (plus `test-results/` with traces, videos and server logs when a run fails).
