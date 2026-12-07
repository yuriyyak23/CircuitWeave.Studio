param(
    [string]$EvidenceIndex = (Join-Path $PSScriptRoot 'Intel8080-current-evidence-v1.json'),
    [switch]$OpenHistoricalPublication,
    [string]$ToolProfile = (Join-Path $PSScriptRoot 'external-tools.local.json')
)

$ErrorActionPreference = 'Stop'

function Resolve-ContainedFile([string]$Root, [string]$RelativePath, [string]$Label) {
    if ([string]::IsNullOrWhiteSpace($RelativePath) -or [IO.Path]::IsPathRooted($RelativePath)) {
        throw "$Label path must be a non-empty relative path."
    }
    $rootFull = [IO.Path]::GetFullPath($Root).TrimEnd([IO.Path]::DirectorySeparatorChar,
        [IO.Path]::AltDirectorySeparatorChar)
    $fileFull = [IO.Path]::GetFullPath((Join-Path $rootFull $RelativePath))
    $prefix = $rootFull + [IO.Path]::DirectorySeparatorChar
    if (-not $fileFull.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "$Label escapes its pinned root."
    }
    if (-not (Test-Path -LiteralPath $fileFull -PathType Leaf)) {
        throw "$Label is missing: $fileFull"
    }
    $item = Get-Item -LiteralPath $fileFull -Force
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "$Label must not be a reparse point: $fileFull"
    }
    return $fileFull
}

function Resolve-ContainedDirectory([string]$Root, [string]$RelativePath, [string]$Label) {
    if ([string]::IsNullOrWhiteSpace($RelativePath) -or [IO.Path]::IsPathRooted($RelativePath)) {
        throw "$Label path must be a non-empty relative path."
    }
    $rootFull = [IO.Path]::GetFullPath($Root).TrimEnd([IO.Path]::DirectorySeparatorChar,
        [IO.Path]::AltDirectorySeparatorChar)
    $directoryFull = [IO.Path]::GetFullPath((Join-Path $rootFull $RelativePath))
    $prefix = $rootFull + [IO.Path]::DirectorySeparatorChar
    if (-not $directoryFull.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "$Label escapes its pinned root."
    }
    if (-not (Test-Path -LiteralPath $directoryFull -PathType Container)) {
        throw "$Label is missing: $directoryFull"
    }
    $item = Get-Item -LiteralPath $directoryFull -Force
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "$Label must not be a reparse point: $directoryFull"
    }
    return $directoryFull
}

function Assert-FilePin([string]$Root, $Pin, [string]$Label) {
    $path = Resolve-ContainedFile $Root $Pin.path $Label
    $item = Get-Item -LiteralPath $path
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($item.Length -ne [long]$Pin.byteLength -or
        $hash -ne [string]$Pin.sha256.ToLowerInvariant()) {
        throw "$Label length/SHA-256 mismatch: expected $($Pin.byteLength)/$($Pin.sha256), got $($item.Length)/$hash"
    }
    Write-Host ("PIN OK {0}: {1} bytes SHA-256 {2}" -f $Label, $item.Length, $hash)
    return $path
}

