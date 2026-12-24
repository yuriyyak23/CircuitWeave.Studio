#requires -Version 7.4
# Production Host capture, packed compilation and structural synthesis only.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Probe,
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
$context = Join-Path $PSScriptRoot 'actual8080-packed-semantic-context.json'
$contextPin = '0ef4361e330d7cf1fde65de75a7e363c673c2fc69ef3ad8e2db6b9304186591f'
$bundle = Join-Path $PSScriptRoot 'candidate-projects/Actual8080CycleV1'
$entry = Join-Path $bundle 'candidate-entry.json'
Assert-Actual8080Pin $entry '9fadeb2b8708c4407e89227c4481121f99e2651901fceac870cd9a1979ec349b'
$selection = Get-Content -LiteralPath $entry -Raw | ConvertFrom-Json
$companion = Join-Path $bundle $selection.companionPath
Assert-Actual8080Pin $companion $selection.companionSha256
Assert-Actual8080Pin $context $contextPin
Assert-Actual8080Pin (Join-Path $PSScriptRoot $selection.sourcePath) $selection.sourceSha256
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
$argv = @('exec', $Probe, '--local-compile-packed-transition-v1', $project, $sdk, $Graph, $Core,
          $root, $context, $contextPin, $companion, $selection.companionSha256)
$tools = @($dotnet, $Probe, $Graph, $Core, $yosys, (Join-Path (Split-Path $Probe) 'HardwareBridge.CSharpCapture.dll'))
@{ date=Get-Date -Format o; executable=$dotnet; argv=$argv; tools=Get-FileHash -LiteralPath $tools
   policy=$null; producerProvenance=$null } | ConvertTo-Json -Depth 5 > "$root/command.json"
& $dotnet @argv > "$root/host.log" 2> "$root/host.err"
$hostCode = $LASTEXITCODE
$hostCode > "$root/host.exit"
if ($hostCode) { throw "Host exit $hostCode. See $root/host.err" }
$result = Get-Content "$root/host.log" -Tail 1 | ConvertFrom-Json
if ($result.schema -cne 'hardwarebridge/local-packed-transition-preparation-observation/v1' -or
    $result.status -cne 'CandidateOnly' -or $result.compilation -cne 'CandidateOnly' -or
    $result.contextSha256 -cne $contextPin -or $result.companionSha256 -cne $selection.companionSha256) {
    throw 'Missing matching Host candidate.'
}
$capture = Join-Path $root ([guid]$result.attemptId).ToString('N') 'capture'
$stage = Join-Path $capture 'packed-transition-stage.json'
Assert-Actual8080Pin $stage $result.stageReceiptSha256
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

