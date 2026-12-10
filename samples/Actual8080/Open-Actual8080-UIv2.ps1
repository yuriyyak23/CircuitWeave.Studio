param([switch]$VerifyOnly)
$ErrorActionPreference='Stop'
Import-Module Microsoft.PowerShell.Utility -ErrorAction Stop
$base=[IO.Path]::GetFullPath($PSScriptRoot)
$repo=[IO.Path]::GetFullPath((Join-Path $base '../..'))
$currentPath=Join-Path $base 'current.json'
$current=Get-Content -LiteralPath $currentPath -Raw | ConvertFrom-Json
if($current.schema -cne 'circuitweave.studio.actual8080-current/v1' -or $current.status -cne 'EvidenceOnly' -or $current.studioLoadable -ne $false){throw 'Actual8080 current pointer is not the expected evidence-only schema.'}
if($current.runId -cne '20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd'){throw 'Actual8080 points to an unexpected run; refresh the script pin after reviewing a new snapshot.'}
$manifestPath=[IO.Path]::GetFullPath((Join-Path $base $current.manifest))
if(-not $manifestPath.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)){throw 'Manifest path escapes Actual8080.'}
$manifestHash=(Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
if($manifestHash -ne $current.manifestSha256){throw 'Current manifest SHA-256 mismatch.'}
$manifest=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if($manifest.schema -cne 'circuitweave.studio.actual8080-evidence-snapshot/v1' -or $manifest.runId -cne $current.runId -or $manifest.qualification -cne 'CandidateOnly' -or $manifest.studioLoadable -ne $false){throw 'Evidence manifest identity/status mismatch.'}
foreach($entry in $manifest.files){$path=[IO.Path]::GetFullPath((Join-Path $base $entry.path)); if(-not $path.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)){throw "Artifact escapes snapshot root: $($entry.path)"}; if(-not (Test-Path -LiteralPath $path -PathType Leaf)){throw "Pinned artifact missing: $($entry.path)"}; $item=Get-Item -LiteralPath $path; if($item.Length -ne [long]$entry.byteLength){throw "Length mismatch: $($entry.path)"}; $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant(); if($hash -ne $entry.sha256){throw "SHA-256 mismatch: $($entry.path)"}}
if($VerifyOnly){Write-Host "Verified evidence-only snapshot $($current.runId); manifest SHA-256 $manifestHash"; exit 0}
$launcher=Join-Path $repo 'Run-CircuitWeave-Studio.cmd'
if(-not(Test-Path -LiteralPath $launcher -PathType Leaf)){throw "UIv2 launcher missing: $launcher"}
Write-Host 'Starting non-WinUI UIv2 workspace. The Actual8080 evidence snapshot is not imported; no compatible canonical HWIR publication exists.'
& $launcher
exit $LASTEXITCODE