$indexPath = [IO.Path]::GetFullPath($EvidenceIndex)
if (-not (Test-Path -LiteralPath $indexPath -PathType Leaf)) {
    throw "8080 evidence index not found: $indexPath"
}
$index = Get-Content -LiteralPath $indexPath -Raw | ConvertFrom-Json
if ($index.schema -ne 'circuitweave.studio.intel8080-run-evidence-index/v1' -or
    $index.currentRun.runId -ne '20261207T103735363Z-ec2ba5d8c053464fb4f501bc2b1fa153' -or
    $index.currentRun.qualification -ne 'CandidateOnly' -or
    $index.currentRun.artifacts.runManifest.sha256 -ne 'b29ecc19f86c14f955ebcbad9c2616b9f835dbe97ca293398305283e4c7647ff' -or
    $index.currentRun.artifacts.candidateHandoff.sha256 -ne '5b31455abe3dda477c349851c33dc9fec56f6d682a59596988ebaadcb00f5033' -or
    $index.currentRun.artifacts.generatorObservation.sha256 -ne '103bd5b373ea6f6af7a16f505ee8955e0725af7df69d49ea33d7cc4952dfda4f' -or
    $index.currentRun.artifacts.generatorObservation.attestation -ne 'Unsigned; not accepted as production evidence' -or
    $index.currentRun.artifacts.sdkProjectCapture.sha256 -ne '216eae4dfd043df6d0932ff7608bce72d80fdfe3b7bb9dafcbfa6cd4a267e5da' -or
    $index.currentRun.artifacts.cscAnalyzerCrosswalk.sha256 -ne 'c651923224a59b1a634bd65e4c75c0e829bbb36686a9053ffb282ebfdfdf36f1' -or
    $index.currentRun.artifacts.cscAnalyzerCrosswalk.status -ne 'Refused' -or
    $index.currentRun.artifacts.cscAnalyzerCrosswalk.accepted -ne $false -or
    $index.currentRun.artifacts.cscAnalyzerCrosswalk.analyzerCoverage -ne 'Incomplete' -or
    $index.currentRun.artifacts.cscAnalyzerCrosswalk.dependencyClosure -ne 'NotEvaluated' -or
    $index.currentRun.artifacts.cscLaunchObservation.status -ne 'PinnedLaunchObserved' -or
    $index.currentRun.artifacts.cscLaunchObservation.cscProcessObservation -ne 'NotRun' -or
    $index.currentRun.artifacts.cscLaunchObservation.targetPath -ne 'staged-sdk/sdk/11.0.100/Roslyn/bincore/csc.exe' -or
    $index.currentRun.artifacts.cscLaunchObservation.targetSha256 -ne '54933132213103c0ae1ce877cc4f4f162402880d66a9a6ca92ba41045bbf55fe' -or
    $index.currentRun.artifacts.cscLaunchObservation.argumentsMatchDiagnosticTask -ne $true -or
    $index.currentRun.artifacts.cscLaunchObservation.responseHeldReadOnlyUntilChildExit -ne $true -or
    $index.currentRun.artifacts.cscLaunchResponse.byteLength -ne 38419 -or
    $index.currentRun.artifacts.cscLaunchResponse.sha256 -ne '7dfdb708ae1afb616d5e72fae1992268a08987f89d2bfa6df95fa09d20b7830c' -or
    $index.currentRun.artifacts.msbuildImportObservation.sha256 -ne 'b37d62f0905d131a9eecee18de298be65d669ab2672f4998302a46571ccf7a3b' -or
    $index.historicalRun.qualification -ne 'CandidateOnly' -or
    $index.historicalRun.publishedWorkspace.manifestSha256 -ne '34757eb02e1cbe0fd40fee3a6d01d1dcbbc78459a4c87eafadd3d6fd25c4bbc5' -or
    $index.currentRun.stages.canonicalHwir -ne 'NotRun' -or
    $index.currentRun.stages.mlir -ne 'NotRun' -or
    $index.currentRun.stages.rtl -ne 'NotRun' -or
    $index.currentRun.stages.publication -ne 'NotRun' -or
    $index.currentRun.stages.ordinaryStudioLoader -ne 'NotRun' -or
    $index.currentRun.stages.cscProcessConsumption -ne 'NotRun' -or
    $index.currentRun.stages.cscProcessObservation -ne 'NotRun' -or
    $index.currentRun.stages.cscLaunchObservation -ne 'PinnedLaunchObserved' -or
    $index.currentRun.stages.sdkClosureComplete -ne $false -or
    $index.currentRun.stages.sdkClosure -ne 'NotEstablished' -or
    $index.currentRun.artifacts.msbuildImportObservation.importAttemptCoverage -ne 'LoadedImportDeclarationsObservedNoHistoricalAttemptProof' -or
    $index.currentRun.artifacts.msbuildImportObservation.rootSdkDeclaration.expression -ne 'Microsoft.NET.Sdk' -or
    $index.currentRun.artifacts.msbuildImportObservation.rootSdkDeclaration.resolvedEdgeCount -ne 2 -or
    $index.currentRun.artifacts.msbuildImportObservation.rootSdkDeclaration.resolvedEdge -ne $true -or
    $index.currentRun.artifacts.msbuildImportObservation.rootSdkDeclaration.edgeCorrelation -ne 'Matched' -or
    $index.currentRun.artifacts.msbuildImportObservation.rootSdkDeclaration.attemptObservation -ne 'ResolvedSdkRootPropsAndTargetsObserved' -or
    $index.currentRun.artifacts.msbuildImportObservation.rootSdkDeclaration.closure -ne 'NotEstablished' -or
    $index.currentRun.stages.sourceRevision -ne 'NotEstablished' -or
    $index.currentRun.stages.sourceToRtl -ne 'Unmapped' -or
    $index.currentRun.stages.targetQualification -ne 'NotEstablished' -or
    $index.currentRun.stages.nativeGuiGate -ne 'NotRun' -or
    $index.currentRun.studioProject.status -ne 'NotPresent' -or
    $index.currentRun.artifacts.sourceOriginPartial.status -ne 'NotEstablished' -or
    $index.currentRun.activeRefusals.newModeProducer -ne 'CWHLS2010' -or
    $index.currentRun.activeRefusals.missingRequiredGeneratorEvidence -ne 'CWHLS1017' -or
    $index.currentRun.activeRefusals.unqualifiedNativeEmitter -ne 'CWHLS2105' -or
    @($index.currentRun.nextStagePrerequisites).Count -ne 3 -or
    $index.currentRun.nextStagePrerequisites[0].stage -ne 'canonicalHwir' -or
    $index.currentRun.nextStagePrerequisites[1].stage -ne 'mlirAndRtl' -or
    $index.currentRun.nextStagePrerequisites[2].stage -ne 'publicationAndLoader') {
    throw '8080 evidence index schema, run identity, or fail-closed stage statuses changed.'
}

$sampleRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$coreRoot = [IO.Path]::GetFullPath((Join-Path $sampleRoot $index.coreRepositoryRelativePath))
$currentRoot = Resolve-ContainedDirectory $coreRoot $index.currentRun.runDirectoryRelativePath 'Current 8080 run directory'
$currentManifestPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.runManifest 'Current run manifest'
$candidatePath = Assert-FilePin $currentRoot $index.currentRun.artifacts.candidateHandoff 'Current GetLow candidate handoff'
$generatorPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.generatorObservation 'Current generator-output observation'
$capturePath = Assert-FilePin $currentRoot $index.currentRun.artifacts.sdkProjectCapture 'Current SDK project capture'
$observationPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.msbuildImportObservation 'Current MSBuild import observation'
$buildLogPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.buildLog 'Current isolated build log'
$buildReceiptPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.buildReceipt 'Current isolated build receipt'
$projectAssetsPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.projectAssets 'Current restored project assets'
$cscInputsPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscInputs 'Current Csc input manifest'
$crosswalkPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscAnalyzerCrosswalk 'Current Csc analyzer crosswalk'
$cscProbeInputsPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscLaunchProbeInputs 'Current Csc probe input pins'
$cscLaunchPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscLaunchObservation 'Current pinned Csc launch observation'
$cscLaunchLogPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscLaunchObservationLog 'Current Csc launch log'
$cscResponsePath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscLaunchResponse 'Current stable Csc response snapshot'
$hostSuiteLogPath = Assert-FilePin $coreRoot $index.currentRun.artifacts.hostSuiteLog 'Current host-suite log'
$semanticCandidateLogPath = Assert-FilePin $coreRoot $index.currentRun.artifacts.semanticCandidateSmoke 'Current GetHigh/GetValue semantic-candidate log'

