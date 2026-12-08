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
    $index.currentRun.hostCommand.exitCode -ne 0 -or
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
    if ($index.freshestAvailableRun.sourcePinDisposition -ne 'ApprovedSnapshotPin' -or
        $latestManifest.sourcePinDisposition -ne 'ApprovedSnapshotPin' -or
        $index.freshestAvailableRun.sourceTreeSha256 -ne '2b683885b75fed35339b020296989d57fab913a8a74824ce872dc40de54d9d21') {
        throw 'Freshest run no longer identifies the approved full-root source snapshot pin.'
    }
    $latestRestorePath = Assert-FilePin $latestRoot $index.freshestAvailableRun.restoreReceipt 'Freshest-run offline restore receipt'
    $latestRestore = Get-Content -LiteralPath $latestRestorePath -Raw | ConvertFrom-Json
    if ($latestRestore.sourcePinDisposition -ne 'ApprovedSnapshotPin' -or
        $latestRestore.sourceTreeSha256 -ne $index.freshestAvailableRun.sourceTreeSha256 -or
        $latestRestore.sourceTreeSha256After -ne $index.freshestAvailableRun.sourceTreeSha256 -or
        $latestRestore.ExitCode -ne 0 -or $latestRestore.Status -ne 'CandidateOnly' -or
        $latestRestore.AppContainerProfileDeleted -ne $true -or $latestRestore.JobClosed -ne $true -or
        $latestRestore.AclsRestored -ne $true) {
        throw 'Freshest-run restore receipt does not match the approved source pin and isolated successful restore.'
    }
    $latestGeneratedReceiptPath = Assert-FilePin $latestRoot $index.freshestAvailableRun.generatedOutputCaptureReceipt 'Freshest-run Csc generated-output receipt'
    $latestGeneratedReceipt = Get-Content -LiteralPath $latestGeneratedReceiptPath -Raw | ConvertFrom-Json
    if ($latestManifest.generatedOutputCapture.status -ne 'DiagnosticOnly/NotAdmitted' -or
        $latestManifest.generatedOutputCapture.receipt.sha256 -ne $index.freshestAvailableRun.generatedOutputCaptureReceipt.sha256 -or
        $latestGeneratedReceipt.qualification -ne 'DiagnosticOnly' -or
        $latestGeneratedReceipt.admission -ne 'NotAdmitted' -or
        $latestGeneratedReceipt.childExitCode -ne 0 -or
        $latestGeneratedReceipt.executableSha256 -ne '54933132213103c0ae1ce877cc4f4f162402880d66a9a6ca92ba41045bbf55fe' -or
        @($latestGeneratedReceipt.files).Count -ne 0 -or
        $index.freshestAvailableRun.generatedOutputCaptureReceipt.acceptedZeroOutput -ne 'NotEstablished') {
        throw 'Freshest-run Csc generated-output receipt does not match its diagnostic-only zero-file observation.'
    }
    Write-Host 'Freshest-run approved source root, isolated restore, and Csc output receipt pins verified; zero output remains unsigned/unaccepted.'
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
            @($targetInventory.analyzers).Count -ne 11 -or $cscAnalyzerRows.Count -ne 10 -or $unmatchedCscRows.Count -ne 0) {
            throw 'Freshest-run target-resolved analyzer inventory is not pinned to exact assets or no longer covers every Csc input image hash.'
        }
        Write-Host 'Freshest-run target resolution matches all 10 Csc analyzer images by length/SHA among 11 resolved rows; target-only DiagnosticOnly, no Csc execution or admission.'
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
            @($roleTarget.analyzers).Count -ne 11 -or $roleLoad.truncated -ne $false -or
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
            @($runtimeClosure.incompleteReasons).Count -ne 274 -or
            $closureInput.analyzers.Count -ne 10 -or $closureLoad.truncated -ne $false -or
            $closureLoad.binderEventsTruncated -ne $false -or
            $closureJoin.observationSha256 -ne $runtimeClosure.managedLoadObservationSha256 -or
            $closureRole.runManifestSha256 -ne $runtimeClosure.runManifestSha256) {
            throw 'Freshest-run runtime binding graph pins, same-run joins, or incomplete diagnostic status changed.'
        }
        if (@($runtimeClosure.loadedImages | Where-Object { $_.byteHashVerified -ne $true -or $_.metadataIdentityVerified -ne $true }).Count -ne 0 -or
            @($runtimeClosure.analyzerRoots | Where-Object { $_.exactTargetInventoryJoin -ne $true }).Count -ne 0 -or
            @($runtimeClosure.incompleteReasons | Where-Object { $_ -like 'NoObservedBindForReference:*' }).Count -lt 1 -or
            @($runtimeClosure.incompleteReasons | Where-Object { $_ -like 'UnattributedReachableBind:*' }).Count -lt 1 -or
            @($runtimeClosure.incompleteReasons | Where-Object { $_ -like 'FailedReachableResolutionProbe:*' }).Count -lt 1) {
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
            elseif ($rawEvent.eventId -eq 292) { $rawSuccess = $payload.Result -eq '1' }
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
    Write-Host ("Freshest available run (not reconciled into the detailed audit): {0}" -f $latestManifest.runId)
    Write-Host 'Freshest run qualification: CandidateOnly; HWIR/RTL/publication/ordinary loader NotRun; sourceRevision NotEstablished; sdkClosureComplete=false; Source-to-RTL Unmapped.'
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
$hostSuiteLogPath = Assert-FilePin $coreRoot $index.currentRun.artifacts.hostSuiteLog 'Audited host-suite log'
$sourceOriginPath = Assert-FilePin $coreRoot $index.currentRun.artifacts.sourceOriginRecheck 'ResearchOnly source-origin recheck'
$strictRefusalPath = Assert-FilePin $coreRoot $index.currentRun.artifacts.strictRefusalReceipt 'Audited strict-route refusal receipt'
$independentOraclePath = Assert-FilePin $coreRoot $index.currentRun.artifacts.independentOracle 'Audited exact GetLow independent oracle'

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
$sourceOrigin = Get-Content -LiteralPath $sourceOriginPath -Raw | ConvertFrom-Json
$strictRefusal = Get-Content -LiteralPath $strictRefusalPath -Raw | ConvertFrom-Json
$independentOracle = Get-Content -LiteralPath $independentOraclePath -Raw | ConvertFrom-Json
$hostSuiteText = Get-Content -LiteralPath $hostSuiteLogPath -Raw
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
    $strictRefusal.capture.sha256 -ne $index.currentRun.artifacts.sdkProjectCapture.sha256 -or
    @($strictRefusal.checks).Count -ne 3 -or
    @($strictRefusal.checks | Where-Object { $_.exitCode -ne 2 -or $_.outputPresent -ne $false }).Count -ne 0 -or
    @($strictRefusal.checks | Where-Object { $_.expectedCode -eq 'CWHLS1017' }).Count -ne 2 -or
    @($strictRefusal.checks | Where-Object { $_.expectedCode -eq 'CWHLS1001' }).Count -ne 1 -or
    @($strictRefusal.checks | Where-Object { $_.expectedCode -eq 'CWHLS1017' -and $_.stderr -match '"code":"CWHLS1017"' }).Count -ne 2 -or
    @($strictRefusal.checks | Where-Object { $_.expectedCode -eq 'CWHLS1001' -and $_.stderr -match '"code":"CWHLS1001"' }).Count -ne 1 -or
    $sourceOrigin.status -ne 'ResearchOnly' -or
    $sourceOrigin.runId -ne $index.currentRun.runId -or
    $sourceOrigin.sourceRevision -ne 'NotEstablished' -or
    $sourceOrigin.runManifest.sha256 -ne $index.currentRun.artifacts.runManifest.sha256 -or
    $sourceOrigin.cscInputManifest.sha256 -ne $index.currentRun.artifacts.cscInputs.sha256 -or
    $independentOracle.status -ne 'CandidateOnly' -or
    $independentOracle.runId -ne $index.currentRun.runId -or
    $independentOracle.handoffSha256 -ne $index.currentRun.artifacts.candidateHandoff.sha256 -or
    $independentOracle.independentVectors -ne 65536 -or
    $independentOracle.maskMutationFirstMismatch -ne 1 -or
    $independentOracle.canonicalHwir -ne 'NotRun' -or $independentOracle.rtl -ne 'NotRun' -or
    -not $hostSuiteText.Contains('APP_CONTAINER_8080_ROSLYN_RESULT') -or
    -not $hostSuiteText.Contains($index.currentRun.runId) -or
    (Test-Path -LiteralPath (Join-Path $currentRoot 'studio.project.json') -PathType Leaf)) {
    throw 'Audited run manifest and GetLow candidate handoff do not agree with the pinned index.'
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
Write-Host ("Audited run result ({0}): offline restore/Release build and exact GetLow Roslyn candidate; CandidateOnly." -f $index.currentRun.runId)
Write-Host 'Pinned Csc launch and stable response bytes were observed; this does not prove Csc consumed the response or read source inputs.'
Write-Host 'The audited run is GetLow(System.UInt16):System.Byte; canonical HWIR, MLIR, RTL, Studio publication, and ordinary loader remain NotRun.'
Write-Host 'cscProcessObservation=NotRun; cscProcessConsumption=NotRun; sdkClosureComplete=false; sdkClosure=NotEstablished; sourceRevision=NotEstablished; Source-to-RTL=Unmapped.'
Write-Host ("Audited run refusals: {0}; {1}; {2}." -f $index.currentRun.activeRefusals.newModeProducer,
    $index.currentRun.activeRefusals.missingRequiredGeneratorEvidence,
    $index.currentRun.activeRefusals.unqualifiedNativeEmitter)
Write-Host 'Historical output inventory verified separately: HWIR + SystemVerilog are from 2026-12-02; MLIR is absent and these bytes do not belong to the current run.'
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
Write-Host ("Audited host-suite log: {0}" -f $hostSuiteLogPath)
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


