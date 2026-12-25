#requires -Version 7.4
# Production Host capture, packed compilation and structural synthesis only.
[CmdletBinding()]
param(
    [Parameter(Mandatory, ParameterSetName='Host')][string]$Probe,
    [Parameter(Mandatory, ParameterSetName='Reader')][string]$StudioCaller,
    [Parameter(Mandatory)][string]$Graph,
    [Parameter(Mandatory)][string]$Core,
    [Parameter(Mandatory)][string]$OutputParent
)
$ErrorActionPreference = 'Stop'
function Assert-Actual8080Pin([string]$File, [string]$Expected) {
    if ((Get-FileHash -LiteralPath $File).Hash -ne $Expected) { throw "Input pin mismatch for $File" }
}
$project = Join-Path $PSScriptRoot 'source/emu8080.Core/emu8080.Core.csproj'
$assets = Join-Path (Split-Path $project) 'obj/project.assets.json'
$context = Join-Path $PSScriptRoot 'actual8080-local-v2-context.json'
$contextPin = '006fa6b77bf948dd2a7b607744ab547d4b0b49c7ce97c4b033b6ae1b00e19deb'
$companion = Join-Path $PSScriptRoot 'actual8080-packed-transition.json'
$companionPin = '974f6cd1297271ea62285b719bb64ac8754a231be6825df0f0da4df5d9bf4a83'
Assert-Actual8080Pin $companion $companionPin
Assert-Actual8080Pin $context $contextPin
$selection = (Get-Content -LiteralPath $companion -Raw | ConvertFrom-Json).selection
Assert-Actual8080Pin (Join-Path (Split-Path $project) $selection.sourcePath) $selection.sourceSha256
Assert-Actual8080Pin $project '88ca3e5ac5d4b53b55305e3d1a368e32b5a0f55a0aa42be834419351470b31e6'
Assert-Actual8080Pin $assets '8f2d06ab47173dfea1025a7ee384b6244e58465427081439a4dafb4241fdbb21'
$restore = Get-Content -LiteralPath $assets -Raw | ConvertFrom-Json
if ($restore.project.restore.projectPath -ne $project -or
    $restore.project.restore.packagesPath.TrimEnd('\') -ne "$env:USERPROFILE\.nuget\packages" -or
    ($restore.libraries.psobject.Properties.Name -join ',') -cne 'Microsoft.Extensions.Logging.Abstractions/11.0.0' -or
    ($restore.targets.psobject.Properties.Name -join ',') -cne 'net11.0') { throw 'Incompatible original assets.' }
$dotnet = (Get-Command dotnet.exe).Source
$sdk = Join-Path (Split-Path $dotnet) 'sdk/11.0.101'
if ((& $dotnet --version) -ne '11.0.101') { throw 'Expected SDK 11.0.101.' }
$profile = Get-Content (Join-Path $PSScriptRoot 'external-tools.local.json') -Raw | ConvertFrom-Json
$yosys = ($profile.tools | Where-Object executable -Like '*\yosys.exe').executable
Assert-Actual8080Pin $yosys $profile.yosysRuntime.fileSha256.'yosys.exe'
if (![IO.Path]::IsPathFullyQualified($OutputParent) -or (Test-Path -LiteralPath $OutputParent)) {
    throw 'Supply a new absolute output directory.'
}
$root = (New-Item -ItemType Directory -Path $OutputParent).FullName
$readerMode = $PSCmdlet.ParameterSetName -eq 'Reader'
$environmentPins = @{}
if ($readerMode) {
    $bin = Split-Path $StudioCaller
    $argv = @('exec', $StudioCaller)
    $environmentPins = @{
        CW_PACKED_CANDIDATE_READER = '1'
        CW_PACKED_PROJECT = $project
        CW_PACKED_SDK = $sdk
        CW_PACKED_GRAPH_TOOL = $Graph
        CW_PACKED_CORE_TOOL = $Core
        CW_PACKED_OUTPUT_PARENT = $root
        CW_PACKED_CONTEXT_PATH = $context
        CW_PACKED_CONTEXT_SHA256 = $contextPin
        CW_PACKED_COMPANION_PATH = $companion
        CW_PACKED_COMPANION_SHA256 = $companionPin
    }
} else {
    $bin = Split-Path $Probe
    $argv = @('exec', $Probe, '--local-compile-packed-transition-v1', $project, $sdk, $Graph, $Core,
              $root, $context, $contextPin, $companion, $companionPin)
}
$tools = @($dotnet, $Graph, $Core, $yosys, (Join-Path $bin 'HardwareBridge.CSharpCapture.dll'),
           (Join-Path $bin 'CscLaunchProbe.dll'), (Join-Path $bin 'CscLaunchProbe.exe'))
if ($readerMode) {
    $tools += @($StudioCaller, (Join-Path $bin 'CircuitWeave.Studio.ToolProviders.dll'),
                (Join-Path $bin 'CircuitWeave.Studio.Integration.dll'))
}
@{ date=Get-Date -Format o; executable=$dotnet; argv=$argv; tools=Get-FileHash -LiteralPath $tools
   environment=$environmentPins; policy=$null; producerProvenance=$null } | ConvertTo-Json -Depth 5 > "$root/command.json"
$original = @{}
try {
    foreach ($key in $environmentPins.Keys) {
        $original[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $environmentPins[$key])
    }
    & $dotnet @argv > "$root/host.log" 2> "$root/host.err"
    $hostCode = $LASTEXITCODE
    $hostCode > "$root/host.exit"
} finally {
    foreach ($key in $original.Keys) { [Environment]::SetEnvironmentVariable($key, $original[$key]) }
}
if ($hostCode) { throw "Host exit $hostCode. See $root/host.log and host.err" }
if ($readerMode) {
    $tail = @(Get-Content "$root/host.log" -Tail 2)
    $completion = $tail[-1] | ConvertFrom-Json
    $result = $tail[-2] | ConvertFrom-Json
    if ($completion.schema -cne 'circuitweave.studio-packed-candidate-host-result/v1' -or
        $completion.exitCode -ne 0 -or $completion.status -cne 'CandidateOnlyVerified' -or
        $result.schema -cne 'circuitweave.studio-packed-candidate-reader-result/v1' -or
        $result.status -cne 'CandidateOnlyVerified' -or $result.requestSha256 -cne $result.hostIntentSha256) {
        throw 'Missing matching final Studio Host and reader receipts.'
    }
} else {
    $result = Get-Content "$root/host.log" -Tail 1 | ConvertFrom-Json
    if ($result.schema -cne 'hardwarebridge/local-packed-transition-preparation-observation/v1' -or
        $result.status -cne 'CandidateOnly' -or $result.compilation -cne 'CandidateOnly') {
        throw 'Missing matching Host candidate.'
    }
}
if ($result.contextSha256 -cne $contextPin -or $result.companionSha256 -cne $companionPin -or
    $result.admission -cne 'NotRun' -or $result.publication -cne 'NotRun') { throw 'Unexpected Host pins or scope.' }
$capture = Join-Path $root ([guid]$result.attemptId).ToString('N') 'capture'
$stage = Join-Path $capture 'packed-transition-stage.json'
Assert-Actual8080Pin $stage $result.stageReceiptSha256
$receipt = Get-Content -LiteralPath $stage -Raw | ConvertFrom-Json
if ($receipt.attemptId -cne $result.attemptId -or $receipt.invocationId -cne $result.invocationId -or
    $receipt.status -cne 'CandidateOnly' -or $receipt.rtlSha256 -cne $result.rtlSha256 -or
    $receipt.hwirSha256 -cne $result.hwirSha256 -or $receipt.companionSha256 -cne $companionPin -or
    $receipt.contextSha256 -cne $contextPin) { throw 'Stage identity or pins changed.' }
Assert-Actual8080Pin "$stage.hwir.json" $result.hwirSha256
Assert-Actual8080Pin "$stage.sv" $result.rtlSha256
$previousPath = $env:PATH
try {
    $env:PATH = "$(Split-Path $yosys);$($profile.yosysRuntime.libraryDirectory);$previousPath"
    & $yosys -V > "$root/yosys.version"
    if ($LASTEXITCODE) { throw 'Yosys version lookup failed.' }
    @('read_verilog -sv packed-transition-stage.json.sv',
      'hierarchy -check -top actual8080_clocked_execute',
      'synth -top actual8080_clocked_execute', 'check -assert') | Set-Content "$root/check.ys"
    Push-Location -LiteralPath $capture
    try {
        & $yosys -s "$root/check.ys" > "$root/yosys.log" 2> "$root/yosys.err"
        $code = $LASTEXITCODE
        $code > "$root/yosys.exit"
        if ($code) { throw "Yosys exit $code." }
    } finally { Pop-Location }
} finally { $env:PATH = $previousPath }
Assert-Actual8080Pin "$stage.sv" $result.rtlSha256
$result | ConvertTo-Json

