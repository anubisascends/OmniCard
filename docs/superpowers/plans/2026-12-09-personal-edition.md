# OmniCard Personal (single-user desktop edition) + upgrade to OmniCard Server

Today OmniCard needs a server: SQL Server, IIS or the Windows service, a data directory and an admin
who sets them up. Goal: a **second release download** that one collector installs like any desktop app
(no SQL Server, no IIS, no .NET runtime to install, no sign-in), plus a supported **path to move their
collection onto the full web version** later.

Working names: **OmniCard Personal** (the single-user app) and **OmniCard Server** (today's web app).
Both come from the same commit and the same version number, as two assets on one GitHub Release.

## Decisions (approved 2026-12-09)

- **One codebase, one web app, two editions.** Personal is `OmniCard.Web` started with
  `Edition=Personal`; no fork of the API or the SPA. The edition decides the database provider, sign-in
  and which features are offered.
- **SQLite for Personal.** One file for the store (`omnicard.db`) and one per game catalog
  (`catalog-scryfall.db`, …) under the data directory. The DbContexts are already multi-provider and the
  whole test suite already runs on SQLite, so this is closing gaps, not porting.
- **Browser + tray app for v1.** A small Windows launcher (`OmniCard.Personal.exe`) starts the web app on
  a free `127.0.0.1` port, opens the default browser and sits in the tray (Open, Back up now, Open data
  folder, Quit). The SPA is already a PWA, so "Install app" in Edge/Chrome gives it its own window. A
  native WebView2 window is a later option, not v1.
- **No sign-in when used on this PC.** Loopback requests are signed in as the owner automatically.
- **Personal hides the multi-user and shop features:** Users/Roles/Permissions, Sites (everything lives
  in the Default site), Kiosk, Intake + store credit, Dashboard SQL widgets (T-SQL only), MCP OAuth.
  Everything else stays: collection, scanning (interactive + watched folders + zip upload), locations,
  binders, decks, lists, trades, sealed inventory, sales/orders, eBay, labels, dashboard (non-SQL
  widgets), tag rules, buy list, query builder, local MCP.
- **Installer: Velopack** (MIT): per-user install to `%LOCALAPPDATA%`, no admin rights, Start-menu
  shortcut, delta updates straight from GitHub Releases. A portable zip ships alongside it.
- **Self-contained win-x64** for Personal (home users won't install the ASP.NET Core runtime). Server
  stays framework-dependent.
- **Upgrade = a transfer package.** Personal writes one `.omnicard` file; OmniCard Server imports it
  (Settings ▸ Administration, or offered on a brand-new server's first sign-in), or the DbMigrator CLI
  imports it headless. v1 imports into an **empty** server only, keeping every id. Merging into a server
  that already has data (as a new site, with id remapping) is a later phase.
- **Windows first.** The web app itself stays cross-platform, so a macOS/Linux Personal build (no tray;
  open the browser) can follow.

## Findings

- `OmniCardDbContext` adds the `rowversion` tokens only on SQL Server (`Database.IsSqlServer()`); on
  SQLite there are none. Fine for one user: last write wins.
- **Schema evolution is the real gap.** The store's EF migrations (`OmniCard.Web/Migrations`) are SQL
  Server only. Tests use `EnsureCreated`, which never alters an existing file. Personal needs its own
  migrations set, and every schema change after this needs a migration for **both** providers.
- `UnifiedMigrationService` is the old desktop's hand-written SQLite patcher (pre-migrations). Not a base
  to build on; leave it for DbMigrator's legacy `inventory.db` path.
- Catalog upgrades: `CatalogSchema.AddSqlServerColumnIfMissing` is a no-op on SQLite (e.g. Scryfall's
  `TcgLowPrice`). Fresh SQLite catalogs get every column from `EnsureCreated`, but the next column added
  would break existing Personal installs.
- **Decimals:** 82 `decimal` properties. EF stores them as TEXT on SQLite and refuses to `ORDER BY` /
  compare / `SUM` them in SQL. Analytics sums in memory today, but any SQL-side price sort/filter will
  throw on SQLite.
- **Case:** SQL Server's default collation is case-insensitive; SQLite's is binary (`=`, `ORDER BY`,
  unique indexes) and `string.Contains` becomes `instr()` (case-sensitive). Location-name uniqueness is
  enforced in code (`StorageContainerService.NameKey`), but searches and sorting would behave differently.
- Raw SQL: only catalog `DELETE FROM Cards/HashCorrections` (portable) and `CatalogSchema` (SQL Server).
  Dashboard SQL widgets are T-SQL + `Microsoft.Data.SqlClient` throughout: Server-only.
- `WritableOmniCardDbContextFactory` hard-codes `SqlServerDb.Configure`. `Program.cs` builds every
  catalog connection with `SqlServerDb`.
- `Program.cs` reads `%LOCALAPPDATA%\OmniCard\appsettings.json` on every start. On a machine that also
  runs a dev Server this would point Personal at SQL Server: Personal must skip it and use its own folder.
- **User data inside the catalog DBs:** `HashCorrections` (match corrections, every game) and Scryfall
  `SetSymbolHashes` (rebuildable). The transfer must carry the corrections; the catalogs themselves are
  re-downloaded.
- `InventoryLot.ScanImagePath` / `TradePhotoPath` store paths to files under the data directory. The
  transfer has to carry those files and rewrite any absolute paths.
- Data-directory settings files: `buy-list-settings`, `catalog-languages(-discovered)`,
  `catalog-schedule(-state)`, `collection-presets`, `ebay-selling`, `intake-settings`, `kiosk-settings`,
  `order-import-templates`, `sales-settings`, `scan-badge-settings`, `scan-folder-settings`,
  `scanner-calibration`, `scanner-profiles`, `scanner-settings`, `set-code-overrides`, plus
  session/trade/upload files. Each needs a transfer rule (carry / carry if missing / machine-local).
- `OmniCard.DbMigrator` already copies SQLite → SQL Server keeping ids (`IDENTITY_INSERT`, FK checks off,
  batched streaming). It predates Cyberpunk, Lorcana and SWU and reads the legacy `inventory.db`. Its
  copy loop is the basis of the importer.

## Phases

### Phase 1: database provider abstraction + SQLite parity (built 2026-12-09, branch `feat/personal-edition`)

Deliverable: `OmniCard.Web.exe --edition personal --db <dir>` runs the whole app on SQLite files.

**Built:** `AppEdition`, `StoreDb` (Web) over `SqliteStore` / `SqlServerDb`, `CatalogDatabases`,
`OmniCard.Migrations.Sqlite` (`InitialSqlite`), `SqliteParity` (conventions + `instr` and `??`
interceptors, applied from every context's `OnConfiguring`, so the test suite's SQLite contexts get them
too), `CatalogSchema.AddColumnIfMissing`, the five `Replace("Data Source=", "")` parsers replaced by
`SqliteParity.DataSourceOf`, no SQL dashboard targets in Personal. Tests: `StoreMigrationsTests` (both
providers vs the model; SQLite migrations = EnsureCreated schema), `SqliteParityTests`, `StoreDbTests`;
fast suite 3165/3165.

**Verified live:** Personal on an empty folder starts, migrates, downloads the Cyberpunk catalog (544
cards + prices) and imports 40 cards from CSV. The same steps on a Server copy (throwaway `OmniCardSmoke*`
databases on the local SQL Server, dropped afterwards), then 98 identical requests to both: every
collection sort (flat/stacked, both directions), 33 searches, sets, row grouping, 24 dashboard widgets:
**98/98 identical**. The first comparison found `cn:b098` missing on SQLite (`COALESCE` drops the
collation), fixed by the `??` interceptor.

**Found while building:** SQLite treats NULLs as distinct in a unique index, so the
`(Name, Game, SiteId)` backstop doesn't catch two game-less locations with the same name; the service
check (`FindNameClashes`) is the rule and covers it. Nothing to change unless another nullable unique
index is relied on without a service check.

- `Edition` config value (`Server` default, `Personal`) bound to an `EditionOptions` singleton.
- Replace `SqlServerDb` with a provider-neutral `StoreDb`: `Configure(options, edition)` /
  `ConfigureCatalog(options, edition, game)`. Personal: `Data Source={dataDir}/db/omnicard.db` and
  `{dataDir}/db/catalog-<game>.db`, `Cache=Shared`, `Default Timeout=30`. `PRAGMA journal_mode=WAL` once at
  startup (background matcher + catalog refresh + UI write concurrently; Microsoft.Data.Sqlite already
  retries `SQLITE_BUSY` for the command timeout). `WritableOmniCardDbContextFactory` takes the options
  builder instead of a SQL Server connection string. One table of games → catalog file/DB suffix shared
  by DI, the dashboard runner and the transfer code (today it's repeated three times).
- **SQLite migrations assembly** `OmniCard.Migrations.Sqlite` (class library, design-time factory),
  baseline migration `InitialSqlite` = today's full model. `Migrate()` picks the assembly by provider.
- **Guard tests:** for each provider, build the context and assert `Database.HasPendingModelChanges()`
  is false (catches a model change with a missing migration on either side); apply all SQLite migrations
  to an empty file and assert the result matches `EnsureCreated`.
- **SQLite model conventions** (in `OmniCardDbContext` + catalog contexts, SQLite only):
  - `decimal` → stored as `REAL` (`HaveConversion<double>()`). Money is 2 dp; arithmetic still happens in
    `decimal` after load. Makes SQL-side sort/compare/sum work.
  - string columns → `COLLATE NOCASE` (equality, `ORDER BY`, unique indexes behave like SQL Server).
  - Audit `Contains`/`StartsWith`/`==` on user text in query code (`CollectionQueryBuilder`,
    `ScryfallCardFilter` SQL prefilter, customers/orders/locations search) and route case-insensitive
    matches through one helper that emits `LIKE` on SQLite. NOCASE folds ASCII only; note the gap for
    accented names.
- `CatalogSchema.AddColumnIfMissing`: SQL Server as today; SQLite via `pragma_table_info` + `ALTER TABLE
  ADD COLUMN`. Convert every `ApplySchemaUpgrades` call.
- Dashboard: don't register `DashboardSqlRunner` in Personal; `Sanitize` drops `sql` widgets; the editor
  doesn't offer the type.
- **Parity run:** the existing suite already runs on SQLite. Add a Personal smoke test (start the host on
  a temp dir, walk the main GET endpoints, a search with sort-by-price, a scan commit, an order) and fix
  what breaks. *Done by hand (above); an automated host-level smoke test moves to Phase 2 with the
  auto sign-in it needs.*

### Phase 2: Personal behaviour (built 2026-12-09, branch `feat/personal-edition`)

**Built:**
- `PersonalEditionMiddleware`: `Guard` (before static files) refuses a non-loopback peer, a non-loopback
  `Host` (DNS rebinding), a foreign `Origin` (own origin, `Personal:AllowedOrigins`, Vite's
  `http://localhost:5173` in Development) and cross-site/same-site writes by `Sec-Fetch-Site`; `SignIn`
  (after `UseAuthentication`) sets the seeded system Admin as `context.User` per request. No cookie is
  issued, so there is no session to steal.
- Edition gating: `AppEdition.ServerOnlyPermissions` (dashboard.sql, kiosk, intake, store credit) are
  dropped from everyone's effective set by `PermissionService` (admins too); `RequirePermission` 404s an
  endpoint whose permissions the edition doesn't offer; `[ServerEditionOnly]` (authorization filter,
  first in line) on Users, Roles, Kiosk*, Intake and the Sites admin actions (`GET /api/sites` stays).
  `AuthStatusDto.Edition`; SPA `useEdition()`, `usePermissions` no longer treats admin as all-powerful in
  Personal, the account menu is hidden, Settings hides Roles/Sites/Kiosk/Intake/Users.
- Backups: `PersonalBackupService` (zip = `VACUUM INTO` store snapshot + per-game corrections JSON +
  settings files + `branding/` + manifest; Manual kept, Daily/Safety keep 14), `PersonalBackupHostedService`
  (daily), a Safety backup before pending migrations, restore at startup (`--restore <zip>` or
  `restore-pending.json` from `POST /api/backups/{name}/restore`, which stops the app with exit code 75 for
  the Phase 3 launcher to restart). `BackupsController` (`[PersonalEditionOnly]`, admin) + Settings ▸ Backup
  (`BackupCard`: list, back up now, download, delete, add a file, restore + reload when back).
- First run: `GET /api/catalog/summary` (sets per game); `PersonalWelcome` (in `App`) shows while every
  game has 0 sets and preference `personal.welcome` isn't done: pick games, "keep up to date" (daily
  06:00, all days), saves the catalog schedule and runs it now; progress from `catalog-status`.
- Help topic `omnicard-personal` (Getting started group).
- Tests: `PersonalEditionHostTests` (real host via `WebApplicationFactory`), `PersonalEditionMiddlewareTests`,
  `PersonalBackupServiceTests`; fast suite 3207/3207.

**Verified live** (empty folder, `--edition personal`): status reports Personal + authenticated, server-only
routes 404, a foreign Origin 403s, the welcome's schedule-and-run downloaded Cyberpunk (2 jobs, 0 failed),
backup → add a location → restore: the app exited 75, the restart restored it (location gone, Safety
backup made, catalog kept).

**Not done / changed from the plan:** settings come from `{dataDir}/appsettings.json` (as Server's do from
its own folder) rather than a `personal.json`; the owner keeps the seeded "Admin" name; `/account` is no
longer linked but still reachable by URL (harmless: there is no sign-in); "Import a CSV" next step not
added to the welcome. Tray backup/restore items arrive with the launcher (Phase 3).

**Original plan:**

- **Auto sign-in:** middleware that, in Personal, signs an unauthenticated **loopback** request in as the
  owner (the seeded Admin, renamed "Owner") with the normal cookie, so every `[ApiAuth]` check works
  unchanged. Non-loopback requests are refused unless LAN access is on (Phase 5).
- **Edition flag to the SPA:** `edition` on `GET /api/auth/status` → `EditionContext` / `useEdition()`.
  Hide: Users/Roles/Permissions, Sites + site picker, Kiosk + Sales ▸ Kiosk, Intake + store credit, SQL
  widget type, MCP OAuth settings, sign-out/change-password. The server enforces the same with a
  `[ServerEditionOnly]` filter (404) on those controllers, so a hidden page can't be reached by URL.
- **Data directory:** `%LOCALAPPDATA%\OmniCard Personal\` (`db/`, `scans/`, `card-images/`, `backups/`,
  settings files). Personal ignores `%LOCALAPPDATA%\OmniCard\appsettings.json`; it reads only
  `appsettings.Personal.json` next to the exe plus `{dataDir}/personal.json` (port, LAN access, backup
  policy).
- **First run:** a welcome screen in the SPA when no catalog has data: pick games, then download each
  game's card data + prices through `CatalogRefreshService` with progress, and optionally turn on the
  catalog schedule (default: prices daily). Offer "Import a CSV" as the next step.
- **Backups:** `VACUUM INTO` snapshots of every DB file + the settings files into
  `backups/omnicard-<timestamp>.zip`. Automatic before every update/migration and daily (keep 14);
  manual from the tray and Settings ▸ Backup. Restore = pick a backup while the app is stopped (launcher
  menu). This is also the first half of the transfer package (Phase 4).
- Help topic "OmniCard Personal" (what it is, where the data lives, backups, what's Server-only).

### Phase 3: launcher, packaging, release (built 2026-12-09, branch `feat/personal-edition`)

**Built:**
- `OmniCard.Personal` (net10.0 WinExe, **NativeAOT**, plain Win32 through `LibraryImport` instead of
  WinForms): one 8 MB exe with no runtime files, so it shares a folder with the self-contained web app
  without either overwriting the other's DLLs (WinForms would have added the ~60 MB desktop runtime and
  clashing framework files). `TrayIcon` (message-only window, `Shell_NotifyIcon`, popup menu, re-adds on
  `TaskbarCreated`), `ServerProcess` (child in a kill-on-close job object; console → `logs/server-console.log`;
  readiness = `/api/auth/status`; stop = `stop` + close stdin, kill after 30 s), `PortChooser` (remembered
  port in `launcher.json`, default 47180, checks IPv4 + IPv6 loopback because Kestrel's `localhost` binds
  both), `StartWithWindows` (HKCU Run, `--background`; removed by Velopack's uninstall hook), `Updater`
  (Velopack `GithubSource`, check 1 min after start + daily, download in background, install on Quit or
  "Restart to update"), single instance per data folder (mutex + an event that opens the browser).
  Retry/Cancel dialog with the log folder when the server exits unexpectedly; exit 75 restarts it.
- Web: `PersonalLauncherLink` (`--Personal:Launcher=true`) stops the app when stdin says `stop` or closes.
- `OmniCard.Personal/publish-personal.ps1`: SPA, web app self-contained win-x64, launcher AOT into one
  `app` folder; drops PDBs, `web.config`, `install-service.ps1`, Tesseract's x86 DLLs; `-Pack` runs `vpk pack`
  (packId `OmniCardPersonal`, fixed forever) and names the downloads. 241 MB folder → 132 MB Setup /
  125 MB portable zip.
- `release.yml` job `publish-personal` (needs `ci`): `vpk download github` (previous release, for deltas;
  allowed to fail), the script with `-Pack`, uploads Setup, portable zip, `releases.win.json` and this
  version's nupkgs. The Server job is unchanged.
- THIRD-PARTY-NOTICES + Components tab: Velopack 1.2.161 (MIT). README: "Which download do I want?"
  table + packaging notes. Help topic: install, tray icon, updates, uninstall. CLAUDE.md.
- Tests: `LauncherTests` (port choice, the web app's command line, settings round trip, instance name,
  launcher ↔ web constants: restart exit code and default data folder); fast suite 3215/3215.

**Verified live** (published `app` folder, scratch data folder, `--background`): the launcher started the
web app on 47180 and saved the port; a second launch handed over and exited; a restore through the API
exited 75 and the launcher restarted the server (new PID, Safety backup made); killing the launcher took the
server down (job object); `stop` on stdin stopped the web app cleanly (exit 0). `vpk pack` produced the
Setup, portable zip, full nupkg and `releases.win.json`.

**Not verified:** clicking the tray menu and its notifications, running the Setup (installs into the
real profile), an actual update (needs two published releases), the release job itself, and the
Ubuntu leg of CI building the new project (it should only warn NETSDK1074 about the icon).

**Changed from the plan:** the Server's in-app update check from the desktop days isn't wired into the web
app, so there was nothing to make edition-aware. The "take a backup before installing an update" step
relies on the web app's Safety backup before pending migrations.

**Original plan:**

- **`OmniCard.Personal`** (net10.0-windows, WinExe, WinForms `NotifyIcon`):
  - single instance (named mutex; a second launch just opens the browser),
  - finds a free port, starts `OmniCard.Web.exe --edition personal --urls http://127.0.0.1:<port>` from
    its own folder as a child process inside a Job Object (the server dies with the launcher), waits for
    `/api/auth/status`, opens the browser,
  - tray: Open OmniCard, Back up now, Open data folder, Check for updates, Start with Windows, Quit,
  - shows a dialog if the server exits early (port, locked DB, failed migration) with the log path.
  Child process rather than hosting in-process: `OmniCard.Web` keeps its shape and its `wwwroot` paths,
  and the same exe still runs headless.
- **Publish layout:** one folder: launcher + `OmniCard.Web` (self-contained, win-x64), SPA in
  `wwwroot/app`, tessdata, no PDBs.
- **Velopack:** `vpk pack` produces `OmniCard-Personal-Setup.exe`, the full/delta packages and
  `releases.win.json`; `UpdateManager` with `GithubSource` in the launcher (check at start + daily, install
  on Quit; take a backup first). The packid stays fixed forever.
- **`release.yml`:** a second job `publish-personal` (same tag/version): build SPA, publish both
  projects self-contained, `vpk pack`, upload `OmniCard-Personal-v{VERSION}-win-x64-Setup.exe`,
  `OmniCard-Personal-v{VERSION}-win-x64-portable.zip` and the Velopack files. The Server zip is unchanged.
  CI builds the launcher on Windows only.
- The Server's in-app update check must ignore Personal assets (and vice versa).
- README: a "Which download do I want?" table at the top; Personal install/uninstall/data location.
  `THIRD-PARTY-NOTICES.txt` + Admin Components tab: Velopack.

### Phase 4: upgrade path (Personal → Server) (built 2026-12-09, branch `feat/personal-edition`)

**Built:**
- `OmniCard.Data/Transfer`: `TransferPackage` (format 1: manifest + `db/omnicard.db` + `corrections/<suffix>.json`
  + `settings/` + `files/<folder>/…`, SHA-256 per entry), `TransferPackageWriter` (VACUUM INTO snapshot, row counts,
  pictures stored uncompressed), `TransferPackageReader` (checks format, presence, sizes and hashes; only
  manifest entries are read; picture names must stay inside `DataDirectoryFiles.CarriedFolders`),
  `DataDirectoryFiles` (every settings file → Carry / MachineLocal / Never; picture folders `scans`,
  `scan-batches`, `trades`, `branding`), `TransferColumns` (user-id columns re-pointed, full-path columns moved),
  `TransferTargetContext` + `StoreCopier` (ids kept; SQL Server NOCHECK + IDENTITY_INSERT inside the
  transaction, SQLite `foreign_keys` pragma; constraints checked before commit), `TransferImporter`
  (`FindBlockingData` precheck → extract + SQLite-migrate the snapshot, refusing unknown (newer) migrations →
  pictures → every table in **one transaction** (seed rows Sites/DeckTypes/MigrationState replaced; Users, Roles,
  SiteAccessGrants not copied; the importing user's clashing preferences replaced) → corrections merged per
  catalog → settings written where missing → report). `SqliteSnapshot` (shared with backups).
- Personal: `TransferExportService` + `TransferExportController` (`/api/transfer/export`: start in the background,
  status/progress, download, delete; newest 3 kept in `{dataDir}/transfer`); Settings ▸ **Move to OmniCard
  Server** (`TransferCard`); tray item **Create transfer file** (waits, then opens Explorer on the file).
- Server: `TransferImportService` + `TransferImportController` (`/api/transfer/import`, admins, `[ServerEditionOnly]`):
  precheck, 16 MB resumable pieces up to 32 GB into `{dataDir}/transfer-uploads/{id}`, background import as the
  uploading admin, package deleted afterwards, report kept; an import interrupted by a restart is marked failed
  (says whether the collection got in). Permission + site-access caches invalidated. Settings ▸ **Import from
  OmniCard Personal**; a brand-new server's Dashboard offers it (`TransferOffer`, "Start fresh" = preference
  `transfer.offer`).
- `OmniCard.DbMigrator import-package <file> --data <dir> [--connection] [--user]` (the old positional copy stays,
  also as `import-legacy`); references `OmniCard.Migrations.Sqlite`.
- Help topic `move-to-server` (+ Administration tab table, Personal topic), README ▸ Upgrading from OmniCard
  Personal, CLAUDE.md rules.
- Tests: `TransferImporterTests` (round trip keeping ids, user re-pointing, path moving, files/settings/corrections,
  non-empty server refused and untouched, newer migration refused, newer format refused, damaged file refused
  before the database copy, unsafe picture names, model guards: every `*UserId` column listed, no shadow
  properties), `DataDirectoryFilesTests` (scans the code for data-directory `*.json` names; 18 found),
  `TransferExportServiceTests`.

**Changed from the plan:** settings files the server already has are kept and listed (no per-file merge); the
precheck allows users, roles, user preferences and a fresh server's seed rows (anything else blocks, including an
admin's saved views made before importing); `card-images/` is never carried (no option); the import doesn't queue
catalog downloads, the report links to Catalog data; the SQL Server leg was verified live rather than by a LocalDB
test.

**Original plan:**


**Package (`.omnicard`, a zip)**
- `manifest.json`: package format version, app version, last applied SQLite migration id, created at,
  machine name, row counts per table, games with corrections, file list with SHA-256.
- `db/omnicard.db` (`VACUUM INTO` snapshot, consistent while the app runs).
- `corrections/<game>.json`: every `HashCorrection` row per catalog. Catalog data itself is not carried.
- `files/`: `scans/`, scan-batch images still under review, `branding/`, trade photos; optional
  `card-images/` (off by default; the server re-downloads art).
- `settings/`: the settings files marked *carry*. A `DataDirectoryFiles` registry gives each file its
  rule: carry (sales, buy list, set-code overrides, order templates, labels-related, scan badges,
  scanner profiles/calibration, catalog languages), machine-local (scan-folder paths, catalog-schedule
  state, session/upload), never (`dataprotection-keys`: eBay must be reconnected on the server, said
  plainly in the UI). A test asserts every settings file name in the code is registered.
- Personal: Settings ▸ Move to OmniCard Server ▸ **Create transfer file** (also a tray item). Explains
  what's carried and what isn't (eBay connection, watched-folder paths).

**Shared transfer code** (`OmniCard.Data/Transfer`, used by the server and DbMigrator):
- `StoreCopier`: the DbMigrator copy loop moved into a class (all entity types, FK checks off, ids kept,
  batched, progress callback, one transaction per table batch, `CHECK CONSTRAINT` at the end).
- `PackageReader`: validates the manifest + hashes, extracts to a temp folder, refuses a package from a
  **newer** app version ("update the server first"), then runs the SQLite migrations on the extracted
  copy to bring it up to the server's version (the server ships the SQLite migrations assembly).

**Server import** (admin, `POST /api/transfer/import`, reusing the resumable piece upload of
`ScanZipUploadService` for large packages):
- Precheck: the store holds only seed rows (the Admin user, Default site, built-in deck types, roles);
  otherwise refuse in v1 and say why.
- Copy: seed rows in the target are replaced by the package's own (same ids), **except users**: every
  user-owned row (`UserPreference`, `SavedView`, `SavedSearch`, `DashboardLayout`, created-by fields)
  is re-pointed from the Personal owner to the importing admin. A test lists every entity with a user id
  so a new one can't be missed.
- Corrections: upserted into each game's catalog DB (`HashCorrectionUpsert`).
- Files: copied under the server's data dir; `ScanImagePath`/`TradePhotoPath` rewritten relative to it.
- Settings: carried files written only where the server has none, else merged per file (listed in the
  report).
- Runs as a background job with progress; afterwards invalidates `PermissionService`,
  `SiteAccessService` and the other caches, writes an import report (counts per table vs manifest, files,
  skipped settings) and tells the admin to download catalogs for the imported games (or queues it).
- Offered in two places: Settings ▸ Administration ▸ Import from OmniCard Personal, and the first
  sign-in of a brand-new server ("Start fresh" / "Import from OmniCard Personal").

**CLI:** `OmniCard.DbMigrator import-package <file.omnicard> --connection "<cs>" --data "<dir>"` for
headless/very large moves; the old `inventory.db` path stays as `import-legacy`. Update its catalog list
(Cyberpunk, Lorcana, SWU) through the shared game table.

**Tests:** package round-trip (Personal SQLite → package → reader → SQLite target, row counts + ids);
user re-pointing; settings rules; a version-too-new package refused. The SQL Server leg runs against
LocalDB, tagged so it is skipped where LocalDB isn't installed; verified live once before release.

Help topic "Move to OmniCard Server" on both editions; README ▸ "Upgrading from OmniCard Personal".

### Phase 5 (later, not v1)

- **Phone / LAN access in Personal:** "Let phones on my network use OmniCard" binds `0.0.0.0`, requires
  a password for non-loopback requests, and shows a QR code with the LAN address. Note: browsers allow
  live camera (`getUserMedia`) only over HTTPS, so over plain LAN HTTP a phone gets photo upload
  (`<input capture>`), not the live camera view.
- Merge a Personal package into a server that already has data, as a **new site** (id remapping of
  every FK, name clashes per site are already impossible).
- macOS/Linux Personal builds (same web app, no tray; Velopack supports both).
- Native window (WebView2) instead of the browser.
- Server → Personal (take a copy home) if ever wanted; the copier is provider-neutral apart from
  `IDENTITY_INSERT`.

## Rules to add to CLAUDE.md when Phase 1 lands

- A change to `OmniCardDbContext`'s model needs a migration in **both** `OmniCard.Web/Migrations` (SQL
  Server) and `OmniCard.Migrations.Sqlite`; `HasPendingModelChanges` tests enforce it.
- A new catalog column goes through `CatalogSchema.AddColumnIfMissing` (both providers).
- A new data-directory settings file must be registered in `DataDirectoryFiles` with its transfer rule.
- A new entity that stores a user id must be in the import's user re-pointing list.
- A new feature that only makes sense with several users/sites is marked `[ServerEditionOnly]` and
  hidden through `useEdition()` (added to CLAUDE.md with Phase 2).

## Answered (2026-12-09)

1. Names: **OmniCard Personal** / **OmniCard Server**.
2. Feature cut as proposed: sales/orders/eBay stay; Intake, store credit and Kiosk are Server-only.
3. Phone scanning to Personal is **not** needed in v1 (LAN access stays in Phase 5).
4. **No code signing** for now: the installer ships unsigned (SmartScreen warns on first run; say so
   in the README's install steps).
