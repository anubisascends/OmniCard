<#
.SYNOPSIS
  Builds OmniCard Personal: the self-contained web app (Edition=Personal) and the NativeAOT tray launcher in
  one folder, then (with -Pack) the Velopack installer, portable zip and update packages.

.DESCRIPTION
  Used by the release workflow (publish-personal job) and by hand. Needs the .NET 10 SDK, Node (unless
  -SkipSpa), the Visual Studio C++ build tools (NativeAOT links with MSVC) and, for -Pack, Velopack's vpk
  tool (dotnet tool install -g vpk --version <the Velopack package version in OmniCard.Personal.csproj>).

  Output:
    <Output>\app         the folder Velopack packs: OmniCard.Personal.exe + OmniCard.Web.exe and everything it needs
    <Output>\releases    (-Pack) OmniCardPersonal-win-Setup.exe, -Portable.zip, *-full.nupkg (+ deltas), releases.win.json
    <Output>\OmniCard-Personal-v<Version>-win-x64-Setup.exe / -portable.zip   (-Pack) the files people download

.EXAMPLE
  ./OmniCard.Personal/publish-personal.ps1 -Version 2.5.0 -Pack
#>
param(
    # The version (no leading v). Empty = MinVer's, from the git tags.
    [string]$Version = '',
    [string]$Output = (Join-Path $PSScriptRoot '..\artifacts\personal'),
    # The SPA is already built into OmniCard.Web/wwwroot/app.
    [switch]$SkipSpa,
    # Also run vpk pack. Put the previous release's packages in <Output>\releases first for delta updates
    # (vpk download github ...).
    [switch]$Pack,
    # The vpk command (a path when it isn't on PATH).
    [string]$Vpk = 'vpk'
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$Output = [System.IO.Path]::GetFullPath($Output)
$app = Join-Path $Output 'app'
$releases = Join-Path $Output 'releases'
$packId = 'OmniCardPersonal'

function Invoke-Step([string]$what, [scriptblock]$command) {
    Write-Host "==> $what" -ForegroundColor Cyan
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

# NativeAOT finds the MSVC linker through vswhere, which isn't on PATH outside a VS developer prompt.
$vsInstaller = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if ((Test-Path $vsInstaller) -and -not ($env:PATH -split ';' -contains $vsInstaller)) {
    $env:PATH = "$env:PATH;$vsInstaller"
}

$versionArgs = @()
if ($Version) { $versionArgs = @("-p:MinVerVersionOverride=$Version") }

if (-not $SkipSpa) {
    Push-Location (Join-Path $root 'OmniCard.Web\ClientApp')
    try { Invoke-Step 'Build the SPA' { npm run build } } finally { Pop-Location }
}

if (Test-Path $app) { Remove-Item $app -Recurse -Force }

# The web app, self-contained: home users don't have the ASP.NET Core runtime.
Invoke-Step 'Publish OmniCard.Web (self-contained)' {
    dotnet publish (Join-Path $root 'OmniCard.Web\OmniCard.Web.csproj') -c Release -r win-x64 --self-contained true @versionArgs -o $app
}
# The launcher, NativeAOT: one exe with no runtime files, so nothing it ships overwrites the web app's.
Invoke-Step 'Publish OmniCard.Personal (NativeAOT launcher)' {
    dotnet publish (Join-Path $root 'OmniCard.Personal\OmniCard.Personal.csproj') -c Release -r win-x64 @versionArgs -o $app
}

# Server-only files, debug symbols, and Tesseract's 32-bit DLLs (this build is 64-bit only).
Get-ChildItem $app -Filter '*.pdb' -Recurse | Remove-Item -Force
if (Test-Path (Join-Path $app 'x86')) { Remove-Item (Join-Path $app 'x86') -Recurse -Force }
foreach ($serverOnly in @('web.config', 'install-service.ps1')) {
    $path = Join-Path $app $serverOnly
    if (Test-Path $path) { Remove-Item $path -Force }
}
foreach ($required in @('OmniCard.Personal.exe', 'OmniCard.Web.exe', 'wwwroot\app\index.html')) {
    if (-not (Test-Path (Join-Path $app $required))) { throw "$required is missing from $app." }
}
$size = (Get-ChildItem $app -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Host ("OmniCard Personal is in {0} ({1:N0} MB)." -f $app, $size) -ForegroundColor Green

if ($Pack) {
    if (-not $Version) {
        $Version = (Get-Item (Join-Path $app 'OmniCard.Web.dll')).VersionInfo.ProductVersion -replace '\+.*$', ''
    }
    New-Item -ItemType Directory -Force $releases | Out-Null
    Invoke-Step "Pack OmniCard Personal $Version with Velopack" {
        & $Vpk pack --packId $packId --packVersion $Version --packDir $app --mainExe 'OmniCard.Personal.exe' `
            --packTitle 'OmniCard Personal' --packAuthors 'Andrew Riebe' `
            --icon (Join-Path $root 'OmniCard.Personal\omnicard.ico') --outputDir $releases
    }
    Copy-Item (Join-Path $releases "$packId-win-Setup.exe") (Join-Path $Output "OmniCard-Personal-v$Version-win-x64-Setup.exe") -Force
    Copy-Item (Join-Path $releases "$packId-win-Portable.zip") (Join-Path $Output "OmniCard-Personal-v$Version-win-x64-portable.zip") -Force
    Write-Host "Installer and portable zip are in $Output; update packages in $releases." -ForegroundColor Green
}
