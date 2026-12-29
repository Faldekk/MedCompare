[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$ManifestPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'docs/data/datasets/chebi-258.manifest.json')
)
$ErrorActionPreference = 'Stop'
if (![IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'Use an absolute isolated download directory.' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$active = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ClinicDaddy'
if ($output.Equals($active, [StringComparison]::OrdinalIgnoreCase) -or $output.StartsWith($active + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Do not download into the active desktop profile.'
}
$entry = [IO.DirectoryInfo]::new($output)
while ($entry) {
    if ($entry.Exists -and ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Junction/symlink output paths are excluded.' }
    $entry = $entry.Parent
}
$manifest = Get-Content -LiteralPath $ManifestPath -Raw | ConvertFrom-Json
$baseUri = [Uri]$manifest.baseUrl
if ($baseUri.Scheme -ne 'https' -or $baseUri.Host -ne 'ftp.ebi.ac.uk') { throw 'Only the official HTTPS ChEBI download host is accepted.' }
$null = New-Item -ItemType Directory -Force -Path $output
foreach ($property in $manifest.filesSha256.PSObject.Properties) {
    $name = $property.Name; $expected = [string]$property.Value
    if ($name -notmatch '^[A-Za-z0-9._-]+$' -or $name -in @('.', '..') -or $expected -notmatch '^[A-Fa-f0-9]{64}$') { throw 'Invalid source manifest entry.' }
    $target = Join-Path $output $name
    if ((Test-Path -LiteralPath $target) -and ((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Symlink source file is excluded: $name"
    }
    if (!(Test-Path -LiteralPath $target)) {
        $partial = $target + '.partial-' + [Guid]::NewGuid().ToString('N')
        Invoke-WebRequest -Uri ([Uri]::new($baseUri, $name)) -OutFile $partial -TimeoutSec 180
        if ((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne $expected) { throw "Checksum mismatch: $name. Partial file retained; no target overwritten." }
        [IO.File]::Move($partial, $target) # Never overwrite an existing target.
    }
    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $expected) { throw "Existing file does not match pinned ChEBI release: $name" }
    Write-Output "Verified ChEBI $($manifest.release): $name"
}
Write-Output 'Vocabulary prepared. No database or application/model process was opened. See source attribution in the manifest.'
