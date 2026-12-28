<#
Offline-first launcher. -Prepare explicitly permits restore/build/pull.
WPF stays on Windows; Docker hosts a read-only API, not the desktop UI.
#>
[CmdletBinding()]
param(
    [ValidateSet('Check', 'Desktop', 'Backend', 'Ollama', 'Status', 'Stop')]
    [string]$Mode = 'Status',
    [string]$DataRoot,
    [string]$SnapshotPath,
    [string]$AppDirectory,
    [ValidateRange(1024, 65535)][int]$Port = 18080,
    [switch]$Prepare
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot

function Invoke-Checked([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command failed (exit $LASTEXITCODE)." }
}

function Test-FullyQualifiedPath([string]$Path) {
    return [IO.Path]::IsPathRooted($Path) -and ($Path -match '^[A-Za-z]:[\\/]' -or $Path -match '^[\\/]{2}')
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

if ($Mode -eq 'Check') {
    if ($Prepare) { throw 'Check is read-only and cannot be combined with -Prepare.' }
    $profile = Resolve-IsolatedPath $DataRoot
    if (!$AppDirectory) { $AppDirectory = Join-Path $projectRoot '.local/reports/launcher/desktop' }
    $checks = [Collections.Generic.List[object]]::new()
    $config = $null
    $settings = $null
    $app = $null
    function Add-Check([string]$Name, [string]$State, [string]$Message) {
        $checks.Add([pscustomobject]@{ Name = $Name; State = $State; Message = $Message })
    }
    try {
        $database = Resolve-IsolatedPath (Join-Path $profile 'data/medcompare.db')
        if (!(Test-Path -LiteralPath $database -PathType Leaf)) { throw 'Database must be a file.' }
        $stream = [IO.File]::Open($database, 'Open', 'Read', 'ReadWrite')
        try {
            $header = [byte[]]::new(16)
            $read = $stream.Read($header, 0, 16)
            if ($stream.Length -lt 1024 -or $read -ne 16 -or [Text.Encoding]::ASCII.GetString($header) -ne "SQLite format 3`0") {
                throw 'Missing SQLite header or file too small. Do not create an empty replacement.'
            }
        } finally { $stream.Dispose() }
        Add-Check 'Database' 'pass' "Copied database header present: $database. This is not an integrity/schema audit."
    } catch { Add-Check 'Database' 'error' $_.Exception.Message }
    try {
        $app = Resolve-IsolatedPath $AppDirectory
        if (!(Test-Path -LiteralPath $app -PathType Container)) { throw 'AppDirectory must be a directory.' }
        foreach ($file in @('MedCompare.App.exe', 'appsettings.json', 'database/schema_sqlite.sql',
            'database/migrations/000_core_schema.sql', 'database/migrations/002_knowledge_clinical_metadata.sql',
            'database/migrations/003_review_metadata.sql', 'database/migrations/004_section_aware_chunking.sql')) {
            if (!(Test-Path -LiteralPath (Join-Path $app $file) -PathType Leaf)) { throw "Required application file missing: $file. Check does not build or create configuration." }
            $null = Resolve-IsolatedPath (Join-Path $app $file)
        }
        Add-Check 'Application files' 'pass' $app
        $config = Get-Content -LiteralPath (Join-Path $app 'appsettings.json') -Raw | ConvertFrom-Json
        if ($config.Database.Provider -ne 'SQLite') { throw 'Database.Provider must be SQLite.' }
        if ($config.ConnectionStrings.DefaultConnection -notmatch '^Data Source=data[/\\]medcompare\.db$') {
            throw 'Connection string must use the isolated-profile default data/medcompare.db.'
        }
        $preferences = Join-Path $profile 'user-settings.json'
        if (Test-Path -LiteralPath $preferences) {
            $preferences = Resolve-IsolatedPath $preferences
            $settings = Get-Content -LiteralPath $preferences -Raw | ConvertFrom-Json
            if ($settings.ConnectionStrings) { throw 'Profile preferences must not override the database connection.' }
            if ($settings.Database.Provider -and $settings.Database.Provider -ne 'SQLite') { throw 'Profile preferences contain an unsupported database provider.' }
        }
        Add-Check 'Configuration' 'pass' 'SQLite and isolated connection checked; no settings changed.'
        if (Test-Path -LiteralPath (Join-Path $app 'coreclr.dll') -PathType Leaf) {
            Add-Check 'Runtime' 'warning' 'Local runtime file present; binary completeness was not executed/validated.'
        } elseif (Get-Command dotnet -ErrorAction SilentlyContinue) {
            $runtimes = & dotnet --list-runtimes
            if ($LASTEXITCODE -eq 0 -and $runtimes -match 'Microsoft.WindowsDesktop.App 10\.') {
                Add-Check 'Runtime' 'pass' '.NET 10 Desktop Runtime available.'
            } else { Add-Check 'Runtime' 'error' '.NET 10 Desktop Runtime missing. Nothing was downloaded.' }
        } else { Add-Check 'Runtime' 'error' 'Install .NET 10 Desktop Runtime for this framework-dependent build.' }
    } catch { Add-Check 'Application/configuration' 'error' $_.Exception.Message }
    $index = Join-Path $profile 'search/embeddings.db'
    if ($config.Rag.Embeddings.IndexPath) {
        $index = [string]$config.Rag.Embeddings.IndexPath
        if (!(Test-FullyQualifiedPath $index)) { $index = Join-Path $app $index }
    }
    if ($settings.Rag.Embeddings.IndexPath) {
        $index = [string]$settings.Rag.Embeddings.IndexPath
        if (!(Test-FullyQualifiedPath $index)) { $index = Join-Path $app $index }
    }
    try {
        $index = [IO.Path]::GetFullPath($index)
        $active = [IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ClinicDaddy'))
        if ($index.Equals($active, [StringComparison]::OrdinalIgnoreCase) -or $index.StartsWith($active + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'The configured vector cache points into the active profile; it was not inspected.'
        }
        if (Test-Path -LiteralPath $index) {
            $null = Resolve-IsolatedPath $index
            Add-Check 'Vector cache' 'warning' 'Profile cache file exists; coverage/model identity not checked. Use Database Status offline diagnostics.'
        } else { Add-Check 'Vector cache' 'warning' 'No profile cache file; FTS may still work. No index was created.' }
    } catch { Add-Check 'Vector cache' 'error' $_.Exception.Message }
    [pscustomobject]@{ Ready = @($checks | Where-Object State -eq 'error').Count -eq 0; Profile = $profile;
        Checks = $checks.ToArray(); Scope = 'Read-only prerequisites only; no app, Docker, Ollama, download, restore/build, migration or packaging.' }
    return
}

if ($Mode -eq 'Desktop') {
    $profile = Resolve-IsolatedPath $DataRoot
    $database = Resolve-IsolatedPath (Join-Path $profile 'data/medcompare.db')
    if ((Get-Item -LiteralPath $database).Length -lt 1024) { throw 'The copied database is empty or invalid.' }
    if (!$AppDirectory) { $AppDirectory = Join-Path $projectRoot '.local/reports/launcher/desktop' }
    $AppDirectory = [IO.Path]::GetFullPath($AppDirectory)
    if ($Prepare) {
        if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK for -Prepare. Normal startup only needs the Desktop Runtime.' }
        Invoke-Checked dotnet @('build', (Join-Path $projectRoot 'src/MedCompare.App/MedCompare.App.csproj'), '-c', 'Release', '-o', $AppDirectory,
            '-p:IncludeBundledDatabase=false', '-p:IncludeLocalConfiguration=false')
    }
    $exe = Join-Path $AppDirectory 'MedCompare.App.exe'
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
    $running = @(Get-Process 'MedCompare.App' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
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
$backend = @('compose', '-p', 'clinicdaddy', '-f', (Join-Path $projectRoot 'deploy/docker/compose.backend.yaml'))
$ollama = @('compose', '-p', 'clinicdaddy', '-f', (Join-Path $projectRoot 'deploy/docker/compose.yaml'))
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
    $compose = $backend + @('-f', (Join-Path $projectRoot 'deploy/docker/compose.snapshot.yaml'))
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
    if (!$ready) { throw 'API did not become ready. Check: docker compose -p clinicdaddy -f deploy/docker/compose.backend.yaml logs backend' }
    $results = Invoke-RestMethod "http://127.0.0.1:$Port/api/registry?q=APAP&limit=5" -TimeoutSec 10
    if ((Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash -ne $before) { throw 'Snapshot hash changed unexpectedly.' }
    Write-Output "API ready: http://127.0.0.1:$Port/healthz ; APAP smoke test: $(@($results).Count) results. Snapshot hash unchanged."
    Write-Output 'Docker Desktop project: clinicdaddy. WPF remains a separate Windows application.'
} finally {
    $env:SNAPSHOT_FILE = $savedSnapshot
    $env:BACKEND_PORT = $savedPort
}
