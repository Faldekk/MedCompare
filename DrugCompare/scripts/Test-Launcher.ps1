param([string]$SnapshotPath)
$ErrorActionPreference = 'Stop'
$launcher = Join-Path (Split-Path -Parent $PSScriptRoot) 'Start-ClinicDaddy.ps1'
$tokens = $null
$parseErrors = $null
$null = [Management.Automation.Language.Parser]::ParseFile($launcher, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors | Out-String) }
foreach ($case in @('missing-profile', 'active-profile', 'missing-database')) {
    $rejected = $false
    try {
        switch ($case) {
            'missing-profile' { & $launcher -Mode Desktop }
            'active-profile' {
                # The launcher must reject this by string comparison before reading it.
                $active = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ClinicDaddy'
                & $launcher -Mode Desktop -DataRoot $active
            }
            'missing-database' { & $launcher -Mode Desktop -DataRoot $PSScriptRoot }
        }
    } catch { $rejected = $true; Write-Output "PASS rejection: $case ($($_.Exception.Message))" }
    if (!$rejected) { throw "Unsafe launcher acceptance: $case" }
}
if ($SnapshotPath) { & $launcher -Mode Backend -SnapshotPath $SnapshotPath }
$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ('clinic-preflight-' + [Guid]::NewGuid().ToString('N'))
try {
    $profile = Join-Path $fixtureRoot 'profile'
    $app = Join-Path $fixtureRoot 'app'
    $null = New-Item -ItemType Directory -Path (Join-Path $profile 'data'), (Join-Path $app 'database/migrations') -Force
    $database = Join-Path $profile 'data/medcompare.db'
    $bytes = [byte[]]::new(1024)
    [Text.Encoding]::ASCII.GetBytes("SQLite format 3`0").CopyTo($bytes, 0)
    [IO.File]::WriteAllBytes($database, $bytes)
    foreach ($file in @('MedCompare.App.exe', 'coreclr.dll', 'database/schema_sqlite.sql',
        'database/migrations/000_core_schema.sql', 'database/migrations/002_knowledge_clinical_metadata.sql',
        'database/migrations/003_review_metadata.sql', 'database/migrations/004_section_aware_chunking.sql')) {
        [IO.File]::WriteAllText((Join-Path $app $file), 'synthetic marker, never executed')
    }
    $configuration = Join-Path $app 'appsettings.json'
    $exampleConfig = Join-Path (Split-Path -Parent $PSScriptRoot) 'appsettings.example.json'
    Copy-Item -LiteralPath $exampleConfig -Destination $configuration
    $valid = Get-Content -LiteralPath $exampleConfig -Raw
    $before = (Get-FileHash -LiteralPath $database).Hash
    $result = & $launcher -Mode Check -DataRoot $profile -AppDirectory $app
    if (!$result.Ready) { throw 'Synthetic complete fixture using real appsettings.example.json should pass file-level preflight.' }
    if ((Get-FileHash -LiteralPath $database).Hash -ne $before) { throw 'Check changed database fixture.' }
    if (Test-Path -LiteralPath (Join-Path $profile 'search')) { throw 'Check created an index directory.' }
    Write-Output 'PASS read-only preflight with real appsettings.example.json and missing-index warning'
    foreach ($case in @('invalid-provider', 'custom-connection', 'malformed-json', 'missing-config', 'missing-schema', 'invalid-header', 'preferences-override', 'active-index')) {
        [IO.File]::WriteAllText($configuration, $valid)
        [IO.File]::WriteAllBytes($database, $bytes)
        [IO.File]::WriteAllText((Join-Path $app 'database/migrations/000_core_schema.sql'), 'synthetic marker')
        $preferences = Join-Path $profile 'user-settings.json'
        if (Test-Path -LiteralPath $preferences) { [IO.File]::Delete($preferences) }
        switch ($case) {
            'invalid-provider' { [IO.File]::WriteAllText($configuration, ($valid.Replace('SQLite','Other'))) }
            'custom-connection' { [IO.File]::WriteAllText($configuration, ($valid.Replace('data/medcompare.db','elsewhere.db'))) }
            'malformed-json' { [IO.File]::WriteAllText($configuration, '{bad-json') }
            'missing-config' { [IO.File]::Delete($configuration) }
            'missing-schema' { [IO.File]::Delete((Join-Path $app 'database/migrations/000_core_schema.sql')) }
            'invalid-header' { [IO.File]::WriteAllBytes($database, [byte[]]::new(1024)) }
            'preferences-override' { [IO.File]::WriteAllText($preferences, '{"ConnectionStrings":{"DefaultConnection":"custom.db"}}') }
            'active-index' {
                # Construct a forbidden path; the launcher must reject it before Test-Path or reading it.
                $activeIndex = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ClinicDaddy/search/embeddings.db'
                [IO.File]::WriteAllText($preferences, (@{ Rag = @{ Embeddings = @{ IndexPath = $activeIndex } } } | ConvertTo-Json -Depth 4))
            }
        }
        $result = & $launcher -Mode Check -DataRoot $profile -AppDirectory $app
        if ($result.Ready) { throw "Preflight accepted invalid case: $case" }
        if ($case -eq 'missing-config' -and (Test-Path -LiteralPath $configuration)) { throw 'Check created configuration.' }
        Write-Output "PASS preflight: $case"
    }
    $rejected = $false
    try { & $launcher -Mode Check -Prepare -DataRoot $profile -AppDirectory $app } catch { $rejected = $true }
    if (!$rejected) { throw 'Check must not allow -Prepare.' }
} finally {
    $resolvedFixture = [IO.Path]::GetFullPath($fixtureRoot)
    $expectedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (!( $resolvedFixture.StartsWith($expectedParent + 'clinic-preflight-', [StringComparison]::OrdinalIgnoreCase))) { throw 'Unexpected fixture cleanup path.' }
    if (Test-Path -LiteralPath $resolvedFixture) { Remove-Item -LiteralPath $resolvedFixture -Recurse -Force }
}
Write-Output 'Launcher checks passed. No builds, pulls, active-database reads or policy changes were requested.'
