param([switch]$ContractsOnly)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$saved = @{}
# Prevent inherited operational flags from triggering local imports/live tests.
foreach ($entry in Get-ChildItem Env: | Where-Object Name -Like 'CLINICDADDY_*') {
    $saved[$entry.Name] = $entry.Value
    [Environment]::SetEnvironmentVariable($entry.Name, $null, 'Process')
}
try {
    $arguments = @('test', (Join-Path $projectRoot 'DrugCompare.Tests/DrugCompare.Tests.csproj'), '-c', 'Release', '--logger', 'trx', '--results-directory', (Join-Path $projectRoot 'TestResults'))
    if ($ContractsOnly) { $arguments += @('--filter', 'TestCategory=Deterministic') }
    & dotnet @arguments
    $testExitCode = $LASTEXITCODE
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
}
exit $testExitCode
