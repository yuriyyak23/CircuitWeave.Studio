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
    $index.currentRun.runId -ne '20261207T235833626Z-a5ef955651824a65a1272615f7dfa3eb' -or
    $index.currentRun.qualification -ne 'CandidateOnly' -or
    $index.currentRun.artifacts.runManifest.sha256 -ne '1a8ef74e88df86f72a1041e030461565817c7e049e4e2bd9826c646c43d88900' -or
    $index.currentRun.artifacts.candidateHandoff.sha256 -ne '5b31455abe3dda477c349851c33dc9fec56f6d682a59596988ebaadcb00f5033' -or
    $index.currentRun.artifacts.generatorObservation.sha256 -ne '060d5f435a6821e5ecf37ecdf69c63b36daf290b3ef38769ea8baf47384cf7a5' -or
    $index.currentRun.artifacts.generatorObservation.attestation -ne 'Unsigned; not accepted as production evidence' -or
    $index.currentRun.artifacts.sdkProjectCapture.sha256 -ne 'b04ceddbc8e4cc651301a4c873b5f06f9f383e9ab53708c56ae5900630021264' -or
    $index.currentRun.artifacts.cscAnalyzerCrosswalk.sha256 -ne '1739c1fd742553a936817fb001ed375bb87c89becc48b5110710d9a9a6d482df' -or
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
    $index.currentRun.artifacts.cscLaunchResponse.sha256 -ne 'fc004ed4b21ef619045710fcb1e9d389e1f3ed5049a9ad5070ab30ae3752a0ec' -or
    $index.currentRun.artifacts.msbuildImportObservation.sha256 -ne '05d911fa6f7e9ce5456c26b7122a0626fdbd7fcc213c215f0076c2af1c6ea3da' -or
    $index.currentRun.artifacts.roslynRequest.sha256 -ne '6db19cd061def462749567a598cdfbc02ba36b20f5951df9512f10deaabbbade' -or
    $index.currentRun.artifacts.roslynResult.sha256 -ne '7eb531df1b9a4d12a5a5b1204054ad53a2c61e9746411b070799403a277268b3' -or
    $index.currentRun.artifacts.strictRefusalReceipt.status -ne 'Refused' -or
    $index.currentRun.artifacts.strictRefusalReceipt.captureSha256 -ne $index.currentRun.artifacts.sdkProjectCapture.sha256 -or
    $index.currentRun.artifacts.independentOracle.status -ne 'CandidateOnly' -or
    $index.currentRun.artifacts.independentOracle.runId -ne $index.currentRun.runId -or
    $index.currentRun.artifacts.sourceOriginPartial.status -ne 'ResearchOnly' -or
    $index.currentRun.hostCommand.status -ne 'EvidenceUnavailable' -or
    $index.currentRun.artifacts.hostSuiteLog.status -ne 'EvidenceUnavailable' -or
    $index.currentRun.artifacts.hostSuiteLog.exitCode -ne $null -or
    $index.currentRun.hostCommand.log -ne 'artifacts/csharp-hls/unified-refactoring-20261208/unified-20261208-host-retained-run.log' -or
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
    $index.currentRun.stages.strictRoute -notmatch 'CWHLS1017.*CWHLS1001' -or
    $index.currentRun.stages.independentSemanticOracle -notmatch 'CandidateOnly' -or
    $index.currentRun.activeRefusals.newModeProducer -ne 'CWHLS2010' -or
    $index.currentRun.activeRefusals.missingRequiredGeneratorEvidence -ne 'CWHLS1017' -or
    $index.currentRun.activeRefusals.unqualifiedNativeEmitter -ne 'CWHLS2105' -or
    @($index.currentRun.nextStagePrerequisites).Count -ne 3 -or
    $index.currentRun.nextStagePrerequisites[0].stage -ne 'canonicalHwir' -or
    $index.currentRun.nextStagePrerequisites[1].stage -ne 'mlirAndRtl' -or
    $index.currentRun.nextStagePrerequisites[2].stage -ne 'publicationAndLoader') {
    throw '8080 evidence index schema, run identity, or fail-closed stage statuses changed.'
}

if ($index.PSObject.Properties.Name -contains 'supersededFreshestRuns') {
    $supersededRuns = @($index.supersededFreshestRuns)
    $prior224 = @($supersededRuns | Where-Object { $_.runId -eq '20261208T224447719Z-913066e4390c4d0ba4128b16705b67a3' })
    $prior135 = @($supersededRuns | Where-Object { $_.runId -eq '20261208T135056703Z-3108c7684ad5480b90d37dff18d60730' })
    if ($supersededRuns.Count -lt 2 -or
        $prior224.Count -ne 1 -or $prior224[0].runManifest.sha256 -ne '7430d47c92db390ac3f8575bb9963c92595a8f07537098b00b2bea5e2fb13071' -or
        $prior224[0].strictRouteRefusalRecheck.runId -ne $prior224[0].runId -or
        $prior224[0].generatedOutputCaptureReceipt.status -ne 'EvidenceUnavailable' -or
        $prior135.Count -ne 1 -or $prior135[0].runManifest.sha256 -ne '4d74ac7a5fb30224ed8e72a811ffc9e740d94930bf8602e5c325d790986ded01') {
        throw 'Prior freshest 2026-12-08 diagnostic evidence was not retained with its exact original run pins.'
    }
    Write-Host 'Prior freshest 2026-12-08 runs remain separately pinned; the older v3 run retains its exact strict refusal and unavailable-output record.'
}

