param([switch]$VerifyOnly)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Actual8080PathSafety.ps1')
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$bundle = Get-ContainedFullPath -Path 'candidate-projects/Actual8080WholeCpuSdk' -Root $PSScriptRoot -Description 'Whole CPU SDK workspace'
$projectPath = Get-ContainedFullPath -Path 'studio.project.json' -Root $bundle -Description 'Whole CPU SDK manifest'
# Reviewed SDK export, independent of the manifest being loaded. No Host authority.
$expected = '773ed80c4dcb4818d3fb3d9802a66dc725078da8644b4f32e880d695e338075a'
if ((Get-FileHash -LiteralPath $projectPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $expected) { throw 'Whole CPU manifest pin mismatch.' }
$project = Get-Content -LiteralPath $projectPath -Raw | ConvertFrom-Json
if ($project.projectId -cne 'transition-f5949a656696fb7e88f0ae2b' -or $project.artifacts.Count -ne 11) { throw 'Unexpected whole CPU workspace identity/inventory.' }
foreach ($artifact in $project.artifacts) {
    $path = Get-ContainedFullPath -Path $artifact.relativePath -Root $bundle -Description "Whole CPU artifact $($artifact.id)"
    if ((Get-Item -LiteralPath $path).Length -ne $artifact.byteLength -or
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $artifact.sha256) { throw "Whole CPU artifact pin mismatch: $($artifact.id)" }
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
if ($VerifyOnly) {
    Write-Output "Pinned bytes verified: 12 sources, 11 artifacts; ExplicitFilesOnly / CandidateOnly. UI replay and Host publication are separate gates. manifest=$expected"
    exit 0
}
$app = Join-Path $repo 'src/CircuitWeave.Studio.UIv2/bin/Release/net11.0-windows10.0.22621.0/win-x64/CircuitWeave.Studio.UIv2.exe'
if (-not (Test-Path -LiteralPath $app -PathType Leaf)) { throw 'Release UIv2 is unavailable. Build its project in Release with --no-restore.' }
Write-Output 'Opening whole CPU SDK CandidateOnly workspace. Source/HWIR/RTL mapping, simulation, independent verification and publication retain their actual evidence status.'
& $app --project $projectPath --project-sha256 $expected
exit $LASTEXITCODE
