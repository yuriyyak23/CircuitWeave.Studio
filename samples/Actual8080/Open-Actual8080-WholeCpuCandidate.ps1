param([switch]$VerifyOnly)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Actual8080PathSafety.ps1')

$base = [IO.Path]::GetFullPath($PSScriptRoot)
$bundleRoot = Get-ContainedFullPath -Path (Join-Path $base 'candidate-projects/Actual8080CycleV1') -Root (Join-Path $base 'candidate-projects') -Description 'Whole CPU candidate bundle'
$entryPath = Get-ContainedFullPath -Path (Join-Path $bundleRoot 'candidate-entry.json') -Root $bundleRoot -Description 'Candidate entry manifest'
$entrySha = (Get-FileHash -LiteralPath $entryPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($entrySha -cne '9fadeb2b8708c4407e89227c4481121f99e2651901fceac870cd9a1979ec349b') { throw 'Candidate entry manifest SHA-256 mismatch.' }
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

$sourcePath = Get-ContainedFullPath -Path (Join-Path $base $entry.sourcePath) -Root $base -Description 'Clocked CPU source'
Assert-Pin $sourcePath $entry.sourceSha256 'Clocked CPU source'
Assert-Pin (Get-ContainedFullPath -Path (Join-Path $bundleRoot $entry.requestPath) -Root $bundleRoot -Description 'Production request') $entry.requestSha256 'Exact production request'
Assert-Pin (Get-ContainedFullPath -Path (Join-Path $bundleRoot $entry.companionPath) -Root $bundleRoot -Description 'Packed companion') $entry.companionSha256 'Packed transition companion'
Assert-Pin (Get-ContainedFullPath -Path (Join-Path $bundleRoot $entry.rtlPath) -Root $bundleRoot -Description 'Production RTL') $entry.rtlSha256 'Production RTL'

$inventoryPath = Get-ContainedFullPath -Path (Join-Path $bundleRoot 'raw-inventory.json') -Root $bundleRoot -Description 'Production raw inventory'
Assert-Pin $inventoryPath $entry.productionRawInventorySha256 'Production raw inventory'
$inventory = Get-Content -LiteralPath $inventoryPath -Raw | ConvertFrom-Json
foreach ($artifact in $inventory) {
    $path = Get-ContainedFullPath -Path (Join-Path $bundleRoot $artifact.path) -Root $bundleRoot -Description "Production artifact $($artifact.path)"
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Production artifact missing: $($artifact.path)" }
    $file = Get-Item -LiteralPath $path
    $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($file.Length -ne [long]$artifact.bytes -or $sha -cne $artifact.sha256) { throw "Production artifact pin mismatch: $($artifact.path)" }
}

$projectPath = Get-ContainedFullPath -Path (Join-Path $bundleRoot 'studio.project.json') -Root $bundleRoot -Description 'Production Studio project'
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
$rtlProjectPath = Get-ContainedFullPath -Path (Join-Path (Split-Path -Parent $projectPath) $rtl[0].relativePath) -Root $bundleRoot -Description 'Project RTL artifact'
if ([IO.Path]::GetFullPath($rtlProjectPath) -cne [IO.Path]::GetFullPath((Join-Path $bundleRoot $entry.rtlPath))) {
    throw 'Project RTL path does not match the explicitly pinned production RTL path.'
}
$buildStatePath = Join-Path $bundleRoot 'snapshots/eadbd95bb06419876aa9252214c56a527dd2bdd99d71cbee1e62fb67bf6451c9/studio-build-state.json'
$buildState = Get-Content -LiteralPath $buildStatePath -Raw | ConvertFrom-Json
if ($buildState.status -cne 'candidateOnly' -or
    @($buildState.stages | Where-Object { $_.stage -ceq 'IndependentVerification' -and $_.status -ceq 'notRun' }).Count -ne 1 -or
    @($buildState.stages | Where-Object { $_.stage -ceq 'EvidencePromotion' -and $_.status -ceq 'notRun' }).Count -ne 1) {
    throw 'Production build state is not an unpromoted CandidateOnly result.'
}

$repo = [IO.Path]::GetFullPath((Join-Path $base '../..'))
$readerPins = @{
    Integration = '6c49ab05b680455c429d64245fcd598b9b11c49d0f086fc9c65cbf9d65f04828'
    Contracts = '6c154eee9e87162ea64e040a9dcdbb3ef4c86e234c103f71e3c6660d2de38f9e'
    Model = '41e4d8b05965e873071043179a9f83a0254b808fdba9703783bc629b7824844b'
    Traces = '978270dacfcaedacdf8c13c26ad25a9e3f948cee8fb83e33ccedec3262b9cb55'
}
function Assert-ReaderDependencies {
    foreach ($name in $readerPins.Keys) {
        $assembly = Join-Path $repo "src/CircuitWeave.Studio.$name/bin/Release/net11.0/CircuitWeave.Studio.$name.dll"
        Assert-Pin $assembly $readerPins[$name] "Reader dependency $name"
    }
}
# Admit the exact pinned candidate through the production workspace reader before opening it.
$readerProject = Join-Path $base 'source/Actual8080ReaderAdmission/Actual8080ReaderAdmission.csproj'
$readerDll = Join-Path $base 'source/Actual8080ReaderAdmission/bin/Release/net11.0/Actual8080ReaderAdmission.dll'
Assert-ReaderDependencies
& dotnet build $readerProject -c Release --no-restore -p:BuildProjectReferences=false
if ($LASTEXITCODE -ne 0) { throw 'Candidate workspace reader build failed. Existing Release assemblies and restore assets are required.' }
Assert-ReaderDependencies
$readerBin = Split-Path -Parent $readerDll
foreach ($name in $readerPins.Keys) {
    Assert-Pin (Join-Path $readerBin "CircuitWeave.Studio.$name.dll") $readerPins[$name] "Copied reader dependency $name"
}
& dotnet $readerDll $projectPath $entry.productionProjectSha256
if ($LASTEXITCODE -ne 0) { throw 'Production workspace reader refused the pinned candidate.' }
$launcher = Join-Path ([IO.Path]::GetFullPath((Join-Path $base '../..'))) 'Run-CircuitWeave-Studio.cmd'
if (-not (Test-Path -LiteralPath $launcher -PathType Leaf)) { throw "non-WinUI UIv2 launcher missing: $launcher" }
if ($VerifyOnly) { Write-Host "Verified whole CPU CandidateOnly project; project SHA-256 $($entry.productionProjectSha256); RTL SHA-256 $($entry.rtlSha256); publication=NotRun."; exit 0 }
Write-Host "Opening whole CPU CandidateOnly / StructuralOnly project. Reader check was point-in-time; UI reopens the path without a pinned SHA. Publication and independent verification remain NotRun."
& $launcher --project ([IO.Path]::GetFullPath($projectPath))
exit $LASTEXITCODE
