# OmniCard - build the Docker image on this PC and publish it to a Linux server that runs Docker, over SSH.
# Run via the "Publish to Docker Server" VS Code task.
#
# Asks for the server's address, user name and password on every run and stores none of them: the
# password is only handed to ssh/scp through their own environment, and the SSH settings and the
# server's key go in a temp folder that is deleted at the end (also after an error or Ctrl+C).
#
# On the server everything lives in ~/omnicard (docker-compose.yml + .env, created on the first run).
# The server half is deploy-docker.sh. See README.md > Docker / Linux > Publish from VS Code.
#
# -Fresh (the "Publish to Docker Server (fresh install)" task, through deploy-docker-fresh.ps1) first
# deletes the OmniCard on the server, with its databases and data. It shows what goes and asks.

param([switch]$Fresh)

$ErrorActionPreference = 'Stop'

$Repo   = Split-Path -Parent $PSScriptRoot   # repo root (.vscode's parent)
$Ssh    = Join-Path $env:windir 'System32\OpenSSH\ssh.exe'
$Scp    = Join-Path $env:windir 'System32\OpenSSH\scp.exe'
$KeyGen = Join-Path $env:windir 'System32\OpenSSH\ssh-keygen.exe'
$Temp   = Join-Path ([IO.Path]::GetTempPath()) ("omnicard-docker-" + [guid]::NewGuid().ToString('N'))
$Utf8   = New-Object System.Text.UTF8Encoding $false
$script:Password = $null

function Get-PlainPassword { (New-Object System.Management.Automation.PSCredential 'x', $script:Password).GetNetworkCredential().Password }

# Runs ssh or scp. With a password it is given to that process only (see askpass.cmd below).
# -Capture returns the output instead of showing it; -StdIn is sent as is (PowerShell's own pipe would
# add a BOM or a CR). Returns an object with Code, StdOut and Out (StdOut plus the error output, where a
# server's login banner also lands).
function Invoke-Remote([string]$Exe, [string]$Arguments, [string]$StdIn, [switch]$Capture) {
    $start = New-Object System.Diagnostics.ProcessStartInfo $Exe, $Arguments
    $start.UseShellExecute = $false
    $start.WorkingDirectory = $Temp
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = [bool]$Capture
    $start.RedirectStandardError = [bool]$Capture
    if ($script:Password) {
        $start.EnvironmentVariables['OMNICARD_SSH_PASSWORD'] = Get-PlainPassword
        $start.EnvironmentVariables['SSH_ASKPASS'] = Join-Path $Temp 'askpass.cmd'
        $start.EnvironmentVariables['SSH_ASKPASS_REQUIRE'] = 'force'
    }
    $process = [System.Diagnostics.Process]::Start($start)
    try {
        if ($StdIn) {
            $bytes = $Utf8.GetBytes($StdIn)
            try { $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length); $process.StandardInput.BaseStream.Flush() } catch { }
        }
        try { $process.StandardInput.Close() } catch { }
        $text = ''
        $stdOut = ''
        if ($Capture) {
            $errors = $process.StandardError.ReadToEndAsync()
            $stdOut = $process.StandardOutput.ReadToEnd().Trim()
            $text = "$stdOut`n$($errors.Result)"
        }
        # In slices, so Ctrl+C is noticed.
        while (-not $process.WaitForExit(250)) { }
        [pscustomobject]@{ Code = $process.ExitCode; StdOut = $stdOut; Out = $text.Trim() }
    } finally {
        if (-not $process.HasExited) { $process.Kill() }
    }
}

function Test-Docker { cmd /c 'docker info >nul 2>&1'; $LASTEXITCODE -eq 0 }

# The server's shell scripts and compose file must have LF line endings, whatever git checked out here.
function Copy-WithLf([string]$From, [string]$Name) {
    [IO.File]::WriteAllText((Join-Path $Temp $Name), [IO.File]::ReadAllText($From).Replace("`r`n", "`n"), $Utf8)
}

