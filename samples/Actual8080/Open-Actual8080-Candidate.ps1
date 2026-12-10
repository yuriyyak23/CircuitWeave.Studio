param(
 [Parameter(Position=0)][ValidateSet('GetLow','GetHigh','GetValue')][string]$Method,
 [ValidateSet('cwsolution','cwproject')][string]$Container='cwsolution'
)
$ErrorActionPreference='Stop'
$base=[IO.Path]::GetFullPath($PSScriptRoot)
$repo=[IO.Path]::GetFullPath((Join-Path $base '../..'))
$index=Get-Content -LiteralPath (Join-Path $base 'candidate-projects/index.json') -Raw | ConvertFrom-Json
if($index.schema -cne 'circuitweave.studio.actual8080-candidate-project-index/v1' -or $index.runId -cne '20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd' -or $index.defaultMethod -cne 'GetLow'){throw 'Actual8080 candidate index schema/run/default pin mismatch.'}
if([string]::IsNullOrWhiteSpace($Method)){
  $entry=@($index.entries|Where-Object method -CEQ $index.defaultMethod)
  if($entry.Count -ne 1){throw 'Default GetLow project pin is missing or ambiguous.'}
  $containerName=if($Container -eq 'cwsolution'){'Actual8080.cwsolution'}else{'Actual8080.cwproject'}
  $containerPin=@($index.containers|Where-Object path -CEQ $containerName)
  if($containerPin.Count -ne 1){throw "No exact pin for $containerName."}
  $containerPath=Join-Path $base $containerName
  if(-not(Test-Path -LiteralPath $containerPath -PathType Leaf)){throw "Studio container missing: $containerPath"}
  $containerBytes=[IO.File]::ReadAllBytes($containerPath);$containerHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($containerBytes)).ToLowerInvariant()
  if($containerBytes.Length -ne [long]$containerPin[0].byteLength -or $containerHash -ne $containerPin[0].sha256){throw 'Studio solution/project container size/SHA mismatch.'}
  $container=[Text.Encoding]::UTF8.GetString($containerBytes)|ConvertFrom-Json
  if($container.schema -cne 'cwstudio.solution/v1' -or $container.publication -cne $entry[0].project){throw 'Studio container does not reference the pinned default publication.'}
  $openPath=$containerPath
}else{
  $entry=@($index.entries|Where-Object method -CEQ $Method)
  if($entry.Count -ne 1){throw "No unique project pin for $Method."}
  $openPath=[IO.Path]::GetFullPath((Join-Path $base $entry[0].project))
}
$projectPath=[IO.Path]::GetFullPath((Join-Path $base $entry[0].project))
$allowedRoot=[IO.Path]::GetFullPath((Join-Path $base 'candidate-projects'))
if(-not $projectPath.StartsWith($allowedRoot,[StringComparison]::OrdinalIgnoreCase)){throw 'Project path escapes candidate-projects.'}
$projectBytes=[IO.File]::ReadAllBytes($projectPath);$projectHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($projectBytes)).ToLowerInvariant()
if($projectBytes.Length -ne [long]$entry[0].projectByteLength -or $projectHash -ne $entry[0].projectSha256){throw 'Candidate project manifest size/SHA pin mismatch.'}
$project=[Text.Encoding]::UTF8.GetString($projectBytes)|ConvertFrom-Json
if($project.schemaVersion -cne 'cwstudio.project/v1' -or $project.projectId -cne $entry[0].projectId -or $project.title -notmatch 'CandidateOnly / StructuralOnly' -or $project.defaultGraphArtifactId -ne $entry[0].selectedGraphArtifactId){throw 'Candidate project schema/status/top identity mismatch.'}
foreach($artifact in $project.artifacts){if($null -eq $artifact.sha256 -or $null -eq $artifact.byteLength){throw "Unpinned candidate artifact: $($artifact.id)"};$path=[IO.Path]::GetFullPath((Join-Path (Split-Path $projectPath -Parent) $artifact.relativePath));if(-not $path.StartsWith((Split-Path $projectPath -Parent),[StringComparison]::OrdinalIgnoreCase)){throw 'Artifact path escapes candidate project.'};if(-not(Test-Path -LiteralPath $path -PathType Leaf)){throw "Candidate artifact missing: $($artifact.id)"};$f=Get-Item -LiteralPath $path;$h=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant();if($f.Length -ne [long]$artifact.byteLength -or $h -ne $artifact.sha256){throw "Candidate artifact pin mismatch: $($artifact.id)"}}
$launcher=Join-Path $repo 'Run-CircuitWeave-Studio.cmd'
if(-not(Test-Path -LiteralPath $launcher -PathType Leaf)){throw "non-WinUI UIv2 launcher missing: $launcher"}
$selected=if([string]::IsNullOrWhiteSpace($Method)){'GetLow default'}else{$Method+' override'}
Write-Host "Opening Intel 8080 $selected CandidateOnly / StructuralOnly (project SHA-256 $projectHash); canonical HWIR=NotRun."
& $launcher --project ([IO.Path]::GetFullPath($openPath))
exit $LASTEXITCODE
