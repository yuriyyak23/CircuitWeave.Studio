param(
    [string]$Publication,
    [string]$ExpectedManifestSha256,
    [string]$ToolProfile = (Join-Path $PSScriptRoot 'external-tools.local.json')
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$launcher = Join-Path $repoRoot 'Run-CircuitWeave-Studio.cmd'
$sampleDraft = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../artifacts/csharp-hls-capture-8080-local-draft-20261206/HardwareExport-21918C17CE1BF4F5B0716468/studio.project.json'))
if ([string]::IsNullOrWhiteSpace($Publication)) {
    throw "No fresh same-run GetLow Studio publication exists. This opener no longer defaults to the old source-only local draft ($sampleDraft). Pass -Publication and -ExpectedManifestSha256 for a deliberately selected, hash-pinned studio.project.json."
}
if ($ExpectedManifestSha256 -notmatch '^(?i:[0-9a-f]{64})$') {
    throw 'ExpectedManifestSha256 must be an explicit 64-character SHA-256 pin.'
}
$publicationPath = [IO.Path]::GetFullPath($Publication)
$profilePath = [IO.Path]::GetFullPath($ToolProfile)

if (-not (Test-Path -LiteralPath $launcher -PathType Leaf)) {
    throw "Studio launcher not found: $launcher"
}
if (-not (Test-Path -LiteralPath $publicationPath -PathType Leaf)) {
    throw "Intel 8080 publication not found: $publicationPath. The fresh capture still needs a Studio publication before it can be opened."
}
if ([IO.Path]::GetFileName($publicationPath) -ine 'studio.project.json') {
    throw 'Publication must be a studio.project.json file.'
}
$actualManifestSha256 = (Get-FileHash -LiteralPath $publicationPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualManifestSha256 -ne $ExpectedManifestSha256.ToLowerInvariant()) {
    throw "Publication manifest SHA-256 mismatch: expected $ExpectedManifestSha256, got $actualManifestSha256."
}
if (-not (Test-Path -LiteralPath $profilePath -PathType Leaf)) {
    throw "External tools profile not found: $profilePath"
}

Write-Host "Opening hash-pinned Studio publication manifest SHA-256 $actualManifestSha256"
& $launcher --project $publicationPath --external-tools-profile $profilePath
exit $LASTEXITCODE