if ($index.PSObject.Properties.Name -contains 'latestExecution') {
    $latestExecution = $index.latestExecution
    if ($latestExecution.runId -ne '20261210T071223773Z-c2adf2abb75046dca826972e137688d4' -or
        $latestExecution.qualification -ne 'CandidateOnly' -or
        $latestExecution.sdkVersion -ne '11.0.101' -or
        $latestExecution.sourceRevision -ne 'NotEstablished' -or
        $latestExecution.sdkClosureComplete -ne $false -or
        $latestExecution.statuses.canonicalHwir -ne 'NotRun' -or
        $latestExecution.statuses.rtl -ne 'CandidateOnly' -or
        $latestExecution.statuses.publication -ne 'NotRun' -or
        $latestExecution.statuses.ordinaryStudioLoader -ne 'NotRun' -or
        $latestExecution.statuses.sourceToRtl -ne 'Unmapped' -or
        $latestExecution.artifactLineage.candidateRtlEvidenceAppliesToThisRun -ne $true -or
        $latestExecution.artifactLineage.candidateRtlEvidenceRunId -ne $latestExecution.runId) {
        throw 'Latest 8080 U2 execution identity or fail-closed lineage/status changed.'
    }
    $latestCoreRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot $index.coreRepositoryRelativePath))
    $latestRoot = Resolve-ContainedDirectory $latestCoreRoot $latestExecution.runDirectoryRelativePath 'Latest execution run directory'
    $latestManifestPath = Assert-FilePin $latestRoot $latestExecution.runManifest 'Latest execution run manifest'
    $latestManifest = Get-Content -LiteralPath $latestManifestPath -Raw | ConvertFrom-Json
    if ($latestManifest.runId -ne $latestExecution.runId -or
        $latestManifest.sourcePinDisposition -ne $latestExecution.sourcePinDisposition -or
        $latestManifest.candidateHandoff.status -ne 'CandidateOnly' -or
        $latestManifest.candidateHandoff.canonicalHwirStatus -ne 'NotRun' -or
        $latestManifest.candidateHandoff.sourceRevision -ne 'NotEstablished') {
        throw 'Latest execution manifest does not match the index or fail-closed handoff.'
    }
    $latestHandoffPath = Assert-FilePin $latestRoot $latestExecution.candidateHandoff 'Latest execution candidate handoff'
    $latestHandoff = Get-Content -LiteralPath $latestHandoffPath -Raw | ConvertFrom-Json
    $latestRoslynPath = Assert-FilePin $latestRoot $latestExecution.roslynResult 'Latest execution Roslyn result'
    $latestRoslyn = Get-Content -LiteralPath $latestRoslynPath -Raw | ConvertFrom-Json
    $latestTargetPath = Assert-FilePin $latestRoot $latestExecution.cscTargetInputCapture 'Latest execution target-input capture'
    $latestTarget = Get-Content -LiteralPath $latestTargetPath -Raw | ConvertFrom-Json
    $latestOutputPath = Assert-FilePin $latestRoot $latestExecution.generatedOutputCaptureReceipt 'Latest execution generated-output receipt'
    $latestOutput = Get-Content -LiteralPath $latestOutputPath -Raw | ConvertFrom-Json
    foreach ($pinName in @('restoreReceipt', 'buildReceipt', 'sdkProjectCapture', 'cscInputs', 'roslynRequest', 'cscAnalyzerCrosswalk', 'buildLog', 'compiledAssembly')) {
        $null = Assert-FilePin $latestRoot $latestExecution.$pinName ("Latest execution {0}" -f $pinName)
    }
    $latestCrosswalkPath = Resolve-ContainedFile $latestRoot $latestExecution.cscAnalyzerCrosswalk.path 'Latest execution analyzer crosswalk'
    $latestCrosswalk = Get-Content -LiteralPath $latestCrosswalkPath -Raw | ConvertFrom-Json
    if ($latestExecution.method -ne 'emu8080.Core.Utils.GetLow(System.UInt16):System.Byte' -or
        $latestRoslyn.outcome -ne 'Passed' -or
        $latestRoslyn.prototypeBinding.MethodSignature -ne 'GetLow(System.UInt16):System.Byte' -or
        $latestRoslyn.prototypeBinding.DeclaringType -ne 'emu8080.Core.Utils' -or
        $latestHandoff.status -ne 'CandidateOnly' -or
        $latestTarget.sdkVersion -ne '11.0.101' -or
        $latestTarget.analyzerRootCrosswalk.matchedRootCount -ne 10 -or
        $latestTarget.analyzerRootCrosswalk.dependencyClosure -ne 'NotEstablished' -or
        $latestTarget.analyzerRootCrosswalk.sdkClosureComplete -ne $false -or
        $latestCrosswalk.status -ne 'Refused' -or
        $latestCrosswalk.accepted -ne $false -or
        $latestCrosswalk.generatorInputs.AnalyzerCoverage -ne 'Incomplete' -or
        $latestCrosswalk.generatorInputs.DependencyClosure -ne 'NotEvaluated' -or
        $latestOutput.qualification -ne 'DiagnosticOnly' -or
        $latestOutput.admission -ne 'NotAdmitted' -or
        @($latestOutput.files).Count -ne 0) {
        throw 'Latest execution artifact contents or diagnostic-only boundaries changed.'
    }
    $s0Evidence = $latestExecution.s0ReplayAndCandidateMaterialization
    if ($null -eq $s0Evidence -or
        $s0Evidence.runId -ne $latestExecution.runId -or
        $s0Evidence.status -ne 'CandidateOnly' -or
        $s0Evidence.canonicalHwirStatus -ne 'NotRun' -or
        $s0Evidence.rtl -ne 'NotRun' -or
        $s0Evidence.publication -ne 'NotRun' -or
        $s0Evidence.ordinaryStudioLoader -ne 'NotRun' -or
        $s0Evidence.sourceToRtl -ne 'Unmapped' -or
        $s0Evidence.strictAdmission -ne 'Refused' -or
        $s0Evidence.strictDiagnostic -ne 'HWI0301' -or
        $s0Evidence.rawPayloadSha256 -ne $s0Evidence.candidateHwir.sha256 -or
        $s0Evidence.canonicalHwirSha256 -eq $s0Evidence.rawPayloadSha256 -or
        $s0Evidence.candidateDesignDigest -eq $s0Evidence.canonicalHwirSha256 -or
        $s0Evidence.candidateDesignDigest -eq $s0Evidence.rawPayloadSha256) {
        throw 'Latest-run S0 replay/materialization status or digest-domain separation changed.'
    }
    $s0ReplayPath = Assert-FilePin $latestCoreRoot $s0Evidence.replayLog 'Latest-run exact S0 replay log'
    $candidateHwirPath = Assert-FilePin $latestCoreRoot $s0Evidence.candidateHwir 'Latest-run CandidateOnly HWIR bytes'
    $candidateSidecarPath = Assert-FilePin $latestCoreRoot $s0Evidence.candidateSidecar 'Latest-run CandidateOnly HWIR sidecar'
    $candidateHwir = Get-Content -LiteralPath $candidateHwirPath -Raw | ConvertFrom-Json
    $candidateSidecar = Get-Content -LiteralPath $candidateSidecarPath -Raw | ConvertFrom-Json
    $s0ReplayText = Get-Content -LiteralPath $s0ReplayPath -Raw
    if ($candidateHwir.domain -ne 'CircuitWeave/HWIR/canonical/v1' -or
        $candidateHwir.schemaVersion -ne 'hwir/v0.1' -or
        $candidateHwir.topModule -ne 'get_low_u16' -or
        $candidateSidecar.schema -ne 'circuitweave.prototype-candidate-hwir-materialization/v1' -or
        $candidateSidecar.status -ne 'CandidateOnly' -or
        $candidateSidecar.candidateHwirV01Encoding -ne 'PrototypeValidated/CandidateOnly' -or
        $candidateSidecar.canonicalHwirStatus -ne 'NotRun' -or
        $candidateSidecar.strictAdmission -ne 'Refused' -or
        $candidateSidecar.strictDiagnostic -ne 'HWI0301' -or
        $candidateSidecar.runId -ne $s0Evidence.runId -or
        $candidateSidecar.runManifestSha256 -ne $latestExecution.runManifest.sha256 -or
        $candidateSidecar.candidateHandoffSha256 -ne $latestExecution.candidateHandoff.sha256 -or
        $candidateSidecar.cscCaptureSha256 -ne $latestExecution.cscInputs.sha256 -or
        $candidateSidecar.rawPayloadSha256 -ne $s0Evidence.rawPayloadSha256 -or
        $candidateSidecar.canonicalHwirSha256 -ne $s0Evidence.canonicalHwirSha256 -or
        $candidateSidecar.candidateDesignDigest -ne $s0Evidence.candidateDesignDigest -or
        $candidateSidecar.methodSignature -ne $s0Evidence.methodSignature -or
        $candidateSidecar.sourceFileSha256 -ne $s0Evidence.sourceFileSha256 -or
        $s0ReplayText -notmatch [regex]::Escape('8080 fresh S0 PASS run=' + $s0Evidence.runId) -or
        $s0ReplayText -notmatch [regex]::Escape('canonicalHwirSha256=' + $s0Evidence.canonicalHwirSha256) -or
        $s0ReplayText -notmatch [regex]::Escape('candidateDesignDigest=' + $s0Evidence.candidateDesignDigest) -or
        $s0ReplayText -notmatch [regex]::Escape('rawPayloadSha256=' + $s0Evidence.rawPayloadSha256) -or
        $s0ReplayText -notmatch 'strictValidation=Refused\(HWI0301\)' -or
        $s0ReplayText -notmatch 'candidateHwirV01Encoding=PrototypeValidated/CandidateOnly' -or
        $s0ReplayText -notmatch 'runCanonicalHwirStatus=NotRun') {
        throw 'Latest-run S0 replay, CandidateOnly HWIR bytes, sidecar or HWI0301 refusal do not match exact pins.'
    }
    Write-Host 'Latest-run S0 replay and CandidateOnly materialization are byte-pinned; strict HWI0301 refusal is retained and canonical HWIR admission remains NotRun.'
    $r5Rtl = $latestExecution.candidateRtlEvidence
    $latestRtlPointer = $index.latestCandidateOnlyRtlExecution
    if ($latestExecution.rtl -ne 'CandidateOnly' -or
        $latestExecution.canonicalHwir -ne 'NotRun' -or
        $latestExecution.publication -ne 'NotRun' -or
        $latestExecution.ordinaryStudioLoader -ne 'NotRun' -or
        $latestRtlPointer.runId -ne $latestExecution.runId -or
        $latestRtlPointer.candidateRtlEvidence.joinReceipt.sha256 -ne $r5Rtl.joinReceipt.sha256 -or
        $r5Rtl.status -ne 'VerifiedCandidateOnly' -or
        $r5Rtl.qualification -ne 'CandidateOnly' -or
        $r5Rtl.runId -ne $latestExecution.runId -or
        $r5Rtl.requestedMode -ne 'Prototype' -or
        $r5Rtl.effectiveMode -ne 'Prototype' -or
        $r5Rtl.profileStatus -ne 'Proposed' -or
        $r5Rtl.admission -ne 'NotEstablished' -or
        $r5Rtl.verificationResult -ne 'PASS-GETLOW-65536' -or
        $r5Rtl.independentVectors -ne 65536 -or
        $r5Rtl.canonicalHwir -ne 'NotRun' -or
        $r5Rtl.sourceToRtl -ne 'Unmapped' -or
        $r5Rtl.publication -ne 'NotRun' -or
        $r5Rtl.ordinaryStudioLoader -ne 'NotRun' -or
        $r5Rtl.nativeGuiGate -ne 'NotRun' -or
        $r5Rtl.emittedRtl.sha256 -ne $r5Rtl.verifiedRtl.sha256 -or
        $r5Rtl.emittedRtl.byteLength -ne $r5Rtl.verifiedRtl.byteLength) {
        throw 'Fresh r5 candidate RTL entry has an identity, mode, digest or fail-closed status mismatch.'
    }
    foreach ($pinName in @('joinReceipt', 'mlir', 'emitterProfile', 'emitterReceipt', 'emittedRtl', 'verifierProfile', 'verificationReceipt', 'verifiedRtl', 'testbench')) {
        $latestPin = $latestRtlPointer.candidateRtlEvidence.$pinName
        $executionPin = $r5Rtl.$pinName
        if ($latestPin.path -ne $executionPin.path -or
            $latestPin.byteLength -ne $executionPin.byteLength -or
            $latestPin.sha256 -ne $executionPin.sha256) {
            throw "Separate latest CandidateOnly RTL pin diverges from latestExecution: $pinName"
        }
    }
    $r5JoinPath = Assert-FilePin $latestCoreRoot $r5Rtl.joinReceipt 'Fresh r5 pipeline-join-r2 receipt'
    $r5MlirPath = Assert-FilePin $latestCoreRoot $r5Rtl.mlir 'Fresh r5 ToolBridge MLIR input'
    $r5EmitterProfilePath = Assert-FilePin $latestCoreRoot $r5Rtl.emitterProfile 'Fresh r5 Proposed emitter profile'
    $r5EmitterReceiptPath = Assert-FilePin $latestCoreRoot $r5Rtl.emitterReceipt 'Fresh r5 ToolBridge receipt'
    $r5EmittedRtlPath = Assert-FilePin $latestCoreRoot $r5Rtl.emittedRtl 'Fresh r5 emitted candidate RTL'
    $r5VerifierProfilePath = Assert-FilePin $latestCoreRoot $r5Rtl.verifierProfile 'Fresh r5 Proposed verifier profile'
    $r5VerifierReceiptPath = Assert-FilePin $latestCoreRoot $r5Rtl.verificationReceipt 'Fresh r5 independent verifier receipt'
    $r5VerifiedRtlPath = Assert-FilePin $latestCoreRoot $r5Rtl.verifiedRtl 'Fresh r5 verifier RTL input copy'
    $r5TestbenchPath = Assert-FilePin $latestCoreRoot $r5Rtl.testbench 'Fresh r5 independent testbench'
    $r5Join = Get-Content -LiteralPath $r5JoinPath -Raw | ConvertFrom-Json
    $r5MlirHash = (Get-FileHash -LiteralPath $r5MlirPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $r5EmitterProfile = Get-Content -LiteralPath $r5EmitterProfilePath -Raw | ConvertFrom-Json
    $r5EmitterReceipt = Get-Content -LiteralPath $r5EmitterReceiptPath -Raw | ConvertFrom-Json
    $r5VerifierProfile = Get-Content -LiteralPath $r5VerifierProfilePath -Raw | ConvertFrom-Json
    $r5VerifierReceipt = Get-Content -LiteralPath $r5VerifierReceiptPath -Raw | ConvertFrom-Json
    $r5EmittedBytes = [IO.File]::ReadAllBytes($r5EmittedRtlPath)
    $r5VerifiedBytes = [IO.File]::ReadAllBytes($r5VerifiedRtlPath)
    $r5TestbenchHash = (Get-FileHash -LiteralPath $r5TestbenchPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($r5Join.schema -ne 'circuitweave.8080-prototype-hwir-mlir-toolbridge-rtl-verification-join/v1' -or
        $r5Join.assessment -ne 'CandidateOnly' -or
        $r5Join.runId -ne $latestExecution.runId -or
        $r5Join.requestSha256 -ne $latestExecution.roslynRequest.sha256 -or
        $r5Join.mode.requested -ne 'Prototype' -or $r5Join.mode.effective -ne 'Prototype' -or
        $r5Join.mode.qualification -ne 'CandidateOnly' -or
        $r5Join.mode.emitterProfileStatus -ne 'Proposed' -or
        $r5Join.mode.admission -ne 'NotEstablished' -or
        $r5Join.upstream.runManifest.sha256 -ne $latestExecution.runManifest.sha256 -or
        $r5Join.upstream.cscCapture.sha256 -ne $latestExecution.cscInputs.sha256 -or
        $r5Join.upstream.roslynRequest.sha256 -ne $latestExecution.roslynRequest.sha256 -or
        $r5Join.upstream.roslynResult.sha256 -ne $latestExecution.roslynResult.sha256 -or
        $r5Join.upstream.candidateHandoff.sha256 -ne $latestExecution.candidateHandoff.sha256 -or
        $r5Join.candidate.canonicalHwirStatus -ne 'NotRun' -or
        $r5Join.candidate.strictValidation.result -ne 'Refused' -or
        $r5Join.candidate.strictValidation.diagnostic -ne 'HWI0301' -or
        $r5Join.mlir.sha256 -ne $r5Rtl.mlir.sha256 -or $r5MlirHash -ne $r5Rtl.mlir.sha256 -or
        $r5Join.emitter.receipt.sha256 -ne $r5Rtl.emitterReceipt.sha256 -or
        $r5Join.emitter.output.sha256 -ne $r5Rtl.emittedRtl.sha256 -or
        $r5Join.verifier.receipt.sha256 -ne $r5Rtl.verificationReceipt.sha256 -or
        $r5Join.verifier.rtlCopy.sha256 -ne $r5Rtl.verifiedRtl.sha256 -or
        $r5Join.verifier.profile.sha256 -ne $r5Rtl.verifierProfile.sha256 -or
        $r5Join.verifier.testbench.sha256 -ne $r5Rtl.testbench.sha256 -or
        $r5Join.verifier.result -ne 'PASS-GETLOW-65536' -or $r5Join.verifier.vectors -ne 65536 -or
        $r5Join.downstream.atomicPublication -ne 'NotRun' -or
        $r5Join.downstream.ordinaryStudioLoader -ne 'NotRun' -or
        $r5Join.downstream.nativeGuiGate -ne 'NotRun' -or
        $r5EmitterProfile.schema -ne 'circuitweave.linux-rtl-candidate-emitter-profile/v2' -or
        $r5EmitterProfile.status -ne 'Proposed' -or
        $r5EmitterProfile.requestedMode -ne 'Prototype' -or $r5EmitterProfile.effectiveMode -ne 'Prototype' -or
        $r5EmitterReceipt.schema -ne 'circuitweave.linux-rtl-candidate-receipt/v2' -or
        $r5EmitterReceipt.qualification -ne 'CandidateOnly' -or
        $r5EmitterReceipt.requestedMode -ne 'Prototype' -or $r5EmitterReceipt.effectiveMode -ne 'Prototype' -or
        $r5EmitterReceipt.profileStatus -ne 'Proposed' -or
        $r5EmitterReceipt.runId -ne $r5Rtl.runId -or
        $r5EmitterReceipt.requestSha256 -ne $r5Rtl.requestSha256 -or
        $r5EmitterReceipt.sourceSha256 -ne $r5Rtl.sourceSha256 -or
        $r5EmitterReceipt.selectedSymbolSha256 -ne $r5Rtl.selectedSymbolSha256 -or
        $r5EmitterReceipt.outputSha256 -ne $r5Rtl.emittedRtl.sha256 -or
        $r5EmitterReceipt.outputBytes -ne $r5Rtl.emittedRtl.byteLength -or
        $r5EmitterReceipt.mlirSha256 -ne $r5Rtl.mlir.sha256 -or
        $r5EmitterReceipt.invocationSha256 -ne $r5Rtl.emitterInvocationSha256 -or
        $r5EmitterReceipt.cgroupCleanup -ne 'PopulatedZeroAndRemoved' -or
        $r5EmitterReceipt.isolation -ne 'cgroup-v2+bubblewrap' -or
        $r5EmitterReceipt.exitCode -ne 0 -or
        $r5VerifierProfile.schema -ne 'circuitweave.linux-rtl-candidate-verifier-profile/v1' -or
        $r5VerifierProfile.status -ne 'Proposed' -or
        $r5VerifierProfile.requestedMode -ne 'Prototype' -or $r5VerifierProfile.effectiveMode -ne 'Prototype' -or
        $r5VerifierReceipt.schema -ne 'circuitweave.linux-rtl-candidate-verification-receipt/v1' -or
        $r5VerifierReceipt.qualification -ne 'CandidateOnly' -or
        $r5VerifierReceipt.requestedMode -ne 'Prototype' -or $r5VerifierReceipt.effectiveMode -ne 'Prototype' -or
        $r5VerifierReceipt.runId -ne $r5Rtl.runId -or
        $r5VerifierReceipt.requestSha256 -ne $r5Rtl.requestSha256 -or
        $r5VerifierReceipt.sourceSha256 -ne $r5Rtl.sourceSha256 -or
        $r5VerifierReceipt.selectedSymbolSha256 -ne $r5Rtl.selectedSymbolSha256 -or
        $r5VerifierReceipt.candidateRtlSha256 -ne $r5Rtl.emittedRtl.sha256 -or
        $r5VerifierReceipt.candidateRtlBytes -ne $r5Rtl.emittedRtl.byteLength -or
        $r5VerifierReceipt.testbenchSha256 -ne $r5TestbenchHash -or
        $r5VerifierReceipt.profileSha256 -ne $r5Rtl.verifierProfile.sha256 -or
        $r5VerifierReceipt.invocationSha256 -ne $r5Rtl.verificationInvocationSha256 -or
        $r5VerifierReceipt.result -ne 'PASS-GETLOW-65536' -or
        $r5VerifierReceipt.icarusSha256 -ne $r5Rtl.icarusSha256 -or
        $r5VerifierReceipt.vvpSha256 -ne $r5Rtl.vvpSha256 -or
        $r5VerifierReceipt.icarusExitCode -ne 0 -or $r5VerifierReceipt.vvpExitCode -ne 0 -or
        $r5VerifierReceipt.cgroupCleanup -ne 'PopulatedZeroAndRemoved' -or
        $r5VerifierReceipt.isolation -ne 'cgroup-v2+bubblewrap' -or
        [Convert]::ToBase64String($r5EmittedBytes) -cne [Convert]::ToBase64String($r5VerifiedBytes)) {
        throw 'Fresh r5 join, emitter, Proposed profiles, RTL bytes or independent verifier pins diverge.'
    }
    Write-Host 'Fresh r5 CandidateOnly RTL verified: run-bound pipeline-join-r2, requested/effective Prototype, Proposed profiles and independent PASS-GETLOW-65536 pins match.'
    Write-Host 'Fresh r5 remains CandidateOnly; canonical admission NotRun/HWI0301, publication/loader NotRun, Source-to-RTL Unmapped.'
}

if ($index.PSObject.Properties.Name -contains 'freshestAvailableRun') {
    $latestCoreRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot $index.coreRepositoryRelativePath))
    $latestRoot = Resolve-ContainedDirectory $latestCoreRoot $index.freshestAvailableRun.runDirectoryRelativePath 'Freshest available run directory'
    $latestManifestPin = [pscustomobject]@{
        path = $index.freshestAvailableRun.runManifest.path
        byteLength = $index.freshestAvailableRun.runManifest.byteLength
        sha256 = $index.freshestAvailableRun.runManifest.sha256
    }
    $latestManifestPath = Assert-FilePin $latestRoot $latestManifestPin 'Freshest available run manifest'
    $latestManifest = Get-Content -LiteralPath $latestManifestPath -Raw | ConvertFrom-Json
    if ($latestManifest.runId -ne $index.freshestAvailableRun.runId -or
        $latestManifest.candidateHandoff.status -ne 'CandidateOnly' -or
        $latestManifest.candidateHandoff.canonicalHwirStatus -ne 'NotRun' -or
        $latestManifest.candidateHandoff.sourceRevision -ne 'NotEstablished' -or
        $latestManifest.msbuildImportObservation.sdkClosureComplete -ne $false -or
        $latestManifest.cscAnalyzerCrosswalk.status -ne 'Refused' -or
        $latestManifest.cscAnalyzerCrosswalk.accepted -ne $false) {
        throw 'Freshest available run manifest identity or fail-closed statuses changed.'
    }
    if ($index.freshestAvailableRun.qualification -ne 'CandidateOnly' -or
        $index.freshestAvailableRun.canonicalHwir -ne 'NotRun' -or
        $index.freshestAvailableRun.rtl -notin @('CandidateOnly', 'NotRun') -or
        $index.freshestAvailableRun.publication -ne 'NotRun' -or
        $index.freshestAvailableRun.ordinaryStudioLoader -ne 'NotRun' -or
        $index.freshestAvailableRun.sourceRevision -ne 'NotEstablished' -or
        $index.freshestAvailableRun.sdkClosureComplete -ne $false -or
        $index.freshestAvailableRun.stages.nativeGuiGate -ne 'NotRun' -or
        $index.freshestAvailableRun.stages.sourceToRtl -ne 'Unmapped' -or
        $index.freshestAvailableRun.stages.strictRoute -notmatch '(CWHLS1017|NotRun for this run)' -or
        $index.freshestAvailableRun.stages.sdkClosure -ne 'NotEstablished' -or
        $index.freshestAvailableRun.stages.dependencyClosure -ne 'NotEstablished' -or
        $index.freshestAvailableRun.stages.generatorOutput -notmatch 'DiagnosticOnly/NotAdmitted' -or
        $index.freshestAvailableRun.stages.generatorOutput -notmatch 'callbacks and accepted zero-output NotEstablished') {
        throw 'Freshest-run stage statuses overstate the v3 capture, compiler handoff, or downstream qualification.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'candidateRtlEvidence') {
    $rtlEvidence = $index.freshestAvailableRun.candidateRtlEvidence
    if ($null -eq $rtlEvidence -or
        $rtlEvidence.status -ne 'VerifiedCandidateOnly' -or
        $rtlEvidence.qualification -ne 'CandidateOnly' -or
        $rtlEvidence.runId -ne $latestManifest.runId -or
        $rtlEvidence.requestedMode -ne 'Prototype' -or
        $rtlEvidence.effectiveMode -ne 'Prototype' -or
        $rtlEvidence.profileStatus -ne 'Proposed' -or
        $rtlEvidence.verificationResult -ne 'PASS-GETLOW-65536' -or
        $rtlEvidence.independentVectors -ne 65536 -or
        $rtlEvidence.canonicalHwir -ne 'NotRun' -or
        $rtlEvidence.sourceToRtl -ne 'Unmapped' -or
        $rtlEvidence.publication -ne 'NotRun' -or
        $rtlEvidence.ordinaryStudioLoader -ne 'NotRun' -or
        $rtlEvidence.cgroupCleanup -ne 'PopulatedZeroAndRemoved') {
        throw 'Freshest candidate RTL verification scope or fail-closed status mismatch.'
    }
    $emittedRtlPath = Assert-FilePin $latestCoreRoot $rtlEvidence.emittedRtl 'Freshest ToolBridge v2 emitted RTL'
    $emitterReceiptPath = Assert-FilePin $latestCoreRoot $rtlEvidence.emitterReceipt 'Freshest ToolBridge v2 receipt'
    $verifiedRtlPath = Assert-FilePin $latestCoreRoot $rtlEvidence.verifiedRtl 'Freshest independently verified RTL copy'
    $verificationReceiptPath = Assert-FilePin $latestCoreRoot $rtlEvidence.verificationReceipt 'Freshest isolated RTL verification receipt'
    $verifierProfilePath = Assert-FilePin $latestCoreRoot $rtlEvidence.profile 'Freshest proposed verifier profile'
    $testbenchPath = Assert-FilePin $latestCoreRoot $rtlEvidence.testbench 'Freshest verifier testbench'
    $emitterReceipt = Get-Content -LiteralPath $emitterReceiptPath -Raw | ConvertFrom-Json
    $verificationReceipt = Get-Content -LiteralPath $verificationReceiptPath -Raw | ConvertFrom-Json
    $verifierProfile = Get-Content -LiteralPath $verifierProfilePath -Raw | ConvertFrom-Json
    $emittedBytes = [IO.File]::ReadAllBytes($emittedRtlPath)
    $verifiedBytes = [IO.File]::ReadAllBytes($verifiedRtlPath)
    $testbenchHash = (Get-FileHash -LiteralPath $testbenchPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($emitterReceipt.schema -ne 'circuitweave.linux-rtl-candidate-receipt/v2' -or
        $emitterReceipt.qualification -ne 'CandidateOnly' -or
        $emitterReceipt.requestedMode -ne 'Prototype' -or $emitterReceipt.effectiveMode -ne 'Prototype' -or
        $emitterReceipt.profileStatus -ne 'Proposed' -or
        $emitterReceipt.runId -ne $rtlEvidence.runId -or
        $emitterReceipt.requestSha256 -ne $rtlEvidence.requestSha256 -or
        $emitterReceipt.sourceSha256 -ne $rtlEvidence.sourceSha256 -or
        $emitterReceipt.selectedSymbolSha256 -ne $rtlEvidence.selectedSymbolSha256 -or
        $emitterReceipt.outputFile -ne 'candidate.sv' -or $emitterReceipt.outputBytes -ne 263 -or
        $emitterReceipt.outputSha256 -ne $rtlEvidence.emittedRtl.sha256 -or
        $emitterReceipt.exitCode -ne 0 -or $emitterReceipt.cgroupCleanup -ne 'PopulatedZeroAndRemoved' -or
        $emitterReceipt.profileSha256 -ne 'de4b0e18b2af6eb16ee73141b14efc15b56e79862032d990a297a83f646fd037' -or
        $emitterReceipt.invocationSha256 -ne $rtlEvidence.emitterInvocationSha256 -or
        $verificationReceipt.schema -ne 'circuitweave.linux-rtl-candidate-verification-receipt/v1' -or
        $verificationReceipt.qualification -ne 'CandidateOnly' -or
        $verificationReceipt.requestedMode -ne 'Prototype' -or $verificationReceipt.effectiveMode -ne 'Prototype' -or
        $verificationReceipt.runId -ne $rtlEvidence.runId -or
        $verificationReceipt.requestSha256 -ne $rtlEvidence.requestSha256 -or
        $verificationReceipt.invocationSha256 -ne $rtlEvidence.verificationInvocationSha256 -or
        $verificationReceipt.sourceSha256 -ne $rtlEvidence.sourceSha256 -or
        $verificationReceipt.selectedSymbolSha256 -ne $rtlEvidence.selectedSymbolSha256 -or
        $verificationReceipt.candidateRtlSha256 -ne $rtlEvidence.emittedRtl.sha256 -or
        $verificationReceipt.candidateRtlBytes -ne $rtlEvidence.emittedRtl.byteLength -or
        $verificationReceipt.testbenchSha256 -ne $rtlEvidence.testbench.sha256 -or
        $verificationReceipt.testbenchBytes -ne $rtlEvidence.testbench.byteLength -or
        $verificationReceipt.icarusSha256 -ne $rtlEvidence.icarusSha256 -or
        $verificationReceipt.vvpSha256 -ne $rtlEvidence.vvpSha256 -or
        $verificationReceipt.icarusExitCode -ne 0 -or $verificationReceipt.vvpExitCode -ne 0 -or
        $verificationReceipt.result -ne 'PASS-GETLOW-65536' -or
        $verificationReceipt.profileSha256 -ne $rtlEvidence.profile.sha256 -or
        $verificationReceipt.cgroupCleanup -ne 'PopulatedZeroAndRemoved' -or
        $verificationReceipt.isolation -ne 'cgroup-v2+bubblewrap' -or
        $verifierProfile.schema -ne 'circuitweave.linux-rtl-candidate-verifier-profile/v1' -or
        $verifierProfile.status -ne 'Proposed' -or
        $verifierProfile.requestedMode -ne 'Prototype' -or $verifierProfile.effectiveMode -ne 'Prototype' -or
        [Convert]::ToBase64String($emittedBytes) -cne [Convert]::ToBase64String($verifiedBytes) -or
        $testbenchHash -ne $verificationReceipt.testbenchSha256) {
        throw 'Fresh candidate RTL bytes, emitter receipt, verifier receipt, profile, or exact-run bindings differ.'
    }
    Write-Host 'Freshest candidate RTL verified: exact emitter bytes match verifier input; 65,536 vectors passed under the Proposed bounded profile.'
    Write-Host 'Verifier mutation [7:0]->[6:0] was reported rejected; separate mutant receipt/log is EvidenceUnavailable.'
    } else {
        if ($index.freshestAvailableRun.rtl -ne 'NotRun' -or $index.freshestAvailableRun.stages.rtl -ne 'NotRun' -or
            $index.freshestAvailableRun.canonicalHwir -ne 'NotRun' -or $index.freshestAvailableRun.stages.canonicalHwir -ne 'NotRun') {
            throw 'Freshest run without candidate RTL must keep RTL and canonical HWIR NotRun.'
        }
        $targetPin = $index.freshestAvailableRun.cscTargetInputCapture
        $targetPath = Assert-FilePin $latestRoot $targetPin 'Freshest same-run Csc target-input capture'
        $targetCapture = Get-Content -LiteralPath $targetPath -Raw | ConvertFrom-Json
        $crosswalk = $targetCapture.analyzerRootCrosswalk
        if ($targetCapture.schema -ne 'circuitweave.csharp-hls-csc-target-input-capture/v2' -or
            $targetCapture.runId -ne $latestManifest.runId -or
            $targetCapture.qualification -ne 'DiagnosticOnly' -or $targetCapture.admission -ne 'NotAdmitted' -or
            $targetCapture.sdkVersion -ne $index.freshestAvailableRun.sdkVersion -or
            $crosswalk.coverage -ne 'Complete' -or $crosswalk.cscAnalyzerRootCount -ne 10 -or
            $crosswalk.finalAnalyzerItemCount -ne 10 -or $crosswalk.matchedRootCount -ne 10 -or
            $crosswalk.missingRootCount -ne 0 -or $crosswalk.extraFinalAnalyzerItemCount -ne 0 -or
            $crosswalk.dependencyClosure -ne 'NotEstablished' -or $crosswalk.sdkClosureComplete -ne $false) {
            throw 'Freshest target-input v2 crosswalk or diagnostic-only closure boundary changed.'
        }
        $generatedPin = $index.freshestAvailableRun.generatedOutputCaptureReceipt
        $generatedPath = Assert-FilePin $latestRoot $generatedPin 'Freshest generated-output diagnostic receipt'
        $generated = Get-Content -LiteralPath $generatedPath -Raw | ConvertFrom-Json
        if ($generated.qualification -ne 'DiagnosticOnly' -or $generated.admission -ne 'NotAdmitted' -or
            $generated.childExitCode -ne 0 -or @($generated.files).Count -ne 0 -or
            $index.freshestAvailableRun.generatorObservation.generatorCallbacks -ne 'NotEstablished' -or
            $index.freshestAvailableRun.generatorObservation.acceptedZeroOutput -ne 'NotEstablished' -or
            $index.freshestAvailableRun.cscRuntimeLoadJoin.generatorCallbacks -ne 'NotEstablished' -or
            $index.freshestAvailableRun.cscRuntimeLoadJoin.acceptedZeroOutput -ne 'NotEstablished') {
            throw 'Freshest generated-output diagnostic receipt overstates callbacks or accepted zero-output.'
        }
        Write-Host 'Freshest 8080 compiler evidence verified: pinned v2 target inputs, 10/10 root byte matches; dependency/runtime closure and zero-output acceptance remain NotEstablished.'
    }    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'roslynResult') {
        $roslynPath = Assert-FilePin $latestRoot $index.freshestAvailableRun.roslynResult 'Freshest-run exact-symbol Roslyn result'
        $roslynResult = Get-Content -LiteralPath $roslynPath -Raw | ConvertFrom-Json
        $cscInputPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run Csc source inputs'
        $cscInputCapture = Get-Content -LiteralPath $cscInputPath -Raw | ConvertFrom-Json
        $ownedSourceRows = @($cscInputCapture.sourceInputs | Where-Object {
            $_.Path -eq $roslynResult.prototypeBinding.SourcePath -and
            $_.Sha256 -eq $roslynResult.prototypeBinding.SourceFileSha256
        })
        if ($latestManifest.roslynResult.sha256 -ne $index.freshestAvailableRun.roslynResult.sha256 -or
            $roslynResult.outcome -ne 'Passed' -or $roslynResult.candidateStatus -ne 'CandidateOnly' -or
            $roslynResult.canonicalHwirStatus -ne 'NotRun' -or $roslynResult.sourceRevision -ne 'NotEstablished' -or
            $ownedSourceRows.Count -ne 1 -or
            $roslynResult.prototypeBinding.DeclaringType -ne 'emu8080.Core.Utils' -or
            $roslynResult.prototypeBinding.MethodSignature -ne 'GetLow(System.UInt16):System.Byte' -or
            $roslynResult.candidateHandoff.sha256 -ne $latestManifest.candidateHandoff.sha256) {
            throw 'Freshest-run Roslyn result does not pin the exact GetLow declaration and CandidateOnly handoff.'
        }
        Write-Host 'Freshest-run Roslyn selection verified: emu8080.Core.Utils.GetLow(System.UInt16):System.Byte; CandidateOnly.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'sourceOriginRecheck') {
        $sourceOriginPin = $index.freshestAvailableRun.sourceOriginRecheck
        $sourceOriginPath = Assert-FilePin $latestCoreRoot $sourceOriginPin 'Freshest-run ResearchOnly source-origin recheck v2'
        $sourceOrigin = Get-Content -LiteralPath $sourceOriginPath -Raw | ConvertFrom-Json
        if ($sourceOrigin.schema -ne 'circuitweave.cwint06-8080-source-origin-recheck/v2' -or
            $sourceOrigin.status -ne 'ResearchOnly' -or
            $sourceOrigin.qualification -ne 'CandidateOnly' -or
            $sourceOrigin.runId -ne $latestManifest.runId -or
            $sourceOrigin.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $sourceOrigin.sourceRevision -ne 'NotEstablished' -or
            $sourceOrigin.handwrittenSourceFilesMatched -ne 7 -or
            $sourceOrigin.handwrittenSourceFileCount -ne 7 -or
            $sourceOrigin.sourceArchive.commitMetadata -ne 'Absent' -or
            @($sourceOrigin.handwrittenCscSources | Where-Object {
                -not $_.cscMatchesLocal -or -not $_.localMatchesArchive -or -not $_.upstreamContentMatchesIgnoringEol
            }).Count -ne 0) {
            throw 'Freshest-run source-origin research does not bind the run and its seven normalized upstream source comparisons.'
        }
        Write-Host 'Freshest-run source-origin comparison verified: seven handwritten files; project overlay and unsigned archive keep sourceRevision NotEstablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'methodSourceOriginResearch') {
        $methodOriginPin = $index.freshestAvailableRun.methodSourceOriginResearch
        $methodOriginPath = Assert-FilePin $latestCoreRoot $methodOriginPin 'Freshest-run method source-origin research v1'
        $methodOrigin = Get-Content -LiteralPath $methodOriginPath -Raw | ConvertFrom-Json
        $manifestOrigin = $methodOrigin.runManifest
        $captureOrigin = $methodOrigin.cscInputCapture
        $roslynOrigin = $methodOrigin.roslynResult
        $handoffOrigin = $methodOrigin.candidateHandoff
        if ($methodOrigin.schema -ne 'circuitweave.8080-method-source-origin-research/v1' -or
            $methodOrigin.qualification -ne 'ResearchOnly' -or
            $methodOrigin.admission -ne 'NotAdmitted' -or
            $methodOrigin.runId -ne $latestManifest.runId -or
            $manifestOrigin.sha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $captureOrigin.sha256 -ne $latestManifest.cscInputs.sha256 -or
            $roslynOrigin.sha256 -ne $latestManifest.roslynResult.sha256 -or
            $handoffOrigin.sha256 -ne $latestManifest.candidateHandoff.sha256 -or
            $methodOrigin.sourceRevision -ne 'NotEstablished' -or
            $methodOrigin.selectedMethod -ne 'emu8080.Core.Utils.GetLow(System.UInt16):System.Byte' -or
            $methodOrigin.selectedMethodSourcePath -ne 'Utils.cs' -or
            $methodOrigin.selectedMethodSourceSha256 -ne $index.freshestAvailableRun.methodSourceOriginResearch.selectedMethodSourceSha256 -or
            $methodOrigin.sourceTreeSha256 -ne $index.freshestAvailableRun.sourceTreeSha256 -or
            $methodOrigin.upstream.revision -ne $index.freshestAvailableRun.methodSourceOriginResearch.upstreamTextMatchRevision -or
            @($methodOrigin.authoredSourceRows).Count -ne 7 -or
            @($methodOrigin.generatedCompileRows).Count -ne 2 -or
            @($methodOrigin.authoredSourceRows | Where-Object { -not $_.normalizedTextMatch }).Count -ne 0 -or
            $methodOrigin.projectOverlay.matchesUpstreamProjectBytes -ne $false -or
            $methodOrigin.claimsNotEstablished -notcontains 'whole-project sourceRevision' -or
            $methodOrigin.claimsNotEstablished -notcontains 'Csc source/reference byte reads or consumption') {
            throw 'Freshest-run method source-origin research does not bind the exact run, symbol, seven authored rows and explicit gaps.'
        }
        Write-Host 'Freshest-run method source-origin research verified: GetLow source and seven authored rows match the local upstream text; project origin and sourceRevision remain unestablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'cscManagedAssemblyLoadObservation') {
        $managedLoadPin = $index.freshestAvailableRun.cscManagedAssemblyLoadObservation
        $managedLoadPath = Assert-FilePin $latestRoot $managedLoadPin 'Freshest-run managed-load observation v3'
        $managedLoad = Get-Content -LiteralPath $managedLoadPath -Raw | ConvertFrom-Json
        $manifestLoadPin = $latestManifest.cscManagedAssemblyLoadObservation
        if ($managedLoad.schema -ne 'circuitweave.csc-managed-assembly-load-observation/v3' -or
            $managedLoad.qualification -ne 'DiagnosticOnly' -or
            $managedLoad.processId -ne $manifestLoadPin.processId -or
            $manifestLoadPin.path -ne $managedLoadPin.path -or
            $manifestLoadPin.sha256 -ne $managedLoadPin.sha256 -or
            $manifestLoadPin.bytes -ne $managedLoadPin.byteLength -or
            $managedLoad.terminal.environmentExitCodeAtEvent -ne 0 -or
            $managedLoad.truncated -ne $false -or $managedLoad.binderEventsTruncated -ne $false -or
            @($managedLoad.binderEvents).Count -ne $managedLoadPin.binderEventCount -or
            @($managedLoad.assemblies).Count -ne $managedLoad.assemblyCount -or
            @($managedLoad.binderEvents | Where-Object { [string]::IsNullOrWhiteSpace($_.activityId) }).Count -ne 0 -or
            @($managedLoad.binderEvents | Where-Object { $_.activityId -notmatch '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' }).Count -ne 0) {
            throw 'Freshest-run v3 observation pin, process join, bounds, or ActivityId rows changed.'
        }
        $startStopActivityCount = 0
        $resolutionActivityCount = 0
        $matchedResolutionCount = 0
        $duplicateActivityCount = 0
        foreach ($activityGroup in @($managedLoad.binderEvents | Group-Object activityId)) {
            $activityRows = @($activityGroup.Group)
            $startRows = @($activityRows | Where-Object { $_.eventId -eq 290 })
            $stopRows = @($activityRows | Where-Object { $_.eventId -eq 291 })
            $resolutionRows = @($activityRows | Where-Object { $_.eventId -eq 292 })
            if ($startRows.Count -eq 1 -and $stopRows.Count -eq 1) {
                $startStopActivityCount++
                $startPayload = @{}
                $stopPayload = @{}
                for ($i = 0; $i -lt $startRows[0].payloadNames.Count; $i++) {
                    $startPayload[[string]$startRows[0].payloadNames[$i]] = [string]$startRows[0].payloadValues[$i]
                }
                for ($i = 0; $i -lt $stopRows[0].payloadNames.Count; $i++) {
                    $stopPayload[[string]$stopRows[0].payloadNames[$i]] = [string]$stopRows[0].payloadValues[$i]
                }
                if ($startPayload.AssemblyName -ne $stopPayload.AssemblyName -or
                    $startPayload.RequestingAssembly -ne $stopPayload.RequestingAssembly -or
                    $startPayload.AssemblyLoadContext -ne $stopPayload.AssemblyLoadContext -or
                    $startPayload.RequestingAssemblyLoadContext -ne $stopPayload.RequestingAssemblyLoadContext) {
                    throw 'ActivityId-matched AssemblyLoadStart/Stop request fields differ.'
                }
            } elseif ($startRows.Count -gt 0 -or $stopRows.Count -gt 0) {
                $duplicateActivityCount++
            }
            if ($resolutionRows.Count -gt 0) {
                $resolutionActivityCount++
                if ($startRows.Count -eq 1 -and $stopRows.Count -eq 1) {
                    foreach ($resolution in $resolutionRows) {
                        $resolutionPayload = @{}
                        for ($i = 0; $i -lt $resolution.payloadNames.Count; $i++) {
                            $resolutionPayload[[string]$resolution.payloadNames[$i]] = [string]$resolution.payloadValues[$i]
                        }
                        if ($resolutionPayload.AssemblyName -ne $startPayload.AssemblyName -or
                            $resolutionPayload.AssemblyLoadContext -ne $startPayload.AssemblyLoadContext) {
                            throw 'ActivityId-matched ResolutionAttempted fields differ from the request start.'
                        }
                        $matchedResolutionCount++
                    }
                }
            }
        }
        if ($duplicateActivityCount -ne 0 -or
            $startStopActivityCount -ne $managedLoadPin.uniqueStartActivityIds -or
            $startStopActivityCount -ne $managedLoadPin.uniqueStopActivityIds -or
            $startStopActivityCount -ne $managedLoadPin.matchedStartStopActivityIds -or
            $resolutionActivityCount -ne $managedLoadPin.uniqueResolutionActivityIds -or
            $matchedResolutionCount -ne $managedLoadPin.resolutionRowsMatchedToStartStop) {
            throw 'Freshest-run ActivityId correlation counts do not match exact raw binder rows.'
        }
        Write-Host ("Freshest-run v3 observation verified: 290/291 pairs={0}, 292 resolution rows={1}, all run-pinned and DiagnosticOnly." -f $startStopActivityCount, $matchedResolutionCount)
    }
    $freshestPostCapture = $index.freshestAvailableRun.postCaptureDiagnostics
    if ($freshestPostCapture -and
        $freshestPostCapture.PSObject.Properties.Name -contains 'analyzerTimingDiagnostic') {
        $timingPin = $freshestPostCapture.analyzerTimingDiagnostic
        $timingPath = Assert-FilePin $latestCoreRoot $timingPin 'Freshest-run compiler-reported analyzer timing diagnostic'
        $timing = Get-Content -LiteralPath $timingPath -Raw | ConvertFrom-Json
        if ($timing.schema -ne 'circuitweave.csharp-hls-analyzer-timing-diagnostic/v1' -or
            $timing.qualification -ne 'CompilerReportedOnly' -or
            $timing.admission -ne 'NotAdmitted' -or
            $timing.runId -ne $index.freshestAvailableRun.runId -or
            $timing.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $timing.buildLogSha256 -ne $index.freshestAvailableRun.buildLog.sha256 -or
            $timing.cscResponseSha256 -ne $index.freshestAvailableRun.cscLaunchResponse.sha256 -or
            $timing.cscLaunchObservationSha256 -ne $index.freshestAvailableRun.cscLaunchObservation.sha256 -or
            $timing.cscInputCaptureSha256 -ne $index.freshestAvailableRun.cscInputs.sha256 -or
            $timing.buildExitCode -ne 0 -or
            $timing.cscAnalyzerInputCount -ne $index.freshestAvailableRun.cscInputs.analyzerCount -or
            $timing.reportAnalyzerSwitchPresent -ne $true -or
            $timing.generatedFilesOutSwitchPresent -ne $true -or
            $timing.cscTaskId -ne $timingPin.taskId -or
            $timing.totalGeneratorTimeRaw -ne $timingPin.totalGeneratorTimeRaw -or
            @($timing.rows).Count -ne $timingPin.timingRows -or
            $timing.generatorCallbacks -ne 'NotEstablished' -or
            $timing.acceptedZeroOutput -ne 'NotEstablished' -or
            $timing.dependencyClosure -ne 'NotEstablished' -or
            $timing.sdkClosureComplete -ne $false -or
            $timing.sourceToRtl -ne 'Unmapped') {
            throw 'Freshest-run analyzer timing report does not match the manifest, Csc inputs, timing summary, or fail-closed status.'
        }
        Write-Host ("Freshest-run compiler timing verified: TaskId {0}, {1} compiler-reported rows, {2}; callback/zero-output acceptance remains NotEstablished." -f
            $timing.cscTaskId, @($timing.rows).Count, $timing.totalGeneratorTimeRaw)
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'hostSuiteLog') {
        $latestHostLogPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.hostSuiteLog 'Freshest-run isolated host-suite log'
        $latestHostLog = Get-Content -LiteralPath $latestHostLogPath -Raw
        if ($index.freshestAvailableRun.hostSuiteLog.exitCode -ne 0 -or
            $latestHostLog -notmatch [regex]::Escape($latestManifest.runId) -or
            $latestHostLog -notmatch 'APP_CONTAINER_8080_BUILD_RESULT' -or
            $latestHostLog -notmatch 'APP_CONTAINER_8080_CSC_INPUTS') {
            throw 'Freshest-run host log does not show the pinned successful isolated Csc/Roslyn run.'
        }
        Write-Host 'Freshest-run host log pin verified; the 8080 AppContainer run exited 0.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'strictRouteRefusalRecheck') {
        $strictRecheck = $index.freshestAvailableRun.strictRouteRefusalRecheck
        $strictReceiptPath = Assert-FilePin $latestCoreRoot $strictRecheck 'Freshest-run strict route refusal recheck'
        $strictReceipt = Get-Content -LiteralPath $strictReceiptPath -Raw | ConvertFrom-Json
        $strictEvidenceRoot = Split-Path -Parent $strictReceiptPath
        if ($strictReceipt.schema -eq 'circuitweave.csharp-hls-strict-refusal-evidence/v1') {
            $capturePin = [pscustomobject]@{
                path = $latestManifest.sdkProjectCapture.path
                byteLength = $latestManifest.sdkProjectCapture.bytes
                sha256 = $latestManifest.sdkProjectCapture.sha256
            }
            $capturePath = Assert-FilePin $latestRoot $capturePin 'Freshest-run strict request capture'
            $captureSha = (Get-FileHash -LiteralPath $capturePath -Algorithm SHA256).Hash.ToLowerInvariant()
            $contextPin = [pscustomobject]@{
                path = $strictReceipt.semanticContext.path
                byteLength = $strictReceipt.semanticContext.bytes
                sha256 = $strictReceipt.semanticContext.sha256
            }
            $contextPath = Assert-FilePin $strictEvidenceRoot $contextPin 'Freshest-run typed semantic context'
            $semanticContext = Get-Content -LiteralPath $contextPath -Raw | ConvertFrom-Json
            $companionBytes = [Convert]::FromBase64String([string]$semanticContext.companionBytes)
            $companion = [Text.Encoding]::UTF8.GetString($companionBytes) | ConvertFrom-Json
            $cliFullPath = [IO.Path]::GetFullPath((Join-Path $strictEvidenceRoot $strictReceipt.cli.path))
            $corePrefix = [IO.Path]::GetFullPath($latestCoreRoot).TrimEnd([IO.Path]::DirectorySeparatorChar,
                [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
            if (-not $cliFullPath.StartsWith($corePrefix, [StringComparison]::OrdinalIgnoreCase) -or
                -not (Test-Path -LiteralPath $cliFullPath -PathType Leaf)) {
                throw 'Freshest-run strict refusal CLI path is missing or escapes the pinned Core repository.'
            }
            $cliSha = (Get-FileHash -LiteralPath $cliFullPath -Algorithm SHA256).Hash.ToLowerInvariant()
            $strictLogPin = [pscustomobject]@{
                path = $strictReceipt.requestFromCapture.log.path
                byteLength = $strictReceipt.requestFromCapture.log.bytes
                sha256 = $strictReceipt.requestFromCapture.log.sha256
            }
            $strictLogPath = Assert-FilePin $strictEvidenceRoot $strictLogPin 'Freshest-run strict request refusal log'
            $strictLogText = Get-Content -LiteralPath $strictLogPath -Raw
            $requestOutputPath = [IO.Path]::GetFullPath((Join-Path $latestCoreRoot $strictRecheck.requestOutputPath))
            if (-not $requestOutputPath.StartsWith($corePrefix, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Freshest-run strict request output path escapes the pinned Core repository.'
            }
            if ($strictReceipt.runId -ne $latestManifest.runId -or
                $strictReceipt.runManifest.sha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
                $strictReceipt.runManifest.bytes -ne $index.freshestAvailableRun.runManifest.byteLength -or
                $strictReceipt.capture.sha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
                $strictReceipt.capture.bytes -ne $latestManifest.sdkProjectCapture.bytes -or
                $captureSha -ne $strictReceipt.capture.sha256 -or
                $strictReceipt.cscInputCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
                $strictReceipt.semanticContext.bindingStatus -ne 'NotEstablished' -or
                $strictReceipt.semanticContext.sha256 -ne $strictRecheck.contextSha256 -or
                $semanticContext.schemaVersion -ne 'circuitweave.csharp-hls-semantic-context/v1' -or
                $semanticContext.profileId -ne 'hwp-scalar-v1' -or
                $semanticContext.root.metadataType -ne 'emu8080.Core.Utils' -or
                $semanticContext.root.member -ne 'GetLow' -or
                @($semanticContext.root.parameterTypes).Count -ne 1 -or
                $semanticContext.root.parameterTypes[0] -ne 'System.UInt16' -or
                $semanticContext.root.returnType -ne 'System.Byte' -or
                $semanticContext.intent.semanticId -ne 'candidate.scalar.low-byte' -or
                $semanticContext.intent.resultWidth -ne 8 -or
                $semanticContext.intent.signedness -ne 'unsigned' -or
                $semanticContext.sourceIdentity.commit -ne 'NotEstablished' -or
                $companion.schemaVersion -ne 'circuitweave.csharp-hls-companions/v1' -or
                $companion.snapshotSha256 -notmatch '^0{64}$' -or
                @($companion.roots).Count -ne 1 -or
                $strictReceipt.semanticContext.bindingNote -notmatch 'before the companion snapshot digest could be rebound' -or
                $strictReceipt.cli.sha256 -ne $cliSha -or
                $strictReceipt.requestFromCapture.exitCode -ne 2 -or
                $strictReceipt.requestFromCapture.status -ne 'Refused' -or
                $strictReceipt.requestFromCapture.code -ne 'CWHLS1017' -or
                $strictReceipt.requestFromCapture.outputFile -ne 'NotCreated' -or
                $strictReceipt.requestFromCapture.outputFilePresent -ne $false -or
                $strictReceipt.requestFromCapture.log.sha256 -ne $strictRecheck.logSha256 -or
                $strictReceipt.generatedOutput.receiptSha256 -ne $latestManifest.generatedOutputCapture.receipt.sha256 -or
                $strictReceipt.generatedOutput.files -ne 0 -or
                $strictReceipt.generatedOutput.childExitCode -ne 0 -or
                $strictReceipt.generatedOutput.qualification -ne 'DiagnosticOnly' -or
                $strictReceipt.generatedOutput.admission -ne 'NotAdmitted' -or
                $strictReceipt.generatedOutput.generatorCallbackObservation -ne 'NotEstablished' -or
                $strictReceipt.generatedOutput.acceptedZeroOutput -ne 'NotEstablished' -or
                $strictRecheck.runId -ne $latestManifest.runId -or
                $strictRecheck.captureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
                $strictRecheck.contextBinding -ne 'NotEstablished' -or
                $strictRecheck.qualification -ne 'DiagnosticOnly' -or $strictRecheck.admission -ne 'NotAdmitted' -or
            $strictRecheck.status -ne 'Refused' -or $strictRecheck.expectedCode -ne 'CWHLS1017' -or
            $strictRecheck.outputsCreated -ne 0 -or
                $strictRecheck.sourceRevision -ne 'NotEstablished' -or
                $strictRecheck.companionRebind -ne 'NotEstablished' -or
                $strictLogText -notmatch '"status":"Refused","code":"CWHLS1017"' -or
                (Test-Path -LiteralPath $requestOutputPath)) {
                throw 'Freshest-run strict refusal evidence no longer joins exact manifest/capture/context/CLI/log pins or companion binding status.'
            }
            Write-Host 'Freshest-run request-from-capture refused CWHLS1017 against exact captured bytes; typed context is recorded, companion rebind is NotEstablished, and no request was created.'
        } elseif ($strictReceipt.schema -eq 'circuitweave.csharp-hls-strict-request-refusal-receipt/v1') {
            $capturePin = [pscustomobject]@{
                path = $latestManifest.sdkProjectCapture.path
                byteLength = $latestManifest.sdkProjectCapture.bytes
                sha256 = $latestManifest.sdkProjectCapture.sha256
            }
            $capturePath = Assert-FilePin $latestRoot $capturePin 'Freshest-run strict request capture'
            $strictLogPin = [pscustomobject]@{
                path = [IO.Path]::GetFileName($strictReceipt.logPath)
                byteLength = $strictReceipt.logBytes
                sha256 = $strictReceipt.logSha256
            }
            $strictEvidenceRoot = Split-Path -Parent $strictReceiptPath
            $strictLogPath = Assert-FilePin $strictEvidenceRoot $strictLogPin 'Freshest-run strict request refusal log'
            $strictLogText = Get-Content -LiteralPath $strictLogPath -Raw
            $strictOutputPath = Join-Path $strictEvidenceRoot 'strict-request.hwir-request.json'
            if ($strictReceipt.runId -ne $latestManifest.runId -or
                $strictReceipt.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
                $strictReceipt.captureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
                $strictReceipt.captureSha256 -ne $strictRecheck.captureSha256 -or
                $strictReceipt.command -ne 'csharp-hls request-from-capture' -or
                $strictReceipt.exitCode -ne 2 -or $strictReceipt.status -ne 'Refused' -or
                $strictReceipt.code -ne 'CWHLS1017' -or $strictReceipt.outputCreated -ne $false -or
                $strictReceipt.qualification -ne 'DiagnosticOnly' -or $strictReceipt.admission -ne 'NotAdmitted' -or
                $strictRecheck.qualification -ne 'DiagnosticOnly' -or $strictRecheck.admission -ne 'NotAdmitted' -or
                $strictRecheck.status -ne 'Refused' -or $strictRecheck.exitCode -ne 2 -or
                $strictRecheck.code -ne 'CWHLS1017' -or $strictRecheck.outputCreated -ne $false -or
                $strictRecheck.sourceRevision -ne 'NotEstablished' -or
                $strictLogText -notmatch '"code":"CWHLS1017"' -or
                (Test-Path -LiteralPath $strictOutputPath) -or
                $index.freshestAvailableRun.stages.strictRoute -notmatch 'CWHLS1017') {
                throw 'Freshest-run strict request refusal identity, capture pin, output absence or diagnostic-only status changed.'
            }
            Write-Host 'Freshest-run strict request-from-capture refusal verified: CWHLS1017, exit 2, no output, DiagnosticOnly/NotAdmitted.'
        } else {
        $strictCapturePin = [pscustomobject]@{
            path = $latestManifest.sdkProjectCapture.path
            byteLength = $latestManifest.sdkProjectCapture.bytes
            sha256 = $latestManifest.sdkProjectCapture.sha256
        }
        $strictCapturePath = Assert-FilePin $latestRoot $strictCapturePin 'Freshest-run strict recheck capture'
        $strictContextPath = Resolve-ContainedFile $latestCoreRoot $strictReceipt.contextPath 'Freshest-run strict recheck context'
        $strictContextBytes = [IO.File]::ReadAllBytes($strictContextPath)
        $strictCliPath = Resolve-ContainedFile $latestCoreRoot $strictReceipt.cliPath 'Freshest-run strict recheck CLI'
        $strictCliBytes = [IO.File]::ReadAllBytes($strictCliPath)
        if ($strictReceipt.schema -ne 'circuitweave.8080-strict-route-refusal-recheck/v1' -or
            $strictReceipt.qualification -ne 'DiagnosticOnly' -or $strictReceipt.admission -ne 'NotAdmitted' -or
            $strictReceipt.runId -ne $latestManifest.runId -or
            $strictReceipt.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $strictReceipt.captureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $strictReceipt.captureByteLength -ne $latestManifest.sdkProjectCapture.bytes -or
            $strictReceipt.contextSha256 -ne (Get-FileHash -LiteralPath $strictContextPath -Algorithm SHA256).Hash.ToLowerInvariant() -or
            $strictReceipt.contextByteLength -ne $strictContextBytes.Length -or
            $strictReceipt.cliSha256 -ne (Get-FileHash -LiteralPath $strictCliPath -Algorithm SHA256).Hash.ToLowerInvariant() -or
            $strictReceipt.cliByteLength -ne $strictCliBytes.Length -or
            $strictReceipt.status -ne 'Refused' -or @($strictReceipt.checks).Count -ne 2 -or
            $strictRecheck.qualification -ne 'DiagnosticOnly' -or $strictRecheck.admission -ne 'NotAdmitted' -or
            $strictRecheck.status -ne 'Refused' -or $strictRecheck.expectedCode -ne 'CWHLS1017' -or
            $strictRecheck.checks -ne 2 -or $strictRecheck.outputsCreated -ne 0 -or
            $strictRecheck.sourceRevision -ne 'NotEstablished' -or $strictRecheck.sdkClosureComplete -ne $false) {
            throw 'Freshest-run strict refusal recheck identity, pins or diagnostic-only statuses changed.'
        }
        foreach ($strictCheck in $strictReceipt.checks) {
            $strictLogPin = [pscustomobject]@{
                path = $strictCheck.logPath
                byteLength = $strictCheck.logByteLength
                sha256 = $strictCheck.logSha256
            }
            $strictLogPath = Assert-FilePin $latestCoreRoot $strictLogPin 'Freshest-run strict refusal log'
            $strictLogText = Get-Content -LiteralPath $strictLogPath -Raw
            $strictOutputFullPath = [IO.Path]::GetFullPath((Join-Path $latestCoreRoot $strictCheck.outputPath))
            $corePrefix = [IO.Path]::GetFullPath($latestCoreRoot).TrimEnd([IO.Path]::DirectorySeparatorChar,
                [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
            if ($strictCheck.exitCode -ne 2 -or $strictCheck.status -ne 'Refused' -or
                $strictCheck.code -ne 'CWHLS1017' -or $strictCheck.outputCreated -ne $false -or
                $strictLogText -notmatch '"code":"CWHLS1017"' -or
                -not $strictOutputFullPath.StartsWith($corePrefix, [StringComparison]::OrdinalIgnoreCase) -or
                (Test-Path -LiteralPath $strictOutputFullPath)) {
                throw 'Freshest-run strict command did not refuse CWHLS1017 without a contained output file.'
            }
        }
        Write-Host 'Freshest-run strict route recheck verified: bind-companion and request-from-capture both refused CWHLS1017 with no output.'
        }
    }
    $approvedSnapshot = $index.freshestAvailableRun.sourcePinDisposition -eq 'ApprovedSnapshotPin'
    $callerSnapshot = $index.freshestAvailableRun.sourcePinDisposition -eq 'UnapprovedCallerSnapshotPinCandidateOnly'
    if ((-not $approvedSnapshot -and -not $callerSnapshot) -or
        $latestManifest.sourcePinDisposition -ne $index.freshestAvailableRun.sourcePinDisposition -or
        [string]::IsNullOrWhiteSpace([string]$index.freshestAvailableRun.sourceTreeSha256)) {
        throw 'Freshest run source snapshot pin disposition is missing or differs from its manifest.'
    }
    if ($approvedSnapshot -and $index.freshestAvailableRun.sourceTreeSha256 -ne '2b683885b75fed35339b020296989d57fab913a8a74824ce872dc40de54d9d21') {
        throw 'Approved freshest run no longer identifies the approved full-root source snapshot pin.'
    }
    $latestRestorePath = Assert-FilePin $latestRoot $index.freshestAvailableRun.restoreReceipt 'Freshest-run offline restore receipt'
    $latestRestore = Get-Content -LiteralPath $latestRestorePath -Raw | ConvertFrom-Json
    if ($latestRestore.sourcePinDisposition -ne $index.freshestAvailableRun.sourcePinDisposition -or
        $latestRestore.sourceTreeSha256 -ne $index.freshestAvailableRun.sourceTreeSha256 -or
        $latestRestore.sourceTreeSha256After -ne $index.freshestAvailableRun.sourceTreeSha256 -or
        $latestRestore.ExitCode -ne 0 -or $latestRestore.Status -ne 'CandidateOnly' -or
        ($approvedSnapshot -and ($latestRestore.AppContainerProfileDeleted -ne $true -or $latestRestore.JobClosed -ne $true -or $latestRestore.AclsRestored -ne $true))) {
        throw 'Freshest-run restore receipt does not match its source pin and isolated successful restore.'
    }
    if ($null -eq $latestManifest.generatedOutputCapture.receipt) {
        if ($latestManifest.generatedOutputCapture.status -ne 'NotEstablished' -or
            $latestManifest.generatedOutputCapture.qualification -ne 'DiagnosticOnly' -or
            $latestManifest.generatedOutputCapture.admission -ne 'NotAdmitted' -or
            $latestManifest.generatedOutputCapture.generatorCallbackObservation -ne 'NotEstablished' -or
            $latestManifest.generatedOutputCapture.acceptedZeroOutput -ne 'NotEstablished' -or
            $index.freshestAvailableRun.generatedOutputCaptureReceipt.status -ne 'EvidenceUnavailable' -or
            $null -ne $index.freshestAvailableRun.generatedOutputCaptureReceipt.receipt -or
            $index.freshestAvailableRun.generatedOutputCaptureReceipt.acceptedZeroOutput -ne 'NotEstablished') {
            throw 'Freshest-run absent generated-output receipt was misrepresented as accepted zero-output evidence.'
        }
        Write-Host 'Freshest-run Csc generated-output receipt is unavailable; generator callbacks and accepted zero-output remain NotEstablished.'
    } else {
        $latestGeneratedReceiptPath = Assert-FilePin $latestRoot $index.freshestAvailableRun.generatedOutputCaptureReceipt 'Freshest-run Csc generated-output receipt'
        $latestGeneratedReceipt = Get-Content -LiteralPath $latestGeneratedReceiptPath -Raw | ConvertFrom-Json
        $latestResponsePath = Resolve-ContainedFile $latestRoot $latestManifest.cscLaunchResponse.path 'Freshest-run captured Csc response'
        $latestResponseSha = (Get-FileHash -LiteralPath $latestResponsePath -Algorithm SHA256).Hash.ToLowerInvariant()
        $latestBuildReceiptPath = Resolve-ContainedFile $latestRoot $latestManifest.buildReceipt.path 'Freshest-run isolated build receipt'
        $latestBuildReceipt = Get-Content -LiteralPath $latestBuildReceiptPath -Raw | ConvertFrom-Json
        if ($latestManifest.generatedOutputCapture.status -ne 'DiagnosticOnly/NotAdmitted' -or
            $latestManifest.generatedOutputCapture.receipt.sha256 -ne $index.freshestAvailableRun.generatedOutputCaptureReceipt.sha256 -or
            $latestGeneratedReceipt.qualification -ne 'DiagnosticOnly' -or
            $latestGeneratedReceipt.admission -ne 'NotAdmitted' -or
            $latestGeneratedReceipt.childExitCode -ne 0 -or
            $latestGeneratedReceipt.executableSha256 -ne $index.freshestAvailableRun.generatedOutputCaptureReceipt.executableSha256 -or
            $latestGeneratedReceipt.childPid -ne $index.freshestAvailableRun.generatedOutputCaptureReceipt.childPid -or
            $latestGeneratedReceipt.childPid -ne $latestBuildReceipt.cscLoadChildPid -or
            $latestGeneratedReceipt.responseSha256 -ne $latestManifest.cscLaunchResponse.sha256 -or
            $latestResponseSha -ne $latestManifest.cscLaunchResponse.sha256 -or
            $latestManifest.generatedOutputCapture.acceptedZeroOutput -ne 'NotEstablished' -or
            $latestManifest.generatedOutputCapture.generatorCallbackObservation -ne 'NotEstablished' -or
            @($latestGeneratedReceipt.files).Count -ne 0 -or
            $index.freshestAvailableRun.generatedOutputCaptureReceipt.acceptedZeroOutput -ne 'NotEstablished') {
            throw 'Freshest-run Csc generated-output receipt does not join the captured response/child or overstates zero-output acceptance.'
        }
        Write-Host 'Freshest-run Csc output receipt joins the manifest, exact response bytes, and observed Csc child; zero output remains unsigned/unaccepted.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 's0SemanticReplay') {
        $s0Pin = $index.freshestAvailableRun.s0SemanticReplay
        $s0LogPath = Assert-FilePin $latestCoreRoot $s0Pin 'Freshest-run same-run S0 semantic replay log'
        $s0Text = Get-Content -LiteralPath $s0LogPath -Raw
        $expectedS0Identity = "8080 fresh S0 PASS run=$($latestManifest.runId) capture=$($latestManifest.cscInputs.sha256) handoff=$($latestManifest.candidateHandoff.sha256)"
        if ($s0Pin.status -ne 'Passed' -or $s0Pin.qualification -ne 'CandidateOnly' -or
            $s0Pin.runId -ne $latestManifest.runId -or
            $s0Pin.captureSha256 -ne $latestManifest.cscInputs.sha256 -or
            $s0Pin.handoffSha256 -ne $latestManifest.candidateHandoff.sha256 -or
            $s0Pin.canonicalHwir -ne 'NotRun' -or
            $s0Text.IndexOf($expectedS0Identity, [StringComparison]::Ordinal) -lt 0 -or
            $s0Text.IndexOf('GetLow/GetHigh ushort domains=65536 each', [StringComparison]::Ordinal) -lt 0 -or
            $s0Text.IndexOf('GetValue byte-pair domain=65536', [StringComparison]::Ordinal) -lt 0 -or
            ($s0Text.IndexOf('wrong-request mutation refused', [StringComparison]::Ordinal) -lt 0 -and
             $s0Text.IndexOf('wrong-request-SHA mutations refused', [StringComparison]::Ordinal) -lt 0) -or
            $s0Text.IndexOf('CandidateOnly/sourceRevision=NotEstablished/canonicalHwir=NotRun', [StringComparison]::Ordinal) -lt 0) {
            throw 'Freshest-run S0 semantic replay log is not joined to the exact candidate/capture pins or overstates qualification.'
        }
        if ($s0Pin.requestArtifactBytes -eq 'Retained') {
            $requestPin = $index.freshestAvailableRun.roslynRequestArtifact
            $requestPath = Assert-FilePin $latestRoot $requestPin 'Freshest-run exact Roslyn request artifact'
            $requestBytes = [IO.File]::ReadAllBytes($requestPath)
            $requestSha = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($requestBytes)).ToLowerInvariant()
            $receiptPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{path=$s0Pin.receiptPath;byteLength=$s0Pin.receiptByteLength;sha256=$s0Pin.receiptSha256}) 'Freshest-run S0 replay receipt'
            $replayReceipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
            if ($requestBytes.Length -ne $replayReceipt.request.byteLength -or
                $requestSha -ne $replayReceipt.request.sha256 -or
                $requestSha -ne $replayReceipt.request.requestSha256InRoslynResult -or
                $requestSha -ne $s0Pin.requestSha256 -or
                $replayReceipt.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
                $replayReceipt.status -ne 'Passed' -or $replayReceipt.qualification -ne 'CandidateOnly') {
                throw 'Freshest-run exact Roslyn request bytes do not match the S0 receipt and pinned run manifest.'
            }
            Write-Host 'Freshest-run exact Roslyn request bytes and bounded S0 receipt verified; qualification remains CandidateOnly.'
        }
        Write-Host 'Freshest-run same-run S0 replay verified: all three scalar domains passed; status remains CandidateOnly and HWIR NotRun.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'generatedOutputRunJoinLog') {
        $outputJoinLogPin = $index.freshestAvailableRun.generatedOutputRunJoinLog
        $outputJoinLogPath = Assert-FilePin $latestCoreRoot $outputJoinLogPin 'Freshest-run generated-output receipt/run join log'
        $outputJoinLog = Get-Content -LiteralPath $outputJoinLogPath -Raw
        $joinIdentity = "run=$($latestManifest.runId); manifest=$($index.freshestAvailableRun.runManifest.sha256)"
        $joinPayload = "hostReceipt=$($latestManifest.buildReceipt.sha256)"
        $joinCapture = "projectNode=capture-root:$($latestManifest.sdkProjectCapture.sha256); project=$($latestManifest.sdkProjectCapture.sha256); cscInputs=$($latestManifest.cscInputs.sha256)"
        $joinOutput = "receipt=$($latestManifest.generatedOutputCapture.receipt.sha256); child=$($latestGeneratedReceipt.childPid); bytes=0; DiagnosticOnly/NotAdmitted"
        if ($outputJoinLogPin.status -ne 'PassedDiagnosticOnly' -or
            $outputJoinLogPin.runId -ne $latestManifest.runId -or
            $outputJoinLogPin.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $outputJoinLogPin.captureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $outputJoinLogPin.receiptSha256 -ne $latestManifest.generatedOutputCapture.receipt.sha256 -or
            $outputJoinLog.IndexOf($joinIdentity, [StringComparison]::Ordinal) -lt 0 -or
            $outputJoinLog.IndexOf($joinPayload, [StringComparison]::Ordinal) -lt 0 -or
            $outputJoinLog.IndexOf($joinCapture, [StringComparison]::Ordinal) -lt 0 -or
            $outputJoinLog.IndexOf($joinOutput, [StringComparison]::Ordinal) -lt 0 -or
            $outputJoinLog.IndexOf('acceptedZeroOutput=NotEstablished', [StringComparison]::Ordinal) -lt 0) {
            throw 'Freshest-run generated-output join log does not bind this run, manifest, SDK capture, Csc inputs, child, and receipt.'
        }
        Write-Host 'Freshest-run generated-output join log verified across manifest, SDK capture, Csc inputs and child receipt; acceptance remains unestablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'strictRequestFromCaptureObservation') {
        $strictObservationPin = $index.freshestAvailableRun.strictRequestFromCaptureObservation
        $strictObservationPath = Assert-FilePin $latestCoreRoot $strictObservationPin 'Freshest-run strict request refusal observation'
        $strictObservation = Get-Content -LiteralPath $strictObservationPath -Raw | ConvertFrom-Json
        $strictLogPin = [pscustomobject]@{
            path = $strictObservation.log.path
            byteLength = $strictObservation.log.byteLength
            sha256 = $strictObservation.log.sha256
        }
        $strictLogPath = Assert-FilePin $latestCoreRoot $strictLogPin 'Freshest-run strict request refusal log'
        $strictLogText = Get-Content -LiteralPath $strictLogPath -Raw
        $strictOutputFullPath = [IO.Path]::GetFullPath((Join-Path $latestCoreRoot $strictObservation.output.path))
        $strictCorePrefix = [IO.Path]::GetFullPath($latestCoreRoot).TrimEnd([IO.Path]::DirectorySeparatorChar,
            [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
        $strictCliPin = [pscustomobject]@{
            path = $strictObservation.cliAssembly.path
            byteLength = $strictObservation.cliAssembly.byteLength
            sha256 = $strictObservation.cliAssembly.sha256
        }
        $null = Assert-FilePin $latestCoreRoot $strictCliPin 'Freshest-run strict refusal CLI assembly'
        if ($strictObservation.runId -ne $latestManifest.runId -or
            $strictObservation.status -ne 'Refused' -or $strictObservation.code -ne 'CWHLS1017' -or
            $strictObservation.exitCode -ne 2 -or $strictObservation.qualification -ne 'CandidateOnly' -or
            $strictObservation.runManifest.sha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $strictObservation.capture.sha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $strictObservation.context.freshCaptureBinding -ne 'NotEstablished' -or
            $strictObservation.output.exists -ne $false -or
            -not $strictOutputFullPath.StartsWith($strictCorePrefix, [StringComparison]::OrdinalIgnoreCase) -or
            (Test-Path -LiteralPath $strictOutputFullPath) -or
            $strictObservationPin.status -ne 'Refused' -or $strictObservationPin.code -ne 'CWHLS1017' -or
            $strictObservationPin.exitCode -ne 2 -or
            $strictObservationPin.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $strictObservationPin.captureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $strictObservationPin.contextFreshCaptureBinding -ne 'NotEstablished' -or
            $strictLogText -notmatch '"status":"Refused","code":"CWHLS1017"') {
            throw 'Freshest-run strict refusal observation does not match the exact capture, bounded log, and absent output.'
        }
        Write-Host 'Freshest-run strict request-from-capture refused CWHLS1017 on the exact capture with no output; context rebinding remains NotEstablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'targetResolvedAnalyzerInventory') {
        $targetInventoryPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.targetResolvedAnalyzerInventory 'Freshest-run target-resolved analyzer inventory'
        $targetInventory = Get-Content -LiteralPath $targetInventoryPath -Raw | ConvertFrom-Json
        $latestCscInputsPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run Csc input capture'
        $latestCscInputsHash = (Get-FileHash -LiteralPath $latestCscInputsPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($latestCscInputsHash -ne $latestManifest.cscInputs.sha256) {
            throw 'Freshest-run Csc input capture does not match the manifest SHA-256 pin.'
        }
        $latestCscInputs = Get-Content -LiteralPath $latestCscInputsPath -Raw | ConvertFrom-Json
        $cscAnalyzerRows = @($latestCscInputs.analyzers)
        $unmatchedCscRows = @($cscAnalyzerRows | Where-Object {
            $cscRow = $_
            @($targetInventory.analyzers | Where-Object { $_.byteLength -eq $cscRow.bytes -and $_.sha256 -eq $cscRow.Sha256 }).Count -eq 0
        })
        if ($targetInventory.schema -ne 'circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1' -or
            $targetInventory.qualification -ne 'DiagnosticOnly' -or $targetInventory.admission -ne 'NotAdmitted' -or
            $targetInventory.runId -ne $latestManifest.runId -or
            $targetInventory.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $targetInventory.projectCaptureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $targetInventory.projectAssetsSha256 -ne $latestManifest.projectAssets.sha256 -or
            $targetInventory.projectAssetsUnchanged -ne $true -or $targetInventory.restoreRequested -ne $false -or
            $targetInventory.coreCompileRequested -ne $false -or $targetInventory.cscRequested -ne $false -or
            @($targetInventory.analyzers).Count -ne $index.freshestAvailableRun.targetResolvedAnalyzerInventory.analyzerCount -or
            $cscAnalyzerRows.Count -eq 0 -or $unmatchedCscRows.Count -ne 0) {
            throw 'Freshest-run target-resolved analyzer inventory is not pinned to exact assets or no longer covers every Csc input image hash.'
        }
        Write-Host ("Freshest-run target resolution matches all {0} Csc analyzer images by length/SHA among {1} resolved rows; target-only DiagnosticOnly, no Csc execution or admission." -f
            $cscAnalyzerRows.Count, @($targetInventory.analyzers).Count)
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerLoadCrosswalk') {
        $analyzerLoadPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.analyzerLoadCrosswalk 'Freshest-run Csc analyzer load crosswalk'
        $analyzerLoad = Get-Content -LiteralPath $analyzerLoadPath -Raw | ConvertFrom-Json
        $managedLoadPath = Resolve-ContainedFile $latestRoot $latestManifest.cscManagedAssemblyLoadObservation.path 'Freshest-run Csc managed assembly load observation'
        $managedLoadSha = (Get-FileHash -LiteralPath $managedLoadPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $cscInputPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run Csc analyzer input capture'
        $cscInputSha = (Get-FileHash -LiteralPath $cscInputPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $runtimeLoadJoinPath = Resolve-ContainedFile $latestRoot $latestManifest.cscRuntimeLoadJoin.path 'Freshest-run Csc runtime load join'
        $runtimeLoadJoinSha = (Get-FileHash -LiteralPath $runtimeLoadJoinPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $targetInventoryPath = Resolve-ContainedFile $latestCoreRoot $index.freshestAvailableRun.targetResolvedAnalyzerInventory.path 'Freshest-run target-resolved analyzer inventory'
        $targetInventoryForLoadJoin = Get-Content -LiteralPath $targetInventoryPath -Raw | ConvertFrom-Json
        $cscInputsForLoadJoin = Get-Content -LiteralPath $cscInputPath -Raw | ConvertFrom-Json
        if ($analyzerLoad.schema -ne 'circuitweave.8080-csc-analyzer-load-crosswalk-researchonly/v1' -or
            $analyzerLoad.qualification -ne 'DiagnosticOnly' -or $analyzerLoad.admission -ne 'NotAdmitted' -or
            $analyzerLoad.runId -ne $latestManifest.runId -or
            $analyzerLoad.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $analyzerLoad.pins.cscInputsSha256 -ne $cscInputSha -or
            $analyzerLoad.pins.managedAssemblyLoadObservationSha256 -ne $managedLoadSha -or
            $analyzerLoad.pins.runtimeLoadJoinSha256 -ne $runtimeLoadJoinSha -or
            $analyzerLoad.pins.targetResolvedAnalyzerInventorySha256 -ne $index.freshestAvailableRun.targetResolvedAnalyzerInventory.sha256 -or
            $analyzerLoad.processId -ne $latestManifest.cscManagedAssemblyLoadObservation.processId -or
            $analyzerLoad.observedCscProcessAssemblyCount -ne 49 -or
            $analyzerLoad.pins.cscResponseSha256 -ne $latestManifest.cscLaunchResponse.sha256 -or
            $analyzerLoad.observationTruncated -ne $false -or
            $analyzerLoad.cscAnalyzerInputCount -ne 10 -or @($analyzerLoad.rows).Count -ne 10) {
            throw 'Freshest-run Csc analyzer load crosswalk pins or diagnostic scope changed.'
        }
        $managedLoad = Get-Content -LiteralPath $managedLoadPath -Raw | ConvertFrom-Json
        $unmatchedLoadRows = @($analyzerLoad.rows | Where-Object {
            $crosswalkRow = $_
            @($managedLoad.assemblies | Where-Object {
                $_.identity -eq $crosswalkRow.observedAssembly.identity -and
                $_.location -eq $crosswalkRow.observedAssembly.location -and
                $_.fileByteLength -eq $crosswalkRow.byteLength -and
                $_.fileSha256 -eq $crosswalkRow.sha256 -and
                $_.loadContextName -eq $crosswalkRow.observedAssembly.loadContextName
            }).Count -ne 1
        })
        $unmatchedInputRows = @($cscInputsForLoadJoin.analyzers | Where-Object {
            $inputRow = $_
            @($analyzerLoad.rows | Where-Object {
                $_.cscInputPath -eq $inputRow.Path -and
                $_.byteLength -eq $inputRow.bytes -and
                $_.sha256 -eq $inputRow.Sha256
            }).Count -ne 1
        })
        $unmatchedTargetRows = @($analyzerLoad.rows | Where-Object {
            $crosswalkRow = $_
            $matchingTargets = @($targetInventoryForLoadJoin.analyzers | Where-Object {
                $_.byteLength -eq $crosswalkRow.byteLength -and $_.sha256 -eq $crosswalkRow.sha256
            } | ForEach-Object { $_.fullPath } | Sort-Object)
            $recordedTargets = @($crosswalkRow.targetResolvedPaths | Sort-Object)
            if ($matchingTargets.Count -lt 1 -or $recordedTargets.Count -ne $matchingTargets.Count) { return $true }
            @(Compare-Object -ReferenceObject $matchingTargets -DifferenceObject $recordedTargets -CaseSensitive).Count -ne 0
        })
        if ($unmatchedLoadRows.Count -ne 0 -or $unmatchedInputRows.Count -ne 0 -or $unmatchedTargetRows.Count -ne 0) {
            throw 'Freshest-run Csc analyzer load rows no longer match their exact managed-load observation entries.'
        }
        Write-Host 'Freshest-run Csc child has one diagnostic managed-load image match for each of 10 analyzer inputs; callback execution and image mapping remain NotEstablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerPeRoleClassification') {
        $roleReportPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.analyzerPeRoleClassification 'Freshest-run analyzer PE role classification'
        $roleReport = Get-Content -LiteralPath $roleReportPath -Raw | ConvertFrom-Json
        $roleLoadPath = Resolve-ContainedFile $latestRoot $latestManifest.cscManagedAssemblyLoadObservation.path 'Freshest-run PE role managed-load observation'
        $roleLoadSha = (Get-FileHash -LiteralPath $roleLoadPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $roleLoad = Get-Content -LiteralPath $roleLoadPath -Raw | ConvertFrom-Json
        $roleInputsPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run PE role Csc inputs'
        $roleInputsSha = (Get-FileHash -LiteralPath $roleInputsPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $roleInputs = Get-Content -LiteralPath $roleInputsPath -Raw | ConvertFrom-Json
        $roleTargetPath = Resolve-ContainedFile $latestCoreRoot $index.freshestAvailableRun.targetResolvedAnalyzerInventory.path 'Freshest-run PE role target inventory'
        $roleTargetSha = (Get-FileHash -LiteralPath $roleTargetPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $roleTarget = Get-Content -LiteralPath $roleTargetPath -Raw | ConvertFrom-Json
        $roleCrosswalkPath = Resolve-ContainedFile $latestRoot $latestManifest.cscAnalyzerCrosswalk.path 'Freshest-run inherited refused Csc crosswalk'
        $roleCrosswalk = Get-Content -LiteralPath $roleCrosswalkPath -Raw | ConvertFrom-Json
        if ($roleReport.schema -ne 'circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2' -or
            $roleReport.qualification -ne 'DiagnosticOnly' -or $roleReport.admission -ne 'NotAdmitted' -or
            $roleReport.runId -ne $latestManifest.runId -or
            $roleReport.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $roleReport.cscInputCaptureSha256 -ne $roleInputsSha -or
            $roleReport.targetResolvedAnalyzerInventorySha256 -ne $roleTargetSha -or
            $roleReport.managedLoadObservationSha256 -ne $roleLoadSha -or
            $roleReport.inheritedCrosswalkStatus -ne 'Refused' -or $roleReport.inheritedCrosswalkAccepted -ne $false -or
            $roleReport.dependencyClosure -ne 'NotEstablished' -or $roleReport.sdkClosureComplete -ne $false -or
            $roleReport.sourceRevision -ne 'NotEstablished' -or $roleReport.generatorCallbacks -ne 'NotEstablished' -or
            $roleReport.acceptedZeroOutput -ne 'NotEstablished' -or
            $roleReport.launchJoin.cscChildProcessId -ne $latestManifest.cscManagedAssemblyLoadObservation.processId -or
            $roleReport.launchJoin.launchObservationSha256 -ne $latestManifest.cscLaunchObservation.sha256 -or
            $roleReport.launchJoin.managedLoadObservationSha256 -ne $roleLoadSha -or
            $roleReport.launchJoin.managedLoadObservationBytes -ne $latestManifest.cscManagedAssemblyLoadObservation.bytes -or
            $roleReport.launchJoin.responseSha256 -ne $latestManifest.cscLaunchResponse.sha256 -or
            $roleReport.launchJoin.responseBytes -ne $latestManifest.cscLaunchResponse.bytes -or
            $roleReport.launchJoin.runtimeLoadJoinSha256 -ne $latestManifest.cscRuntimeLoadJoin.sha256 -or
            $roleReport.launchJoin.runtimeLoadJoinChildPid -ne $latestManifest.cscManagedAssemblyLoadObservation.processId -or
            $roleReport.launchJoin.runtimeLoadJoinObservationSha256 -ne $roleLoadSha -or
            $roleReport.launchJoin.runtimeLoadJoinResponseSha256 -ne $latestManifest.cscLaunchResponse.sha256 -or
            $roleReport.roleResolutionContext.aliasRule -notmatch 'no general version fallback' -or
            $roleReport.roleResolutionContext.scope -notmatch 'not a dependency closure' -or
            @($roleReport.rows).Count -ne 10 -or @($roleInputs.analyzers).Count -ne 10 -or
            @($roleTarget.analyzers).Count -ne $index.freshestAvailableRun.targetResolvedAnalyzerInventory.analyzerCount -or
            $roleLoad.truncated -ne $false -or
            $roleCrosswalk.status -ne 'Refused' -or $roleCrosswalk.accepted -ne $false) {
            throw 'Freshest-run analyzer PE classification pins, launch joins, or diagnostic limits changed.'
        }
        $roleCounts = @($roleReport.rows | Group-Object independentPeRole)
        $diagnosticRoleCount = @($roleReport.rows | Where-Object { $_.independentPeRole -eq 'DiagnosticAnalyzer' }).Count
        $generatorRoleCount = @($roleReport.rows | Where-Object { $_.independentPeRole -eq 'SourceGenerator' }).Count
        $unknownRoleCount = @($roleReport.rows | Where-Object { $_.independentPeRole -eq 'Unknown' }).Count
        if ($diagnosticRoleCount -ne 1 -or $generatorRoleCount -ne 3 -or $unknownRoleCount -ne 6 -or
            @($roleReport.rows | Where-Object { $_.roleQualification -ne 'DiagnosticOnly' -or $_.roleAdmission -ne 'NotAdmitted' }).Count -ne 0) {
            throw 'Freshest-run independent analyzer role results or per-row qualification changed.'
        }
        $unmatchedRoleInputs = @($roleInputs.analyzers | Where-Object {
            $cscInput = $_
            @($roleReport.rows | Where-Object {
                $_.cscPath -eq $cscInput.Path -and $_.byteLength -eq $cscInput.bytes -and $_.sha256 -eq $cscInput.Sha256
            }).Count -ne 1
        })
        $unmatchedRoleTargets = @($roleReport.rows | Where-Object {
            $roleRow = $_
            @($roleTarget.analyzers | Where-Object { $_.byteLength -eq $roleRow.byteLength -and $_.sha256 -eq $roleRow.sha256 }).Count -lt 1
        })
        $invalidBinderAliases = @()
        foreach ($roleRow in $roleReport.rows) {
            foreach ($edge in @($roleRow.observedRoslynBindingEdges)) {
                $matchingEvents = @()
                foreach ($event in $roleLoad.binderEvents) {
                    if ($event.eventId -ne 291 -or $event.eventName -ne 'AssemblyLoadStop') { continue }
                    $payload = @{}
                    for ($i = 0; $i -lt $event.payloadNames.Count; $i++) {
                        $payload[[string]$event.payloadNames[$i]] = [string]$event.payloadValues[$i]
                    }
                    if ($payload.RequestingAssembly -eq $edge.requestingAssembly -and
                        $payload.Success -eq 'True' -and
                        $payload.AssemblyName -eq $edge.requestedIdentity -and
                        $payload.ResultAssemblyName -eq $edge.resultIdentity -and
                        $payload.ResultAssemblyPath -eq $edge.resultPath -and
                        $payload.AssemblyLoadContext -eq $edge.assemblyLoadContext -and
                        $payload.RequestingAssemblyLoadContext -eq $edge.requestingAssemblyLoadContext) {
                        $matchingEvents += $event
                    }
                }
                $matchingResultRows = @($roleLoad.assemblies | Where-Object {
                    $_.identity -eq $edge.resultIdentity -and $_.location -eq $edge.resultPath -and
                    $_.fileByteLength -eq $edge.resultByteLength -and $_.fileSha256 -eq $edge.resultSha256 -and
                    $_.fileCaptureStatus -eq 'FileBytesHashed'
                })
                if ($edge.eventId -ne 291 -or $edge.eventName -ne 'AssemblyLoadStop' -or $edge.success -ne $true -or
                    $edge.requestingAssembly -ne $roleRow.requestingAssemblyIdentity -or
                    $edge.assemblyLoadContext -notmatch 'AnalyzerAssemblyLoader\+DirectoryLoadContext' -or
                    $edge.requestingAssemblyLoadContext -notmatch 'AnalyzerAssemblyLoader\+DirectoryLoadContext' -or
                    $matchingEvents.Count -lt 1 -or $matchingResultRows.Count -ne 1) {
                    $invalidBinderAliases += $edge
                }
            }
        }
        if ($unmatchedRoleInputs.Count -ne 0 -or $unmatchedRoleTargets.Count -ne 0 -or $invalidBinderAliases.Count -ne 0) {
            throw 'Freshest-run PE roles do not join to all exact Csc inputs, target images, and binder/load result bytes.'
        }
        Write-Host 'Freshest-run PE roles independently identify one analyzer and three generators; six remain Unknown, all DiagnosticOnly/NotAdmitted with exact event-bound aliases.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'runtimeBindingClosure') {
        $runtimeClosurePath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.runtimeBindingClosure 'Freshest-run runtime binding closure graph'
        $runtimeClosure = Get-Content -LiteralPath $runtimeClosurePath -Raw | ConvertFrom-Json
        $closureInputPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run closure Csc inputs'
        $closureInput = Get-Content -LiteralPath $closureInputPath -Raw | ConvertFrom-Json
        $closureLoadPath = Resolve-ContainedFile $latestRoot $latestManifest.cscManagedAssemblyLoadObservation.path 'Freshest-run closure managed-load observation'
        $closureLoad = Get-Content -LiteralPath $closureLoadPath -Raw | ConvertFrom-Json
        $closureJoinPath = Resolve-ContainedFile $latestRoot $latestManifest.cscRuntimeLoadJoin.path 'Freshest-run closure runtime-load join'
        $closureJoin = Get-Content -LiteralPath $closureJoinPath -Raw | ConvertFrom-Json
        $closureRolePath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.analyzerPeRoleClassification 'Freshest-run closure PE-role report'
        $closureRole = Get-Content -LiteralPath $closureRolePath -Raw | ConvertFrom-Json
        if ($runtimeClosure.schema -ne 'circuitweave.csharp-hls-runtime-binding-closure-diagnostic/v1' -or
            $runtimeClosure.qualification -ne 'DiagnosticOnly' -or $runtimeClosure.admission -ne 'NotAdmitted' -or
            $runtimeClosure.runId -ne $latestManifest.runId -or
            $runtimeClosure.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $runtimeClosure.cscInputCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
            $runtimeClosure.cscInputCaptureBytesSha256 -ne $latestManifest.cscInputs.sha256 -or
            $runtimeClosure.managedLoadObservationSha256 -ne $latestManifest.cscManagedAssemblyLoadObservation.sha256 -or
            $runtimeClosure.runtimeLoadJoinSha256 -ne $latestManifest.cscRuntimeLoadJoin.sha256 -or
            $runtimeClosure.cscLaunchObservationSha256 -ne $latestManifest.cscLaunchObservation.sha256 -or
            $runtimeClosure.targetInventorySha256 -ne $index.freshestAvailableRun.targetResolvedAnalyzerInventory.sha256 -or
            $runtimeClosure.roleReportSha256 -ne $index.freshestAvailableRun.analyzerPeRoleClassification.sha256 -or
            $runtimeClosure.cscChildPid -ne $latestManifest.cscManagedAssemblyLoadObservation.processId -or
            $runtimeClosure.status -ne 'Incomplete' -or $runtimeClosure.closureComplete -ne $false -or
            $runtimeClosure.sdkClosureComplete -ne $false -or $runtimeClosure.dependencyClosure -ne 'NotEstablished' -or
            $runtimeClosure.generatorCallbacks -ne 'NotEstablished' -or $runtimeClosure.acceptedZeroOutput -ne 'NotEstablished' -or
            $runtimeClosure.rootCount -ne 10 -or $runtimeClosure.reachableImageCount -ne 33 -or
            $runtimeClosure.joinedEdgeCount -ne 75 -or $runtimeClosure.binderEventCount -ne 666 -or
            $runtimeClosure.rehashedLoadedImageCount -ne 49 -or @($runtimeClosure.loadedImages).Count -ne 49 -or
            @($runtimeClosure.events).Count -ne 666 -or @($runtimeClosure.analyzerRoots).Count -ne 10 -or
            @($runtimeClosure.incompleteReasons).Count -ne $index.freshestAvailableRun.runtimeBindingClosure.incompleteReasonCount -or
            $closureInput.analyzers.Count -ne 10 -or $closureLoad.truncated -ne $false -or
            $closureLoad.binderEventsTruncated -ne $false -or
            $closureJoin.observationSha256 -ne $runtimeClosure.managedLoadObservationSha256 -or
            $closureRole.runManifestSha256 -ne $runtimeClosure.runManifestSha256) {
            throw 'Freshest-run runtime binding graph pins, same-run joins, or incomplete diagnostic status changed.'
        }
        if (@($runtimeClosure.loadedImages | Where-Object { $_.byteHashVerified -ne $true -or $_.metadataIdentityVerified -ne $true }).Count -ne 0 -or
            @($runtimeClosure.analyzerRoots | Where-Object { $_.exactTargetInventoryJoin -ne $true }).Count -ne 0 -or
            @($runtimeClosure.incompleteReasons | Where-Object { $_ -like 'AnalyzerRoleAmbiguous:*' }).Count -lt 1 -or
            @($runtimeClosure.incompleteReasons | Where-Object { $_ -like 'UnattributedReachableBind:*' }).Count -lt 1 -or
            @($runtimeClosure.incompleteReasons | Where-Object { $_ -like 'FailedReachableBindOrProbe:*' }).Count -lt 1) {
            throw 'Freshest-run runtime binding graph no longer demonstrates exact loaded-image checks and explicit closure gaps.'
        }
        $unmatchedRuntimeImages = @($runtimeClosure.loadedImages | Where-Object {
            $image = $_
            @($closureLoad.assemblies | Where-Object {
                $_.identity -ceq $image.identity -and $_.location -ceq $image.observedPath -and
                $_.fileByteLength -eq $image.byteLength -and $_.fileSha256 -ceq $image.sha256 -and
                [string]$_.loadContextName -ceq [string]$image.loadedImageAlc
            }).Count -ne 1
        })
        $unmatchedRuntimeEvents = @()
        for ($eventIndex = 0; $eventIndex -lt $closureLoad.binderEvents.Count; $eventIndex++) {
            $rawEvent = $closureLoad.binderEvents[$eventIndex]
            $graphEvent = $runtimeClosure.events[$eventIndex]
            $payload = @{}
            for ($payloadIndex = 0; $payloadIndex -lt $rawEvent.payloadNames.Count; $payloadIndex++) {
                $payload[[string]$rawEvent.payloadNames[$payloadIndex]] = [string]$rawEvent.payloadValues[$payloadIndex]
            }
            $rawSuccess = $false
            if ($rawEvent.eventId -eq 291) { $rawSuccess = $payload.Success -eq 'True' }
            elseif ($rawEvent.eventId -eq 292) { $rawSuccess = $payload.Result -eq '0' }
            if ($graphEvent.EventIndex -ne $eventIndex -or $graphEvent.EventId -ne $rawEvent.eventId -or
                $graphEvent.EventName -cne $rawEvent.eventName -or
                $graphEvent.RequesterIdentity -cne [string]$payload.RequestingAssembly -or
                $graphEvent.RequesterEventLoadContext -cne [string]$payload.RequestingAssemblyLoadContext -or
                $graphEvent.RequestedIdentity -cne [string]$payload.AssemblyName -or
                $graphEvent.EventLoadContext -cne [string]$payload.AssemblyLoadContext -or
                $graphEvent.Success -ne $rawSuccess -or
                $graphEvent.ResultIdentity -cne [string]$payload.ResultAssemblyName -or
                $graphEvent.ResultPath -cne [string]$payload.ResultAssemblyPath) {
                $unmatchedRuntimeEvents += $eventIndex
            }
        }
        $invalidRuntimeEdges = @($runtimeClosure.edges | Where-Object {
            $edge = $_
            $matchingBinds = @($closureLoad.binderEvents | Where-Object {
                if ($_.eventId -ne 291 -or $_.eventName -cne 'AssemblyLoadStop') { return $false }
                $payload = @{}
                for ($i = 0; $i -lt $_.payloadNames.Count; $i++) { $payload[[string]$_.payloadNames[$i]] = [string]$_.payloadValues[$i] }
                $payload.Success -eq 'True' -and
                    ([string]$payload.RequestingAssembly).Replace(', ', ',') -ceq ([string]$edge.RequesterIdentity).Replace(', ', ',') -and
                    $payload.RequestingAssemblyLoadContext -ceq $edge.RequesterEventLoadContext -and
                    $payload.AssemblyName -ceq $edge.RequestedIdentity -and
                    ([string]$edge.MetadataReferenceIdentity).Replace(', ', ',') -ceq ([string]$edge.RequestedIdentity).Replace(', ', ',') -and
                    $payload.ResultAssemblyName -ceq $edge.ResolvedIdentity -and
                    $payload.ResultAssemblyPath -ceq $edge.ResolvedPath -and
                    $payload.AssemblyLoadContext -ceq $edge.EventResultLoadContext
            })
            $matchingImage = @($closureLoad.assemblies | Where-Object {
                ([string]$_.identity).Replace(', ', ',') -ceq ([string]$edge.ResolvedImageIdentity).Replace(', ', ',') -and $_.location -ceq $edge.ResolvedImagePath -and
                $_.fileByteLength -eq $edge.ResolvedByteLength -and $_.fileSha256 -ceq $edge.ResolvedSha256 -and
                [string]$_.loadContextName -ceq [string]$edge.ResolvedImageLoadContext
            })
            $matchingBinds.Count -ne $edge.SuccessfulEventCount -or $matchingImage.Count -ne 1 -or
                $edge.RequesterContextMatched -ne $true
        })
        if ($unmatchedRuntimeImages.Count -ne 0 -or $unmatchedRuntimeEvents.Count -ne 0 -or $invalidRuntimeEdges.Count -ne 0) {
            throw 'Freshest-run runtime binding graph rows no longer exactly match raw AssemblyLoad/binder observations.'
        }
        Write-Host 'Freshest-run CLR graph pin verified: 49/49 loaded files rehashed, 75 joined edges, 666 events; closure remains Incomplete/NotEstablished and NotAdmitted.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'runtimeBindingObservation') {
        $bindingPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.runtimeBindingObservation 'Freshest-run CLR binder event observation'
        $binding = Get-Content -LiteralPath $bindingPath -Raw | ConvertFrom-Json
        if ($binding.schema -ne 'circuitweave.8080-csc-binding-event-observation/v1' -or
            $binding.qualification -ne 'DiagnosticOnly' -or $binding.admission -ne 'NotAdmitted' -or
            $binding.runId -ne $latestManifest.runId -or
            $binding.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $binding.request.identity -ne 'System.Memory, Version=4.0.1.2, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51' -or
            $binding.request.requestingAssembly -ne 'Microsoft.CodeAnalysis.NetAnalyzers, Version=11.0.100.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35' -or
            $binding.request.resolvedIdentity -ne 'System.Memory, Version=11.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51' -or
            $binding.request.resolutionEventLoadContext -notmatch 'AnalyzerAssemblyLoader\+DirectoryLoadContext' -or
            $binding.request.resolvedAssemblyObservedLoadContext -ne 'Default' -or
            $binding.request.contextInterpretation -notmatch 'separate Assembly.Load inventory' -or
            $binding.request.success -ne $true -or $binding.request.resolvedImageSha256 -notmatch '^[0-9a-f]{64}$' -or
            $binding.limits -notcontains 'This covers one observed edge only; it is not complete transitive analyzer closure, full SDK closure, or an authenticated observation.' -or
            $index.freshestAvailableRun.runtimeBindingObservation.sdkClosureComplete -ne $false) {
            throw 'Freshest-run CLR binder event observation is not pinned or its diagnostic-only limits changed.'
        }
        Write-Host 'Freshest-run CLR binder event verified for one NetAnalyzers System.Memory request; SDK closure remains false.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'hardwareBridgeOutputJoin') {
        $outputJoinPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.hardwareBridgeOutputJoin 'Freshest-run HardwareBridge output receipt join'
        $outputJoin = Get-Content -LiteralPath $outputJoinPath -Raw | ConvertFrom-Json
        if ($outputJoin.schema -ne 'circuitweave.8080-hardwarebridge-output-join-researchonly/v1' -or
            $outputJoin.qualification -ne 'DiagnosticOnly' -or $outputJoin.admission -ne 'NotAdmitted' -or
            $outputJoin.runId -ne $latestManifest.runId -or
            $outputJoin.runManifest.sha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $outputJoin.join.result -ne 'Passed' -or $outputJoin.join.exitCode -ne 0 -or
            $outputJoin.join.generatedFiles -ne 0 -or $outputJoin.join.acceptedZeroOutput -ne 'NotEstablished' -or
            $outputJoin.probe.generatedOutputReceiptSha256 -ne $latestManifest.generatedOutputCapture.receipt.sha256 -or
            $outputJoin.limits -notcontains 'HB receipt is unsigned DiagnosticOnly/NotAdmitted.' -or
            $outputJoin.limits -notcontains 'The HB v1 receipt carries child PID but no child creation FILETIME; caller supplies the run binding.' -or
            $index.freshestAvailableRun.hardwareBridgeOutputJoin.acceptedZeroOutput -ne 'NotEstablished') {
            throw 'Freshest-run HardwareBridge output receipt join pins or limitations changed.'
        }
        Write-Host 'Freshest-run HardwareBridge output receipt joined to AppContainer child/run pins; accepted zero-output remains NotEstablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerInvocationCrosswalk') {
        $invocationCrosswalkPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.analyzerInvocationCrosswalk 'Freshest-run Csc analyzer invocation crosswalk'
        $invocationCrosswalk = Get-Content -LiteralPath $invocationCrosswalkPath -Raw | ConvertFrom-Json
        $crosswalkCscPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run invocation Csc inputs'
        $crosswalkCsc = Get-Content -LiteralPath $crosswalkCscPath -Raw | ConvertFrom-Json
        $crosswalkRolePath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.analyzerPeRoleClassification 'Freshest-run invocation PE-role report'
        $crosswalkRole = Get-Content -LiteralPath $crosswalkRolePath -Raw | ConvertFrom-Json
        $expectedInvocation = $index.freshestAvailableRun.analyzerInvocationCrosswalk
        if ($invocationCrosswalk.schema -ne 'circuitweave.csharp-hls-csc-analyzer-invocation-crosswalk-diagnostic/v1' -or
            $invocationCrosswalk.qualification -ne 'DiagnosticOnly' -or $invocationCrosswalk.admission -ne 'NotAdmitted' -or
            $invocationCrosswalk.status -ne 'Incomplete' -or $invocationCrosswalk.runId -ne $latestManifest.runId -or
            $invocationCrosswalk.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $invocationCrosswalk.cscInputCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
            $invocationCrosswalk.targetInventorySha256 -ne $index.freshestAvailableRun.targetResolvedAnalyzerInventory.sha256 -or
            $invocationCrosswalk.roleReportSha256 -ne $index.freshestAvailableRun.analyzerPeRoleClassification.sha256 -or
            $invocationCrosswalk.cscAnalyzerRowsCoverage -ne 'Complete' -or
            $invocationCrosswalk.evaluatedProjectAnalyzerCoverage -ne 'Incomplete' -or
            $invocationCrosswalk.dependencyClosure -ne 'NotEstablished' -or $invocationCrosswalk.sdkClosureComplete -ne $false -or
            $invocationCrosswalk.cscAnalyzerRootCount -ne 10 -or $invocationCrosswalk.rootsMatchedToEvaluatedAnalyzerInputs -ne 2 -or
            $invocationCrosswalk.rootsMatchedToEvaluatedDependencyInputs -ne 0 -or
            $invocationCrosswalk.rootsMissingFromEvaluatedGeneratorInputs -ne 8 -or
            $invocationCrosswalk.rootsMissingFromRoleCorrectEvaluatedInputs -ne 9 -or
            $invocationCrosswalk.unknownPeRoleCount -ne 6 -or $invocationCrosswalk.ambiguousRootMappingCount -ne 0 -or
            $expectedInvocation.qualification -ne 'DiagnosticOnly' -or $expectedInvocation.admission -ne 'NotAdmitted' -or
            $expectedInvocation.sdkClosureComplete -ne $false -or @($invocationCrosswalk.rows).Count -ne 10 -or
            @($crosswalkCsc.analyzers).Count -ne 10 -or @($crosswalkRole.rows).Count -ne 10) {
            throw 'Freshest-run Csc analyzer invocation crosswalk pins or incomplete diagnostic fields changed.'
        }
        $unmatchedInvocationRows = @()
        for ($invocationIndex = 0; $invocationIndex -lt 10; $invocationIndex++) {
            $invocationRow = $invocationCrosswalk.rows[$invocationIndex]
            $cscRow = $crosswalkCsc.analyzers[$invocationIndex]
            $roleRow = $crosswalkRole.rows[$invocationIndex]
            if ($invocationRow.ordinal -ne $invocationIndex -or $roleRow.ordinal -ne $invocationIndex -or
                $invocationRow.cscPath -cne $cscRow.Path -or $invocationRow.byteLength -ne $cscRow.bytes -or
                $invocationRow.sha256 -cne $cscRow.Sha256 -or $invocationRow.cscPath -cne $roleRow.cscPath -or
                $invocationRow.byteLength -ne $roleRow.byteLength -or $invocationRow.sha256 -cne $roleRow.sha256 -or
                $invocationRow.peRole -cne $roleRow.independentPeRole -or
                $invocationRow.peRoleReason -cne $roleRow.independentPeReason) { $unmatchedInvocationRows += $invocationIndex }
        }
        if ($unmatchedInvocationRows.Count -ne 0) { throw 'Invocation crosswalk rows do not exactly join Csc and PE-role rows by ordinal/path/bytes.' }
        Write-Host 'Freshest-run Csc invocation crosswalk verified: 10 exact roots, 2 evaluated matches, 8 missing roots, 6 Unknown roles; closure remains NotEstablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerLoadOutputJoin') {
        $loadOutputJoinPin = $index.freshestAvailableRun.analyzerLoadOutputJoin
        $loadOutputJoinPath = Assert-FilePin $latestCoreRoot $loadOutputJoinPin 'Freshest-run analyzer load/output join'
        $loadOutputJoin = Get-Content -LiteralPath $loadOutputJoinPath -Raw | ConvertFrom-Json
        $loadOutputJoinTestPath = Assert-FilePin $latestCoreRoot $loadOutputJoinPin.focusedTestLog 'Freshest-run analyzer load/output join focused test log'
        $loadOutputJoinTest = Get-Content -LiteralPath $loadOutputJoinTestPath -Raw
        $loadOutputJoinCscPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run analyzer load/output join Csc inputs'
        $loadOutputJoinCsc = Get-Content -LiteralPath $loadOutputJoinCscPath -Raw | ConvertFrom-Json
        $loadOutputJoinRows = @($loadOutputJoin.LoadedAnalyzerImages)
        $loadOutputJoinCscRows = @($loadOutputJoinCsc.analyzers)
        if ($loadOutputJoin.schema -ne 'circuitweave.csc-analyzer-load-output-join-diagnostic/v1' -or
            $loadOutputJoin.Qualification -ne 'DiagnosticOnly' -or $loadOutputJoin.Admission -ne 'NotAdmitted' -or
            $loadOutputJoin.RunId -ne $latestManifest.runId -or $loadOutputJoin.RunId -ne $loadOutputJoinPin.runId -or
            $loadOutputJoin.CscProcessId -ne $loadOutputJoinPin.cscProcessId -or
            $loadOutputJoin.AnalyzerInputCount -ne 10 -or $loadOutputJoin.LoadedAnalyzerImageCount -ne 10 -or
            $loadOutputJoinPin.qualification -ne 'DiagnosticOnly' -or $loadOutputJoinPin.admission -ne 'NotAdmitted' -or
            $loadOutputJoinPin.analyzerInputCount -ne 10 -or $loadOutputJoinPin.loadedAnalyzerImageCount -ne 10 -or
            $loadOutputJoinRows.Count -ne 10 -or $loadOutputJoinCscRows.Count -ne 10 -or
            $loadOutputJoin.ClaimLimits -notmatch 'GeneratorCallbackObservation=NotEstablished' -or
            $loadOutputJoin.ClaimLimits -notmatch 'AcceptedZeroOutput=NotEstablished' -or
            $loadOutputJoin.ClaimLimits -notmatch 'Assembly.Location file bytes, not mapped images' -or
            $loadOutputJoin.ClaimLimits -notmatch 'PID only, no creation time' -or
            $loadOutputJoin.ClaimLimits -notmatch 'FilesystemNotReobservedAfterCapture' -or
            $loadOutputJoin.ClaimLimits -notmatch 'OutputInventoryProfile=empty only;nonempty receipts unsupported by this reader' -or
            @($loadOutputJoinPin.claimLimits).Count -ne 6 -or
            $loadOutputJoinTest -notmatch 'PASS exact run diagnostic join: 10/10 analyzer image hashes matched Csc Assembly.Location observations' -or
            $loadOutputJoinTest -notmatch 'callback/accepted-zero-output remain NotEstablished') {
            throw 'Freshest-run analyzer load/output join report, test log, or DiagnosticOnly limits changed.'
        }
        $unmatchedLoadOutputRows = @()
        foreach ($cscRow in $loadOutputJoinCscRows) {
            $joinedRows = @($loadOutputJoinRows | Where-Object { $_.CscRelativePath -ceq $cscRow.Path })
            if ($joinedRows.Count -ne 1 -or $joinedRows[0].ByteLength -ne $cscRow.bytes -or
                $joinedRows[0].Sha256 -cne $cscRow.Sha256 -or @($joinedRows[0].ObservedAssemblyIdentities).Count -lt 1) {
                $unmatchedLoadOutputRows += $cscRow.Path
            }
        }
        $uniqueLoadOutputPaths = @($loadOutputJoinRows | ForEach-Object { $_.CscRelativePath } | Sort-Object -Unique).Count
        if ($unmatchedLoadOutputRows.Count -ne 0 -or
            $uniqueLoadOutputPaths -ne 10) {
            throw 'Freshest-run analyzer load/output join does not exactly cover ten Csc roots by path/length/SHA.'
        }
        Write-Host 'Freshest-run analyzer load/output join verified: 10/10 analyzer file-byte hashes match Assembly.Location observations; callbacks/accepted zero-output remain NotEstablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerPeRoleSetV2') {
        $roleSetPin = $index.freshestAvailableRun.analyzerPeRoleSetV2
        $roleSetPath = Assert-FilePin $latestCoreRoot $roleSetPin.report 'Freshest-run analyzer PE role-set v2 report'
        $roleSet = Get-Content -LiteralPath $roleSetPath -Raw | ConvertFrom-Json
        $roleSetTestPath = Assert-FilePin $latestCoreRoot $roleSetPin.focusedTestLog 'Freshest-run analyzer PE role-set v2 test log'
        $roleSetTest = Get-Content -LiteralPath $roleSetTestPath -Raw
        $roleSetRows = @($roleSet.rows)
        $dualRoleRows = @($roleSetRows | Where-Object { @($_.Roles).Count -eq 2 })
        if ($roleSet.schema -ne 'circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1' -or
            $roleSet.qualification -ne 'DiagnosticOnly' -or $roleSet.admission -ne 'NotAdmitted' -or
            $roleSet.runId -ne $latestManifest.runId -or $roleSet.runId -ne $roleSetPin.runId -or
            $roleSet.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $roleSet.cscInputCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
            $roleSet.runtimeBindingClosureSha256 -ne $index.freshestAvailableRun.runtimeBindingClosure.sha256 -or
            $roleSet.roleReportSha256 -ne $index.freshestAvailableRun.analyzerPeRoleClassification.sha256 -or
            $roleSet.managedLoadObservationSha256 -ne $latestManifest.cscManagedAssemblyLoadObservation.sha256 -or
            $roleSet.pinnedRuntimeImages -ne 49 -or $roleSet.observedAliasCount -ne 18 -or
            $roleSet.completeRoleCount -ne 0 -or $roleSet.partialRoleCount -ne 9 -or
            $roleSet.unknownRoleCount -ne 1 -or $roleSet.refusedCount -ne 0 -or
            $roleSetRows.Count -ne 10 -or $dualRoleRows.Count -ne 4 -or
            $roleSetPin.qualification -ne 'DiagnosticOnly' -or $roleSetPin.admission -ne 'NotAdmitted' -or
            $roleSetPin.completeRoleCount -ne 0 -or $roleSetPin.partialRoleCount -ne 9 -or
            $roleSetPin.unknownRoleCount -ne 1 -or $roleSetPin.dualRoleRootCount -ne 4 -or
            $roleSetPin.pinnedRuntimeImages -ne 49 -or $roleSetPin.observedAliasCount -ne 18 -or
            @($roleSet.claimLimits).Count -ne 5 -or
            $roleSet.claimLimits -notcontains 'The runtime closure report itself remains incomplete and does not establish generator callbacks or accepted zero-output.' -or
            $roleSetTest -notmatch 'PASS exact-run role-set diagnostic run=20261208T135056703Z-3108c7684ad5480b90d37dff18d60730 images=49 aliases=18 complete=0 partial=9 unknown=1 refused=0') {
            throw 'Freshest-run PE role-set report/test pins or partial diagnostic fields changed.'
        }
        Write-Host 'Freshest-run PE role-set verified: 9 Partial, 1 Unknown, 4 dual-role roots; no closure/callback/output/admission claim.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerPeRoleSetV3') {
        $roleSetV3Pin = $index.freshestAvailableRun.analyzerPeRoleSetV3
        $roleSetV3Path = Assert-FilePin $latestCoreRoot $roleSetV3Pin.report 'Freshest-run analyzer PE role-set v3 diagnostic report'
        $roleSetV3 = Get-Content -LiteralPath $roleSetV3Path -Raw | ConvertFrom-Json
        $roleSetV3LogPath = Assert-FilePin $latestCoreRoot $roleSetV3Pin.focusedTestLog 'Freshest-run analyzer PE role-set v3 exact-run log'
        $roleSetV3Log = Get-Content -LiteralPath $roleSetV3LogPath -Raw
        $roleSetV3SyntheticPath = Assert-FilePin $latestCoreRoot $roleSetV3Pin.syntheticTestLog 'Freshest-run analyzer PE role-set v3 synthetic test log'
        $roleSetV3SyntheticLog = Get-Content -LiteralPath $roleSetV3SyntheticPath -Raw
        $roleSetV3IndependentPath = Assert-FilePin $latestCoreRoot $roleSetV3Pin.independentRecheckLog 'Freshest-run analyzer PE role-set v3 independent recheck log'
        $roleSetV3IndependentLog = Get-Content -LiteralPath $roleSetV3IndependentPath -Raw
        $roleSetV3Rows = @($roleSetV3.rows)
        $roleSetV3Truncated = @($roleSetV3Rows | Where-Object { $_.UnresolvedEdgesTruncated -eq $true })
        $roleSetV3EdgeCount = 0
        foreach ($roleSetV3Row in $roleSetV3Rows) { $roleSetV3EdgeCount += @($roleSetV3Row.UnresolvedEdges).Count }
        if ($roleSetV3.schema -ne 'circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1' -or
            $roleSetV3.qualification -ne 'DiagnosticOnly' -or $roleSetV3.admission -ne 'NotAdmitted' -or
            $roleSetV3.runId -ne $latestManifest.runId -or $roleSetV3.runId -ne $roleSetV3Pin.runId -or
            $roleSetV3.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $roleSetV3.cscInputCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
            $roleSetV3.runtimeBindingClosureSha256 -ne $index.freshestAvailableRun.runtimeBindingClosure.sha256 -or
            $roleSetV3.roleReportSha256 -ne $index.freshestAvailableRun.analyzerPeRoleClassification.sha256 -or
            $roleSetV3.managedLoadObservationSha256 -ne $latestManifest.cscManagedAssemblyLoadObservation.sha256 -or
            $roleSetV3Rows.Count -ne 10 -or $roleSetV3.pinnedRuntimeImages -ne 49 -or $roleSetV3.observedAliasCount -ne 18 -or
            $roleSetV3.completeRoleCount -ne 0 -or $roleSetV3.partialRoleCount -ne 9 -or
            $roleSetV3.unknownRoleCount -ne 1 -or $roleSetV3.refusedCount -ne 0 -or
            $roleSetV3Truncated.Count -ne 1 -or $roleSetV3Pin.truncatedRootCount -ne 1 -or
            $roleSetV3Pin.maximumEdgesPerRoot -ne 512 -or $roleSetV3EdgeCount -le 0 -or
            @($roleSetV3.claimLimits).Count -ne 6 -or
            $roleSetV3.claimLimits -notcontains 'Unresolved metadata edges are bounded to 512 per root row; truncation is explicit and never clears unresolved status.' -or
            $roleSetV3Pin.qualification -ne 'DiagnosticOnly' -or $roleSetV3Pin.admission -ne 'NotAdmitted' -or
            $roleSetV3Log -notmatch 'PASS exact-run role-set diagnostic run=20261208T135056703Z-3108c7684ad5480b90d37dff18d60730 images=49 aliases=18 complete=0 partial=9 unknown=1 refused=0') {
            throw 'Freshest-run PE role-set v3 pins, edge diagnostics, truncation bound, or conservative statuses changed.'
        }
        if ($roleSetV3SyntheticLog -notmatch 'PASS multi-role PE classifier v2' -or
            $roleSetV3IndependentLog -notmatch 'PASS v3 report pin and exact-run joins bytes=658129 sha256=e357c3c81c996268ff36649a4eb6e82d3de0940f0ae988d044ec620171378d3f roots=10 unresolvedEdges=1466 truncatedRoots=1 maxRootEdges=512 statuses=0/9/1') {
            throw 'Freshest-run PE role-set v3 focused tests or independent pin recheck changed.'
        }
        Write-Host "Freshest-run PE role-set v3 verified: 9 Partial, 1 Unknown, $roleSetV3EdgeCount bounded unresolved edges; one root truncated at 512, no admission claim."
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerPeRoleSetV4') {
        $roleSetV4Pin = $index.freshestAvailableRun.analyzerPeRoleSetV4
        $roleSetV4Path = Assert-FilePin $latestCoreRoot $roleSetV4Pin.report 'Freshest-run analyzer PE role-set v4 diagnostic report'
        $roleSetV4 = Get-Content -LiteralPath $roleSetV4Path -Raw | ConvertFrom-Json
        $roleSetV4SeedPath = Assert-FilePin $latestCoreRoot $roleSetV4Pin.edgeSeedReport 'Freshest-run analyzer PE role-set v4 unresolved-edge seed'
        $roleSetV4Seed = Get-Content -LiteralPath $roleSetV4SeedPath -Raw | ConvertFrom-Json
        $roleSetV4LogPath = Assert-FilePin $latestCoreRoot $roleSetV4Pin.exactRunLog 'Freshest-run analyzer PE role-set v4 exact-run log'
        $roleSetV4Log = Get-Content -LiteralPath $roleSetV4LogPath -Raw
        $roleSetV4SyntheticPath = Assert-FilePin $latestCoreRoot $roleSetV4Pin.syntheticTestLog 'Freshest-run analyzer PE role-set v4 synthetic test log'
        $roleSetV4SyntheticLog = Get-Content -LiteralPath $roleSetV4SyntheticPath -Raw
        $roleSetV4IndependentPath = Assert-FilePin $latestCoreRoot $roleSetV4Pin.independentRecheckLog 'Freshest-run analyzer PE role-set v4 independent recheck log'
        $roleSetV4IndependentLog = Get-Content -LiteralPath $roleSetV4IndependentPath -Raw
        $roleSetV4Rows = @($roleSetV4.rows)
        $roleSetV4Truncated = @($roleSetV4Rows | Where-Object { $_.UnresolvedEdgesTruncated -eq $true })
        $roleSetV4EdgeCount = 0
        $roleSetV4MissingCount = 0
        foreach ($roleSetV4Row in $roleSetV4Rows) {
            $roleSetV4Edges = @($roleSetV4Row.UnresolvedEdges)
            $roleSetV4EdgeCount += $roleSetV4Edges.Count
            $roleSetV4MissingCount += @($roleSetV4Edges | Where-Object { $_.Reason -eq 'MissingExactImage' }).Count
        }
        if ($roleSetV4.schema -ne 'circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1' -or
            $roleSetV4.qualification -ne 'DiagnosticOnly' -or $roleSetV4.admission -ne 'NotAdmitted' -or
            $roleSetV4.runId -ne $latestManifest.runId -or $roleSetV4.runId -ne $roleSetV4Pin.runId -or
            $roleSetV4.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $roleSetV4.cscInputCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
            $roleSetV4.runtimeBindingClosureSha256 -ne $index.freshestAvailableRun.runtimeBindingClosure.sha256 -or
            $roleSetV4.roleReportSha256 -ne $index.freshestAvailableRun.analyzerPeRoleClassification.sha256 -or
            $roleSetV4.unresolvedEdgeSeedReportSha256 -ne $roleSetV4Pin.edgeSeedReport.sha256 -or
            $roleSetV4Seed.runId -ne $roleSetV4.runId -or
            $roleSetV4Seed.runManifestSha256 -ne $roleSetV4.runManifestSha256 -or
            $roleSetV4Seed.cscInputCaptureSha256 -ne $roleSetV4.cscInputCaptureSha256 -or
            $roleSetV4Rows.Count -ne 10 -or $roleSetV4.pinnedRuntimeImages -ne 49 -or
            $roleSetV4.observedAliasCount -ne 28 -or $roleSetV4.roleReportAliasCount -ne 18 -or
            $roleSetV4.closureGraphAliasCount -ne 10 -or $roleSetV4.unresolvedMissingAliasPairCount -ne 15 -or
            $roleSetV4.completeRoleCount -ne 0 -or $roleSetV4.partialRoleCount -ne 9 -or
            $roleSetV4.unknownRoleCount -ne 1 -or $roleSetV4.refusedCount -ne 0 -or
            $roleSetV4EdgeCount -ne 1466 -or $roleSetV4MissingCount -ne 156 -or
            $roleSetV4Truncated.Count -ne 1 -or @($roleSetV4Truncated[0].UnresolvedEdges).Count -ne 512 -or
            $roleSetV4Pin.totalUnresolvedEdges -ne 1466 -or $roleSetV4Pin.remainingMissingExactImageEdges -ne 156 -or
            $roleSetV4Pin.maximumAliasCount -ne 64 -or $roleSetV4Pin.qualification -ne 'DiagnosticOnly' -or
            $roleSetV4Pin.admission -ne 'NotAdmitted' -or @($roleSetV4.claimLimits).Count -ne 7 -or
            $roleSetV4.claimLimits -notcontains 'The merged alias set adds only closure graph event-291 requester/request pairs present in unresolved MissingExactImage metadata edges; each target path, identity, byte length and SHA-256 must match one exact re-read closure image.' -or
            $roleSetV4Log -notmatch 'PASS exact-run role-set diagnostic run=20261208T135056703Z-3108c7684ad5480b90d37dff18d60730 images=49 aliases=28 complete=0 partial=9 unknown=1 refused=0' -or
            $roleSetV4SyntheticLog -notmatch 'PASS multi-role PE classifier v2' -or
            $roleSetV4IndependentLog -notmatch 'PASS exact-run v4 pin/join bytes=658675 sha256=2aed95462020fbba8ad518fe9d81b3d913bfc68209e6e3d3ea05d93411480092 seedSha256=e357c3c81c996268ff36649a4eb6e82d3de0940f0ae988d044ec620171378d3f aliases=28 \(18 role-report \+ 10 closure\); unresolved candidate pairs=15; edges=1466; MissingExactImage=156; truncated=1x512; statuses=0/9/1') {
            throw 'Freshest-run PE role-set v4 pins, seed binding, focused aliases, unresolved-edge reduction, truncation or conservative statuses changed.'
        }
        Write-Host 'Freshest-run PE role-set v4 verified: 10 exact event aliases were added to 18; MissingExactImage edges fell to 156, with 9 Partial and 1 Unknown unchanged.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerPeRoleSetV5') {
        $roleSetV5Pin = $index.freshestAvailableRun.analyzerPeRoleSetV5
        $roleSetV5Path = Assert-FilePin $latestCoreRoot $roleSetV5Pin.report 'Freshest-run analyzer PE role-set v5 diagnostic report'
        $roleSetV5 = Get-Content -LiteralPath $roleSetV5Path -Raw | ConvertFrom-Json
        $roleSetV5SeedPath = Assert-FilePin $latestCoreRoot $roleSetV5Pin.edgeSeedReport 'Freshest-run analyzer PE role-set v5 edge seed'
        $roleSetV5Seed = Get-Content -LiteralPath $roleSetV5SeedPath -Raw | ConvertFrom-Json
        $roleSetV5LogPath = Assert-FilePin $latestCoreRoot $roleSetV5Pin.exactRunLog 'Freshest-run analyzer PE role-set v5 exact-run log'
        $roleSetV5Log = Get-Content -LiteralPath $roleSetV5LogPath -Raw
        $roleSetV5SyntheticPath = Assert-FilePin $latestCoreRoot $roleSetV5Pin.syntheticTestLog 'Freshest-run analyzer PE role-set v5 synthetic test log'
        $roleSetV5SyntheticLog = Get-Content -LiteralPath $roleSetV5SyntheticPath -Raw
        $roleSetV5IndependentPath = Assert-FilePin $latestCoreRoot $roleSetV5Pin.independentRecheckLog 'Freshest-run analyzer PE role-set v5 independent recheck log'
        $roleSetV5IndependentLog = Get-Content -LiteralPath $roleSetV5IndependentPath -Raw
        $roleSetV5Rows = @($roleSetV5.rows)
        $roleSetV5Truncated = @($roleSetV5Rows | Where-Object { $_.UnresolvedEdgesTruncated -eq $true })
        $roleSetV5EdgeCount = 0
        $roleSetV5MissingCount = 0
        $roleSetV5DecodedTypeSpecCount = 0
        $roleSetV5NestedUnsupportedCount = 0
        $roleSetV5TypeSpecUnsupportedCount = 0
        foreach ($roleSetV5Row in $roleSetV5Rows) {
            $roleSetV5Edges = @($roleSetV5Row.UnresolvedEdges)
            $roleSetV5EdgeCount += $roleSetV5Edges.Count
            $roleSetV5MissingCount += @($roleSetV5Edges | Where-Object { $_.Reason -eq 'MissingExactImage' }).Count
            $roleSetV5DecodedTypeSpecCount += $roleSetV5Row.DecodedGenericTypeSpecificationCount
            $roleSetV5NestedUnsupportedCount += @($roleSetV5Edges | Where-Object { $_.Reason -eq 'NestedScopeUnsupported' }).Count
            $roleSetV5TypeSpecUnsupportedCount += @($roleSetV5Edges | Where-Object {
                $_.Reason -in @('UnsupportedTypeSpecificationForm', 'TypeSpecificationSignatureLimit')
            }).Count
        }
        if ($roleSetV5.schema -ne 'circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1' -or
            $roleSetV5.qualification -ne 'DiagnosticOnly' -or $roleSetV5.admission -ne 'NotAdmitted' -or
            $roleSetV5.runId -ne $latestManifest.runId -or $roleSetV5.runId -ne $roleSetV5Pin.runId -or
            $roleSetV5.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $roleSetV5.cscInputCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
            $roleSetV5.runtimeBindingClosureSha256 -ne $index.freshestAvailableRun.runtimeBindingClosure.sha256 -or
            $roleSetV5.roleReportSha256 -ne $index.freshestAvailableRun.analyzerPeRoleClassification.sha256 -or
            $roleSetV5.unresolvedEdgeSeedReportSha256 -ne $roleSetV5Pin.edgeSeedReport.sha256 -or
            $roleSetV5Seed.runId -ne $roleSetV5.runId -or
            $roleSetV5Seed.runManifestSha256 -ne $roleSetV5.runManifestSha256 -or
            $roleSetV5Seed.cscInputCaptureSha256 -ne $roleSetV5.cscInputCaptureSha256 -or
            $roleSetV5Rows.Count -ne 10 -or $roleSetV5.pinnedRuntimeImages -ne 49 -or
            $roleSetV5.observedAliasCount -ne 28 -or $roleSetV5.roleReportAliasCount -ne 18 -or
            $roleSetV5.closureGraphAliasCount -ne 10 -or $roleSetV5.unresolvedMissingAliasPairCount -ne 15 -or
            $roleSetV5.completeRoleCount -ne 0 -or $roleSetV5.partialRoleCount -ne 9 -or
            $roleSetV5.unknownRoleCount -ne 1 -or $roleSetV5.refusedCount -ne 0 -or
            $roleSetV5EdgeCount -ne 1461 -or $roleSetV5MissingCount -ne 160 -or
            $roleSetV5DecodedTypeSpecCount -ne 740 -or $roleSetV5NestedUnsupportedCount -ne 0 -or
            $roleSetV5TypeSpecUnsupportedCount -ne 0 -or $roleSetV5Truncated.Count -ne 1 -or
            @($roleSetV5Truncated[0].UnresolvedEdges).Count -ne 512 -or
            $roleSetV5Pin.totalUnresolvedEdges -ne 1461 -or $roleSetV5Pin.remainingMissingExactImageEdges -ne 160 -or
            $roleSetV5Pin.maximumAliasCount -ne 64 -or $roleSetV5Pin.maximumTypeSpecificationSignatureBytes -ne 512 -or
            $roleSetV5Pin.qualification -ne 'DiagnosticOnly' -or $roleSetV5Pin.admission -ne 'NotAdmitted' -or
            @($roleSetV5.claimLimits).Count -ne 9 -or
            $roleSetV5.claimLimits -notcontains 'Only generic-instantiation TypeSpecifications with an exact TypeDef/TypeRef generic definition are lowered; signatures are capped at 512 bytes and all other forms remain unresolved.' -or
            $roleSetV5.claimLimits -notcontains 'Nested TypeReference scopes are followed only through a bounded parent chain ending at an exact AssemblyReference; unsupported scopes, namespace forms, cycles and depth overflow remain unresolved.' -or
            $roleSetV5Log -notmatch 'PASS exact-run role-set diagnostic run=20261208T135056703Z-3108c7684ad5480b90d37dff18d60730 images=49 aliases=28 complete=0 partial=9 unknown=1 refused=0' -or
            $roleSetV5SyntheticLog -notmatch 'PASS multi-role PE classifier v2' -or
            $roleSetV5IndependentLog -notmatch 'PASS exact-run v5 pin/join bytes=760000 sha256=5536cb5c205086786cfed918489986617e3f8638a6bee37be844c2e0dd78afd2 seedSha256=e357c3c81c996268ff36649a4eb6e82d3de0940f0ae988d044ec620171378d3f aliases=28 decodedGenericTypeSpecificationWalks=740; unresolvedEdges=1461; MissingExactImage=160; nestedScopeUnsupported=0; truncated=1x512; statuses=0/9/1') {
            throw 'Freshest-run PE role-set v5 pins, seed binding, generic TypeSpecification/nested TypeRef lowering, bounds or conservative statuses changed.'
        }
        Write-Host 'Freshest-run PE role-set v5 verified: 740 bounded generic TypeSpecification decodes, nested scope refusals cleared, 9 Partial and 1 Unknown unchanged.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'targetCscAnalyzerReconciliation') {
        $targetCscPin = $index.freshestAvailableRun.targetCscAnalyzerReconciliation
        $targetCscPath = Assert-FilePin $latestCoreRoot $targetCscPin.report 'Freshest-run target/Csc analyzer reconciliation report'
        $targetCsc = Get-Content -LiteralPath $targetCscPath -Raw | ConvertFrom-Json
        $targetCscTestPath = Assert-FilePin $latestCoreRoot $targetCscPin.focusedTestLog 'Freshest-run target/Csc reconciliation focused test log'
        $targetCscTest = Get-Content -LiteralPath $targetCscTestPath -Raw
        $targetCscInputPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run target/Csc reconciliation Csc inputs'
        $targetCscInputs = Get-Content -LiteralPath $targetCscInputPath -Raw | ConvertFrom-Json
        $targetCscRows = @($targetCsc.rows)
        $targetCscInputsRows = @($targetCscInputs.analyzers)
        if ($targetCsc.schema -ne 'circuitweave.csharp-hls-target-csc-analyzer-reconciliation/v1' -or
            $targetCsc.qualification -ne 'DiagnosticOnly' -or $targetCsc.admission -ne 'NotAdmitted' -or
            $targetCsc.runId -ne $latestManifest.runId -or $targetCsc.runId -ne $targetCscPin.runId -or
            $targetCsc.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $targetCsc.projectCaptureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $targetCsc.projectAssetsSha256 -ne $latestManifest.projectAssets.sha256 -or
            $targetCsc.cscInputCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
            $targetCsc.targetInventorySha256 -ne $index.freshestAvailableRun.targetResolvedAnalyzerInventory.sha256 -or
            $targetCsc.cscAnalyzerRootCount -ne 10 -or $targetCsc.targetAnalyzerRowCount -ne 11 -or
            $targetCsc.cscRootsWithByteMatches -ne 10 -or $targetCsc.cscRootsWithUniqueByteMatches -ne 9 -or
            $targetCsc.cscRootsWithSuffixPathMatches -ne 10 -or
            $targetCsc.restoreRequested -ne $false -or $targetCsc.coreCompileRequested -ne $false -or
            $targetCsc.cscRequested -ne $false -or $targetCsc.cscConsumption -ne 'NotEstablished' -or
            $targetCscRows.Count -ne 10 -or $targetCscInputsRows.Count -ne 10 -or
            $targetCscPin.qualification -ne 'DiagnosticOnly' -or $targetCscPin.admission -ne 'NotAdmitted' -or
            $targetCscPin.cscConsumption -ne 'NotEstablished' -or
            $targetCsc.claimLimits -notmatch 'No role, callback, dependency-closure, or admission claim is made\.' -or
            $targetCscTest -notmatch 'PASS target/Csc analyzer diagnostic reconciliation: roots=10/10 have SHA\+length matches, unique=9, suffixPath=10; CoreCompile/Csc not requested') {
            throw 'Freshest-run target/Csc analyzer reconciliation pins or diagnostic-only fields changed.'
        }
        $unmatchedTargetCscRows = @()
        for ($targetCscIndex = 0; $targetCscIndex -lt 10; $targetCscIndex++) {
            $targetCscRow = $targetCscRows[$targetCscIndex]
            $targetCscInputRow = $targetCscInputsRows[$targetCscIndex]
            if ($targetCscRow.CscRelativePath -cne $targetCscInputRow.Path -or
                $targetCscRow.ByteLength -ne $targetCscInputRow.bytes -or
                $targetCscRow.Sha256 -cne $targetCscInputRow.Sha256) {
                $unmatchedTargetCscRows += $targetCscIndex
            }
        }
        if ($unmatchedTargetCscRows.Count -ne 0) {
            throw 'Freshest-run target/Csc reconciliation rows no longer exactly match captured Csc analyzer paths/bytes.'
        }
        Write-Host 'Freshest-run target/Csc reconciliation verified: 10 roots, 11 rows, 10 byte and suffix matches, 9 unique bytes; no CoreCompile/Csc or consumption claim.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'hardwareBridgeRetainedAnalyzerCapture') {
        $hbRetained = $index.freshestAvailableRun.hardwareBridgeRetainedAnalyzerCapture
        $hbReceiptPath = Assert-FilePin $latestCoreRoot $hbRetained.receipt 'Freshest-run HardwareBridge retained analyzer receipt'
        $hbVerificationPath = Assert-FilePin $latestCoreRoot $hbRetained.verification 'Freshest-run Core retained analyzer verification'
        $hbReceipt = Get-Content -LiteralPath $hbReceiptPath -Raw | ConvertFrom-Json
        $hbVerification = Get-Content -LiteralPath $hbVerificationPath -Raw | ConvertFrom-Json
        $hbBundle = Split-Path -Parent $hbReceiptPath
        $hbRunManifestPath = Resolve-ContainedFile $hbBundle 'run-manifest.json' 'Retained analyzer copied run manifest'
        $hbCscPath = Resolve-ContainedFile $hbBundle 'csc-input-capture.json' 'Retained analyzer copied Csc inputs'
        $hbCrossPath = Resolve-ContainedFile $hbBundle 'analyzer-crosswalk.json' 'Retained analyzer copied Csc crosswalk'
        $hbResponsePath = Resolve-ContainedFile $hbBundle 'csc-response.rsp' 'Retained analyzer copied response'
        $hbLaunchPath = Resolve-ContainedFile $hbBundle 'csc-launch-observation.jsonl' 'Retained analyzer copied launch observation'
        $hbRunManifest = Get-Content -LiteralPath $hbRunManifestPath -Raw | ConvertFrom-Json
        $hbCsc = Get-Content -LiteralPath $hbCscPath -Raw | ConvertFrom-Json
        $hbCross = Get-Content -LiteralPath $hbCrossPath -Raw | ConvertFrom-Json
        $originalCscPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Original retained-run Csc inputs'
        $originalCsc = Get-Content -LiteralPath $originalCscPath -Raw | ConvertFrom-Json
        if ($hbReceipt.schema -ne 'hybridcpu.hardwarebridge.csc-analyzer-retained-capture/v1' -or
            $hbReceipt.status -ne 'RetainedDiagnosticCaptureComplete' -or $hbReceipt.qualification -ne 'DiagnosticOnly' -or
            $hbReceipt.runId -ne $latestManifest.runId -or $hbReceipt.crosswalkAcceptance -ne 'Refused' -or
            $hbReceipt.dependencyClosure -ne 'NotEvaluated' -or
            $hbVerification.schema -ne 'circuitweave.csharp-hls-hb-retained-analyzer-capture-verification/v1' -or
            $hbVerification.status -ne 'PassedDiagnosticOnly' -or $hbVerification.admission -ne 'NotAdmitted' -or
            $hbVerification.runId -ne $latestManifest.runId -or $hbVerification.receiptSha256 -ne $hbRetained.receipt.sha256 -or
            $hbVerification.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $hbVerification.cscInputsSha256 -ne $latestManifest.cscInputs.sha256 -or
            $hbVerification.crosswalkSha256 -ne $latestManifest.cscAnalyzerCrosswalk.sha256 -or
            $hbVerification.responseSha256 -ne $latestManifest.cscLaunchResponse.sha256 -or
            $hbVerification.launchObservationSha256 -ne $latestManifest.cscLaunchObservationLog.sha256 -or
            $hbVerification.cscAnalyzerRowsCoverage -ne 'Complete' -or $hbVerification.crosswalkAcceptance -ne 'Refused' -or
            $hbVerification.crosswalkAccepted -ne $false -or $hbVerification.dependencyClosure -ne 'NotEvaluated' -or
            $hbVerification.sdkClosureComplete -ne $false -or $hbVerification.analyzerCount -ne 10 -or
            $hbVerification.totalAnalyzerBytes -ne 8533512 -or $hbRetained.sdkClosureComplete -ne $false -or
            $hbRunManifest.runId -ne $latestManifest.runId -or $hbCross.status -ne 'Refused' -or $hbCross.accepted -ne $false -or
            $hbCross.generatorInputs.DependencyClosure -ne 'NotEvaluated' -or @($hbCsc.analyzers).Count -ne 10 -or
            @($originalCsc.analyzers).Count -ne 10 -or @($hbCross.generatorInputs.Analyzers).Count -ne 10 -or
            @($hbReceipt.analyzers).Count -ne 10 -or @($hbVerification.analyzerRows).Count -ne 10) {
            throw 'Freshest-run retained analyzer bundle/verification pins or DiagnosticOnly limits changed.'
        }
        $unmatchedRetainedAnalyzerRows = @()
        for ($retainedIndex = 0; $retainedIndex -lt 10; $retainedIndex++) {
            $bundleRow = $hbVerification.analyzerRows[$retainedIndex]
            $cscRow = $hbCsc.analyzers[$retainedIndex]
            $originalRow = $originalCsc.analyzers[$retainedIndex]
            $crossRow = $hbCross.generatorInputs.Analyzers[$retainedIndex]
            $receiptRow = $hbReceipt.analyzers[$retainedIndex]
            $artifactPath = Resolve-ContainedFile $hbBundle $bundleRow.artifact 'Retained analyzer image'
            $artifactSha = (Get-FileHash -LiteralPath $artifactPath -Algorithm SHA256).Hash.ToLowerInvariant()
            $artifactBytes = (Get-Item -LiteralPath $artifactPath).Length
            if ($bundleRow.ordinal -ne $retainedIndex -or $bundleRow.cscInputPath -cne $cscRow.Path -or
                $bundleRow.cscInputPath -cne $originalRow.Path -or $bundleRow.byteLength -ne $cscRow.bytes -or
                $bundleRow.byteLength -ne $originalRow.bytes -or $bundleRow.sha256 -cne $cscRow.Sha256 -or
                $bundleRow.sha256 -cne $originalRow.Sha256 -or $crossRow.CscPath -cne $cscRow.Path -or
                $crossRow.ByteLength -ne $cscRow.bytes -or $crossRow.Sha256 -cne $cscRow.Sha256 -or
                $receiptRow.artifact -cne $bundleRow.artifact -or $receiptRow.artifactSha256 -cne $bundleRow.sha256 -or
                $artifactBytes -ne $bundleRow.byteLength -or $artifactSha -cne $bundleRow.sha256) { $unmatchedRetainedAnalyzerRows += $retainedIndex }
        }
        if ($unmatchedRetainedAnalyzerRows.Count -ne 0) { throw 'Retained analyzer bytes do not exactly join original and copied ordered Csc/Crosswalk rows.' }
        Write-Host 'Freshest-run HardwareBridge retained capture/Core reader pair verified: exact response and 10 analyzer bytes; crosswalk remains Refused, dependency closure NotEvaluated, execution/output unestablished.'
    }    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'diagnosticCrosswalkV2') {
        $latestCrosswalkPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.diagnosticCrosswalkV2 'Freshest-run DiagnosticOnly v2 crosswalk'
        $latestReceiptPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.diagnosticCrosswalkReceipt 'Freshest-run DiagnosticOnly v2 receipt'
        $latestCrosswalk = Get-Content -LiteralPath $latestCrosswalkPath -Raw | ConvertFrom-Json
        $latestReceipt = Get-Content -LiteralPath $latestReceiptPath -Raw | ConvertFrom-Json
        if ($latestCrosswalk.schema -ne 'circuitweave.csharp-hls-csc-analyzer-crosswalk/v2' -or
            $latestCrosswalk.qualification -ne 'DiagnosticOnly' -or $latestCrosswalk.admission -ne 'NotAdmitted' -or
            $latestCrosswalk.pins.runId -ne $latestManifest.runId -or
            $latestCrosswalk.pins.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $latestCrosswalk.cscAnalyzerRowsCoverage -ne 'Complete' -or
            $latestCrosswalk.evaluatedProjectAnalyzerCoverage -ne 'Incomplete' -or
            $latestCrosswalk.dependencyClosure -ne 'NotEstablished' -or
            $latestReceipt.qualification -ne 'DiagnosticOnly' -or $latestReceipt.admission -ne 'NotAdmitted' -or
            $latestReceipt.crosswalk.sha256 -ne $index.freshestAvailableRun.diagnosticCrosswalkV2.sha256) {
            throw 'Freshest-run diagnostic sidecar or receipt does not match the pinned manifest and status fields.'
        }
        Write-Host 'Freshest-run v2 analyzer crosswalk/receipt pins verified: DiagnosticOnly/NotAdmitted; project analyzer coverage Incomplete; dependency closure NotEstablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'analyzerCrosswalkReconciliation') {
        $reconciliationPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.analyzerCrosswalkReconciliation 'Freshest-run ResearchOnly analyzer reconciliation'
        $reconciliation = Get-Content -LiteralPath $reconciliationPath -Raw | ConvertFrom-Json
        if ($reconciliation.schema -ne 'circuitweave.8080-analyzer-crosswalk-reconciliation/v1' -or
            $reconciliation.qualification -ne 'ResearchOnly' -or $reconciliation.admission -ne 'NotAdmitted' -or
            $reconciliation.runId -ne $latestManifest.runId -or
            $reconciliation.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $reconciliation.cscAnalyzerCount -ne 10 -or $reconciliation.projectSnapshotAnalyzerCount -ne 2 -or
            $reconciliation.projectSnapshotExplicitlyUnmatchedCscRows -ne 8 -or
            $reconciliation.cscRowsAllMatchTargetInventory -ne $true -or
            $reconciliation.cscAnalyzerRowsAllPresentAndRehashed -ne $true -or
            $reconciliation.runtimeJoinExactHashSetsMatch -ne $true -or
            $reconciliation.crosswalkProjectCoverage -ne 'Incomplete' -or
            $reconciliation.generatedOutput.acceptedZeroOutput -ne 'NotEstablished' -or
            $reconciliation.sdkClosureComplete -ne $false) {
            throw 'Freshest-run ResearchOnly analyzer reconciliation pins or scope do not match the incomplete diagnostic state.'
        }
        Write-Host 'Freshest-run analyzer reconciliation pins verified: ten Csc rows rehashed; eight project rows unmatched; admission unchanged.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'staticClosureDiscoveryRefusal') {
        $closureRefusalPath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.staticClosureDiscoveryRefusal 'Freshest-run static closure discovery refusal'
        $closureRefusal = Get-Content -LiteralPath $closureRefusalPath -Raw | ConvertFrom-Json
        if ($closureRefusal.schema -ne 'circuitweave.generator-static-closure-discovery/v1' -or
            $closureRefusal.qualification -ne 'DiagnosticOnly' -or
            $closureRefusal.status -ne 'Refused/Unresolved' -or
            $closureRefusal.runId -ne $latestManifest.runId -or
            $closureRefusal.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $closureRefusal.unresolved.assemblyIdentity -ne $index.freshestAvailableRun.staticClosureDiscoveryRefusal.unresolvedIdentity -or
            $closureRefusal.unresolved.distinctByteVariants -ne 3 -or
            $closureRefusal.claims.sdkClosureComplete -ne $false -or
            $closureRefusal.claims.admission -ne 'NotEstablished' -or
            $closureRefusal.tool.buildExitCode -ne 0 -or $closureRefusal.tool.captureExitCode -ne 2) {
            throw 'Freshest-run static closure refusal is not pinned to the current run or ambiguity state.'
        }
        Write-Host 'Freshest-run static closure discovery refusal verified: ambiguous System.Memory remains unresolved.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'runtimeResolutionCandidate') {
        $runtimeCandidatePath = Assert-FilePin $latestCoreRoot $index.freshestAvailableRun.runtimeResolutionCandidate 'Freshest-run runtime-resolution candidate observation'
        $runtimeCandidate = Get-Content -LiteralPath $runtimeCandidatePath -Raw | ConvertFrom-Json
        if ($runtimeCandidate.schema -ne 'circuitweave.8080-runtime-resolution-candidate/v1' -or
            $runtimeCandidate.qualification -ne 'DiagnosticOnly' -or $runtimeCandidate.admission -ne 'NotAdmitted' -or
            $runtimeCandidate.runId -ne $latestManifest.runId -or
            $runtimeCandidate.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
            $runtimeCandidate.requestingReference.referenceResolution -ne 'NotEstablished' -or
            $runtimeCandidate.observedCandidate.compatibilityAssessment -ne 'CompatibleFallbackCandidate' -or
            $runtimeCandidate.observedCandidate.binding -ne 'NotObserved' -or
            $runtimeCandidate.closure -ne 'NotEstablished' -or
            $runtimeCandidate.staticClosureRefusal.closureStatus -ne $false -or
            $runtimeCandidate.staticClosureRefusal.admission -ne 'NotEstablished' -or
            $index.freshestAvailableRun.runtimeResolutionCandidate.sdkClosureComplete -ne $false) {
            throw 'Freshest-run runtime candidate must remain unbound and excluded from SDK closure.'
        }
        Write-Host 'Freshest-run runtime candidate verified: compatible Default image observed; direct binding remains NotEstablished.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'strictRefusal') {
        $refusal = $index.freshestAvailableRun.strictRefusal
        if ($refusal.captureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $refusal.expectedCode -ne 'CWHLS1017' -or $refusal.exitCode -ne 2 -or
            $refusal.operation -ne 'csharp-hls bind-companion' -or
            $refusal.outputPresent -ne $false -or
            (Test-Path -LiteralPath (Join-Path $latestCoreRoot $refusal.requestOutputPath))) {
            throw 'Freshest-run strict refusal is not bound to the captured project bytes or emitted an output.'
        }
        $refusalReceiptPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
            path = $refusal.receiptPath
            byteLength = $refusal.receiptByteLength
            sha256 = $refusal.receiptSha256
        }) 'Freshest-run strict refusal receipt'
        $refusalReceipt = Get-Content -LiteralPath $refusalReceiptPath -Raw | ConvertFrom-Json
        if ($refusalReceipt.schema -ne 'circuitweave.csharp-hls-strict-refusal-observation/v1' -or
            $refusalReceipt.qualification -ne 'DiagnosticOnly' -or $refusalReceipt.admission -ne 'NotAdmitted' -or
            $refusalReceipt.signature -ne 'Absent' -or $refusalReceipt.runId -ne $latestManifest.runId -or
            $refusalReceipt.operation -ne $refusal.operation -or
            $refusalReceipt.capture.sha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $refusalReceipt.result.exitCode -ne 2 -or $refusalReceipt.result.code -ne 'CWHLS1017' -or
            $refusalReceipt.result.outputPresent -ne $false -or
            $refusalReceipt.result.log.sha256 -ne $refusal.logSha256 -or
            $refusalReceipt.result.log.byteLength -ne $refusal.logByteLength) {
            throw 'Freshest-run refusal receipt does not bind the exact run, capture, result, and log.'
        }
        $refusalLogPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
            path = $refusal.logPath
            byteLength = $refusal.logByteLength
            sha256 = $refusal.logSha256
        }) 'Freshest-run strict refusal log'
        $refusalText = Get-Content -LiteralPath $refusalLogPath -Raw
        if ($refusalText -notmatch '"status":"Refused","code":"CWHLS1017"') {
            throw 'Freshest-run strict refusal log lacks the expected CWHLS1017 result.'
        }
        Write-Host 'Freshest-run strict bind-companion request refused with CWHLS1017; output absent.'
    }
    if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'strictContextRecheck') {
        $contextRecheck = $index.freshestAvailableRun.strictContextRecheck
        if ($contextRecheck.status -ne 'Refused' -or $contextRecheck.code -ne 'CWHLS1017' -or
            $contextRecheck.exitCode -ne 2 -or $contextRecheck.runId -ne $latestManifest.runId -or
            $contextRecheck.captureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
            $contextRecheck.contextBinding -ne 'ExactSnapshotDigestBound' -or
            $contextRecheck.requestOutput.exists -ne $false -or
            (Test-Path -LiteralPath (Join-Path $latestCoreRoot $contextRecheck.requestOutput.path))) {
            throw 'Freshest-run context-bound strict refusal does not match the exact run or unexpectedly produced a request.'
        }
        $contextPath = Assert-FilePin $latestCoreRoot $contextRecheck.context 'Freshest-run exact snapshot digest context'
        $context = Get-Content -LiteralPath $contextPath -Raw | ConvertFrom-Json
        try { $companionText = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($context.companionBytes)) }
        catch { throw 'Freshest-run context companion bytes are not valid Base64.' }
        $companionBytes = [Convert]::FromBase64String($context.companionBytes)
        $companionHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($companionBytes)).ToLowerInvariant()
        $companion = $companionText | ConvertFrom-Json
        if ($context.schemaVersion -ne 'circuitweave.csharp-hls-semantic-context/v1' -or
            $context.root.metadataType -ne 'emu8080.Core.Utils' -or $context.root.member -ne 'GetLow' -or
            $context.root.parameterTypes.Count -ne 1 -or $context.root.parameterTypes[0] -ne 'System.UInt16' -or
            $context.root.returnType -ne 'System.Byte' -or
            $companion.schemaVersion -ne 'circuitweave.csharp-hls-companions/v1' -or
            $companion.snapshotSha256 -ne $contextRecheck.snapshotSha256 -or
            $context.companionSha256 -ne $companionHash) {
            throw 'Freshest-run context does not bind the exact snapshot digest and owned GetLow declaration.'
        }
        $contextLogPath = Assert-FilePin $latestCoreRoot $contextRecheck.log 'Freshest-run context-bound strict refusal log'
        $contextLog = Get-Content -LiteralPath $contextLogPath -Raw
        if ($contextLog -notmatch '"status":"Refused","code":"CWHLS1017"' -or
            $contextLog -notmatch ('captureSha256=' + [regex]::Escape($contextRecheck.captureSha256)) -or
            $contextLog -notmatch ('contextSha256=' + [regex]::Escape($contextRecheck.context.sha256)) -or
            $contextLog -notmatch 'exitCode=2' -or $contextLog -notmatch 'outputCreated=False') {
            throw 'Freshest-run context-bound refusal log does not match the pinned refusal result.'
        }
        Write-Host 'Freshest-run exact snapshot digest context verified for owned GetLow; strict request refused with CWHLS1017 and emitted no output.'
    }
    $freshCandidatePayload = $index.freshestCandidatePayloadEvidence
    $freshMaterialization = $freshCandidatePayload.candidateHwirV01Materialization
    if ($null -eq $freshCandidatePayload -or $freshCandidatePayload.runId -ne $latestManifest.runId -or
        $freshCandidatePayload.pathRoot -ne 'coreRepository' -or
        $freshCandidatePayload.status -ne 'CandidateOnly' -or $freshCandidatePayload.canonicalHwir -ne 'NotRun' -or
        $freshCandidatePayload.sourceRevision -ne 'NotEstablished' -or
        $freshCandidatePayload.payloadSchema -ne 'hwir/v0.1' -or
        $freshCandidatePayload.payloadPath -ne $freshMaterialization.designPath -or
        $freshCandidatePayload.payloadBytes -ne $freshMaterialization.designBytes -or
        $freshCandidatePayload.payloadSha256 -ne $freshMaterialization.rawPayloadSha256 -or
        $freshCandidatePayload.requestModeBinding -ne 'NotEstablished' -or
        $freshCandidatePayload.fullCompilationInputClosure.generatedSourceBytes -ne 'EvidenceUnavailable' -or
        $freshCandidatePayload.fullCompilationInputClosure.acceptedZeroOutput -ne 'NotEstablished' -or
        $freshCandidatePayload.fullCompilationInputClosure.cscAnalyzerCrosswalk -ne 'Refused' -or
        $freshCandidatePayload.fullCompilationInputClosure.sdkClosureComplete -ne $false -or
        $freshCandidatePayload.consumerBoundary.status -ne 'NotRun' -or
        $freshMaterialization.encodingStatus -ne 'PrototypeValidated/CandidateOnly' -or
        $freshMaterialization.canonicalHwir -ne 'NotRun' -or
        $freshMaterialization.strictAdmission -ne 'Refused' -or $freshMaterialization.strictDiagnostic -ne 'HWI0301' -or
        $freshMaterialization.exitCode -ne 0 -or $freshMaterialization.sourceRevision -ne 'NotEstablished' -or
        @($index.priorCandidatePayloadEvidence).Count -ne 1 -or
        $index.priorCandidatePayloadEvidence.runId -ne '20261209T205558567Z-ef5585444c4a461ea42867c847980409') {
        throw 'Freshest CandidateOnly HWIR materialization or preserved prior evidence status changed.'
    }
    $freshDesignPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
        path = $freshMaterialization.designPath
        byteLength = $freshMaterialization.designBytes
        sha256 = $freshMaterialization.rawPayloadSha256
    }) 'Freshest CandidateOnly HWIR v0.1 payload'
    if ($freshMaterialization.designPath -ne $freshCandidatePayload.payloadPath -or
        $freshMaterialization.designBytes -ne $freshCandidatePayload.payloadBytes -or
        $freshMaterialization.rawPayloadSha256 -ne $freshCandidatePayload.payloadSha256) {
        throw 'Freshest CandidateOnly HWIR payload aliases do not match their pinned bytes.'
    }
    $freshSidecarPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
        path = $freshMaterialization.sidecarPath
        byteLength = $freshMaterialization.sidecarBytes
        sha256 = $freshMaterialization.sidecarSha256
    }) 'Freshest CandidateOnly HWIR materialization sidecar'
    $freshManifestPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
        path = $freshMaterialization.runManifestPath
        byteLength = $freshMaterialization.runManifestBytes
        sha256 = $freshMaterialization.runManifestSha256
    }) 'Freshest CandidateOnly materialization run manifest'
    $freshHandoffPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
        path = $freshMaterialization.candidateHandoffPath
        byteLength = $freshMaterialization.candidateHandoffBytes
        sha256 = $freshMaterialization.candidateHandoffSha256
    }) 'Freshest CandidateOnly materialization handoff'
    $freshCscCapturePath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
        path = $freshMaterialization.cscCapturePath
        byteLength = $freshMaterialization.cscCaptureBytes
        sha256 = $freshMaterialization.cscCaptureSha256
    }) 'Freshest CandidateOnly materialization Csc capture'
    $freshRoslynResultPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
        path = $freshMaterialization.roslynResultPath
        byteLength = $freshMaterialization.roslynResultBytes
        sha256 = $freshMaterialization.roslynResultSha256
    }) 'Freshest CandidateOnly materialization Roslyn result'
    $freshSourcePath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
        path = $freshMaterialization.sourcePath
        byteLength = $freshMaterialization.sourceBytes
        sha256 = $freshMaterialization.sourceFileSha256
    }) 'Freshest CandidateOnly materialization source bytes'
    $freshReplayLogPath = Assert-FilePin $latestCoreRoot ([pscustomobject]@{
        path = $freshMaterialization.materializationLogPath
        byteLength = $freshMaterialization.materializationLogBytes
        sha256 = $freshMaterialization.materializationLogSha256
    }) 'Freshest CandidateOnly materialization replay log'
    $freshRunManifest = Get-Content -LiteralPath $freshManifestPath -Raw | ConvertFrom-Json
    $freshHandoff = Get-Content -LiteralPath $freshHandoffPath -Raw | ConvertFrom-Json
    $freshCscCapture = Get-Content -LiteralPath $freshCscCapturePath -Raw | ConvertFrom-Json
    $freshRoslynResult = Get-Content -LiteralPath $freshRoslynResultPath -Raw | ConvertFrom-Json
    $freshSidecar = Get-Content -LiteralPath $freshSidecarPath -Raw | ConvertFrom-Json
    $freshSourceRow = @($freshCscCapture.sourceInputs | Where-Object {
        $_.Path -eq 'Utils.cs' -and $_.Sha256 -eq $freshMaterialization.sourceFileSha256 -and
        $_.bytes -eq $freshMaterialization.sourceBytes
    })
    try {
        $freshHandoffPayloadBytes = [Convert]::FromBase64String($freshHandoff.candidatePayloadBase64)
        $freshHandoffBindingBytes = [Convert]::FromBase64String($freshHandoff.sourceBindingBase64)
    } catch { throw 'Freshest CandidateOnly handoff nested payload or source binding is not valid Base64.' }
    $freshHandoffPayloadSha = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($freshHandoffPayloadBytes)).ToLowerInvariant()
    $freshHandoffBindingSha = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($freshHandoffBindingBytes)).ToLowerInvariant()
    $freshHandoffPayload = [Text.Encoding]::UTF8.GetString($freshHandoffPayloadBytes) | ConvertFrom-Json
    $freshHandoffBinding = [Text.Encoding]::UTF8.GetString($freshHandoffBindingBytes) | ConvertFrom-Json
    $freshDesignBytes = [IO.File]::ReadAllBytes($freshDesignPath)
    $freshDesignSha = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($freshDesignBytes)).ToLowerInvariant()
    $freshReplayText = Get-Content -LiteralPath $freshReplayLogPath -Raw
    if ($freshMaterialization.runManifestSha256 -ne $index.freshestAvailableRun.runManifest.sha256 -or
        $freshMaterialization.candidateHandoffSha256 -ne $latestManifest.candidateHandoff.sha256 -or
        $freshMaterialization.cscCaptureSha256 -ne $latestManifest.cscInputs.sha256 -or
        $freshMaterialization.methodSignature -ne 'GetLow(System.UInt16):System.Byte' -or
        $freshSourceRow.Count -ne 1 -or
        $freshRunManifest.runId -ne $latestManifest.runId -or
        $freshHandoff.schema -ne 'circuitweave.hwir-prototype-handoff/v2' -or
        $freshHandoff.status -ne 'CandidateOnly' -or
        $freshHandoffPayloadSha -ne $freshHandoff.candidatePayloadSha256 -or
        $freshHandoffBindingSha -ne $freshHandoff.sourceBindingSha256 -or
        $freshHandoffPayload.schema -ne 'circuitweave.hwir-prototype-payload/v1' -or
        $freshHandoffPayload.status -ne 'CandidateOnly' -or
        $freshHandoffPayload.payloadSha256 -ne $freshMaterialization.rawPayloadSha256 -or
        $freshHandoffPayload.candidateDesignDigest -ne $freshMaterialization.candidateDesignDigest -or
        $freshHandoffBinding.sourceFileSha256 -ne $freshMaterialization.sourceFileSha256 -or
        $freshHandoffBinding.methodSignature -ne $freshMaterialization.methodSignature -or
        $freshHandoffBinding.selectedSymbolSha256 -ne $freshMaterialization.selectedSymbolSha256 -or
        $freshHandoffBinding.roslynSymbolSha256 -ne $freshMaterialization.roslynSymbolSha256 -or
        $freshRoslynResult.prototypeBinding.SourceFileSha256 -ne $freshMaterialization.sourceFileSha256 -or
        $freshRoslynResult.prototypeBinding.MethodSignature -ne $freshMaterialization.methodSignature -or
        $freshRoslynResult.prototypeBinding.SelectedSymbolSha256 -ne $freshMaterialization.selectedSymbolSha256 -or
        $freshRoslynResult.prototypeBinding.RoslynSymbolSha256 -ne $freshMaterialization.roslynSymbolSha256 -or
        $freshRoslynResult.candidateHandoff.sha256 -ne $freshMaterialization.candidateHandoffSha256 -or
        $freshRoslynResult.cscInputsManifestSha256 -ne $freshMaterialization.cscCaptureSha256 -or
        $freshSidecar.schema -ne 'circuitweave.prototype-candidate-hwir-materialization/v1' -or
        $freshSidecar.status -ne 'CandidateOnly' -or
        $freshSidecar.canonicalHwirStatus -ne 'NotRun' -or
        $freshSidecar.sourceRevision -ne 'NotEstablished' -or
        $freshSidecar.strictAdmission -ne 'Refused' -or $freshSidecar.strictDiagnostic -ne 'HWI0301' -or
        $freshSidecar.runId -ne $latestManifest.runId -or
        $freshSidecar.runManifestSha256 -ne $freshMaterialization.runManifestSha256 -or
        $freshSidecar.candidateHandoffSha256 -ne $freshMaterialization.candidateHandoffSha256 -or
        $freshSidecar.cscCaptureSha256 -ne $freshMaterialization.cscCaptureSha256 -or
        $freshSidecar.sourceFileSha256 -ne $freshMaterialization.sourceFileSha256 -or
        $freshSidecar.methodSignature -ne $freshMaterialization.methodSignature -or
        $freshDesignSha -ne $freshMaterialization.rawPayloadSha256 -or
        $freshDesignSha -eq $freshMaterialization.canonicalHwirSha256 -or
        $freshDesignSha -eq $freshMaterialization.candidateDesignDigest -or
        $freshMaterialization.canonicalHwirSha256 -eq $freshMaterialization.candidateDesignDigest -or
        $freshReplayText -notmatch ('8080 fresh S0 PASS run=' + [regex]::Escape($latestManifest.runId)) -or
        $freshReplayText -notmatch ('canonicalHwirSha256=' + [regex]::Escape($freshMaterialization.canonicalHwirSha256)) -or
        $freshReplayText -notmatch ('candidateDesignDigest=' + [regex]::Escape($freshMaterialization.candidateDesignDigest)) -or
        $freshReplayText -notmatch 'strictValidation=Refused\(HWI0301\)' -or
        $freshReplayText -notmatch 'candidateHwirV01Encoding=PrototypeValidated/CandidateOnly' -or
        $freshReplayText -notmatch 'runCanonicalHwirStatus=NotRun') {
        throw 'Freshest CandidateOnly materialization does not bind exact manifest/Csc/source/handoff bytes and distinct digest/status fields.'
    }
    $joinPin = $freshMaterialization.toolBridgeJoinReceipt
    if ($null -eq $joinPin -or $joinPin.qualification -ne 'CandidateOnly' -or
        $joinPin.schema -ne 'circuitweave.8080-prototype-hwir-mlir-rtl-join/v1' -or
        $joinPin.status -ne 'ExactCandidateBytesJoinedToExistingToolBridgeAndVerifierReceipts') {
        throw 'Freshest CandidateOnly ToolBridge join receipt pin/status is missing or changed.'
    }
    $joinReceiptPath = Assert-FilePin $latestCoreRoot $joinPin 'Freshest CandidateOnly HWIR/MLIR/RTL join receipt'
    $joinReceipt = Get-Content -LiteralPath $joinReceiptPath -Raw | ConvertFrom-Json
    if ($joinReceipt.schema -ne $joinPin.schema -or
        $joinReceipt.qualification -ne 'CandidateOnly' -or
        $joinReceipt.status -ne $joinPin.status -or
        $joinReceipt.runId -ne $latestManifest.runId -or
        $joinReceipt.runManifest.byteLength -ne $freshMaterialization.runManifestBytes -or
        $joinReceipt.runManifest.sha256 -ne $freshMaterialization.runManifestSha256 -or
        $joinReceipt.requestSha256 -ne $freshRoslynResult.requestSha256 -or
        $joinReceipt.candidateHandoff.byteLength -ne $freshMaterialization.candidateHandoffBytes -or
        $joinReceipt.candidateHandoff.sha256 -ne $freshMaterialization.candidateHandoffSha256 -or
        $joinReceipt.roslynResult.byteLength -ne $freshMaterialization.roslynResultBytes -or
        $joinReceipt.roslynResult.sha256 -ne $freshMaterialization.roslynResultSha256 -or
        $joinReceipt.roslynResult.outcome -ne 'Passed' -or
        $joinReceipt.roslynResult.candidateStatus -ne 'CandidateOnly' -or
        $joinReceipt.roslynResult.ownedSymbol -ne ('emu8080.Core.Utils.' + $freshMaterialization.methodSignature) -or
        $joinReceipt.cscCapture.byteLength -ne $freshMaterialization.cscCaptureBytes -or
        $joinReceipt.cscCapture.sha256 -ne $freshMaterialization.cscCaptureSha256 -or
        $joinReceipt.cscCapture.generatedSources -ne 'DiagnosticOnly/NotAdmitted' -or
        $joinReceipt.cscCapture.generatorCallbackObservation -ne 'NotEstablished' -or
        $joinReceipt.cscCapture.acceptedZeroOutput -ne 'NotEstablished' -or
        $joinReceipt.cscCapture.crosswalk -ne 'Refused' -or
        $joinReceipt.cscCapture.dependencyClosure -ne 'NotEvaluated' -or
        $joinReceipt.source.path -ne 'Utils.cs' -or
        $joinReceipt.source.byteLength -ne $freshMaterialization.sourceBytes -or
        $joinReceipt.source.sha256 -ne $freshMaterialization.sourceFileSha256 -or
        $joinReceipt.source.declaringType -ne 'emu8080.Core.Utils' -or
        $joinReceipt.source.method -ne $freshMaterialization.methodSignature -or
        $joinReceipt.source.selectedSymbolSha256 -ne $freshMaterialization.selectedSymbolSha256 -or
        $joinReceipt.source.producerIdentity -ne $freshRoslynResult.prototypeBinding.ProducerIdentity -or
        $joinReceipt.candidateHwir.path -ne [IO.Path]::GetFileName($freshMaterialization.designPath) -or
        $joinReceipt.candidateHwir.byteLength -ne $freshMaterialization.designBytes -or
        $joinReceipt.candidateHwir.rawPayloadSha256 -ne $freshMaterialization.rawPayloadSha256 -or
        $joinReceipt.candidateHwir.parsedCanonicalDigest -ne $freshMaterialization.canonicalHwirSha256 -or
        $joinReceipt.candidateHwir.candidateDesignDigest -ne $freshMaterialization.candidateDesignDigest -or
        $joinReceipt.candidateHwir.strictCanonicalHwir -ne 'NotRun' -or
        $joinReceipt.candidateHwir.strictValidation -ne 'Refused/HWI0301' -or
        $joinReceipt.candidateHwir.sourceRevision -ne 'NotEstablished' -or
        $freshMaterialization.rawPayloadSha256 -eq $freshMaterialization.canonicalHwirSha256 -or
        $freshMaterialization.rawPayloadSha256 -eq $freshMaterialization.candidateDesignDigest -or
        $freshMaterialization.canonicalHwirSha256 -eq $freshMaterialization.candidateDesignDigest -or
        $joinReceipt.mlir.producerIdentity -ne 'cw-prototype-scalar-mlir/v1' -or
        $joinReceipt.mlir.byteLength -le 0 -or
        $joinReceipt.mlir.sha256 -ne $emitterReceipt.mlirSha256 -or
        $joinReceipt.mlir.byteLength -ne $emitterReceipt.mlirBytes -or
        $joinReceipt.mlir.exactToolBridgeInputSha256Match -ne $true -or
        $joinReceipt.toolBridge.producerIdentity -ne $emitterReceipt.schema -or
        $joinReceipt.toolBridge.receiptSha256 -ne $rtlEvidence.emitterReceipt.sha256 -or
        $joinReceipt.toolBridge.requestedMode -ne $emitterReceipt.requestedMode -or
        $joinReceipt.toolBridge.effectiveMode -ne $emitterReceipt.effectiveMode -or
        $joinReceipt.toolBridge.modeNegotiation -ne 'NotEstablished' -or
        $joinReceipt.toolBridge.profileStatus -ne 'Proposed' -or
        $joinReceipt.toolBridge.profileSha256 -ne $emitterReceipt.profileSha256 -or
        $joinReceipt.toolBridge.cgroupCleanup -ne $emitterReceipt.cgroupCleanup -or
        $joinReceipt.toolBridge.outputBytes -ne $emitterReceipt.outputBytes -or
        $joinReceipt.toolBridge.outputSha256 -ne $emitterReceipt.outputSha256 -or
        $joinReceipt.toolBridge.outputBytes -ne $rtlEvidence.emittedRtl.byteLength -or
        $joinReceipt.toolBridge.outputSha256 -ne $rtlEvidence.emittedRtl.sha256 -or
        $joinReceipt.independentVerifier.producerIdentity -ne $verificationReceipt.schema -or
        $joinReceipt.independentVerifier.receiptSha256 -ne $rtlEvidence.verificationReceipt.sha256 -or
        $joinReceipt.independentVerifier.profileSha256 -ne $verificationReceipt.profileSha256 -or
        $joinReceipt.independentVerifier.testbenchSha256 -ne $verificationReceipt.testbenchSha256 -or
        $joinReceipt.independentVerifier.result -ne 'PASS-GETLOW-65536' -or
        $joinReceipt.independentVerifier.vectors -ne 65536 -or
        $joinReceipt.independentVerifier.sameInputBytes -ne $true -or
        [Convert]::ToBase64String($emittedBytes) -cne [Convert]::ToBase64String($verifiedBytes) -or
        $joinReceipt.mutationCheck.changedRawHwirByteRefused -ne $true -or
        $joinReceipt.mutationCheck.previousRtlByteShaPreserved -ne $true -or
        $joinReceipt.sourceRevision -ne 'NotEstablished' -or
        $joinReceipt.sourceToRtl -ne 'Unmapped' -or
        $joinReceipt.admission -ne 'NotEstablished' -or
        $joinReceipt.producerModeNegotiation -ne 'NotEstablished' -or
        $joinReceipt.sdkClosureComplete -ne $false) {
        throw 'Freshest HWIR/MLIR/ToolBridge/verifier join receipt diverges from exact candidate, emitter, RTL, verifier or fail-closed status pins.'
    }
    Write-Host 'Freshest exact-run CandidateOnly HWIR/MLIR/RTL join verified: HWIR digest domains, MLIR-to-ToolBridge input, emitter RTL bytes and independent PASS-GETLOW-65536 receipt match; admission/mode negotiation remain NotEstablished, source-to-RTL Unmapped.'
    Write-Host ("Freshest available run (v7 target/role/closure audited separately; legacy detail remains pinned to its own run): {0}" -f $latestManifest.runId)
    Write-Host 'Freshest run qualification: CandidateOnly; canonical HWIR NotRun; candidate RTL independently verified; publication/ordinary loader NotRun; sourceRevision NotEstablished; sdkClosureComplete=false; Source-to-RTL Unmapped.'
}

$sampleRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$coreRoot = [IO.Path]::GetFullPath((Join-Path $sampleRoot $index.coreRepositoryRelativePath))
$currentRoot = Resolve-ContainedDirectory $coreRoot $index.currentRun.runDirectoryRelativePath 'Audited 8080 run directory'
$currentManifestPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.runManifest 'Audited run manifest'
$candidatePath = Assert-FilePin $currentRoot $index.currentRun.artifacts.candidateHandoff 'Audited GetLow candidate handoff'
$generatorPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.generatorObservation 'Audited generator-output observation'
$capturePath = Assert-FilePin $currentRoot $index.currentRun.artifacts.sdkProjectCapture 'Audited SDK project capture'
$observationPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.msbuildImportObservation 'Audited MSBuild import observation'
$buildLogPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.buildLog 'Audited isolated build log'
$buildReceiptPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.buildReceipt 'Audited isolated build receipt'
$projectAssetsPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.projectAssets 'Audited restored project assets'
$cscInputsPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscInputs 'Audited Csc input manifest'
$crosswalkPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscAnalyzerCrosswalk 'Audited Csc analyzer crosswalk'
$cscProbeInputsPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscLaunchProbeInputs 'Audited Csc probe input pins'
$cscLaunchPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscLaunchObservation 'Audited pinned Csc launch observation'
$cscLaunchLogPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscLaunchObservationLog 'Audited Csc launch log'
$cscResponsePath = Assert-FilePin $currentRoot $index.currentRun.artifacts.cscLaunchResponse 'Audited stable Csc response snapshot'
$roslynRequestPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.roslynRequest 'Audited exact-symbol Roslyn request'
$roslynResultPath = Assert-FilePin $currentRoot $index.currentRun.artifacts.roslynResult 'Audited Roslyn candidate result'
$hostSuiteLogPath = $null
$hostSuiteLogAvailable = $false
$hostSuiteText = ''
$hostSuiteCandidatePath = Join-Path $coreRoot $index.currentRun.artifacts.hostSuiteLog.path
if ($index.currentRun.artifacts.hostSuiteLog.status -eq 'Verified') {
    $hostSuiteLogPath = Assert-FilePin $coreRoot $index.currentRun.artifacts.hostSuiteLog 'Audited host-suite log'
    $hostSuiteText = Get-Content -LiteralPath $hostSuiteLogPath -Raw
    $hostSuiteLogAvailable = $true
} elseif ($index.currentRun.artifacts.hostSuiteLog.status -eq 'EvidenceUnavailable' -and
    -not (Test-Path -LiteralPath $hostSuiteCandidatePath -PathType Leaf)) {
    Write-Host 'Audited host-suite log: EvidenceUnavailable; historical path is absent, so no host result is inferred.'
} else {
    throw 'Host-suite evidence availability status does not match the retained historical log.'
}
$sourceOriginAvailable = $index.currentRun.artifacts.sourceOriginRecheck.evidenceAvailability -eq 'Verified'
$strictRefusalAvailable = $index.currentRun.artifacts.strictRefusalReceipt.evidenceAvailability -eq 'Verified'
$independentOracleAvailable = $index.currentRun.artifacts.independentOracle.evidenceAvailability -eq 'Verified'
$sourceOriginPath = $null
$strictRefusalPath = $null
$independentOraclePath = $null
foreach ($row in @(
    @{ pin = $index.currentRun.artifacts.sourceOriginRecheck; available = $sourceOriginAvailable; label = 'ResearchOnly source-origin recheck' },
    @{ pin = $index.currentRun.artifacts.strictRefusalReceipt; available = $strictRefusalAvailable; label = 'Audited strict-route refusal receipt' },
    @{ pin = $index.currentRun.artifacts.independentOracle; available = $independentOracleAvailable; label = 'Audited exact GetLow independent oracle' }
)) {
    $optionalCandidatePath = Join-Path $coreRoot $row.pin.path
    if ($row.available) {
        $resolvedPath = Assert-FilePin $coreRoot $row.pin $row.label
        if ($row.label -eq 'ResearchOnly source-origin recheck') { $sourceOriginPath = $resolvedPath }
        elseif ($row.label -eq 'Audited strict-route refusal receipt') { $strictRefusalPath = $resolvedPath }
        else { $independentOraclePath = $resolvedPath }
    } elseif ($row.pin.evidenceAvailability -eq 'EvidenceUnavailable' -and
        -not (Test-Path -LiteralPath $optionalCandidatePath -PathType Leaf)) {
        Write-Host ("{0}: EvidenceUnavailable; historical path is absent, no result is inferred." -f $row.label)
    } else {
        throw ("{0} availability status does not match the retained historical file." -f $row.label)
    }
}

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
$roslynRequest = Get-Content -LiteralPath $roslynRequestPath -Raw | ConvertFrom-Json
$roslynResult = Get-Content -LiteralPath $roslynResultPath -Raw | ConvertFrom-Json
$sourceOrigin = if ($sourceOriginAvailable) { Get-Content -LiteralPath $sourceOriginPath -Raw | ConvertFrom-Json } else { $null }
$strictRefusal = if ($strictRefusalAvailable) { Get-Content -LiteralPath $strictRefusalPath -Raw | ConvertFrom-Json } else { $null }
$independentOracle = if ($independentOracleAvailable) { Get-Content -LiteralPath $independentOraclePath -Raw | ConvertFrom-Json } else { $null }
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
    $roslynRequest.OwnedBodyReferences.Count -ne 1 -or
    $roslynRequest.OwnedBodyReferences[0] -ne 'emu8080.Core.Utils.GetLow(System.UInt16):System.Byte' -or
    $roslynRequest.RootSelectors.Count -ne 1 -or
    $roslynRequest.RootSelectors[0] -ne 'emu8080.Core.Utils.GetLow(System.UInt16):System.Byte' -or
    $roslynRequest.SourcePaths.Count -ne 9 -or
    $roslynRequest.MetadataOnlyReferences.Count -ne 176 -or
    $roslynResult.schema -ne 'circuitweave.8080-roslyn-candidate-result/v2' -or
    $roslynResult.outcome -ne 'Passed' -or $roslynResult.stageExitCode -ne 0 -or
    $roslynResult.requestSha256 -ne $index.currentRun.artifacts.roslynRequest.sha256 -or
    $roslynResult.cscInputsManifestSha256 -ne $index.currentRun.artifacts.cscInputs.sha256 -or
    $roslynResult.candidateStatus -ne 'CandidateOnly' -or
    $roslynResult.symbol.Path -ne 'emu8080.Core/Utils.cs' -or
    $roslynResult.symbol.DeclaringType -ne 'emu8080.Core.Utils' -or
    $roslynResult.symbol.Member -ne 'GetLow' -or
    $roslynResult.symbol.ParameterTypes.Count -ne 1 -or
    $roslynResult.symbol.ParameterTypes[0] -ne 'System.UInt16' -or
    $roslynResult.symbol.ReturnType -ne 'System.Byte' -or
    $roslynResult.sourceRevision -ne 'NotEstablished' -or
    $roslynResult.canonicalHwirStatus -ne 'NotRun' -or
    $roslynResult.candidateHandoff.sha256 -ne $index.currentRun.artifacts.candidateHandoff.sha256 -or
    ($strictRefusalAvailable -and
        ($strictRefusal.capture.sha256 -ne $index.currentRun.artifacts.sdkProjectCapture.sha256 -or
         @($strictRefusal.checks).Count -ne 3 -or
         @($strictRefusal.checks | Where-Object { $_.exitCode -ne 2 -or $_.outputPresent -ne $false }).Count -ne 0 -or
         @($strictRefusal.checks | Where-Object { $_.expectedCode -eq 'CWHLS1017' }).Count -ne 2 -or
         @($strictRefusal.checks | Where-Object { $_.expectedCode -eq 'CWHLS1001' }).Count -ne 1 -or
         @($strictRefusal.checks | Where-Object { $_.expectedCode -eq 'CWHLS1017' -and $_.stderr -match '"code":"CWHLS1017"' }).Count -ne 2 -or
         @($strictRefusal.checks | Where-Object { $_.expectedCode -eq 'CWHLS1001' -and $_.stderr -match '"code":"CWHLS1001"' }).Count -ne 1)) -or
    ($sourceOriginAvailable -and
        ($sourceOrigin.status -ne 'ResearchOnly' -or
         $sourceOrigin.runId -ne $index.currentRun.runId -or
         $sourceOrigin.sourceRevision -ne 'NotEstablished' -or
         $sourceOrigin.runManifest.sha256 -ne $index.currentRun.artifacts.runManifest.sha256 -or
         $sourceOrigin.cscInputManifest.sha256 -ne $index.currentRun.artifacts.cscInputs.sha256)) -or
    ($independentOracleAvailable -and
        ($independentOracle.status -ne 'CandidateOnly' -or
         $independentOracle.runId -ne $index.currentRun.runId -or
         $independentOracle.handoffSha256 -ne $index.currentRun.artifacts.candidateHandoff.sha256 -or
         $independentOracle.independentVectors -ne 65536 -or
         $independentOracle.maskMutationFirstMismatch -ne 1 -or
         $independentOracle.canonicalHwir -ne 'NotRun' -or $independentOracle.rtl -ne 'NotRun')) -or
    ($hostSuiteLogAvailable -and
        (-not $hostSuiteText.Contains('APP_CONTAINER_8080_ROSLYN_RESULT') -or
         -not $hostSuiteText.Contains($index.currentRun.runId))) -or
    (Test-Path -LiteralPath (Join-Path $currentRoot 'studio.project.json') -PathType Leaf)) {
    throw 'Audited run manifest and GetLow candidate handoff do not agree with the pinned index.'
}

