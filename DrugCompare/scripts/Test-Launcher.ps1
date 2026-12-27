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
Write-Output 'Launcher checks passed. No builds, pulls, active-database reads or policy changes were requested.'
