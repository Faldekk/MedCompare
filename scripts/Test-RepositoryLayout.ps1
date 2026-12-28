[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if (Test-Path -LiteralPath (Join-Path $repositoryRoot 'DrugCompare')) {
    throw 'The retired DrugCompare directory must not return. Use src/scripts/docs/deploy and ignored .local.'
}
foreach ($directory in @('src', 'tests', 'tools', 'scripts', 'deploy/docker',
        'docs/architecture', 'docs/guides', 'docs/data', 'docs/development', 'docs/plans', 'docs/checkpoints')) {
    if (!(Test-Path -LiteralPath (Join-Path $repositoryRoot $directory) -PathType Container)) {
        throw "Missing repository owner directory: $directory"
    }
}
$rootMarkdown = @('README.md', 'SECURITY.md', 'DISCLAIMER.md')
foreach ($script in Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.ps1' -File) {
    $tokens = $null; $parseErrors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile($script.FullName, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count) { throw "PowerShell syntax error in $($script.Name): $($parseErrors.Message -join '; ')" }
}
$unexpected = @(Get-ChildItem -LiteralPath $repositoryRoot -Filter '*.md' -File | Where-Object Name -NotIn $rootMarkdown)
if ($unexpected.Count) { throw "Move technical notes out of root: $($unexpected.Name -join ', ')" }
$documents = @($rootMarkdown | ForEach-Object { Join-Path $repositoryRoot $_ }) +
    @(Join-Path $repositoryRoot 'tests/MedCompare.Tests/README.md') +
    @(Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'docs') -Recurse -Filter '*.md' -File |
        Where-Object FullName -NotMatch '[\\/](checkpoints|plans)[\\/]' | ForEach-Object FullName)
foreach ($document in $documents) {
    foreach ($match in [regex]::Matches((Get-Content -LiteralPath $document -Raw), '\]\(([^\s\)]+)\)')) {
        $target = $match.Groups[1].Value.Split('#')[0]
        if (!$target -or $target -match '^[a-zA-Z]+:|^#') { continue }
        if (!(Test-Path -LiteralPath (Join-Path (Split-Path -Parent $document) $target))) {
            throw "Broken current-documentation link: $document -> $target"
        }
    }
}
$compose = Get-Content -LiteralPath (Join-Path $repositoryRoot 'deploy/docker/compose.backend.yaml') -Raw
if ($compose -notmatch 'context: \.\./\.\.' -or $compose -notmatch 'dockerfile: deploy/docker/Dockerfile') {
    throw 'Compose must build from repository root with the relocated Dockerfile.'
}
Write-Output 'PASS: repository owners, separated agent notes, current Markdown links and Docker paths.'