$manifest = Get-Content -LiteralPath $currentManifestPath -Raw | ConvertFrom-Json
$candidate = Get-Content -LiteralPath $candidatePath -Raw | ConvertFrom-Json
$sourceBinding = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([string]$candidate.sourceBindingBase64)) | ConvertFrom-Json
$generator = Get-Content -LiteralPath $generatorPath -Raw | ConvertFrom-Json
$importObservation = Get-Content -LiteralPath $observationPath -Raw | ConvertFrom-Json
$buildReceipt = Get-Content -LiteralPath $buildReceiptPath -Raw | ConvertFrom-Json
$cscInputs = Get-Content -LiteralPath $cscInputsPath -Raw | ConvertFrom-Json
$crosswalk = Get-Content -LiteralPath $crosswalkPath -Raw | ConvertFrom-Json
$cscLaunch = Get-Content -LiteralPath $cscLaunchPath -Raw | ConvertFrom-Json
$cscLaunchRows = @(Get-Content -LiteralPath $cscLaunchLogPath | ForEach-Object { $_ | ConvertFrom-Json })
$probeInputs = Get-Content -LiteralPath $cscProbeInputsPath -Raw | ConvertFrom-Json
if ($manifest.runId -ne $index.currentRun.runId -or
    $manifest.schema -ne 'circuitweave.8080-captured-run/v5' -or
    $manifest.candidateHandoff.sha256 -ne $index.currentRun.artifacts.candidateHandoff.sha256 -or
    $manifest.candidateHandoff.status -ne 'CandidateOnly' -or
    $manifest.candidateHandoff.canonicalHwirStatus -ne 'NotRun' -or
    $manifest.candidateHandoff.sourceRevision -ne 'NotEstablished' -or
    $manifest.cscAnalyzerCrosswalk.sha256 -ne $index.currentRun.artifacts.cscAnalyzerCrosswalk.sha256 -or
    $manifest.cscAnalyzerCrosswalk.status -ne 'Refused' -or
    $manifest.cscAnalyzerCrosswalk.accepted -ne $false -or
    $manifest.msbuildImportObservation.sdkClosureComplete -ne $false -or
    $manifest.msbuildImportObservation.scope -ne 'ResolvedEdgesOnly' -or
    $candidate.schema -ne 'circuitweave.hwir-prototype-handoff/v2' -or
    $candidate.status -ne 'CandidateOnly' -or
    $sourceBinding.sourcePath -ne 'emu8080.Core/Utils.cs' -or
    $sourceBinding.declaringType -ne 'emu8080.Core.Utils' -or
    $sourceBinding.methodSignature -ne 'GetLow(System.UInt16):System.Byte' -or
    $generator.status -ne 'ObservedZeroForThisRun' -or
    $generator.fileCount -ne 0 -or $generator.totalBytes -ne 0 -or
    $generator.buildRequestSha256 -ne $manifest.buildRequest.sha256 -or
    $generator.buildLogSha256 -ne $manifest.buildLog.sha256 -or
    $importObservation.status -ne 'Observed' -or
    $importObservation.scope -ne 'ResolvedEdgesOnly' -or
    $importObservation.sdkClosureComplete -ne $false -or
    $importObservation.importAttemptCoverage -ne 'LoadedImportDeclarationsObservedNoHistoricalAttemptProof' -or
    @($importObservation.rootImportAttempts | Where-Object { $_.declarationKind -eq 'ProjectSdkAttribute' -and $_.expression -eq 'Microsoft.NET.Sdk' -and $_.edgeCorrelation -eq 'Matched' -and $_.attemptObservation -eq 'ResolvedSdkRootPropsAndTargetsObserved' }).Count -ne 1 -or
    $manifest.cscLaunchObservation.status -ne 'PinnedLaunchObserved' -or
    $manifest.cscLaunchObservation.sha256 -ne $index.currentRun.artifacts.cscLaunchObservation.sha256 -or
    $manifest.cscLaunchResponse.sha256 -ne $index.currentRun.artifacts.cscLaunchResponse.sha256 -or
    $cscLaunch.status -ne 'PinnedLaunchObserved' -or
    $cscLaunch.cscProcessObservation -ne 'NotRun' -or
    $cscLaunch.childExitCode -ne 0 -or
    $cscLaunch.argumentsMatchDiagnosticTask -ne $true -or
    $cscLaunch.response.sha256 -ne $index.currentRun.artifacts.cscLaunchResponse.sha256 -or
    $cscLaunchRows.Count -ne 3 -or
    $cscLaunchRows[0].record -ne 'launch' -or
    $cscLaunchRows[1].record -ne 'response-snapshot' -or
    $cscLaunchRows[2].record -ne 'result' -or
    $cscLaunchRows[0].targetHashPinMatched -ne $true -or
    $cscLaunchRows[0].targetExecutableSha256 -ne $index.currentRun.artifacts.cscLaunchObservation.targetSha256 -or
    $cscLaunchRows[1].sourceHeldReadOnlyUntilChildExit -ne $true -or
    $cscLaunchRows[1].responseBytes -ne $index.currentRun.artifacts.cscLaunchResponse.byteLength -or
    $cscLaunchRows[1].responseSha256 -ne $index.currentRun.artifacts.cscLaunchResponse.sha256 -or
    $cscLaunchRows[2].childExitCode -ne 0 -or
    $cscLaunchRows[2].responseBytes -ne $index.currentRun.artifacts.cscLaunchResponse.byteLength -or
    $cscLaunchRows[2].responseSha256 -ne $index.currentRun.artifacts.cscLaunchResponse.sha256 -or
    $buildReceipt.ExitCode -ne 0 -or
    $buildReceipt.Status -ne 'CandidateOnly' -or
    $buildReceipt.cscProcessObservation -ne 'NotRun' -or
    $buildReceipt.generatedOutputFiles -ne 0 -or
    $buildReceipt.generatedOutputBytes -ne 0 -or
    $cscInputs.targetFramework -ne 'net11.0' -or
    $cscInputs.configuration -ne 'Release' -or
    $cscInputs.analyzers.Count -ne 10 -or
    $crosswalk.schema -ne 'circuitweave.8080-csc-analyzer-crosswalk-observation/v1' -or
    $crosswalk.runId -ne $index.currentRun.runId -or
    $crosswalk.projectSha256 -ne $manifest.project.sha256 -or
    $crosswalk.sdkProjectCaptureSha256 -ne $index.currentRun.artifacts.sdkProjectCapture.sha256 -or
    $crosswalk.cscInputsManifestSha256 -ne $index.currentRun.artifacts.cscInputs.sha256 -or
    $crosswalk.accepted -ne $false -or
    $crosswalk.generatorInputs.Status -ne 'Refused' -or
    $crosswalk.generatorInputs.AnalyzerCoverage -ne 'Incomplete' -or
    $crosswalk.generatorInputs.DependencyClosure -ne 'NotEvaluated' -or
    $crosswalk.generatorInputs.Analyzers.Count -ne 10 -or
    @($crosswalk.generatorInputs.Analyzers | Where-Object { $_.Classification -eq 'DiagnosticAnalyzer' }).Count -ne 2 -or
    @($crosswalk.generatorInputs.Analyzers | Where-Object { $_.Classification -eq 'SourceGenerator' }).Count -ne 7 -or
    @($crosswalk.generatorInputs.Analyzers | Where-Object { $_.Classification -eq 'GeneratorSupportDependency' }).Count -ne 1 -or
    @($crosswalk.generatorInputs.Analyzers | Where-Object { $_.Classification -in @('SourceGenerator', 'GeneratorSupportDependency') -and $_.ProjectInputMatched -ne $true }).Count -ne 8 -or
    $cscInputs.sourceInputs.Count -ne 9 -or
    $cscInputs.metadataReferences.Count -ne 176 -or
    $cscInputs.analyzers.Count -ne 10 -or
    $cscInputs.additionalFiles -ne 0 -or
    $probeInputs.files.Count -ne 4 -or
    (Test-Path -LiteralPath (Join-Path $currentRoot 'studio.project.json') -PathType Leaf)) {
    throw 'Current run manifest and GetLow candidate handoff do not agree with the pinned index.'
}

