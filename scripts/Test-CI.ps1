[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$applicationRoot = Split-Path -Parent $PSScriptRoot
$repositoryRoot = $applicationRoot
$solution = Join-Path $repositoryRoot 'MedCompare.sln'
$saved = @{}
foreach ($entry in Get-ChildItem Env: | Where-Object Name -Like 'CLINICDADDY_*') {
    $saved[$entry.Name] = $entry.Value
    [Environment]::SetEnvironmentVariable($entry.Name, $null, 'Process')
}
function Invoke-Dotnet([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $($Arguments -join ' ')" }
}
$pushedLocation = $false
try {
    Push-Location -LiteralPath $repositoryRoot
    $pushedLocation = $true
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^10\.') { throw 'CI requires .NET SDK 10.' }
    $sql = @('database/schema_sqlite.sql', 'database/migrations/000_core_schema.sql',
        'database/migrations/002_knowledge_clinical_metadata.sql',
        'database/migrations/003_review_metadata.sql', 'database/migrations/004_section_aware_chunking.sql')
    foreach ($file in $sql) {
        & git -c "safe.directory=$($repositoryRoot.Replace('\','/'))" -C $repositoryRoot ls-files --error-unmatch -- "src/MedCompare.Sqlite/$file" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Required SQL is not versioned: $file" }
    }
    $properties = @('-p:IncludeBundledDatabase=false', '-p:IncludeLocalConfiguration=false')
    & (Join-Path $PSScriptRoot 'Test-SourceOwnership.ps1')
    & (Join-Path $PSScriptRoot 'Test-RepositoryLayout.ps1')
    Invoke-Dotnet (@('restore', $solution) + $properties)
    Invoke-Dotnet (@('build', $solution, '-c', 'Release', '--no-restore') + $properties)
    foreach ($output in @('src/MedCompare.App/bin/Release/net10.0-windows', 'tests/MedCompare.Tests/bin/Release/net10.0-windows',
            'tools/MedCompare.Snapshot/bin/Release/net10.0')) {
        foreach ($file in $sql) {
            if (!(Test-Path -LiteralPath (Join-Path $repositoryRoot "$output/$file"))) { throw "SQL not copied to output: $output/$file" }
        }
    }
    # Separate process because the common runner exits with the test runner's code.
    & (Get-Process -Id $PID).Path -NoProfile -File (Join-Path $PSScriptRoot 'Test-Offline.ps1') -NoBuild -NoRestore
    if ($LASTEXITCODE -ne 0) { throw 'Offline tests failed.' }
    $trx = Get-ChildItem (Join-Path $applicationRoot 'TestResults') -Filter '*.trx' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (!$trx) { throw 'No TRX report produced.' }
    [xml]$result = Get-Content -LiteralPath $trx.FullName
    if ([int]$result.TestRun.ResultSummary.Counters.passed -lt 1) { throw 'No tests passed.' }
    # Derive operational classes from their source directory rather than a name-prefix convention.
    $operationalClasses = @(Get-ChildItem (Join-Path $repositoryRoot 'tests/MedCompare.Tests/Operations') -Filter '*.cs' | ForEach-Object {
        [regex]::Matches((Get-Content -LiteralPath $_.FullName -Raw), '\bclass\s+(\w+)') | ForEach-Object { $_.Groups[1].Value }
    })
    $operationalIds = @($result.TestRun.TestDefinitions.UnitTest | Where-Object {
        ($_.TestMethod.className -split '\.')[-1] -in $operationalClasses
    } | ForEach-Object { $_.id })
    # Legacy test classes also contain live methods alongside ordinary unit tests.
    $legacyLiveMethods = @('ActualOllama_InteractionQuestions_ReadOnly', 'ActualDatabase_EvidenceAssistantPairChecks_ReadOnly',
        'RealDatabaseAndOllama_ReturnGroundedFindings', 'UnreviewedMultiProductBenchmark_WritesResultsWithoutApprovingDatabase')
    $operational = @($result.TestRun.Results.UnitTestResult | Where-Object {
        $_.testId -in $operationalIds -or $_.testName -in $legacyLiveMethods
    })
    if ($operational.Count -lt 1) { throw 'Operational-test guard found no matching test results.' }
    if (@($operational | Where-Object outcome -ne 'NotExecuted').Count) { throw 'Operational/live test unexpectedly executed.' }
    Write-Output "Verified $($operational.Count) operational tests were not executed."
    & (Get-Process -Id $PID).Path -NoProfile -File (Join-Path $PSScriptRoot 'Test-Launcher.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Read-only launcher checks failed.' }
    & (Get-Process -Id $PID).Path -NoProfile -File (Join-Path $PSScriptRoot 'Test-PublishPortable.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Publish-Portable guardrail checks failed.' }
    Write-Output "Offline CI checks passed. TRX: $($trx.FullName)"
} finally {
    if ($pushedLocation) { Pop-Location }
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
}