$historicalManifestPath = $null
if ($index.historicalRun.evidenceAvailability -eq 'Verified') {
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
} elseif ($index.historicalRun.evidenceAvailability -eq 'EvidenceUnavailable') {
    $historicalCandidatePath = Join-Path (Join-Path $coreRoot $index.historicalRun.runDirectoryRelativePath) $index.historicalRun.publishedWorkspace.manifestPath
    if (Test-Path -LiteralPath $historicalCandidatePath -PathType Leaf) {
        throw 'Historical publication availability status is stale; re-pin its exact bytes before audit.'
    }
    Write-Host 'Historical publication: EvidenceUnavailable; its pinned run directory is absent and no historical bytes are claimed.'
} else {
    throw 'Historical publication must be explicitly Verified or EvidenceUnavailable.'
}

Write-Host ''
Write-Host ("Audited run result ({0}): offline restore/Release build and exact GetLow Roslyn candidate; CandidateOnly." -f $index.currentRun.runId)
Write-Host 'Pinned Csc launch and stable response bytes were observed; this does not prove Csc consumed the response or read source inputs.'
Write-Host 'The audited run is GetLow(System.UInt16):System.Byte; canonical HWIR, MLIR, RTL, Studio publication, and ordinary loader remain NotRun.'
Write-Host 'cscProcessObservation=NotRun; cscProcessConsumption=NotRun; sdkClosureComplete=false; sdkClosure=NotEstablished; sourceRevision=NotEstablished; Source-to-RTL=Unmapped.'
Write-Host ("Audited run refusals: {0}; {1}; {2}." -f $index.currentRun.activeRefusals.newModeProducer,
    $index.currentRun.activeRefusals.missingRequiredGeneratorEvidence,
    $index.currentRun.activeRefusals.unqualifiedNativeEmitter)
