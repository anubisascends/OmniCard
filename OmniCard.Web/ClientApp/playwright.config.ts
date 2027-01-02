import { defineConfig, devices, type PlaywrightTestConfig } from '@playwright/test';
import {
  adminStorageState,
  configuration,
  isCI,
  personalEdition,
  serverDll,
  serverEdition,
  storeConnectionString,
  storeDatabase,
  tcgcsvStub,
  webProjectDir,
  type E2EServer,
} from './e2e/env';
import { cardNexusBasePath } from './e2e/stubs/cardnexus';

/**
 * OmniCard's browser (E2E) suite: real OmniCard.Web + the built SPA, started by Playwright per project.
 *  - `server`   OmniCard Server on a throwaway SQL Server database, signed in as the seeded Admin
 *               (`setup` signs in once and saves the session);
 *  - `personal` OmniCard Personal on SQLite (no sign-in): edition gating (`personal-setup` checks the
 *               first-run Welcome dialog and skips it).
 * Catalog data comes from a local TCGCSV stub (e2e/stubs/tcgcsv.ts, a few Pokémon cards in
 * e2e/data/tcgcsv), which the setup projects load through the real catalog update.
 * `npx playwright test --project=personal` needs no SQL Server. Firefox/WebKit runs of the server specs
 * are opt-in: `--project=server-firefox` / `--project=server-webkit`.
 * See CLAUDE.md ▸ Playwright E2E tests.
 */

type WebServer = Exclude<NonNullable<PlaywrightTestConfig['webServer']>, unknown[]>;

function omniCard(s: E2EServer, extraArgs: string[], env: Record<string, string> = {}): WebServer {
  const args = [
    `"${serverDll}"`,
    `--urls ${s.baseURL}`,
    `--db "${s.dataDir}"`,
    `--SettingsDirectory "${s.settingsDir}"`,
    ...extraArgs,
  ];
  return {
    command: `dotnet ${args.join(' ')}`,
    // The content root (wwwroot/app = the SPA build) is the working directory when the dll is run directly.
    cwd: webProjectDir,
    url: `${s.baseURL}/api/auth/status`,
    // First start creates and migrates the store and one catalog database per game.
    timeout: 240_000,
    // Never attach to something already on the port unless asked to: it could be a server with real data.
    reuseExistingServer: !isCI && process.env.OMNICARD_E2E_REUSE === '1',
    stdout: 'ignore',
    stderr: 'pipe',
    env: {
      ASPNETCORE_ENVIRONMENT: 'Production',
      DOTNET_NOLOGO: '1',
      // Server log under test-results/omnicard/<edition>/data/logs (uploaded by CI when a run fails).
      Logging__File__Enabled: 'true',
      'Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command': 'Warning',
      'Logging__LogLevel__Microsoft.AspNetCore': 'Warning',
      // Catalog updates read the local TCGCSV stub, never tcgcsv.com.
      CatalogSources__TcgCsv: tcgcsvStub.baseURL,
      // Slab certificates come from the same stub, never api.psacard.com.
      CatalogSources__Psa: tcgcsvStub.baseURL,
      // Store events are written to a pretend Google Calendar on it too, never to googleapis.com.
      CatalogSources__GoogleApi: tcgcsvStub.baseURL,
      CatalogSources__GoogleToken: tcgcsvStub.baseURL,
      // And CardNexus's API, never public-api.cardnexus.com.
      CardNexus__BaseUrl: `${tcgcsvStub.baseURL}${cardNexusBasePath}`,
      // Exchange rates, never api.frankfurter.dev.
      ExchangeRates__BaseUrl: `${tcgcsvStub.baseURL}/exchange`,
      ...env,
    },
    name: `OmniCard ${s.edition} (${configuration})`,
  };
}

const serverWebServer = omniCard(serverEdition, [`--CatalogDatabasePrefix ${storeDatabase}`], {
  // Through the environment, not the command line: it can hold a password.
  ConnectionStrings__OmniCard: storeConnectionString(),
});
const personalWebServer = omniCard(personalEdition, ['--edition personal']);

/** The TCGCSV stand-in: started once for the whole run (whichever editions run), before their servers. */
const tcgcsvWebServer: WebServer = {
  command: `node e2e/stubs/tcgcsv.ts ${tcgcsvStub.port}`,
  url: `${tcgcsvStub.baseURL}/tcgplayer/3/groups`,
  timeout: 30_000,
  reuseExistingServer: !isCI && process.env.OMNICARD_E2E_REUSE === '1',
  stdout: 'ignore',
  stderr: 'pipe',
  name: 'TCGCSV stub',
};

const signedIn = { baseURL: serverEdition.baseURL, storageState: adminStorageState };

export default defineConfig({
  testDir: './e2e',
  globalSetup: './e2e/global-setup.ts',
  globalTeardown: './e2e/global-teardown.ts',
  webServer: tcgcsvWebServer,
  fullyParallel: true,
  forbidOnly: isCI,
  retries: isCI ? 2 : 0,
  // Every spec shares one server (and database) per edition; a couple of workers keep SQL Server calm.
  workers: isCI ? 2 : undefined,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: isCI ? [['list'], ['html', { open: 'never' }], ['github']] : [['list'], ['html', { open: 'never' }]],
  use: {
    trace: 'on-first-retry',
    screenshot: 'only-on-failure',
    video: 'retain-on-failure',
    actionTimeout: 15_000,
    navigationTimeout: 30_000,
    locale: 'en-US',
    timezoneId: 'UTC',
    viewport: { width: 1440, height: 900 },
  },
  projects: [
    {
      name: 'setup',
      testMatch: /auth\.setup\.ts$/,
      use: { ...devices['Desktop Chrome'], baseURL: serverEdition.baseURL },
      webServer: serverWebServer,
    },
    {
      name: 'server',
      testDir: './e2e/server',
      dependencies: ['setup'],
      use: { ...devices['Desktop Chrome'], ...signedIn, viewport: { width: 1440, height: 900 } },
    },
    {
      // Specs that add a second site, which changes what every other page asks for: only once `server` is done.
      // OMNICARD_E2E_SITES_ONLY=1 with --project=server-sites leaves the other specs out.
      name: 'server-sites',
      testDir: './e2e/server-sites',
      dependencies: [process.env.OMNICARD_E2E_SITES_ONLY === '1' ? 'setup' : 'server'],
      use: { ...devices['Desktop Chrome'], ...signedIn, viewport: { width: 1440, height: 900 } },
    },
    {
      name: 'server-firefox',
      testDir: './e2e/server',
      dependencies: ['setup'],
      default: false,
      use: { ...devices['Desktop Firefox'], ...signedIn, viewport: { width: 1440, height: 900 } },
    },
    {
      name: 'server-webkit',
      testDir: './e2e/server',
      dependencies: ['setup'],
      default: false,
      use: { ...devices['Desktop Safari'], ...signedIn, viewport: { width: 1440, height: 900 } },
    },
    {
      name: 'personal-setup',
      testMatch: /personal\.setup\.ts$/,
      use: { ...devices['Desktop Chrome'], baseURL: personalEdition.baseURL },
      webServer: personalWebServer,
    },
    {
      name: 'personal',
      testDir: './e2e/personal',
      dependencies: ['personal-setup'],
      use: { ...devices['Desktop Chrome'], baseURL: personalEdition.baseURL, viewport: { width: 1440, height: 900 } },
    },
  ],
});
