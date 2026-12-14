[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$DotnetPath,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('WinUI', 'UIv2')][string]$Target = 'WinUI'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'Select-EXT15UiV2Payload.ps1')
if (-not $IsWindows) { throw 'EXT15 requires Windows x64.' }
if (-not [IO.Path]::IsPathFullyQualified($DotnetPath) -or
    -not (Test-Path -LiteralPath $DotnetPath -PathType Leaf)) {
    throw 'Select an absolute existing dotnet.exe path.'
}
if ($Version.Length -gt 64 -or $Version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9]+(?:[.-][A-Za-z0-9]+)*)?\z') {
    throw 'Invalid release version.'
}
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$output = [IO.Path]::GetFullPath($OutputDirectory)
$project = Join-Path $repo "src/CircuitWeave.Studio.$Target/CircuitWeave.Studio.$Target.csproj"
if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "Selected release target '$Target' is missing. No automatic fallback; UIv2 candidate requires -Target UIv2."
}
$console = Join-Path $repo 'tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj'
$archive = Join-Path $output "CircuitWeave.Studio.$Target-$Version-win-x64.zip"
if ((Test-Path -LiteralPath $archive) -or (Test-Path -LiteralPath "$archive.sha256")) {
    throw 'Release output already exists.'
}
function Invoke-Dotnet([string[]]$Arguments) {
    & $DotnetPath @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $LASTEXITCODE" }
}
Push-Location $repo
try {
    $expected = (Get-Content -LiteralPath 'global.json' -Raw | ConvertFrom-Json).sdk.version
    $actual = (& $DotnetPath --version).Trim()
    if ($LASTEXITCODE -ne 0 -or $expected -cne '11.0.101' -or $actual -cne $expected) {
        throw "SDK mismatch: expected 11.0.101, observed '$actual'."
    }
    $stage = Join-Path ([IO.Path]::GetTempPath()) ("cw-ext15-publish-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $stage | Out-Null
    try {
        Invoke-Dotnet @('publish', $project, '-c', 'Release', '-r', 'win-x64',
            '--self-contained', 'true', '-p:Platform=x64', '-p:PlatformTarget=x64',
            '--no-restore', '-o', $stage)
        if ($Target -ceq 'UIv2') {
            # Pack admits no extra executable. Omit only the exact restored
            # optional restart/crash-dump helpers from this disposable candidate.
            $assetsPath = Join-Path (Split-Path -Parent $project) 'obj/project.assets.json'
            $windowsAppSdkPin = Get-EXT15WindowsAppSdkPin -ProjectPath $project
            Remove-EXT15OptionalRestartAgent -Stage $stage -AssetsPath $assetsPath -WindowsAppSdkPin $windowsAppSdkPin
            Remove-EXT15OptionalCreateDump -Stage $stage -AssetsPath $assetsPath
        }
        Invoke-Dotnet @('run', '--project', $console, '-c', 'Release', '--no-build', '--',
            'pack', $stage, $repo, $archive, $Version, $expected, $Target)
        Invoke-Dotnet @('run', '--project', $console, '-c', 'Release', '--no-build', '--',
            'verify', $archive)
        Write-Output "EXT15_ARCHIVE_BYTES: $((Get-Item -LiteralPath $archive).Length)"
        Write-Output "EXT15_ARCHIVE_PIN: $((Get-Content -LiteralPath "$archive.sha256" -Raw).Trim())"
        Write-Output "UNSIGNED_CANDIDATE: $archive"
    }
    finally {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
finally { Pop-Location }
