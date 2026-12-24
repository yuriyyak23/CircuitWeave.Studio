#requires -Version 7.4
# Independent ExplicitFilesOnly SDK export. No Host admission or publication authority.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CoreCheckout,
    [Parameter(Mandatory)][string]$OutputParent
)
$ErrorActionPreference = 'Stop'
function Get-Actual8080Sha([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Invoke-Actual8080Stage([string]$Name, [string]$Tool, [string[]]$Arguments) {
    $started = Get-Date -Format o
    & $Tool @Arguments > "$root/$Name.log" 2> "$root/$Name.err"
    $code = $LASTEXITCODE
    @{date=$started;cwd=$PWD.Path;tool=$Tool;argv=$Arguments;exitCode=$code} |
        ConvertTo-Json -Compress | Add-Content "$root/commands.ndjson"
    if ($code) { throw "$Name failed ($code). See $root/$Name.err and $root/$Name.log." }
}
if (![IO.Path]::IsPathFullyQualified($OutputParent) -or (Test-Path -LiteralPath $OutputParent)) {
    throw 'Supply a new absolute output directory.'
}
$root = (New-Item -ItemType Directory -Path $OutputParent).FullName
$workspace = (New-Item -ItemType Directory -Path "$root/workspace").FullName
$src = Join-Path $PSScriptRoot 'source/emu8080.Core'
$core = Join-Path (Resolve-Path -LiteralPath $CoreCheckout).Path 'src/CircuitWeave.Cli/bin/Release/net11.0/CircuitWeave.Cli.dll'
$dotnet = (Get-Command dotnet.exe).Source
$reader = Join-Path $PSScriptRoot 'source/Actual8080ReaderAdmission/bin/Release/net11.0/Actual8080ReaderAdmission.dll'
$readerPins = @{
    'Actual8080ReaderAdmission' = '5497e782c7e9f3e7afb190f706de126c82d661f43db826818cab2ff42c4c645e'
    'CircuitWeave.Studio.Integration' = '5ee6cd132ce609f6f73d8519c68bebdbf990b8de399240368449626080bd35ab'
    'CircuitWeave.Studio.Contracts' = '1380b02685b2bf0a1c8b84507587c7015769fa17949e4dbf007c0b03b269cc9b'
    'CircuitWeave.Studio.Model' = 'ef249dd053731b4f6bbefe8ebf8a31557487b8341e52d0468158b82dba480b34'
    'CircuitWeave.Studio.Traces' = '930c4df5ce9689d577fc045fb7bc3a73641a2708b7a2283f20b03dd503ac9671'
}
function Assert-Actual8080Reader {
    foreach ($assembly in $readerPins.Keys) {
        $path = Join-Path (Split-Path $reader) "$assembly.dll"
        if ((Get-Actual8080Sha $path) -ne $readerPins[$assembly]) { throw "Reader pin mismatch for $assembly" }
    }
}
Assert-Actual8080Reader
$profile = Get-Content "$PSScriptRoot/external-tools.local.json" -Raw | ConvertFrom-Json
$yosys = ($profile.tools | Where-Object executable -Like '*\yosys.exe').executable
if ((Get-Actual8080Sha $yosys) -ne $profile.yosysRuntime.fileSha256.'yosys.exe') { throw 'Yosys pin mismatch.' }
$template = Join-Path $PSScriptRoot 'candidate-projects/Actual8080CycleV1/evidence/actual8080-cycle-v1-request.json'
if ((Get-Actual8080Sha $template) -ne 'a24ec389b040c4eec72076b32c8cb063bda91130d7e527b8b44f4fd56632437e') {
    throw 'SDK reference inventory pin mismatch.'
}
$request = Get-Content -LiteralPath $template -Raw | ConvertFrom-Json -AsHashtable
if ($request.snapshot.coverage -cne 'ExplicitFilesOnly' -or $request.snapshot.metadataReferences.Count -ne 176) {
    throw 'Unexpected SDK input profile.'
}
$request.snapshot.sourceRoot = $src
$request.snapshot.sources = @(foreach ($file in Get-ChildItem -LiteralPath $src -File -Filter '*.cs' | Sort-Object Name) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    [ordered]@{path=$file.Name;base64=[Convert]::ToBase64String($bytes)
        sha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()}
})
$selection = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($request.companion.base64)) | ConvertFrom-Json
if ($selection.selection.sourceSha256 -ne (Get-Actual8080Sha "$src/ClockedCpuExecute.cs") -or
    $selection.moduleName -cne 'actual8080_clocked_execute') { throw 'Tick or top changed. Update the SDK selection.' }
