param(
    [Parameter(Position=0)][ValidateSet('GetLow','GetHigh','GetValue')][string]$Method,
    [switch]$VerifyOnly,
    [ValidateSet('allstages','cwsolution','cwproject')][string]$Container='allstages'
)

$ErrorActionPreference = 'Stop'
Import-Module Microsoft.PowerShell.Utility -ErrorAction Stop
. (Join-Path $PSScriptRoot 'Actual8080PathSafety.ps1')

$base = [IO.Path]::GetFullPath($PSScriptRoot)
$repo = [IO.Path]::GetFullPath((Join-Path $base '../..'))
$current = Get-Content -LiteralPath (Join-Path $base 'current.json') -Raw | ConvertFrom-Json
if ($current.schema -cne 'circuitweave.studio.actual8080-current/v1' -or
    $current.runId -cne '20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd' -or
    $current.status -cne 'EvidenceOnly' -or $current.studioLoadable -ne $false) {
    throw 'Actual8080 root evidence pointer status/run mismatch.'
}

$rootManifestPath = Get-ContainedFullPath -Path (Join-Path $base $current.manifest) -Root $base -Description 'Root evidence manifest'
if ((Get-FileHash -LiteralPath $rootManifestPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $current.manifestSha256) {
    throw 'Root evidence manifest SHA-256 mismatch.'
}
$rootManifest = Get-Content -LiteralPath $rootManifestPath -Raw | ConvertFrom-Json
if ($rootManifest.schema -cne 'circuitweave.studio.actual8080-evidence-snapshot/v1' -or
    $rootManifest.runId -cne $current.runId -or $rootManifest.qualification -cne 'CandidateOnly' -or
    $rootManifest.studioLoadable -ne $false) {
    throw 'Root evidence manifest run/qualification status mismatch.'
}
foreach ($pinned in $rootManifest.files) {
    $filePath = Get-Actual8080EvidencePath -Base $base -RelativePath $pinned.path
    if (-not (Test-Path -LiteralPath $filePath -PathType Leaf)) { throw "Root evidence file missing: $($pinned.path)" }
    $file = Get-Item -LiteralPath $filePath
    $sha = (Get-FileHash -LiteralPath $filePath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($file.Length -ne [long]$pinned.byteLength -or $sha -ne $pinned.sha256) { throw "Root evidence pin mismatch: $($pinned.path)" }
}

$indexPath = Get-ContainedFullPath -Path (Join-Path $base 'candidate-projects/index-b107.json') -Root $base -Description 'Fresh candidate project index'
$indexInfo = Get-Item -LiteralPath $indexPath
$indexHash = (Get-FileHash -LiteralPath $indexPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($indexInfo.Length -ne 3223 -or $indexHash -cne 'd9f45c8f7eeaf3b889b8c320db5ac27893acc51a69d69d29d7965726d7929030') {
    throw 'Fresh b107 candidate index size/SHA-256 pin mismatch.'
}
$index = Get-Content -LiteralPath $indexPath -Raw | ConvertFrom-Json
if ($index.schema -cne 'circuitweave.studio.actual8080-candidate-project-index/v2' -or $index.defaultMethod -cne 'GetLow') {
    throw 'Actual8080 candidate index schema/default mismatch.'
}
$requiredMethods = @('GetLow','GetHigh','GetValue')
if (@($index.entries).Count -ne $requiredMethods.Count) { throw 'Candidate index must contain exactly three immutable method entries.' }
foreach ($requiredMethod in $requiredMethods) {
    if (@($index.entries | Where-Object { $_.method -ceq $requiredMethod }).Count -ne 1) {
        throw "Candidate index has a missing or ambiguous $requiredMethod entry."
    }
}

$allowedRoot = [IO.Path]::GetFullPath((Join-Path $base 'candidate-projects'))
$validatedEntries = @{}
foreach ($entry in $index.entries) {
    if ($entry.qualification -cne 'CandidateOnly' -or $entry.loaderTrust -cne 'StructuralOnly') {
        throw "Candidate index status mismatch for $($entry.method); automatic promotion or trust lowering is forbidden."
    }
    if ($entry.method -ceq $index.defaultMethod) {
        if ($entry.evidenceScope -cne 'FreshCurrentRun') { throw 'Default GetLow entry is not marked as the fresh run.' }
    } elseif ($entry.evidenceScope -cne 'HistoricalSnapshot') {
        throw "$($entry.method) must remain identified as a historical immutable snapshot."
    }

    $projectPath = Get-ContainedFullPath -Path (Join-Path $base $entry.project) -Root $allowedRoot -Description "Candidate project $($entry.method)"
    if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) { throw "Candidate project missing: $($entry.project)" }
    $projectBytes = [IO.File]::ReadAllBytes($projectPath)
    $projectHash = (Get-FileHash -LiteralPath $projectPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($projectBytes.Length -ne [long]$entry.projectByteLength -or $projectHash -ne $entry.projectSha256) {
        throw "Candidate project manifest size/SHA pin mismatch: $($entry.method)"
    }
    $project = [Text.Encoding]::UTF8.GetString($projectBytes) | ConvertFrom-Json
    if ($project.schemaVersion -cne 'cwstudio.project/v1' -or $project.projectId -cne $entry.projectId -or
        $project.title -notmatch 'CandidateOnly / StructuralOnly' -or
        $project.defaultGraphArtifactId -cne $entry.selectedGraphArtifactId -or
        @($project.artifacts).Count -ne [int]$entry.artifactCount) {
        throw "Candidate project schema/status/top identity mismatch: $($entry.method)"
    }
    $graphArtifact = @($project.artifacts | Where-Object { $_.id -ceq $entry.selectedGraphArtifactId })
    if ($graphArtifact.Count -ne 1 -or $graphArtifact[0].kind -cne 'hardwareIr' -or
        $graphArtifact[0].sha256 -cne $entry.selectedGraphSha256) {
        throw "Candidate graph artifact SHA does not match the candidate index: $($entry.method)"
    }
    $artifactRoot = Split-Path -Parent $projectPath
    foreach ($artifact in $project.artifacts) {
        if ($null -eq $artifact.sha256 -or $null -eq $artifact.byteLength) { throw "Unpinned candidate artifact: $($artifact.id)" }
        $path = Get-ContainedFullPath -Path (Join-Path $artifactRoot $artifact.relativePath) -Root $artifactRoot -Description "Candidate artifact $($artifact.id)"
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Candidate artifact missing: $($artifact.id)" }
        $file = Get-Item -LiteralPath $path
        $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($file.Length -ne [long]$artifact.byteLength -or $sha -ne $artifact.sha256) { throw "Candidate artifact pin mismatch: $($entry.method)/$($artifact.id)" }
    }

    $runArtifacts = @($project.artifacts | Where-Object { $_.id -ceq $entry.runManifestArtifactId })
    if ($runArtifacts.Count -ne 1 -or $runArtifacts[0].relativePath -cne 'artifacts/run/run-manifest.json') {
        throw "Run-manifest artifact is missing or ambiguous: $($entry.method)"
    }
    $runManifestPath = Get-ContainedFullPath -Path (Join-Path $artifactRoot $runArtifacts[0].relativePath) -Root $artifactRoot -Description "Run manifest $($entry.method)"
    $runManifest = Get-Content -LiteralPath $runManifestPath -Raw | ConvertFrom-Json
    if ($runManifest.runId -cne $entry.runId) { throw "Index/run-manifest runId mismatch: $($entry.method)" }
    $validatedEntries[$entry.method] = [pscustomobject]@{ Entry=$entry; ProjectPath=$projectPath; Project=$project; ProjectHash=$projectHash }
}

$defaultEntry = $validatedEntries[$index.defaultMethod].Entry
$containers = @{}
foreach ($containerName in @('Actual8080-AllStages.cwsolution','Actual8080-b107.cwsolution','Actual8080-b107.cwproject','Actual8080.cwsolution','Actual8080.cwproject')) {
    $containerPin = @($index.containers | Where-Object { $_.path -ceq $containerName })
    if ($containerPin.Count -ne 1) { throw "No unique exact pin for $containerName." }
    $containerPath = Get-ContainedFullPath -Path (Join-Path $base $containerName) -Root $base -Description "Studio container $containerName"
    $containerBytes = [IO.File]::ReadAllBytes($containerPath)
    $containerHash = (Get-FileHash -LiteralPath $containerPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($containerBytes.Length -ne [long]$containerPin[0].byteLength -or $containerHash -ne $containerPin[0].sha256) {
        throw "Studio container size/SHA mismatch: $containerName"
    }
    $containerDoc = [Text.Encoding]::UTF8.GetString($containerBytes) | ConvertFrom-Json
    if ($containerDoc.schema -cne 'cwstudio.solution/v1' -or $containerDoc.publication -cne $defaultEntry.project) {
        throw "Studio container does not resolve to the fresh default GetLow publication: $containerName"
    }
    $containers[$containerName] = [pscustomobject]@{ Path=$containerPath; Document=$containerDoc }
}

if ([string]::IsNullOrWhiteSpace($Method)) {
    $entry = $defaultEntry
    $containerName = switch ($Container) {
        'cwsolution' { 'Actual8080.cwsolution' }
        'cwproject' { 'Actual8080.cwproject' }
        'allstages' { 'Actual8080-AllStages.cwsolution' }
    }
    $openPath = $containers[$containerName].Path
} else {
    $entry = $validatedEntries[$Method].Entry
    $openPath = $validatedEntries[$Method].ProjectPath
}

$launcher = Join-Path $repo 'Run-CircuitWeave-Studio.cmd'
if (-not (Test-Path -LiteralPath $launcher -PathType Leaf)) { throw "non-WinUI UIv2 launcher missing: $launcher" }
$historical = $entry.evidenceScope -ceq 'HistoricalSnapshot'
if ($historical) { $selected = "Historical $Method snapshot (run $($entry.runId))" }
else { $selected = "GetLow fresh CandidateOnly default (run $($entry.runId))" }
if ($VerifyOnly) { Write-Host "Verified $selected; selected entry point: $openPath"; exit 0 }
Write-Host "Opening Intel 8080 $selected / StructuralOnly (project SHA-256 $($validatedEntries[$entry.method].ProjectHash)); canonical HWIR=$($entry.canonicalHwir)."
& $launcher --project ([IO.Path]::GetFullPath($openPath))
exit $LASTEXITCODE