$failed = $null
Push-Location $Repo
try {
    foreach ($tool in $Ssh, $Scp, $KeyGen) {
        if (-not (Test-Path -LiteralPath $tool)) { throw "Windows' OpenSSH client is missing. Add it in Settings > System > Optional features > OpenSSH Client." }
    }
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw "Docker isn't installed on this PC. The image is built here, so Docker Desktop (or similar) is needed." }

    # ---- 1. Where to ----
    $server = (Read-Host 'IP address of the Linux server (add :port if SSH is not on port 22)').Trim()
    $sshPort = 22
    if ($server -match '^([^:]+):(\d{1,5})$') { $server = $Matches[1]; $sshPort = [int]$Matches[2] }
    if ($server -notmatch '^[A-Za-z0-9][A-Za-z0-9.:-]*$') { throw "'$server' isn't an IP address or host name." }
    $user = (Read-Host 'User name').Trim()
    if ($user -notmatch '^[A-Za-z0-9_][A-Za-z0-9_.@-]*$') { throw "'$user' isn't a user name." }

    New-Item -ItemType Directory -Path $Temp | Out-Null
    $tempSlash = $Temp.Replace('\', '/')
    $known = Join-Path $Temp 'known_hosts'
    # Only these settings apply (-F): nothing from ~/.ssh/config, and no keys offered.
    [IO.File]::WriteAllText((Join-Path $Temp 'ssh_config'), (@(
        'Host *'
        "  Port $sshPort"
        "  UserKnownHostsFile `"$tempSlash/known_hosts`" `"$($env:USERPROFILE.Replace('\', '/'))/.ssh/known_hosts`""
        '  StrictHostKeyChecking accept-new'
        '  UpdateHostKeys no'
        '  PubkeyAuthentication no'
        '  PreferredAuthentications password,keyboard-interactive'
        '  NumberOfPasswordPrompts 1'
        '  ConnectTimeout 10'
        '  ServerAliveInterval 30'
        '  LogLevel INFO'
    ) -join "`n") + "`n", $Utf8)
    # ssh runs this to ask for the password. It holds no password itself: it prints the variable that
    # Invoke-Remote set, through PowerShell because cmd's echo would mangle characters such as % and &.
    [IO.File]::WriteAllText((Join-Path $Temp 'askpass.cmd'),
        "@powershell.exe -NoProfile -Command `"[Console]::OutputEncoding = New-Object Text.UTF8Encoding `$false; [Console]::Out.Write(`$env:OMNICARD_SSH_PASSWORD)`"`r`n", $Utf8)
    $target = "-l $user $server"
    $scpHost = if ($server.Contains(':')) { "[$server]" } else { $server }

    # ---- 2. Is it the right server? Asked before the password is sent anywhere ----
    Write-Host "Connecting to $server" -ForegroundColor Cyan
    $probe = Invoke-Remote $Ssh "-F ssh_config -o BatchMode=yes -o PreferredAuthentications=none $target true" -Capture
    if ($probe.Out -match 'IDENTIFICATION HAS CHANGED|Host key verification failed') {
        throw "$server answers with a different key than the one in $env:USERPROFILE\.ssh\known_hosts. If you reinstalled the server, run: ssh-keygen -R $server`nOtherwise this may not be your server."
    }
    if ($probe.Code -ne 0 -and $probe.Out -notmatch 'Permission denied') { throw "Can't connect to $server over SSH: $($probe.Out)" }
    if ((Test-Path -LiteralPath $known) -and (Get-Item -LiteralPath $known).Length -gt 0) {
        Write-Host "Key of this server: $((& $KeyGen -lf $known) -replace '^\d+ (\S+) .*\((\S+)\)$', '$2 $1')"
        if ((Read-Host 'Is this your server? It is asked each time, because nothing is stored (y/n)') -notmatch '^\s*y') { throw 'Cancelled.' }
    }

    $script:Password = Read-Host "Password for $user" -AsSecureString
    if ($script:Password.Length -eq 0) { throw 'No password given.' }

    # ---- 3. Check the server first, so a problem shows before the slow build ----
    Write-Host 'Checking the server' -ForegroundColor Cyan
    $r = Invoke-Remote $Ssh "-F ssh_config $target `"mkdir -p omnicard/upload && cd omnicard && pwd`"" -Capture
    if ($r.Code -ne 0) {
        if ($r.Out -match 'Permission denied \(') { throw "$server didn't accept that user name and password (or its SSH server doesn't allow passwords)." }
        throw "Can't prepare the folder omnicard on the server: $($r.Out)"
    }
    $dir = ($r.StdOut -split "`n")[-1].Trim()
    if ($dir -notmatch '^/[A-Za-z0-9_./@-]+$') { throw "Unexpected home folder on the server: $dir" }

    Copy-WithLf (Join-Path $PSScriptRoot 'deploy-docker.sh') 'deploy-docker.sh'
    Copy-WithLf (Join-Path $Repo 'docker-compose.yml') 'docker-compose.yml'
    Copy-WithLf (Join-Path $Repo '.env.example') 'env.example'
    $r = Invoke-Remote $Scp "-F ssh_config -q deploy-docker.sh docker-compose.yml env.example $user@${scpHost}:omnicard/upload/" -Capture
    if ($r.Code -ne 0) { throw "Couldn't copy files to the server: $($r.Out)" }

    # Users outside the docker group need sudo, which gets the same password on its input.
    $sudo = ''
    $stdin = ''
    $r = Invoke-Remote $Ssh "-F ssh_config $target `"docker info`"" -Capture
    if ($r.Code -ne 0) {
        $sudo = "sudo -S -p '' "
        $stdin = (Get-PlainPassword) + "`n"
        $asRoot = Invoke-Remote $Ssh "-F ssh_config $target `"${sudo}docker info`"" $stdin -Capture
        if ($asRoot.Code -ne 0) {
            throw "$user can't use Docker on the server, directly or with sudo.`n  docker: $(($r.Out -split "`n")[-1])`n  sudo:   $(($asRoot.Out -split "`n")[-1])`nTo allow it, run there: sudo usermod -aG docker $user"
        }
    }
    $script = "${sudo}sh $dir/upload/deploy-docker.sh"
    $freshArg = if ($Fresh) { ' fresh' } else { '' }
    $r = Invoke-Remote $Ssh "-F ssh_config $target `"$script check $dir$freshArg`"" $stdin -Capture
    if ($r.Code -ne 0) { throw $r.Out }

    if ($Fresh) {
        $r = Invoke-Remote $Ssh "-F ssh_config $target `"$script list`"" $stdin -Capture
        if ($r.Code -ne 0) { throw "Couldn't list what is installed on the server: $($r.Out)" }
        if ($r.StdOut) {
            Write-Host "`nA fresh install DELETES this OmniCard on ${server}:" -ForegroundColor Yellow
            Write-Host $r.StdOut
            Write-Host 'Every card, order, user, scan and catalog in it is gone for good. No backup is made.' -ForegroundColor Yellow
            Write-Host "The settings in $dir/.env are kept.`n"
            # The address rather than y/n: it makes you look at which server this is.
            if ((Read-Host "Type the server's address ($server) to delete it").Trim() -ne $server) { throw 'Cancelled. Nothing was deleted.' }
        } else {
            Write-Host 'There is no OmniCard on this server yet, so there is nothing to delete.'
        }
    }

    # ---- 4. Build the image here ----
    if (-not (Test-Docker)) {
        $desktop = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe'
        if (-not (Test-Path -LiteralPath $desktop)) { throw "Docker isn't running on this PC. Start it, then run the task again." }
        Write-Host 'Starting Docker Desktop' -ForegroundColor Cyan
        Start-Process $desktop
        $until = (Get-Date).AddMinutes(3)
        while (-not (Test-Docker)) {
            if ((Get-Date) -gt $until) { throw "Docker Desktop didn't start within 3 minutes. Start it, then run the task again." }
            Start-Sleep -Seconds 2
        }
    }
    # The build context has no git history, so the version is worked out here. A Docker tag can't hold a '+'.
    $version = "$(dotnet msbuild OmniCard.Web/OmniCard.Web.csproj -t:MinVer -getProperty:MinVerVersion)".Trim()
    if ($LASTEXITCODE -ne 0 -or $version -notmatch '^\d+\.\d+\.\d+[A-Za-z0-9.+-]*$') { throw "Couldn't work out the version (is the solution restored? run: dotnet restore OmniCard.slnx). Got: $version" }
    $version = $version.Replace('+', '-')
    $image = "omnicard-web:$version"
    Write-Host "Building $image" -ForegroundColor Cyan
    docker build --platform linux/amd64 --build-arg "APP_VERSION=$version" -t $image .
    if ($LASTEXITCODE -ne 0) { throw "docker build FAILED (exit $LASTEXITCODE)." }

    # ---- 5. Send it ----
    docker save -o (Join-Path $Temp 'image.tar') $image
    if ($LASTEXITCODE -ne 0) { throw "docker save FAILED (exit $LASTEXITCODE)." }
    $size = [math]::Round((Get-Item -LiteralPath (Join-Path $Temp 'image.tar')).Length / 1MB)
    Write-Host "Copying the image to the server ($size MB)" -ForegroundColor Cyan
    $r = Invoke-Remote $Scp "-F ssh_config image.tar $user@${scpHost}:omnicard/upload/"
    if ($r.Code -ne 0) { throw "Couldn't copy the image to the server (is its disk full?). OmniCard there is unchanged." }

    # ---- 6. Load and start it there ----
    Write-Host 'Installing on the server' -ForegroundColor Cyan
    $r = Invoke-Remote $Ssh "-F ssh_config $target `"$script install $dir $version$freshArg`"" $stdin
    if ($r.Code -ne 0) { throw "The install on the server FAILED (exit $($r.Code)) - see its output above." }
    $r = Invoke-Remote $Ssh "-F ssh_config $target `"$script port $dir`"" $stdin -Capture
    $port = if ($r.StdOut -match '(\d+)$') { $Matches[1] } else { '8080' }
    Write-Host "DONE - OmniCard $version is running: http://${scpHost}:$port/app/" -ForegroundColor Green
} catch {
    $failed = $_.Exception.Message
} finally {
    $script:Password = $null
    $stdin = $null
    Pop-Location
    if (Test-Path -LiteralPath $Temp) { Remove-Item -LiteralPath $Temp -Recurse -Force -ErrorAction SilentlyContinue }
}
if ($failed) { Write-Host $failed -ForegroundColor Red; exit 1 }