Write-Host 'Historical output inventory verified separately: HWIR + SystemVerilog are from 2026-12-02; MLIR is absent and these bytes do not belong to the current run.'
if ($index.currentRun.auditStatus -like 'Superseded*') {
    Write-Host 'Historical detailed compiler diagnostics remain pinned to prior runs; freshest 8080 evidence was audited above.'
}

Write-Host ("Audited run manifest: {0}" -f $currentManifestPath)
Write-Host ("Audited candidate handoff: {0}" -f $candidatePath)
Write-Host ("Audited SDK capture: {0}" -f $capturePath)
Write-Host ("Audited generator-output observation: {0} (ObservedZeroForThisRun, unsigned)" -f $generatorPath)
Write-Host ("Audited import observation: {0}" -f $observationPath)
Write-Host ("Audited Csc launch observation: {0}" -f $cscLaunchPath)
Write-Host ("Audited stable response snapshot: {0}" -f $cscResponsePath)
Write-Host ("Audited build log: {0}" -f $buildLogPath)
Write-Host ("Audited project assets: {0}" -f $projectAssetsPath)
Write-Host ("Audited Csc input manifest: {0}" -f $cscInputsPath)
Write-Host ("Audited exact-symbol Roslyn request: {0}; result: {1}" -f $roslynRequestPath, $roslynResultPath)
if ($hostSuiteLogAvailable) { Write-Host ("Audited host-suite log: {0}" -f $hostSuiteLogPath) }
Write-Host ("Audited Csc analyzer crosswalk: {0}; Refused/Incomplete, accepted=false, dependency closure NotEvaluated." -f $crosswalkPath)
Write-Host ("Strict refusal receipt: {0}; CWHLS1017 strict route and CWHLS1001 changed-pin checks refused with no request output." -f $strictRefusalPath)
Write-Host ("Independent GetLow oracle: {0}; 65,536 values, CandidateOnly; canonical HWIR and RTL remain NotRun." -f $independentOraclePath)
Write-Host ("Source-origin recheck: {0}; ResearchOnly, sourceRevision remains NotEstablished." -f $sourceOriginPath)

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
    if ($index.historicalRun.evidenceAvailability -ne 'Verified' -or [string]::IsNullOrWhiteSpace($historicalManifestPath)) {
        throw 'Historical publication is EvidenceUnavailable; the launcher will not be invoked.'
    }
    $launcher = Join-Path (Split-Path -Parent (Split-Path -Parent $sampleRoot)) 'Run-CircuitWeave-Studio.cmd'
    $profilePath = [IO.Path]::GetFullPath($ToolProfile)
    if (-not (Test-Path -LiteralPath $launcher -PathType Leaf)) { throw "Studio launcher not found: $launcher" }
    if (-not (Test-Path -LiteralPath $profilePath -PathType Leaf)) { throw "Tool profile not found: $profilePath" }
    Write-Warning 'Opening the separately verified 2026-12-02 historical publication. This does not open or qualify freshestAvailableRun.'
    & $launcher --project $historicalManifestPath --external-tools-profile $profilePath
    exit $LASTEXITCODE
}