$semanticSmoke = $index.currentRun.artifacts.semanticCandidateSmoke
$semanticSmokeText = Get-Content -LiteralPath $semanticCandidateLogPath -Raw
if ($semanticSmoke.exitCode -ne 0 -or
    $semanticSmoke.qualification -ne 'CandidateOnly' -or
    $semanticSmoke.cscInputManifestSha256 -ne $index.currentRun.artifacts.cscInputs.sha256 -or
    $semanticSmoke.canonicalHwir -ne 'NotRun' -or
    $semanticSmoke.originalCscConsumption -ne 'NotEstablished' -or
    @($semanticSmoke.candidates).Count -ne 2 -or
    $semanticSmoke.candidates[0].symbol -ne 'emu8080.Core.Utils.GetHigh(System.UInt16):System.Byte' -or
    $semanticSmoke.candidates[0].semanticVectors -ne 65536 -or
    $semanticSmoke.candidates[1].symbol -ne 'emu8080.Core.Utils.GetValue(System.Byte,System.Byte):System.UInt16' -or
    $semanticSmoke.candidates[1].semanticVectors -ne 65536 -or
    -not $semanticSmokeText.Contains('8080 GetHigh(ushort) exact-source semantic candidate: full captured Csc source/reference set passed 65,536 independent C# input comparisons; mutations checked.') -or
    -not $semanticSmokeText.Contains('8080 GetValue(byte,byte) exact-source semantic candidate: full captured Csc source/reference set passed 65,536 independent C# input pairs; shift/OR/cast-width mutations detected, missing cast rejected with CS0266.')) {
    throw 'Current GetHigh/GetValue semantic candidate log or Csc-input binding differs from the pinned index.'
}

