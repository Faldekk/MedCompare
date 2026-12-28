[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SeedDatabasePath,
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\artifacts\ClinicDaddy-win-x64"),
    [string]$ZipPath,
    [string]$Version,
    [switch]$SkipZip,
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$repositoryRoot = Split-Path -Parent $projectRoot

function Resolve-FullPath([string]$Path, [string]$BasePath) {
    if ([IO.Path]::IsPathRooted($Path) -and ($Path -match '^[A-Za-z]:[\\/]' -or $Path -match '^[\\/]{2}')) {
        return [IO.Path]::GetFullPath($Path)
    }
    return [IO.Path]::GetFullPath((Join-Path $BasePath $Path))
}

function Assert-NoReparsePointAncestors([string]$TargetPath, [string]$StopAtRoot) {
    $checkedPath = $TargetPath
    while ($checkedPath -and ($StopAtRoot.Length -eq 0 -or $checkedPath.Length -ge $StopAtRoot.Length)) {
        if ((Test-Path -LiteralPath $checkedPath) -and ((Get-Item -LiteralPath $checkedPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Ścieżka nie może prowadzić przez dowiązanie lub junction: $checkedPath"
        }
        $parent = [IO.Path]::GetDirectoryName($checkedPath)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $checkedPath) { break }
        $checkedPath = $parent
    }
}

$activePath = [IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ClinicDaddy/data/medcompare.db'))
$rawSeedCandidate = Resolve-FullPath -Path $SeedDatabasePath -BasePath (Get-Location).Path
if ($rawSeedCandidate.Equals($activePath, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Nie publikuj aktywnej bazy. Wskaż zweryfikowany snapshot.'
}
Assert-NoReparsePointAncestors -TargetPath $rawSeedCandidate -StopAtRoot ''
$seedPath = (Resolve-Path -LiteralPath $SeedDatabasePath).Path
if ($seedPath.Equals($activePath, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Nie publikuj aktywnej bazy. Wskaż zweryfikowany snapshot.'
}
if (-not (Test-Path -LiteralPath $seedPath -PathType Leaf)) {
    throw 'Snapshot musi być istniejącym plikiem, nie katalogiem.'
}
Assert-NoReparsePointAncestors -TargetPath $seedPath -StopAtRoot ''
foreach ($sidecar in @('-wal', '-shm', '-journal')) {
    if (Test-Path -LiteralPath ($seedPath + $sidecar)) {
        throw "Snapshot nie może mieć aktywnych plików sidecar ($sidecar)."
    }
}

$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts'))
$resolvedOutputPath = Resolve-FullPath -Path $OutputPath -BasePath $projectRoot
if ($seedPath.StartsWith($resolvedOutputPath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Snapshot źródłowy musi być poza katalogiem docelowej paczki.'
}
if (-not $resolvedOutputPath.StartsWith($artifactsRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Publikacja jest dozwolona wyłącznie w podkatalogu artifacts, nigdy w katalogu projektu ani poza nim.'
}
Assert-NoReparsePointAncestors -TargetPath $resolvedOutputPath -StopAtRoot $artifactsRoot

$resolvedZipPath = $null
$resolvedManifestPath = $null
$resolvedChecksumPath = $null
if (-not $SkipZip) {
    if ([string]::IsNullOrWhiteSpace($ZipPath)) {
        $resolvedZipPath = $resolvedOutputPath.TrimEnd('\', '/') + '.zip'
    } else {
        $resolvedZipPath = Resolve-FullPath -Path $ZipPath -BasePath $projectRoot
    }
    if (-not $resolvedZipPath.StartsWith($artifactsRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Archiwum ZIP musi znajdować się wyłącznie w podkatalogu artifacts.'
    }
    $normalizedOutput = $resolvedOutputPath.TrimEnd('\', '/')
    if ($resolvedZipPath.TrimEnd('\', '/').Equals($normalizedOutput, [StringComparison]::OrdinalIgnoreCase) -or
        $resolvedZipPath.StartsWith($normalizedOutput + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Archiwum ZIP nie może pokrywać się z pakowanym katalogiem ani znajdować wewnątrz niego.'
    }
    Assert-NoReparsePointAncestors -TargetPath $resolvedZipPath -StopAtRoot $artifactsRoot
    $resolvedManifestPath = $resolvedZipPath + '.manifest.json'
    $resolvedChecksumPath = $resolvedZipPath + '.sha256'
}

foreach ($existing in @($resolvedOutputPath, $resolvedZipPath, $resolvedManifestPath, $resolvedChecksumPath)) {
    if ($existing -and (Test-Path -LiteralPath $existing)) {
        if (-not $Clean) {
            throw "Element docelowy już istnieje: $existing. Użyj -Clean, aby go zastąpić."
        }
        Remove-Item -LiteralPath $existing -Recurse -Force
    }
}

$gitCommit = $null
$gitDirty = $null
if (Get-Command git -ErrorAction SilentlyContinue) {
    $safeRepo = $repositoryRoot.Replace('\', '/')
    $detectedCommit = & git -c "safe.directory=$safeRepo" -C $repositoryRoot rev-parse HEAD 2>$null
    if ($LASTEXITCODE -eq 0 -and $detectedCommit) {
        $gitCommit = $detectedCommit.Trim()
        $statusOutput = & git -c "safe.directory=$safeRepo" -C $repositoryRoot status --porcelain 2>$null
        if ($LASTEXITCODE -eq 0) {
            $gitDirty = -not [string]::IsNullOrWhiteSpace(($statusOutput -join ''))
        }
    }
}
$appVersion = if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $Version.Trim()
} elseif ($gitCommit) {
    '0.0.0-dev+' + $gitCommit.Substring(0, [Math]::Min(7, $gitCommit.Length))
} else {
    '0.0.0-unversioned'
}

$dotnetArgs = @(
    'publish', (Join-Path $repositoryRoot 'src/MedCompare.App/MedCompare.App.csproj'),
    '--configuration', 'Release',
    '--runtime', 'win-x64',
    '--self-contained', 'true',
    '-p:IncludeBundledDatabase=false',
    '-p:IncludeLocalConfiguration=false',
    '--output', $resolvedOutputPath
)
& dotnet @dotnetArgs
if ($LASTEXITCODE -ne 0) { throw "Publikacja nie powiodła się (kod $LASTEXITCODE)." }

Copy-Item -LiteralPath (Join-Path $projectRoot 'appsettings.example.json') -Destination (Join-Path $resolvedOutputPath 'appsettings.json')
$seedDirectory = Join-Path $resolvedOutputPath 'data'
New-Item -ItemType Directory -Path $seedDirectory -Force | Out-Null
& dotnet run --project (Join-Path $repositoryRoot 'tools/MedCompare.Snapshot/MedCompare.Snapshot.csproj') -c Release -- $seedPath (Join-Path $seedDirectory 'medcompare.db')
if ($LASTEXITCODE -ne 0) { throw 'Eksport bazy startowej lub kontrola integralności nie powiodły się.' }

$requiredFiles = @(
    'MedCompare.App.exe',
    'appsettings.json',
    'data/medcompare.db',
    'database/schema_sqlite.sql',
    'database/migrations/000_core_schema.sql',
    'database/migrations/002_knowledge_clinical_metadata.sql',
    'database/migrations/003_review_metadata.sql',
    'database/migrations/004_section_aware_chunking.sql'
)
foreach ($requiredFile in $requiredFiles) {
    $candidate = Join-Path $resolvedOutputPath ($requiredFile -replace '/', '\')
    if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
        throw "Niekompletna paczka: brakuje $requiredFile."
    }
}

$forbiddenPatterns = @('user-settings.json', 'appsettings.local.json', 'appsettings.Development.json', '.env', '*.db-wal', '*.db-shm', '*.db-journal', '*.bak')
foreach ($file in (Get-ChildItem -LiteralPath $resolvedOutputPath -Recurse -File)) {
    foreach ($pattern in $forbiddenPatterns) {
        if ($file.Name -like $pattern) {
            throw "Paczka zawiera niedozwolony plik prywatny lub tymczasowy: $($file.FullName)"
        }
    }
}

$exeItem = Get-Item -LiteralPath (Join-Path $resolvedOutputPath 'MedCompare.App.exe')
$dbItem = Get-Item -LiteralPath (Join-Path $resolvedOutputPath 'data\medcompare.db')
$cfgItem = Get-Item -LiteralPath (Join-Path $resolvedOutputPath 'appsettings.json')
$sqlEntries = @(
    foreach ($sqlFile in ($requiredFiles | Where-Object { $_ -like 'database/*' })) {
        $sqlItem = Get-Item -LiteralPath (Join-Path $resolvedOutputPath ($sqlFile -replace '/', '\'))
        [ordered]@{
            path = $sqlFile
            sizeBytes = $sqlItem.Length
            sha256 = (Get-FileHash -LiteralPath $sqlItem.FullName -Algorithm SHA256).Hash
        }
    }
)
$allFiles = @(Get-ChildItem -LiteralPath $resolvedOutputPath -Recurse -File)
$manifest = [ordered]@{
    schemaVersion = 1
    createdUtc = [DateTime]::UtcNow.ToString('o')
    app = [ordered]@{
        name = 'MedCompare'
        version = $appVersion
        gitCommit = $gitCommit
        gitDirty = $gitDirty
        configuration = 'Release'
        runtime = 'win-x64'
        selfContained = $true
    }
    executable = [ordered]@{
        path = 'MedCompare.App.exe'
        sizeBytes = $exeItem.Length
        sha256 = (Get-FileHash -LiteralPath $exeItem.FullName -Algorithm SHA256).Hash
    }
    configuration = [ordered]@{
        path = 'appsettings.json'
        source = 'appsettings.example.json'
        sha256 = (Get-FileHash -LiteralPath $cfgItem.FullName -Algorithm SHA256).Hash
    }
    data = [ordered]@{
        path = 'data/medcompare.db'
        sizeBytes = $dbItem.Length
        sha256 = (Get-FileHash -LiteralPath $dbItem.FullName -Algorithm SHA256).Hash
        sourceLicenseStatus = 'unverified'
        distributionCleared = $false
        activeDatabaseUsed = $false
    }
    privateSettingsIncluded = $false
    requiredSqlFiles = $sqlEntries
    payloadFileCount = $allFiles.Count
    archive = $null
}

$utf8NoBom = [Text.UTF8Encoding]::new($false)
$manifestJson = $manifest | ConvertTo-Json -Depth 6
$packageManifestPath = Join-Path $resolvedOutputPath 'release-manifest.json'
[IO.File]::WriteAllText($packageManifestPath, $manifestJson, $utf8NoBom)

if (-not $SkipZip) {
    $zipParent = [IO.Path]::GetDirectoryName($resolvedZipPath)
    if (-not (Test-Path -LiteralPath $zipParent)) {
        New-Item -ItemType Directory -Path $zipParent -Force | Out-Null
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory(
        $resolvedOutputPath,
        $resolvedZipPath,
        [IO.Compression.CompressionLevel]::Optimal,
        $false
    )
    $zipItem = Get-Item -LiteralPath $resolvedZipPath
    $zipHash = (Get-FileHash -LiteralPath $zipItem.FullName -Algorithm SHA256).Hash
    $manifest.archive = [ordered]@{
        fileName = $zipItem.Name
        sizeBytes = $zipItem.Length
        sha256 = $zipHash
    }
    $externalManifestJson = $manifest | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText($resolvedManifestPath, $externalManifestJson, $utf8NoBom)
    [IO.File]::WriteAllText($resolvedChecksumPath, "$zipHash  $($zipItem.Name)", [Text.Encoding]::ASCII)
    Write-Host "Gotowe archiwum ZIP: $resolvedZipPath"
    Write-Host "SHA-256: $zipHash ($resolvedChecksumPath)"
    Write-Host "Manifest wydania: $resolvedManifestPath"
}

Write-Host "Gotowa paczka: $resolvedOutputPath"
Write-Host "Wewnętrzny manifest: $packageManifestPath"
Write-Host 'Uwaga: dystrybucja połączonej bazy wymaga osobnego potwierdzenia pochodzenia i praw do danych.'
Write-Host 'Standardowo aplikacja używa %LocalAppData%\ClinicDaddy. Do izolowanego testu ustaw CLINICDADDY_DATA_ROOT wyłącznie w procesie potomnym.'
