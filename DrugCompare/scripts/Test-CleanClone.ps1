[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$applicationRoot = Split-Path -Parent $PSScriptRoot
$repositoryRoot = Split-Path -Parent $applicationRoot
$safeRepository = $repositoryRoot.Replace('\', '/')
$stamp = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$verificationRoot = Join-Path $applicationRoot "reports/clean-clone-$stamp"
$clone = Join-Path $verificationRoot 'repository'
$privateIndex = Join-Path $verificationRoot 'verification.index'
$branch = "codex-verify-p0-$stamp"
$ref = "refs/heads/$branch"
$savedIndex = $env:GIT_INDEX_FILE
$candidate = $null
$createdRef = $false
New-Item -ItemType Directory -Path $verificationRoot | Out-Null

function Invoke-Git([string[]]$Arguments) {
    $result = & git -c "safe.directory=$safeRepository" -C $repositoryRoot @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Git failed: $($Arguments -join ' ')" }
    return $result
}
function Invoke-Dotnet([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $($Arguments -join ' ')" }
}

try {
    $head = (Invoke-Git @('rev-parse', 'HEAD')).Trim()
    # Private index: include reviewed working-tree changes without changing the user's index or main.
    $env:GIT_INDEX_FILE = $privateIndex
    $null = Invoke-Git @('read-tree', 'HEAD')
    $null = Invoke-Git @('add', '-A', '--', '.')
    $tree = (Invoke-Git @('write-tree')).Trim()
    $candidate = (Invoke-Git @('commit-tree', $tree, '-p', $head, '-m', 'Temporary clean-clone verification candidate')).Trim()
    $env:GIT_INDEX_FILE = $savedIndex
    $null = Invoke-Git @('update-ref', $ref, $candidate, ('0' * $head.Length))
    $createdRef = $true
    & git clone --no-local --depth 1 --single-branch --branch $branch $repositoryRoot $clone
    if ($LASTEXITCODE -ne 0) { throw 'Fresh local clone failed.' }
    $clonedApplication = Join-Path $clone 'DrugCompare'
    foreach ($unexpected in @('appsettings.json', 'data/medcompare.db', 'bin', 'obj', 'reports', 'sqlite_export')) {
        if (Test-Path -LiteralPath (Join-Path $clonedApplication $unexpected)) { throw "Clone includes ignored local material: $unexpected" }
    }
    $sql = @(& git -C $clone ls-files '*.sql')
    if ($LASTEXITCODE -ne 0 -or $sql.Count -ne 5) { throw "Expected five versioned SQL files; found $($sql.Count)." }
    # Execute exactly the same restore/build/SQL guards/tests as GitHub Actions.
    & (Get-Process -Id $PID).Path -NoProfile -File (Join-Path $clonedApplication 'scripts/Test-CI.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Fresh-clone regression failed.' }
    $emptyDatabase = Join-Path $verificationRoot 'empty-schema.db'
    $emptyManifest = Join-Path $verificationRoot 'empty-schema.manifest.json'
    $snapshotProject = Join-Path $clonedApplication 'Backend/Snapshot/ClinicDaddy.Snapshot.csproj'
    Invoke-Dotnet @('run', '--project', $snapshotProject, '-c', 'Release', '--no-build', '--', 'schema', $emptyDatabase)
    Invoke-Dotnet @('run', '--project', $snapshotProject, '-c', 'Release', '--no-build', '--', 'audit', $emptyDatabase, $emptyManifest)
    $manifest = Get-Content -LiteralPath $emptyManifest -Raw | ConvertFrom-Json
    if (@($manifest.datasets | Where-Object { $null -eq $_.rows -or $_.rows -ne 0 }).Count) { throw 'New schema contains clinical records or missing dataset tables.' }
    $trx = Get-ChildItem (Join-Path $clonedApplication 'TestResults') -Filter '*.trx' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    [xml]$testRun = Get-Content -LiteralPath $trx.FullName
    $counters = $testRun.TestRun.ResultSummary.Counters
    $report = [ordered]@{
        status = 'passed'; baseCommit = $head; candidateCommit = $candidate
        clone = $clone; sqlFiles = $sql; ignoredLocalFilesAbsent = $true
        testsPassed = [int]$counters.passed; testsFailed = [int]$counters.failed
        testsSkipped = @($testRun.TestRun.Results.UnitTestResult | Where-Object outcome -eq 'NotExecuted').Count
        emptySchema = $emptyDatabase; emptySchemaMigrations = $manifest.schemaMigrations
        emptySchemaIntegrityAudit = $emptyManifest; activeDatabaseAccess = 'not requested'
        packaging = 'not performed'; completedUtc = [DateTime]::UtcNow.ToString('o')
    }
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $verificationRoot 'result.json') -Encoding utf8
    Write-Output "Clean-clone verification passed: $verificationRoot/result.json"
} catch {
    [ordered]@{ status = 'failed'; error = $_.Exception.ToString(); clone = $clone; candidateCommit = $candidate } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $verificationRoot 'result.json') -Encoding utf8
    throw
} finally {
    $env:GIT_INDEX_FILE = $savedIndex
    # Remove only the uniquely named temporary ref, and only if it still points at our commit.
    if ($createdRef) { $null = Invoke-Git @('update-ref', '-d', $ref, $candidate) }
}
