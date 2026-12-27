param([switch]$ContractsOnly, [switch]$NoBuild, [switch]$NoRestore)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path (Split-Path -Parent $projectRoot) 'DrugCompare.sln'
$saved = @{}
# Prevent inherited operational flags from triggering local imports/live tests.
foreach ($entry in Get-ChildItem Env: | Where-Object Name -Like 'CLINICDADDY_*') {
    $saved[$entry.Name] = $entry.Value
    [Environment]::SetEnvironmentVariable($entry.Name, $null, 'Process')
}
try {
    $arguments = @('test', $solutionPath, '-c', 'Release', '-p:IncludeBundledDatabase=false', '-p:IncludeLocalConfiguration=false', '--logger', 'trx', '--results-directory', (Join-Path $projectRoot 'TestResults'))
    if ($ContractsOnly) { $arguments += @('--filter', 'TestCategory=Deterministic') }
    if ($NoBuild) { $arguments += '--no-build' }
    if ($NoRestore) { $arguments += '--no-restore' }
    & dotnet @arguments
    $testExitCode = $LASTEXITCODE
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
}
exit $testExitCode