# Use the sample-owned exact companion shape agreed for the current packed reader.
$companionPath = Join-Path $PSScriptRoot 'actual8080-sdk-ui-companion.json'
$companionPin = Get-Actual8080Sha $companionPath
if ($companionPin -cne 'b5a5328c291c0fa8100cb6c91e84052ca0eb7861c3c21c6de3d9015b865d70be') { throw 'Current packed companion pin mismatch.' }
$request.companion.base64 = [Convert]::ToBase64String([IO.File]::ReadAllBytes($companionPath))
$request.companion.sha256 = $companionPin
$request.target.name = 'Actual8080'
$request.sourceIdentity.repository = ([Uri](Resolve-Path "$PSScriptRoot/../..").Path).AbsoluteUri
$request.sourceIdentity.commit = git -C $src rev-parse HEAD
if ($LASTEXITCODE) { throw 'Sample HEAD unavailable.' }
$inputPath = "$root/request.json"
$request | ConvertTo-Json -Compress -Depth 20 | Set-Content -NoNewline $inputPath
# Measure local producer sources, including uncommitted changes. This is diagnostic only.
$paths = git -C $CoreCheckout ls-files -- 'src/**/*.cs' 'src/**/*.csproj' 'src/**/*.props' 'src/**/*.targets' 'Directory.Build.*' 'Directory.Packages.props' 'global.json'
if ($LASTEXITCODE -or !$paths) { throw 'Core source inventory unavailable.' }
$paths | Where-Object { $_ -notmatch '(^|/)[^/]*Tests?(/|$)' } | ForEach-Object {
    $file = Get-Item -LiteralPath (Join-Path $CoreCheckout $_)
    [ordered]@{path=$_;bytes=$file.Length;sha256=Get-Actual8080Sha $file.FullName}
} | ConvertTo-Json -Compress > "$root/core-sources.json"
$image = Get-Actual8080Sha $core
$sourcePin = Get-Actual8080Sha "$root/core-sources.json"
$inputPin = Get-Actual8080Sha $inputPath
Invoke-Actual8080Stage 'produce' $dotnet @($core,'csharp-hls','produce','--request',$inputPath,
    '--request-sha256',$inputPin,'--workspace',$workspace,'--producer-image-sha256',$image,
    '--producer-source-snapshot-sha256',$sourcePin,'--clocked-rtl','CandidateOnly','--result-format','compilation-v1')