if ($index.freshestAvailableRun.PSObject.Properties.Name -contains 'v7RuntimeClosureEvidence') {
    $v7Pin = $index.freshestAvailableRun.v7RuntimeClosureEvidence
    $v7TargetPath = Assert-FilePin $latestCoreRoot $v7Pin.targetResolvedAnalyzerInventory 'Freshest-run v7 target analyzer inventory'
    $v7RolePath = Assert-FilePin $latestCoreRoot $v7Pin.analyzerPeRoleClassification 'Freshest-run v7 PE role report'
    $v7ClosurePath = Assert-FilePin $latestCoreRoot $v7Pin.runtimeBindingClosure 'Freshest-run v7 runtime closure'
    $v7RoleSetPath = Assert-FilePin $latestCoreRoot $v7Pin.exactRunRoleSet 'Freshest-run v7 exact-run role set'
    $v7WrongPinLogPath = Assert-FilePin $latestCoreRoot $v7Pin.wrongPinRefusal 'Freshest-run v7 wrong-pin refusal log'
    $v7WrongPinLog = Get-Content -LiteralPath $v7WrongPinLogPath -Raw
    $v7Target = Get-Content -LiteralPath $v7TargetPath -Raw | ConvertFrom-Json
    $v7Role = Get-Content -LiteralPath $v7RolePath -Raw | ConvertFrom-Json
    $v7Closure = Get-Content -LiteralPath $v7ClosurePath -Raw | ConvertFrom-Json
    $v7RoleSet = Get-Content -LiteralPath $v7RoleSetPath -Raw | ConvertFrom-Json
    $v7CscInputPath = Resolve-ContainedFile $latestRoot $latestManifest.cscInputs.path 'Freshest-run v7 Csc inputs'
    $v7CscInputs = Get-Content -LiteralPath $v7CscInputPath -Raw | ConvertFrom-Json
    $v7ManifestSha = [string]$index.freshestAvailableRun.runManifest.sha256
    $v7CscSha = [string]$latestManifest.cscInputs.sha256
    $unmatchedV7Inputs = @($v7CscInputs.analyzers | Where-Object {
        $inputRow = $_
        @($v7Target.analyzers | Where-Object {
            $_.byteLength -eq $inputRow.bytes -and $_.sha256 -ceq $inputRow.Sha256
        }).Count -ne 1
    })
    $roleCounts = @($v7Role.rows | Group-Object independentPeRole)
    $diagnosticCount = @($v7Role.rows | Where-Object independentPeRole -eq 'DiagnosticAnalyzer').Count
    $generatorCount = @($v7Role.rows | Where-Object independentPeRole -eq 'SourceGenerator').Count
    $unknownCount = @($v7Role.rows | Where-Object independentPeRole -eq 'Unknown').Count
    if ($v7Pin.qualification -ne 'DiagnosticOnly' -or $v7Pin.admission -ne 'NotAdmitted' -or
        $v7Target.runId -ne $latestManifest.runId -or $v7Target.runManifestSha256 -ne $v7ManifestSha -or
        $v7Target.projectCaptureSha256 -ne $latestManifest.sdkProjectCapture.sha256 -or
        $v7Target.projectAssetsSha256 -ne $latestManifest.projectAssets.sha256 -or
        @($v7Target.analyzers).Count -ne 10 -or @($v7CscInputs.analyzers).Count -ne 10 -or
        $unmatchedV7Inputs.Count -ne 0 -or
        $v7Role.schema -ne 'circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2' -or
        $v7Role.runId -ne $latestManifest.runId -or $v7Role.runManifestSha256 -ne $v7ManifestSha -or
        $v7Role.cscInputCaptureSha256 -ne $v7CscSha -or
        $v7Role.targetResolvedAnalyzerInventorySha256 -ne $v7Pin.targetResolvedAnalyzerInventory.sha256 -or
        $v7Role.dependencyClosure -ne 'NotEstablished' -or $v7Role.sdkClosureComplete -ne $false -or
        $v7Role.generatorCallbacks -ne 'NotEstablished' -or $v7Role.acceptedZeroOutput -ne 'NotEstablished' -or
        @($v7Role.rows).Count -ne 10 -or $diagnosticCount -ne 1 -or $generatorCount -ne 3 -or $unknownCount -ne 6 -or
        $v7Closure.schema -ne 'circuitweave.csharp-hls-runtime-binding-closure-diagnostic/v1' -or
        $v7Closure.runId -ne $latestManifest.runId -or $v7Closure.runManifestSha256 -ne $v7ManifestSha -or
        $v7Closure.cscInputCaptureSha256 -ne $v7CscSha -or
        $v7Closure.targetInventorySha256 -ne $v7Pin.targetResolvedAnalyzerInventory.sha256 -or
        $v7Closure.roleReportSha256 -ne $v7Pin.analyzerPeRoleClassification.sha256 -or
        $v7Closure.status -ne 'Incomplete' -or $v7Closure.closureComplete -ne $false -or
        $v7Closure.sdkClosureComplete -ne $false -or $v7Closure.generatorCallbacks -ne 'NotEstablished' -or
        $v7Closure.acceptedZeroOutput -ne 'NotEstablished' -or $v7Closure.rootCount -ne 10 -or
        $v7Closure.rehashedLoadedImageCount -ne 49 -or $v7Closure.reachableImageCount -ne 33 -or
        $v7Closure.joinedEdgeCount -ne 75 -or $v7Closure.binderEventCount -ne 666 -or
        @($v7Closure.incompleteReasons).Count -ne 233 -or
        $v7RoleSet.schema -ne 'circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1' -or
        $v7RoleSet.runId -ne $latestManifest.runId -or $v7RoleSet.runManifestSha256 -ne $v7ManifestSha -or
        $v7RoleSet.cscInputCaptureSha256 -ne $v7CscSha -or
        $v7RoleSet.roleReportSha256 -ne $v7Pin.analyzerPeRoleClassification.sha256 -or
        $v7RoleSet.runtimeBindingClosureSha256 -ne $v7Pin.runtimeBindingClosure.sha256 -or
        $v7RoleSet.qualification -ne 'DiagnosticOnly' -or $v7RoleSet.admission -ne 'NotAdmitted' -or
        $v7RoleSet.completeRoleCount -ne 4 -or $v7RoleSet.partialRoleCount -ne 5 -or
        $v7RoleSet.unknownRoleCount -ne 1 -or $v7RoleSet.refusedCount -ne 0 -or
        $v7Pin.wrongPinRefusal.exitCode -eq 0 -or
        $v7WrongPinLog -notmatch [regex]::Escape([string]$v7Pin.wrongPinRefusal.expectedError) -or
        $v7Pin.closureComplete -ne $false -or $v7Pin.sdkClosureComplete -ne $false -or
        $v7Pin.generatorCallbacks -ne 'NotEstablished' -or $v7Pin.acceptedZeroOutput -ne 'NotEstablished') {
        throw 'Freshest-run v7 target/role/closure/role-set evidence pins or diagnostic-only boundaries changed.'
    }
    Write-Host 'Freshest-run v7 closure evidence verified: 10/10 Csc roots, 49 hashed images, 33 reachable, 75 edges, 666 events; closure incomplete and not admitted.'
}