$historicalRoot = Resolve-ContainedDirectory $coreRoot $index.historicalRun.runDirectoryRelativePath 'Historical run directory'
$historicalManifestPin = [pscustomobject]@{
    path = $index.historicalRun.publishedWorkspace.manifestPath
    byteLength = $index.historicalRun.publishedWorkspace.manifestByteLength
    sha256 = $index.historicalRun.publishedWorkspace.manifestSha256
}
$historicalManifestPath = Assert-FilePin $historicalRoot $historicalManifestPin 'Historical Studio publication manifest'
$historicalManifest = Get-Content -LiteralPath $historicalManifestPath -Raw | ConvertFrom-Json
if ($historicalManifest.schemaVersion -ne 'cwstudio.project/v1' -or
    $historicalManifest.projectId -ne 'csharp-hls-8080-low-byte-extraction-u16') {
    throw 'Historical Studio manifest identity changed.'
}
$hwirEntry = @($historicalManifest.artifacts | Where-Object id -eq $index.historicalRun.publishedWorkspace.hardwareIr.manifestArtifactId)
$rtlEntry = @($historicalManifest.artifacts | Where-Object id -eq $index.historicalRun.publishedWorkspace.systemVerilog.manifestArtifactId)
$mlirEntries = @($historicalManifest.artifacts | Where-Object {
    $_.id -match 'mlir' -or $_.kind -match 'mlir'
})
if ($hwirEntry.Count -ne 1 -or $rtlEntry.Count -ne 1 -or
    $mlirEntries.Count -ne 0 -or
    $hwirEntry[0].relativePath -ne ($index.historicalRun.publishedWorkspace.hardwareIr.path -replace '^published-workspace/', '') -or
    $rtlEntry[0].relativePath -ne ($index.historicalRun.publishedWorkspace.systemVerilog.path -replace '^published-workspace/', '')) {
    throw 'Historical publication artifact inventory differs from the evidence index.'
}
Assert-FilePin $historicalRoot $index.historicalRun.publishedWorkspace.hardwareIr 'Historical HWIR preview' | Out-Null
Assert-FilePin $historicalRoot $index.historicalRun.publishedWorkspace.systemVerilog 'Historical SystemVerilog' | Out-Null
if ($index.historicalRun.publishedWorkspace.mlir -ne 'NotPresentInPublishedManifest') {
    throw 'Historical publication MLIR inventory status changed; review its exact manifest before use.'
}

Write-Host ''
Write-Host '8080 current-run result: fresh offline restore/Release build and Roslyn candidate; CandidateOnly.'
Write-Host 'Pinned Csc launch and stable response bytes were observed; this does not prove Csc consumed the response or read source inputs.'
Write-Host 'Current run is GetLow(System.UInt16):System.Byte, but canonical HWIR, MLIR, RTL, Studio publication, and ordinary loader remain NotRun.'
Write-Host 'cscProcessObservation=NotRun; cscProcessConsumption=NotRun; sdkClosureComplete=false; sdkClosure=NotEstablished; sourceRevision=NotEstablished; Source-to-RTL=Unmapped.'
Write-Host ("Current refusals: {0}; {1}; {2}." -f $index.currentRun.activeRefusals.newModeProducer,
    $index.currentRun.activeRefusals.missingRequiredGeneratorEvidence,
    $index.currentRun.activeRefusals.unqualifiedNativeEmitter)
