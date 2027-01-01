[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$applicationRoot = Split-Path -Parent $PSScriptRoot
$repositoryRoot = $applicationRoot
$projects = @('src/MedCompare.App/MedCompare.App.csproj',
    'src/MedCompare.Core/MedCompare.Core.csproj', 'src/MedCompare.Sqlite/MedCompare.Sqlite.csproj',
    'src/MedCompare.Host/MedCompare.Host.csproj', 'tools/MedCompare.Snapshot/MedCompare.Snapshot.csproj',
    'tools/MedCompare.Launcher/MedCompare.Launcher.csproj',
    'tests/MedCompare.Tests/MedCompare.Tests.csproj')
$solution = Get-Content -LiteralPath (Join-Path $repositoryRoot 'MedCompare.sln') -Raw
$sdkConfig = Get-Content -LiteralPath (Join-Path $repositoryRoot 'global.json') -Raw | ConvertFrom-Json
if ($sdkConfig.sdk.version -notmatch '^10\.' -or $sdkConfig.sdk.rollForward -ne 'latestFeature' -or
    $sdkConfig.sdk.allowPrerelease -ne $false -or '$host$' -notin $sdkConfig.sdk.paths) {
    throw 'Keep stable .NET 10 SDK selection and a host-installation fallback for fresh clones.'
}
foreach ($project in $projects) {
    $projectPath = Join-Path $repositoryRoot $project
    if (!$solution.Contains($project.Replace('/', '\'))) { throw "Project missing from solution: $project" }
    [xml]$xml = Get-Content -LiteralPath $projectPath -Raw
    $assemblyName = $xml.SelectSingleNode('//AssemblyName')
    if (!$assemblyName -or $assemblyName.InnerText -ne [IO.Path]::GetFileNameWithoutExtension($projectPath)) {
        throw "Assembly name must match the MedCompare project: $project"
    }
    foreach ($reference in $xml.SelectNodes('//ProjectReference[@Include]')) {
        $referencePath = Join-Path (Split-Path -Parent $projectPath) $reference.Include
        if (!(Test-Path -LiteralPath $referencePath -PathType Leaf)) { throw "Broken project reference: $project -> $($reference.Include)" }
    }
}
if ([regex]::Matches($solution, '(?m)^Project\(').Count -ne $projects.Count) {
    throw "Expected exactly $($projects.Count) solution projects, without obsolete wrapper folders."
}
if (@(Get-ChildItem -LiteralPath $repositoryRoot -Filter '*.sln' -File).Count -ne 1) {
    throw 'Keep exactly one root solution: MedCompare.sln.'
}

# Core and Sqlite physically own their C# sources and Sqlite owns the SQL assets.
foreach ($project in @('src/MedCompare.Core/MedCompare.Core.csproj',
        'src/MedCompare.Sqlite/MedCompare.Sqlite.csproj')) {
    [xml]$xml = Get-Content -LiteralPath (Join-Path $repositoryRoot $project) -Raw
    foreach ($item in $xml.SelectNodes('//Compile[@Include]')) {
        throw "Shared projects must use their own default C# sources, not explicit Compile Include: $project ($($item.Include))"
    }
}
foreach ($directory in @('src/MedCompare.Core/Models', 'src/MedCompare.Core/Contracts/Services',
        'src/MedCompare.Core/Contracts/Repositories', 'src/MedCompare.Core/Rag',
        'src/MedCompare.Core/Documents', 'src/MedCompare.Sqlite/SQLite')) {
    $sources = @(Get-ChildItem -LiteralPath (Join-Path $repositoryRoot $directory) -Recurse -Filter '*.cs' -File)
    if ($sources.Count -eq 0) { throw "Owned source directory is empty: $directory" }
}
foreach ($retired in @('Application/Models', 'Application/Services/Contracts',
        'Application/Repositories/Contracts', 'Application/Services/Implementations/Rag',
        'Features/ChPLNavigator/Models', 'Infrastructure/SQLite')) {
    $path = Join-Path $applicationRoot $retired
    if ((Test-Path -LiteralPath $path) -and
        @(Get-ChildItem -LiteralPath $path -Recurse -Filter '*.cs' -File).Count -gt 0) {
        throw "C# sources were restored outside their owning project: $retired"
    }
}
Write-Output 'PASS: Core and Sqlite physically own shared C# sources; retired locations contain no C# copies.'