if ($index.freshestAvailableRun.v7RuntimeClosureEvidence.PSObject.Properties.Name -contains 'supportDependencyCrosswalk') {
    $supportPin = $index.freshestAvailableRun.v7RuntimeClosureEvidence.supportDependencyCrosswalk
    $supportPath = Assert-FilePin $latestCoreRoot $supportPin 'Freshest-run support-dependency crosswalk'
    $support = Get-Content -LiteralPath $supportPath -Raw | ConvertFrom-Json
    $wrongClosurePath = Assert-FilePin $latestCoreRoot $supportPin.negativeClosurePinRefusal 'Freshest-run support-crosswalk wrong-closure refusal'
    $wrongClosureText = Get-Content -LiteralPath $wrongClosurePath -Raw
    $supportRows = @($support.supportDependencyRows)
    $supportRow = @($supportRows | Where-Object { $_.targetSha256 -ceq '4fd0ef95741502a1810cf73c55b5409f014608b9b0478a3023481ce3de71e4f4' })
    $supportBindings = @()
    if ($supportRow.Count -eq 1) { $supportBindings = @($supportRow[0].bindings) }
    $supportCliPath = Resolve-ContainedFile $latestCoreRoot $supportPin.currentCliPath 'Freshest-run support-crosswalk CLI'
    $supportCliBytes = [IO.File]::ReadAllBytes($supportCliPath)
    if ($support.schema -ne 'circuitweave.csharp-hls-csc-analyzer-invocation-crosswalk-diagnostic/v3' -or
        $support.qualification -ne 'DiagnosticOnly' -or $support.admission -ne 'NotAdmitted' -or
        $support.status -ne 'DiagnosticOnly' -or $support.runId -ne $latestManifest.runId -or
        $support.runManifestSha256 -ne $v7ManifestSha -or
        $support.runtimeClosureSha256 -ne $v7Pin.runtimeBindingClosure.sha256 -or
        $support.runtimeClosureStatus -ne 'Incomplete' -or $support.sdkClosureComplete -ne $false -or
        $support.dependencyClosure -ne 'NotEstablished' -or $support.rawPeRolesPreserved -ne $true -or
        $support.inferredGeneratorSupportDependencyCount -ne 1 -or
        $support.refusedOrUnresolvedTargetCount -ne 9 -or $supportRows.Count -ne 10 -or
        $supportRow.Count -ne 1 -or $supportRow[0].peRole -ne 'Unknown' -or
        $supportRow[0].targetRoleScan -ne 'Unknown' -or
        $supportRow[0].disposition -ne 'GeneratorSupportDependency' -or
        $supportBindings.Count -ne 1 -or $supportBindings[0].successfulEventCount -ne 1 -or
        $supportBindings[0].requesterContextMatched -ne $true -or
        $supportBindings[0].admission -ne 'NotAdmitted' -or
        $supportPin.currentCliByteLength -ne $supportCliBytes.Length -or
        $supportPin.currentCliSha256 -ne (Get-FileHash -LiteralPath $supportCliPath -Algorithm SHA256).Hash.ToLowerInvariant() -or
        $supportPin.negativeClosurePinRefusal.exitCode -ne 2 -or
        $supportPin.negativeClosurePinRefusal.outputCreated -ne $false -or
        $wrongClosureText -notmatch 'Runtime closure SHA mismatch') {
        throw 'Freshest-run support-dependency evidence pin, exact target relation, or diagnostic-only boundary changed.'
    }
    Write-Host 'Freshest-run support-dependency diagnostic verified: exact byte-pinned relation, raw PE role Unknown preserved, one inferred row, no admission.'
}
Write-Host 'No GUI, compiler, MLIR, RTL, or native tool was launched. Pass -OpenHistoricalPublication only to open the historical publication explicitly.'
exit 0
