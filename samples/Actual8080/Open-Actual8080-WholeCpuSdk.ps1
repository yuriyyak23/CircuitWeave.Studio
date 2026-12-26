param([switch]$VerifyOnly)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Actual8080PathSafety.ps1')
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$bundle = Get-ContainedFullPath -Path 'candidate-projects/Actual8080WholeCpuSdk20261225Current' -Root $PSScriptRoot -Description 'Whole CPU SDK workspace'
$projectPath = Get-ContainedFullPath -Path 'studio.project.json' -Root $bundle -Description 'Whole CPU SDK manifest'
# Reviewed SDK export, independent of the manifest being loaded. No Host authority.
$expected = 'af308191c1caa660631a6d53b3cefbeb8f58810307da8dc14c94174e005bd222'
if ((Get-FileHash -LiteralPath $projectPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $expected) { throw 'Whole CPU manifest pin mismatch.' }
$project = Get-Content -LiteralPath $projectPath -Raw | ConvertFrom-Json
if ($project.projectId -cne 'transition-4a08f3fd2471a20957725e43' -or $project.artifacts.Count -ne 11) { throw 'Unexpected whole CPU workspace identity/inventory.' }
$expectedRoot = 'packed-a461ace53535a09c002fb84ce6fd825d0826d57a13275ddf90fe5eca4b1505fe'
foreach ($artifact in $project.artifacts) {
    $path = Get-ContainedFullPath -Path $artifact.relativePath -Root $bundle -Description "Whole CPU artifact $($artifact.id)"
    if ((Get-Item -LiteralPath $path).Length -ne $artifact.byteLength -or
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $artifact.sha256) { throw "Whole CPU artifact pin mismatch: $($artifact.id)" }
}
$indexRows = @($project.artifacts | Where-Object id -CEQ 'csharp-hls-design-index')
if ($indexRows.Count -ne 1) { throw 'Missing unique compilation index.' }
$index = Get-Content -LiteralPath (Join-Path $bundle $indexRows[0].relativePath) -Raw | ConvertFrom-Json
$roots = @($index.roots | Where-Object rootId -CEQ $expectedRoot)
if ($roots.Count -ne 1 -or $roots[0].status -cne 'CandidateHwirPublished' -or
    $roots[0].moduleName -cne 'actual8080_clocked_execute' -or
    $roots[0].designArtifactId -cne 'transition-design' -or $roots[0].rtlArtifactId -cne 'transition-rtl') {
    throw 'The explicitly selected canonical root differs from the reviewed compilation entry.'
}
$inventoryRow = @($project.artifacts | Where-Object id -CEQ 'csharp-hls-source-inventory')
$capturedRow = @($project.artifacts | Where-Object id -CEQ 'csharp-hls-captured-sources')
if ($inventoryRow.Count -ne 1 -or $capturedRow.Count -ne 1) { throw 'Missing source lineage documents.' }
$inventory = Get-Content -LiteralPath (Join-Path $bundle $inventoryRow[0].relativePath) -Raw | ConvertFrom-Json
$captured = Get-Content -LiteralPath (Join-Path $bundle $capturedRow[0].relativePath) -Raw | ConvertFrom-Json
if ($inventory.configuration -cne 'ExplicitFilesOnly' -or $inventory.capturedSourceFiles.Count -ne 12 -or
    $captured.files.Count -ne 12 -or $captured.inventorySha256 -cne $inventoryRow[0].sha256) { throw 'Whole CPU source lineage mismatch.' }
$sourceRoot = Join-Path $PSScriptRoot 'source/emu8080.Core'
$currentFiles = @(Get-ChildItem -LiteralPath $sourceRoot -File -Filter '*.cs')
if ($currentFiles.Count -ne 12) { throw 'Current source inventory differs from the pinned SDK export.' }
foreach ($source in $inventory.capturedSourceFiles) {
    $path = Get-ContainedFullPath -Path $source.relativePath -Root $sourceRoot -Description 'Current CPU source'
    $encoded = @($captured.files | Where-Object path -CEQ $source.path)
    if ($encoded.Count -ne 1 -or (Get-Item -LiteralPath $path).Length -ne $source.length -or
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $source.sha256 -or
        [Convert]::ToBase64String([IO.File]::ReadAllBytes($path)) -cne $encoded[0].bytes) { throw "CPU source changed since SDK export: $($source.relativePath)" }
}
$solution = Get-ContainedFullPath -Path 'Actual8080-WholeCpu.cwsolution' -Root $PSScriptRoot -Description 'Whole CPU Studio solution'
$container = Get-Content -LiteralPath $solution -Raw | ConvertFrom-Json
if ($container.schema -cne 'cwstudio.solution/v1' -or
    $container.publication -cne 'candidate-projects/Actual8080WholeCpuSdk20261225Current/studio.project.json' -or
    $container.cSharpInputs.Count -ne 1 -or $container.cSharpInputs[0] -cne 'source/emu8080.Core/emu8080.Core.csproj') { throw 'Whole CPU solution points at a different workspace.' }
if ($VerifyOnly) {
    Write-Output "Pinned bytes verified: 12 sources, 11 artifacts; ExplicitFilesOnly / CandidateOnly. UI replay and Host publication are separate gates. manifest=$expected"
    exit 0
}
$app = Join-Path $repo 'src/CircuitWeave.Studio.UIv2/bin/x64/Release/net11.0-windows10.0.22621.0/win-x64/CircuitWeave.Studio.UIv2.exe'
if (-not (Test-Path -LiteralPath $app -PathType Leaf)) { throw 'Release UIv2 is unavailable. Build its project in Release with --no-restore.' }
Write-Output 'Opening whole CPU SDK CandidateOnly workspace. Source/HWIR/RTL mapping, simulation, independent verification and publication retain their actual evidence status.'
& $app --project $solution --project-sha256 $expected --csharp-root-id $expectedRoot
exit $LASTEXITCODE
