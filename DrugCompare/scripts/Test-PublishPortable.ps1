[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$scriptPath = Join-Path $PSScriptRoot 'Publish-Portable.ps1'

# 1. PowerShell AST syntax check (works on PS 5.1 and 7 without executing dotnet publish).
$tokens = $null
$parseErrors = $null
$null = [Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors | Out-String) }
Write-Output 'PASS parse: Publish-Portable.ps1'

function Assert-Rejected([string]$Name, [scriptblock]$Action) {
    $rejected = $false
    try {
        & $Action
    } catch {
        $rejected = $true
        Write-Output "PASS rejection: $Name ($($_.Exception.Message))"
    }
    if (-not $rejected) {
        throw "Unsafe Publish-Portable acceptance: $Name"
    }
}

# 2. Guardrail checks using only non-existent or synthetic paths (no DB reads, no publish, no ZIP).
$activeDb = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ClinicDaddy/data/medcompare.db'
Assert-Rejected 'active-database' { & $scriptPath -SeedDatabasePath $activeDb }

$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('publish-guard-' + [Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
    $fakeSeed = Join-Path $tempDir 'synthetic.db'
    [IO.File]::WriteAllText($fakeSeed, 'synthetic marker, never published')

    Assert-Rejected 'output-outside-artifacts' {
        $outsideOut = Join-Path $tempDir 'out-outside-artifacts'
        & $scriptPath -SeedDatabasePath $fakeSeed -OutputPath $outsideOut
    }
    Assert-Rejected 'seed-inside-output' { & $scriptPath -SeedDatabasePath $fakeSeed -OutputPath $tempDir }
    Assert-Rejected 'zip-outside-artifacts' {
        $out = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\guard-check-nonexistent'
        & $scriptPath -SeedDatabasePath $fakeSeed -OutputPath $out -ZipPath (Join-Path $tempDir 'bad.zip')
    }
    Assert-Rejected 'zip-inside-output' {
        $out = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\guard-check-nonexistent'
        & $scriptPath -SeedDatabasePath $fakeSeed -OutputPath $out -ZipPath (Join-Path $out 'nested.zip')
    }
    Assert-Rejected 'seed-with-wal-sidecar' {
        [IO.File]::WriteAllText($fakeSeed + '-wal', 'marker')
        try {
            & $scriptPath -SeedDatabasePath $fakeSeed
        } finally {
            [IO.File]::Delete($fakeSeed + '-wal')
        }
    }
} finally {
    if (Test-Path -LiteralPath $tempDir) { Remove-Item -LiteralPath $tempDir -Recurse -Force }
}

Write-Output 'Publish-Portable static and guardrail checks passed. No publish, ZIP, or database reads were executed.'
