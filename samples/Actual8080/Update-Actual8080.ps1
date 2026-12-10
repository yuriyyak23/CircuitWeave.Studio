param([switch]$VerifyOnly)
$ErrorActionPreference='Stop'
Import-Module Microsoft.PowerShell.Utility -ErrorAction Stop
$base=[IO.Path]::GetFullPath($PSScriptRoot)
$repo=[IO.Path]::GetFullPath((Join-Path $base '../..'))
$indexPath=Join-Path $repo 'samples/HybridCPU/Intel8080-current-evidence-v1.json'
if(-not(Test-Path -LiteralPath $indexPath -PathType Leaf)){throw "Fresh evidence index missing: $indexPath"}
$index=Get-Content -LiteralPath $indexPath -Raw | ConvertFrom-Json
$current=Get-Content -LiteralPath (Join-Path $base 'current.json') -Raw | ConvertFrom-Json
if($current.schema -cne 'circuitweave.studio.actual8080-current/v1'){throw 'Unexpected Actual8080 pointer schema.'}
$manifestPath=Join-Path $base $current.manifest
if((Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $current.manifestSha256){throw 'Current snapshot manifest hash check failed.'}
$manifest=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if($manifest.runId -cne $current.runId){throw 'Pointer and manifest runId differ.'}
if($index.currentRun.runId -ceq $current.runId){
  & (Join-Path $base 'Open-Actual8080-UIv2.ps1') -VerifyOnly
  if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
  Write-Host "Already current: evidence index and pinned snapshot both reference $($current.runId). No files changed."
  exit 0
}
throw "Fresh evidence index run $($index.currentRun.runId) differs from snapshot $($current.runId). Automatic ingestion is not safe from the current evidence-index schema. It indexes only one currentRun.method and one candidateRtlEvidence object (GetLow), and does not provide a method array with per-method request/source/owned-symbol hashes plus run-bound paths, lengths, and SHA-256 for each RTL, MLIR, candidate payload, ToolBridge receipt, and verifier receipt. It also has no complete immutable source/run artifact inventory suitable for staging. Refresh only after the producer writes a versioned multi-method inventory with those pins and the source/run inventory; validate all source bytes before copying, stage a new snapshots/<runId>, verify staged bytes and manifest, then atomically replace current.json. Existing snapshots are never overwritten."

