/**
 * Where and how the E2E suite runs OmniCard: shared by playwright.config.ts, global setup/teardown and
 * the specs. Everything a run touches is its own:
 *  - Server edition: a throwaway SQL Server database `OmniCardE2E_<run>` plus its own catalog databases
 *    (`--CatalogDatabasePrefix`), dropped again by global teardown (not in CI, whose SQL Server container
 *    is thrown away anyway);
 *  - Personal edition: SQLite files in its own data folder;
 *  - both: an empty settings folder (`--SettingsDirectory`), so the developer's
 *    %LOCALAPPDATA%\OmniCard\appsettings.json (read after the command line, so it would win) never
 *    points a test server at real data.
 * Data folders live under test-results/, which Playwright empties at the start of every run, and keep
 * the server logs (`logs/`) for a failed run.
 */
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const clientAppDir = fileURLToPath(new URL('..', import.meta.url));
export const webProjectDir = path.resolve(clientAppDir, '..');
export const repoRoot = path.resolve(webProjectDir, '..');

export const isCI = !!process.env.CI;

/** Build configuration of OmniCard.Web the servers run from (global setup builds it). */
export const configuration = process.env.OMNICARD_E2E_CONFIGURATION ?? 'Release';
export const serverDll = path.join(webProjectDir, 'bin', configuration, 'net10.0', 'OmniCard.Web.dll');
export const spaIndex = path.join(webProjectDir, 'wwwroot', 'app', 'index.html');

// The config file is loaded again by every worker; the first load fixes the run id in the environment,
// which the workers inherit, so every process agrees on the database name.
process.env.OMNICARD_E2E_RUN_ID ??= `${Date.now().toString(36)}${Math.floor(Math.random() * 36 ** 3).toString(36)}`;
export const runId = process.env.OMNICARD_E2E_RUN_ID;

/** Prefix of every database an E2E run creates (teardown drops this run's, and stale ones of crashed runs). */
export const databasePrefix = 'OmniCardE2E_';
export const storeDatabase = `${databasePrefix}${runId}`;

/** SQL Server without a database name. Local default: this PC's default instance, Windows sign-in. */
export const sqlServer =
  process.env.OMNICARD_E2E_SQL ?? 'Server=localhost;Trusted_Connection=True;TrustServerCertificate=True;';

export const runRoot = path.join(clientAppDir, 'test-results', 'omnicard');

export interface E2EServer {
  edition: 'server' | 'personal';
  port: number;
  baseURL: string;
  dataDir: string;
  settingsDir: string;
}

function server(edition: E2EServer['edition'], fallbackPort: number): E2EServer {
  const envPort = Number(process.env[`OMNICARD_E2E_${edition.toUpperCase()}_PORT`]);
  const port = Number.isInteger(envPort) && envPort > 0 ? envPort : fallbackPort;
  return {
    edition,
    port,
    // 127.0.0.1, not localhost: Personal only answers a loopback Host, and this skips an IPv6 attempt.
    baseURL: `http://127.0.0.1:${port}`,
    dataDir: path.join(runRoot, edition, 'data'),
    settingsDir: path.join(runRoot, edition, 'settings'),
  };
}

export const serverEdition = server('server', 5055);
export const personalEdition = server('personal', 5056);

/** The local stand-in for tcgcsv.com (e2e/stubs/tcgcsv.ts) both servers update their catalogs from. */
export const tcgcsvStub = (() => {
  const envPort = Number(process.env.OMNICARD_E2E_TCGCSV_PORT);
  const port = Number.isInteger(envPort) && envPort > 0 ? envPort : 5057;
  return { port, baseURL: `http://127.0.0.1:${port}` };
})();

export const adminUser = { username: 'Admin', password: 'admin' };

/** Signed-in Admin session the `server` projects start from (written by auth.setup.ts). */
export const adminStorageState = path.join(clientAppDir, 'e2e', '.auth', 'admin.json');

export function storeConnectionString(): string {
  const base = sqlServer.trim().replace(/;?$/, ';');
  return `${base}Database=${storeDatabase};`;
}
