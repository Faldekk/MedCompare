<#
Offline-first launcher. -Prepare explicitly permits restore/build/pull.
WPF stays on Windows; Docker hosts a read-only API, not the desktop UI.
#>
[CmdletBinding()]
param(
    [ValidateSet('Desktop', 'Backend', 'Ollama', 'Status', 'Stop')]
    [string]$Mode = 'Status',
    [string]$DataRoot,
    [string]$SnapshotPath,
    [string]$AppDirectory,
    [ValidateRange(1024, 65535)][int]$Port = 18080,
    [switch]$Prepare
)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot

function Invoke-Checked([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command failed (exit $LASTEXITCODE)." }
}

function Resolve-IsolatedPath([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { throw 'Specify an explicit database copy/profile path. See QUICKSTART.md.' }
    $resolved = [IO.Path]::GetFullPath($Path)
    $activeRoot = [IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ClinicDaddy'))
    if ($resolved.Equals($activeRoot, [StringComparison]::OrdinalIgnoreCase) -or
        $resolved.StartsWith($activeRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The launcher refuses the default active ClinicDaddy profile. Supply a separate copy.'
    }
    $resolved = (Resolve-Path -LiteralPath $resolved).ProviderPath
    $entry = Get-Item -LiteralPath $resolved
    while ($null -ne $entry) {
        if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Symlink/junction paths are not allowed for database copies.' }
        if ($entry -is [IO.FileInfo]) { $entry = $entry.Directory } else { $entry = $entry.Parent }
    }
    return $resolved
}

if ($Mode -eq 'Desktop') {
    $profile = Resolve-IsolatedPath $DataRoot
    $database = Resolve-IsolatedPath (Join-Path $profile 'data/medcompare.db')
    if ((Get-Item -LiteralPath $database).Length -lt 1024) { throw 'The copied database is empty or invalid.' }
    if (!$AppDirectory) { $AppDirectory = Join-Path $projectRoot 'reports/launcher/desktop' }
    $AppDirectory = [IO.Path]::GetFullPath($AppDirectory)
    if ($Prepare) {
        if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK for -Prepare. Normal startup only needs the Desktop Runtime.' }
        Invoke-Checked dotnet @('build', (Join-Path $projectRoot 'DrugCompare.csproj'), '-c', 'Release', '-o', $AppDirectory,
            '-p:IncludeBundledDatabase=false', '-p:IncludeLocalConfiguration=false')
    }
    $exe = Join-Path $AppDirectory 'DrugCompare.exe'
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Desktop build missing. Run once with -Prepare, then launch without it offline.' }
    if (!(Test-Path -LiteralPath (Join-Path $AppDirectory 'coreclr.dll'))) {
        if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install .NET 10 Desktop Runtime for this framework-dependent build.' }
        $runtimes = & dotnet --list-runtimes
        if ($LASTEXITCODE -ne 0 -or !($runtimes -match 'Microsoft.WindowsDesktop.App 10\.')) {
            throw 'The .NET 10 Desktop Runtime is missing. No runtime was downloaded automatically.'
        }
    }
    $configPath = Join-Path $AppDirectory 'appsettings.json'
    if (!(Test-Path -LiteralPath $configPath)) { Copy-Item -LiteralPath (Join-Path $projectRoot 'appsettings.example.json') -Destination $configPath }
    $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    if ($config.ConnectionStrings.DefaultConnection -notmatch '^Data Source=data[/\\]medcompare\.db$') {
        throw 'Desktop launcher requires the isolated-profile default connection string, not a custom database path.'
    }
    $preferences = Join-Path $profile 'user-settings.json'
    if (Test-Path -LiteralPath $preferences) {
        $settings = Get-Content -LiteralPath $preferences -Raw | ConvertFrom-Json
        if ($settings.ConnectionStrings) { throw 'Profile preferences must not override the isolated database connection.' }
    }
    $running = @(Get-Process DrugCompare -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
    if ($running.Count) {
        Write-Output "This desktop build is already running (PID $($running[0].Id)). Use its open window; no second writer was started."
        return
    }
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $exe
    $start.WorkingDirectory = $AppDirectory
    $start.UseShellExecute = $false
    $start.EnvironmentVariables['CLINICDADDY_DATA_ROOT'] = $profile
    $process = [Diagnostics.Process]::Start($start)
    Write-Output "Desktop started: PID $($process.Id). Copy profile: $profile"
    Write-Output 'Ollama is optional. No models are downloaded by this launcher.'
    return
}

if (!(Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Docker CLI missing. Install Docker Desktop first.' }
& docker info --format '{{.ServerVersion}}' 2>$null
if ($LASTEXITCODE -ne 0) { throw 'Docker engine unavailable. Start Docker Desktop and retry; no automatic installation or download was attempted.' }
$backend = @('compose', '-p', 'clinicdaddy', '-f', (Join-Path $projectRoot 'compose.backend.yaml'))
$ollama = @('compose', '-p', 'clinicdaddy', '-f', (Join-Path $projectRoot 'compose.yaml'))
if ($Mode -eq 'Status') {
    Invoke-Checked docker ($backend + @('ps', '-a'))
    Invoke-Checked docker ($ollama + @('ps', '-a'))
    return
}
if ($Mode -eq 'Stop') {
    Invoke-Checked docker ($backend + @('stop', 'backend'))
    Invoke-Checked docker ($ollama + @('stop', 'ollama'))
    Write-Output 'Stopped. Databases, images and model volumes were preserved.'
    return
}
if ($Mode -eq 'Ollama') {
    if ($Prepare) { Invoke-Checked docker ($ollama + @('pull', 'ollama')) }
    Invoke-Checked docker ($ollama + @('up', '-d', '--no-build', '--pull', 'never', 'ollama'))
    Write-Output 'Ollama: http://127.0.0.1:11435 (models must already be present for offline use).'
    return
}

$snapshot = Resolve-IsolatedPath $SnapshotPath
if (!(Test-Path -LiteralPath $snapshot -PathType Leaf)) { throw 'Snapshot must be a file.' }
foreach ($suffix in @('-wal', '-shm')) {
    if (Test-Path -LiteralPath ($snapshot + $suffix)) { throw 'Use a standalone exported snapshot without WAL/SHM sidecars, not an open desktop database.' }
}
$before = (Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
$savedSnapshot = $env:SNAPSHOT_FILE
$savedPort = $env:BACKEND_PORT
try {
    $env:SNAPSHOT_FILE = $snapshot
    $env:BACKEND_PORT = [string]$Port
    $compose = $backend + @('-f', (Join-Path $projectRoot 'compose.snapshot.yaml'))
    if ($Prepare) { Invoke-Checked docker ($compose + @('build', 'backend')) }
    Invoke-Checked docker ($compose + @('up', '-d', '--no-build', '--pull', 'never', 'backend'))
    $ready = $false
    for ($attempt = 0; $attempt -lt 20; $attempt++) {
        try {
            $null = Invoke-RestMethod "http://127.0.0.1:$Port/readyz" -TimeoutSec 2
            $ready = $true
            break
        } catch { Start-Sleep -Seconds 1 }
    }
    if (!$ready) { throw 'API did not become ready. Check: docker compose -p clinicdaddy -f compose.backend.yaml logs backend' }
    $results = Invoke-RestMethod "http://127.0.0.1:$Port/api/registry?q=APAP&limit=5" -TimeoutSec 10
    if ((Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash -ne $before) { throw 'Snapshot hash changed unexpectedly.' }
    Write-Output "API ready: http://127.0.0.1:$Port/healthz ; APAP smoke test: $(@($results).Count) results. Snapshot hash unchanged."
    Write-Output 'Docker Desktop project: clinicdaddy. WPF remains a separate Windows application.'
} finally {
    $env:SNAPSHOT_FILE = $savedSnapshot
    $env:BACKEND_PORT = $savedPort
}
