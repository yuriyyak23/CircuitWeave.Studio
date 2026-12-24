param([switch]$VerifyOnly)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Actual8080PathSafety.ps1')

$base = [IO.Path]::GetFullPath($PSScriptRoot)
$bundleRoot = Get-ContainedFullPath -Path (Join-Path $base 'candidate-projects/Actual8080CycleV1') -Root (Join-Path $base 'candidate-projects') -Description 'Whole CPU candidate bundle'
$entryPath = Join-Path $bundleRoot 'candidate-entry.json'
$entry = Get-Content -LiteralPath $entryPath -Raw | ConvertFrom-Json
if ($entry.schema -cne 'circuitweave.studio.actual8080-candidate-entry/v1' -or
    $entry.status -cne 'CandidateOnly' -or $entry.evidenceScope -cne 'StructuralOnly' -or
    $entry.publication -cne 'NotRun' -or $entry.independentSemanticVerification -cne 'NotRun' -or
    $entry.authority -cne 'CandidateOnly; no Integrated or publication authority') {
    throw 'Whole CPU candidate entry status/authority mismatch.'
}

function Assert-Pin([string]$Path, [string]$ExpectedSha, [string]$Description) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "$Description is missing: $Path" }
    $actual = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -cne $ExpectedSha) { throw "$Description SHA-256 mismatch." }
}

$sourcePath = Get-ContainedFullPath -Path (Join-Path $bundleRoot $entry.sourcePath) -Root $base -Description 'Clocked CPU source'
Assert-Pin $sourcePath $entry.sourceSha256 'Clocked CPU source'
Assert-Pin (Join-Path $bundleRoot $entry.requestPath) $entry.requestSha256 'Exact production request'
Assert-Pin (Join-Path $bundleRoot $entry.companionPath) $entry.companionSha256 'Packed transition companion'

$inventoryPath = Join-Path $bundleRoot 'raw-inventory.json'
Assert-Pin $inventoryPath $entry.productionRawInventorySha256 'Production raw inventory'
$inventory = Get-Content -LiteralPath $inventoryPath -Raw | ConvertFrom-Json
foreach ($artifact in $inventory) {
    $path = Get-ContainedFullPath -Path (Join-Path $bundleRoot $artifact.path) -Root $bundleRoot -Description "Production artifact $($artifact.path)"
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Production artifact missing: $($artifact.path)" }
    $file = Get-Item -LiteralPath $path
    $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($file.Length -ne [long]$artifact.bytes -or $sha -cne $artifact.sha256) { throw "Production artifact pin mismatch: $($artifact.path)" }
}

$projectPath = Join-Path $bundleRoot 'studio.project.json'
Assert-Pin $projectPath $entry.productionProjectSha256 'Production Studio project'
$project = Get-Content -LiteralPath $projectPath -Raw | ConvertFrom-Json
if ($project.schemaVersion -cne 'cwstudio.project/v1' -or
    $project.projectId -cne 'transition-a24ec389b040c4eec72076b3' -or
    $project.title -notmatch 'STRUCTURAL ONLY' -or $project.defaultGraphArtifactId -cne 'hwir') {
    throw 'Production Studio project identity or candidate label mismatch.'
}
$rtl = @($project.artifacts | Where-Object { $_.id -ceq 'transition-rtl' })
$hwir = @($project.artifacts | Where-Object { $_.id -ceq 'transition-design' })
if ($rtl.Count -ne 1 -or $rtl[0].sha256 -cne $entry.rtlSha256 -or
    $hwir.Count -ne 1 -or $hwir[0].sha256 -cne $entry.canonicalHwirSha256) {
    throw 'Production RTL/HWIR artifact pins mismatch.'
}
$buildStatePath = Join-Path $bundleRoot 'snapshots/eadbd95bb06419876aa9252214c56a527dd2bdd99d71cbee1e62fb67bf6451c9/studio-build-state.json'
$buildState = Get-Content -LiteralPath $buildStatePath -Raw | ConvertFrom-Json
if ($buildState.status -cne 'candidateOnly' -or
    @($buildState.stages | Where-Object { $_.stage -ceq 'IndependentVerification' -and $_.status -ceq 'notRun' }).Count -ne 1 -or
    @($buildState.stages | Where-Object { $_.stage -ceq 'EvidencePromotion' -and $_.status -ceq 'notRun' }).Count -ne 1) {
    throw 'Production build state is not an unpromoted CandidateOnly result.'
}

$launcher = Join-Path ([IO.Path]::GetFullPath((Join-Path $base '../..'))) 'Run-CircuitWeave-Studio.cmd'
if (-not (Test-Path -LiteralPath $launcher -PathType Leaf)) { throw "non-WinUI UIv2 launcher missing: $launcher" }
if ($VerifyOnly) { Write-Host "Verified whole CPU CandidateOnly project; project SHA-256 $($entry.productionProjectSha256); RTL SHA-256 $($entry.rtlSha256); publication=NotRun."; exit 0 }
Write-Host "Opening whole CPU CandidateOnly / StructuralOnly project (publication=NotRun; independent verification=NotRun)."
& $launcher --project ([IO.Path]::GetFullPath($projectPath))
exit $LASTEXITCODE
