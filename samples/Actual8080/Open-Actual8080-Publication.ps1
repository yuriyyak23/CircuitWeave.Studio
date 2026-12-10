param(
 [Parameter(Mandatory=$true)][string]$Publication,
 [Parameter(Mandatory=$true)][string]$ExpectedManifestSha256,
 [string]$ToolProfile
)
$ErrorActionPreference='Stop'
Import-Module Microsoft.PowerShell.Utility -ErrorAction Stop
$base=[IO.Path]::GetFullPath($PSScriptRoot)
if([string]::IsNullOrWhiteSpace($ToolProfile)){$ToolProfile=Join-Path $base '../HybridCPU/external-tools.local.json'}
$current=Get-Content -LiteralPath (Join-Path $base 'current.json') -Raw | ConvertFrom-Json
if($current.runId -cne '20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd'){throw 'Actual8080 current run is unexpected; review/update pin before launch.'}
if($current.studioLoadable -ne $true){throw 'No compatible loader-native Studio publication is pinned for the current Actual8080 evidence. Current HWIR is NotRun:Refused(HWI0301).'}
if($ExpectedManifestSha256 -notmatch '^(?i:[0-9a-f]{64})$'){throw 'ExpectedManifestSha256 must be 64 hex characters.'}
$pub=[IO.Path]::GetFullPath($Publication)
if([IO.Path]::GetFileName($pub) -ine 'studio.project.json'){throw 'Publication must be studio.project.json.'}
$actual=(Get-FileHash -LiteralPath $pub -Algorithm SHA256).Hash.ToLowerInvariant()
if($actual -ne $ExpectedManifestSha256.ToLowerInvariant()){throw 'Publication manifest SHA-256 mismatch.'}
$project=Get-Content -LiteralPath $pub -Raw | ConvertFrom-Json
if($project.schemaVersion -cne 'cwstudio.project/v1'){throw 'Unsupported Studio project schema.'}
$launcher=Join-Path ([IO.Path]::GetFullPath((Join-Path $base '../..'))) 'Run-CircuitWeave-Studio.cmd'
& $launcher --project $pub --external-tools-profile ([IO.Path]::GetFullPath($ToolProfile))
exit $LASTEXITCODE




