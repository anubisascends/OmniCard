import { execSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import {
  clientAppDir,
  configuration,
  personalEdition,
  runRoot,
  serverDll,
  serverEdition,
  spaIndex,
  webProjectDir,
} from './env';

/**
 * Runs before the servers start (Playwright starts project servers after global setup):
 *  - builds the SPA when a source file is newer than wwwroot/app (so a run never tests a stale bundle),
 *  - builds OmniCard.Web in the run's configuration,
 *  - makes each edition's empty data + settings folders.
 * CI builds both itself first and sets OMNICARD_E2E_SKIP_BUILD=1.
 */
export default function globalSetup() {
  if (process.env.OMNICARD_E2E_SKIP_BUILD !== '1') {
    if (spaIsStale()) run('npm run build', clientAppDir, 'Building the SPA (a source file is newer than wwwroot/app)');
    run(`dotnet build OmniCard.Web.csproj -c ${configuration} --nologo -v q`, webProjectDir, `Building OmniCard.Web (${configuration})`);
  }
  if (!fs.existsSync(spaIndex)) throw new Error(`No SPA build at ${spaIndex}. Run "npm run build" in OmniCard.Web/ClientApp.`);
  if (!fs.existsSync(serverDll)) throw new Error(`No server build at ${serverDll}. Run "dotnet build OmniCard.Web -c ${configuration}".`);

  fs.rmSync(runRoot, { recursive: true, force: true });
  for (const s of [serverEdition, personalEdition]) {
    fs.mkdirSync(s.dataDir, { recursive: true });
    fs.mkdirSync(s.settingsDir, { recursive: true });
  }
}

function run(command: string, cwd: string, title: string) {
  console.log(`[e2e] ${title}…`);
  execSync(command, { cwd, stdio: 'inherit' });
}

/** Whether anything the SPA build reads changed after the last build. */
function spaIsStale(): boolean {
  if (!fs.existsSync(spaIndex)) return true;
  const built = fs.statSync(spaIndex).mtimeMs;
  const inputs = ['src', 'public', 'index.html', 'kiosk.html', 'browse.html', 'vite.config.ts', 'package-lock.json', 'tsconfig.json'];
  return inputs.some((p) => newest(path.join(clientAppDir, p)) > built);
}

function newest(p: string): number {
  if (!fs.existsSync(p)) return 0;
  const stat = fs.statSync(p);
  if (!stat.isDirectory()) return stat.mtimeMs;
  let latest = stat.mtimeMs;
  for (const entry of fs.readdirSync(p)) latest = Math.max(latest, newest(path.join(p, entry)));
  return latest;
}
