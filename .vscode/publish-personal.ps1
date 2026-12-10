<#
.SYNOPSIS
  Builds OmniCard Personal into artifacts\personal\app (OmniCard.Personal/publish-personal.ps1) and starts its
  tray launcher, which starts the web app and opens the browser. Used by the "Publish Personal" VS Code task.

  A copy already running from that folder is stopped first, or its files couldn't be replaced. It uses the
  normal Personal data folder (%LOCALAPPDATA%\OmniCard Personal) unless -DataDir is given.
#>
param(
    [string]$DataDir = '',
    # The SPA is already built into OmniCard.Web/wwwroot/app.
    [switch]$SkipSpa
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$output = Join-Path $root 'artifacts\personal'
$app = Join-Path $output 'app'

# Stop the launcher first: its job object takes its web app down with it. Then anything left in the folder.
foreach ($name in @('OmniCard.Personal', 'OmniCard.Web')) {
    $running = Get-Process -Name $name -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith("$app\", [StringComparison]::OrdinalIgnoreCase) }
    foreach ($process in $running) {
        Write-Host "Stopping $name (PID $($process.Id)) from the last publish." -ForegroundColor Yellow
        Stop-Process -Id $process.Id -Force
        $process.WaitForExit(15000) | Out-Null
    }
}

$publishArgs = @{ Output = $output }
if ($SkipSpa) { $publishArgs.SkipSpa = $true }
& (Join-Path $root 'OmniCard.Personal\publish-personal.ps1') @publishArgs

$launcher = Join-Path $app 'OmniCard.Personal.exe'
$launcherArgs = @()
if ($DataDir) { $launcherArgs = @('--db', "`"$DataDir`"") }
Write-Host "==> Start OmniCard Personal" -ForegroundColor Cyan
if ($launcherArgs) { Start-Process -FilePath $launcher -ArgumentList $launcherArgs -WorkingDirectory $app }
else { Start-Process -FilePath $launcher -WorkingDirectory $app }
Write-Host "OmniCard Personal is starting: look for its tray icon; the browser opens when it's ready." -ForegroundColor Green