Write-Host 'Historical output inventory verified separately: HWIR + SystemVerilog are from 2026-12-02; MLIR is absent and these bytes do not belong to the current run.'
Write-Host ("Current run manifest: {0}" -f $currentManifestPath)
Write-Host ("Current candidate handoff: {0}" -f $candidatePath)
Write-Host ("Current SDK capture: {0}" -f $capturePath)
Write-Host ("Current generator-output observation: {0} (ObservedZeroForThisRun, unsigned)" -f $generatorPath)
Write-Host ("Current import observation: {0}" -f $observationPath)
Write-Host ("Current Csc launch observation: {0}" -f $cscLaunchPath)
Write-Host ("Current stable response snapshot: {0}" -f $cscResponsePath)
Write-Host ("Current build log: {0}" -f $buildLogPath)
Write-Host ("Current project assets: {0}" -f $projectAssetsPath)
Write-Host ("Current Csc input manifest: {0}" -f $cscInputsPath)
Write-Host ("Current GetHigh/GetValue semantic-candidate smoke: {0} (65,536 vectors each, CandidateOnly; no canonical HWIR or original Csc consumption established)" -f $semanticCandidateLogPath)
Write-Host ("Current host-suite log: {0}" -f $hostSuiteLogPath)
Write-Host ("Current Csc analyzer crosswalk: {0}; Refused/Incomplete, accepted=false, dependency closure NotEvaluated." -f $crosswalkPath)
Write-Host 'Source-origin sidecar: NotEstablished for this run; do not reuse an older run sidecar.'

Write-Host ''
Write-Host 'Fresh same-run continuation gates:'
foreach ($gate in $index.currentRun.nextStagePrerequisites) {
    Write-Host ("  {0}: {1}" -f $gate.stage, $gate.status)
    foreach ($requirement in $gate.requires) { Write-Host ("    Requires: {0}" -f $requirement) }
    Write-Host ("    Retry when: {0}" -f $gate.retryWhen)
}

# This inventory is informational only. Finding a binary does not qualify its
# identity, isolation, invocation contract, or the Core production emitter.
$nativeTools = @('firtool', 'circt-opt', 'circt-translate', 'yosys', 'iverilog', 'verilator', 'slang', 'surelog')
$nativeAvailability = foreach ($toolName in $nativeTools) {
    $tool = Get-Command $toolName -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    [pscustomobject]@{ name = $toolName; available = ($null -ne $tool); path = if ($tool) { $tool.Source } else { $null } }
}
$availableNativeTools = @($nativeAvailability | Where-Object available)
if ($availableNativeTools.Count -eq 0) {
    Write-Host 'Windows PowerShell PATH discovery: no CIRCT/RTL executables found; WSL/profile tools were not inspected or launched.'
    Write-Host 'No native stage was launched.'
} else {
    Write-Host ('Windows PowerShell PATH discovery (unqualified): ' + (($availableNativeTools | ForEach-Object { "{0}={1}" -f $_.name, $_.path }) -join '; '))
    Write-Host 'WSL/profile tools were not inspected or launched.'
    Write-Host 'Executable discovery does not satisfy CWHLS2105; no native stage was launched.'
}

if ($OpenHistoricalPublication) {
    $launcher = Join-Path (Split-Path -Parent (Split-Path -Parent $sampleRoot)) 'Run-CircuitWeave-Studio.cmd'
    $profilePath = [IO.Path]::GetFullPath($ToolProfile)
    if (-not (Test-Path -LiteralPath $launcher -PathType Leaf)) { throw "Studio launcher not found: $launcher" }
    if (-not (Test-Path -LiteralPath $profilePath -PathType Leaf)) { throw "Tool profile not found: $profilePath" }
    Write-Warning 'Opening the separately verified 2026-12-02 historical publication. This does not open or qualify the current 2026-12-07 run.'
    & $launcher --project $historicalManifestPath --external-tools-profile $profilePath
    exit $LASTEXITCODE
}

Write-Host 'No GUI, compiler, MLIR, RTL, or native tool was launched. Pass -OpenHistoricalPublication only to open the historical publication explicitly.'
exit 0