$project = "$workspace/studio.project.json"
$manifestPin = Get-Actual8080Sha $project
$receipt = Get-Content "$root/produce.log" -Raw | ConvertFrom-Json
if ($receipt.status -cne 'CandidateOnly' -or $receipt.code -cne 'CWHLS0000' -or
    $receipt.manifestSha256 -cne $manifestPin -or $receipt.requestSha256 -cne $inputPin -or
    $receipt.producerImageSha256 -cne $image -or $receipt.producerSourceSnapshotSha256 -cne $sourcePin) {
    throw 'Missing matching Core compilation receipt.'
}
$manifest = Get-Content $project -Raw | ConvertFrom-Json
$artifacts = @{}
foreach ($item in $manifest.artifacts) {
    $path = [IO.Path]::GetFullPath([IO.Path]::Combine($workspace,$item.relativePath))
    if (!$path.StartsWith("$workspace\",[StringComparison]::OrdinalIgnoreCase) -or
        (Get-Item -LiteralPath $path).Length -ne $item.byteLength -or (Get-Actual8080Sha $path) -ne $item.sha256 -or $artifacts.ContainsKey($item.id)) { throw 'Artifact mismatch.' }
    $artifacts[$item.id] = $path
}
$captured = Get-Content -LiteralPath $artifacts['csharp-hls-captured-sources'] -Raw | ConvertFrom-Json
$inventory = Get-Content -LiteralPath $artifacts['csharp-hls-source-inventory'] -Raw | ConvertFrom-Json
if ($captured.files.Count -ne $request.snapshot.sources.Count -or
    $inventory.capturedSourceFiles.Count -ne $request.snapshot.sources.Count -or
    $captured.inventorySha256 -ne (Get-Actual8080Sha $artifacts['csharp-hls-source-inventory'])) {
    throw 'Incomplete source inventory.'
}
foreach ($source in $request.snapshot.sources) {
    $sourcePath = Join-Path $src $source.path
    $row = @($inventory.capturedSourceFiles | Where-Object path -CEQ $sourcePath)
    $encoded = @($captured.files | Where-Object path -CEQ $sourcePath)
    if ($row.Count -ne 1 -or $encoded.Count -ne 1 -or $row[0].sha256 -cne $source.sha256 -or
        $encoded[0].bytes -cne $source.base64 -or (Get-Actual8080Sha $sourcePath) -cne $source.sha256) {
        throw "Source closure changed at $sourcePath"
    }
}
$rtl = $artifacts['transition-rtl']
$hw = $artifacts['transition-design']
$rtlPin = Get-Actual8080Sha $rtl
$hwPin = Get-Actual8080Sha $hw
if ($receipt.hwirSha256 -ne $hwPin) { throw 'Core HWIR receipt mismatch.' }
$canonical = (Get-Content $rtl -First 2)[1]
if ($canonical -cnotmatch '^// canonical-hwir-sha256: ([0-9a-f]{64})$') { throw 'Missing canonical digest.' }
Invoke-Actual8080Stage 'verify' $dotnet @($core,'csharp-hls','verify-local-hwir',$hw,$hwPin,$Matches[1])
$top = 'actual8080_clocked_execute'
if ((Split-Path $rtl -Leaf) -cne 'transition.sv') { throw 'Unexpected RTL name.' }
$oldPath = $env:PATH
Push-Location -LiteralPath $root
try {
    $env:PATH = "$(Split-Path $yosys);$($profile.yosysRuntime.libraryDirectory);$oldPath"
    Invoke-Actual8080Stage 'version' $yosys @('-V')
    $rtlPath = $rtl.Replace('\','/')
    if ($rtlPath.Contains('"') -or $rtlPath.Contains(';' ) -or $rtlPath -match '[\r\n]') { throw 'Unsupported RTL path.' }
    @(('read_verilog -sv "' + $rtlPath + '"'),"hierarchy -check -top $top",
      "synth -top $top",'check -assert','stat','write_json synthesized.json') | Set-Content "$root/check.ys"
    Invoke-Actual8080Stage 'yosys' $yosys @('-s',"$root/check.ys")
} finally { Pop-Location; $env:PATH = $oldPath }
Assert-Actual8080Reader
Invoke-Actual8080Stage 'reader' $dotnet @($reader,$project,$manifestPin)
if ((Get-Content "$root/reader.log" -First 1) -cne 'reader=Accepted') { throw 'No reader acceptance.' }
if ((Get-Actual8080Sha $rtl) -ne $rtlPin -or (Get-Actual8080Sha $hw) -ne $hwPin -or
    (Get-Actual8080Sha $project) -ne $manifestPin -or (Get-Actual8080Sha $core) -ne $image) { throw 'Stage changed.' }
[ordered]@{status='CandidateOnly';coverage='ExplicitFilesOnly';sources=$request.snapshot.sources.Count
    top=$top;request=$inputPin;project=$manifestPin;hwir=$hwPin;rtl=$rtlPin
    producerTrust='NotEstablished';independentVerification='NotRun';workspaceReader='Accepted';admission='NotRun';localPublication='NotRun'
    tools=Get-FileHash -LiteralPath @($dotnet,$core,$reader,$yosys)} | ConvertTo-Json -Depth 5 > "$root/result.json"
Get-ChildItem -LiteralPath $root -File -Recurse -Force | Sort-Object FullName | ForEach-Object {
    [ordered]@{path=[IO.Path]::GetRelativePath($root,$_.FullName);bytes=$_.Length;sha256=Get-Actual8080Sha $_.FullName}
} | ConvertTo-Json | Set-Content "$root/inventory.json"
Get-Content "$root/result.json"

