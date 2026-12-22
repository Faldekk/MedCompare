[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SeedDatabasePath,
    [string]$OutputPath = (Join-Path $PSScriptRoot "..\artifacts\ClinicDaddy-win-x64"),
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$seedPath = (Resolve-Path -LiteralPath $SeedDatabasePath).Path
$activePath = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ClinicDaddy/data/medcompare.db'
if ($seedPath.Equals([IO.Path]::GetFullPath($activePath), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Nie publikuj aktywnej bazy. Wskaż zweryfikowany snapshot.'
}
if ((Get-Item -LiteralPath $seedPath).Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Snapshot nie może być dowiązaniem.'
}
$resolvedOutputPath = [System.IO.Path]::GetFullPath($OutputPath, $projectRoot)
if ($seedPath.StartsWith($resolvedOutputPath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Snapshot źródłowy musi być poza katalogiem docelowej paczki.'
}
$artifactsRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts'))
if (-not $resolvedOutputPath.StartsWith($artifactsRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Publikacja jest dozwolona wyłącznie w podkatalogu artifacts, nigdy w katalogu projektu ani poza nim.'
}
$checkedPath = $resolvedOutputPath
while ($checkedPath -and $checkedPath.Length -ge $artifactsRoot.Length) {
    if ((Test-Path -LiteralPath $checkedPath) -and ((Get-Item -LiteralPath $checkedPath).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Katalog docelowy nie może prowadzić przez dowiązanie: $checkedPath"
    }
    $checkedPath = [IO.Path]::GetDirectoryName($checkedPath)
}

if (Test-Path -LiteralPath $resolvedOutputPath) {
    if (-not $Clean) {
        throw "Katalog docelowy już istnieje: $resolvedOutputPath. Użyj -Clean, aby go zastąpić."
    }

    Remove-Item -LiteralPath $resolvedOutputPath -Recurse -Force
}

dotnet publish (Join-Path $projectRoot 'DrugCompare.csproj') `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    -p:IncludeBundledDatabase=false `
    -p:IncludeLocalConfiguration=false `
    --output $resolvedOutputPath
if ($LASTEXITCODE -ne 0) { throw "Publikacja nie powiodła się (kod $LASTEXITCODE)." }
Copy-Item -LiteralPath (Join-Path $projectRoot 'appsettings.example.json') -Destination (Join-Path $resolvedOutputPath 'appsettings.json')
$seedDirectory = Join-Path $resolvedOutputPath 'data'
New-Item -ItemType Directory -Path $seedDirectory -Force | Out-Null
dotnet run --project (Join-Path $projectRoot 'Backend/Snapshot/ClinicDaddy.Snapshot.csproj') -c Release -- $seedPath (Join-Path $seedDirectory 'medcompare.db')
if ($LASTEXITCODE -ne 0) { throw 'Eksport bazy startowej lub kontrola integralności nie powiodły się.' }
foreach ($requiredFile in @('DrugCompare.exe', 'appsettings.json', 'data\medcompare.db')) {
    if (-not (Test-Path -LiteralPath (Join-Path $resolvedOutputPath $requiredFile) -PathType Leaf)) {
        throw "Niekompletna paczka: brakuje $requiredFile."
    }
}

Write-Host "Gotowa paczka: $resolvedOutputPath"
Write-Host 'Standardowo aplikacja używa %LocalAppData%\ClinicDaddy. Do izolowanego testu ustaw CLINICDADDY_DATA_ROOT wyłącznie w procesie potomnym.'
