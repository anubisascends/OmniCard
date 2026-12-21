import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { clientAppDir, databasePrefix, isCI, runId, serverEdition, sqlServer } from './env';

/**
 * Drops the run's SQL Server databases (store + one per catalog) once the servers have stopped, and any
 * left by a crashed run more than a day ago. Skipped in CI (its SQL Server container goes away) and with
 * OMNICARD_E2E_KEEP_DATABASES=1 (to look at what a run left), and when the Server edition never started
 * (`--project=personal`: no SQL Server needed). The data folders stay under test-results/ until the next run.
 */
export default function globalTeardown() {
  if (isCI || process.env.OMNICARD_E2E_KEEP_DATABASES === '1') return;
  // The server fills its (empty) data folder at startup, so an empty one means it never ran.
  if (!fs.existsSync(serverEdition.dataDir) || fs.readdirSync(serverEdition.dataDir).length === 0) return;
  try {
    execFileSync('dotnet', ['run', path.join(clientAppDir, 'e2e', 'tools', 'DropE2EDatabases.cs'), '--', databasePrefix, runId], {
      stdio: ['ignore', 'ignore', 'inherit'],
      env: { ...process.env, OMNICARD_E2E_SQL_CONNECTION: sqlServer, DOTNET_NOLOGO: '1', DOTNET_CLI_TELEMETRY_OPTOUT: '1' },
    });
  } catch (err) {
    // Never fail a green run over cleanup; the next run's teardown sweeps what's older than a day.
    console.warn(`[e2e] Could not drop the run's databases (${databasePrefix}${runId}*): ${(err as Error).message}`);
  }
}
