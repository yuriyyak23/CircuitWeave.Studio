$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'Select-EXT15UiV2Payload.ps1')
$project = Join-Path $PSScriptRoot '../../src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj'
$windowsAppSdkPin = Get-EXT15WindowsAppSdkPin -ProjectPath $project
$root = Join-Path ([IO.Path]::GetTempPath()) ('cw-ext15-select-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $root 'stage'
$cache = Join-Path $root 'cache'
$assetPath = Join-Path $root 'project.assets.json'
$relative = 'runtimes-framework/win-x64/native/RestartAgent.exe'
$package = 'Microsoft.WindowsAppSDK.Foundation/2.0.0-test'
$restored = Join-Path (Join-Path $cache $package.ToLowerInvariant()) $relative
$staged = Join-Path $stage 'RestartAgent.exe'
$other = Join-Path $stage 'unexpected.exe'
$good = [byte[]](1, 2, 3, 4)
$wrong = [byte[]](1, 2, 3, 5)
function Assert-Selection([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    Write-Output "PASS: $Message"
}
function Write-Inventory([string]$PackageKey, [string]$Asset, [string[]]$MetaVersions = @($windowsAppSdkPin)) {
    $target = @{}
    foreach ($pin in $MetaVersions) { $target["Microsoft.WindowsAppSDK/$pin"] = @{} }
    $target[$PackageKey] = @{}
    $libraries = @{}
    $libraries[$PackageKey] = @{
        type = 'package'; path = $PackageKey.ToLowerInvariant(); files = @($Asset)
    }
    $folders = @{}
    $folders[$cache] = @{}
    @{
        targets = @{ 'net11.0-windows10.0.22621/win-x64' = $target }
        libraries = $libraries
        packageFolders = $folders
    } | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $assetPath -Encoding utf8NoBOM
}
function Reject-Selection([string]$Message, [string]$Reason = '*does not match exactly one approved restored SDK package identity*') {
    $before = (Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash
    $refused = $false
    try { Remove-EXT15OptionalRestartAgent -Stage $stage -AssetsPath $assetPath -WindowsAppSdkPin $windowsAppSdkPin }
    catch {
        if ($_.Exception.Message -notlike $Reason) { throw }
        $refused = $true
    }
    Assert-Selection ($refused -and (Test-Path -LiteralPath $staged) -and
        (Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash -ceq $before) $Message
}
$dumpPackage = 'Microsoft.NETCore.App.Runtime.win-x64'
$dumpVersion = '11.0.0'
$dumpRelative = 'runtimes/win-x64/native/createdump.exe'
$dumpPack = Join-Path (Join-Path $cache $dumpPackage.ToLowerInvariant()) $dumpVersion
$dumpRestored = Join-Path $dumpPack $dumpRelative
$dumpList = Join-Path $dumpPack 'data/RuntimeList.xml'
$dumpStaged = Join-Path $stage 'createdump.exe'
function Write-DumpInventory([string]$Name, [string]$Version, [bool]$Duplicate = $false) {
    $framework = 'net11.0-windows10.0.22621'
    $dependencies = @(@{ name = $Name; version = $Version })
    if ($Duplicate) { $dependencies += @{ name = $Name; version = $Version } }
    $targets = @{}
    $targets["$framework/win-x64"] = @{}
    $frameworks = @{}
    $frameworks[$framework] = @{ targetAlias = $framework; downloadDependencies = $dependencies }
    $folders = @{}
    $folders[$cache] = @{}
    @{
        targets = $targets; project = @{ frameworks = $frameworks }; packageFolders = $folders
    } | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $assetPath -Encoding utf8NoBOM
}
function Write-DumpList([string]$Asset, [string]$Type = 'Native', [bool]$Duplicate = $false) {
    $row = '<File Type="' + $Type + '" Path="' + $Asset + '" />'
    $xml = '<FileList>' + $row + $(if ($Duplicate) { $row }) + '</FileList>'
    Set-Content -LiteralPath $dumpList -Value $xml -Encoding utf8NoBOM
}
function Reject-DumpSelection([string]$Message, [string]$Reason) {
    $before = (Get-FileHash -LiteralPath $dumpStaged -Algorithm SHA256).Hash
    $refused = $false
    try { Remove-EXT15OptionalCreateDump -Stage $stage -AssetsPath $assetPath }
    catch {
        if ($_.Exception.Message -notlike $Reason) { throw }
        $refused = $true
    }
    Assert-Selection ($refused -and (Test-Path -LiteralPath $dumpStaged) -and
        (Get-FileHash -LiteralPath $dumpStaged -Algorithm SHA256).Hash -ceq $before) $Message
}
try {
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    New-Item -ItemType Directory -Path (Split-Path -Parent $restored) -Force | Out-Null
    [IO.File]::WriteAllBytes($restored, $good)
    [IO.File]::WriteAllBytes($other, $wrong)
    Write-Inventory $package $relative
    [IO.File]::WriteAllBytes($staged, $wrong)
    Reject-Selection 'same-name/same-size wrong bytes remain and refuse'
    [IO.File]::WriteAllBytes($staged, $good)
    Write-Inventory $package 'unlisted/RestartAgent.exe'
    Reject-Selection 'unlisted asset remains and refuses'
    Write-Inventory 'Unrelated.Package/2.0.0-test' $relative
    Reject-Selection 'unapproved package remains and refuses'
    $otherPin = if ($windowsAppSdkPin -ceq '2.7.0') { '2.7.2' } else { '2.7.0' }
    $wrongPinReason = '*requires the exact pinned WindowsAppSDK*'
    Write-Inventory $package $relative @($otherPin)
    Reject-Selection 'different restored SDK pin refuses without deletion' $wrongPinReason
    Write-Inventory $package $relative @()
    Reject-Selection 'missing restored SDK pin refuses without deletion' $wrongPinReason
    Write-Inventory $package $relative @($windowsAppSdkPin, $otherPin)
    Reject-Selection 'ambiguous restored SDK pins refuse without deletion' $wrongPinReason
    Write-Inventory $package $relative
    Remove-EXT15OptionalRestartAgent -Stage $stage -AssetsPath $assetPath -WindowsAppSdkPin $windowsAppSdkPin
    Assert-Selection (-not (Test-Path -LiteralPath $staged)) 'exact optional restored asset removed from staging'
    Assert-Selection ((Test-Path -LiteralPath $restored) -and (Test-Path -LiteralPath $other)) 'restore cache and unexpected executable untouched'
    Remove-EXT15OptionalRestartAgent -Stage $stage -AssetsPath $assetPath -WindowsAppSdkPin $windowsAppSdkPin
    Assert-Selection (Test-Path -LiteralPath $other) 'absent optional asset does not remove other files'

    New-Item -ItemType Directory -Path (Split-Path -Parent $dumpRestored) -Force | Out-Null
    New-Item -ItemType Directory -Path (Split-Path -Parent $dumpList) -Force | Out-Null
    [IO.File]::WriteAllBytes($dumpRestored, $good)
    [IO.File]::WriteAllBytes($dumpStaged, $wrong)
    $nested = Join-Path $stage 'nested'
    New-Item -ItemType Directory -Path $nested | Out-Null
    $nestedDump = Join-Path $nested 'createdump.exe'
    [IO.File]::WriteAllBytes($nestedDump, $good)
    $exactVersion = "[$dumpVersion, $dumpVersion]"
    $noPack = '*requires one exact restored .NET runtime-pack version*'
    $noAsset = '*does not match exactly one restored runtime-pack native asset*'
    Write-DumpInventory $dumpPackage $exactVersion
    Write-DumpList $dumpRelative
    Reject-DumpSelection 'createdump same-size wrong bytes refuse without deletion' $noAsset
    [IO.File]::WriteAllBytes($dumpStaged, $good)
    Write-DumpInventory 'Unrelated.Package' $exactVersion
    Reject-DumpSelection 'createdump unrelated download dependency refuses' $noPack
    Write-DumpInventory $dumpPackage '[11.0.0, 11.0.1]'
    Reject-DumpSelection 'createdump non-exact version refuses' $noPack
    Write-DumpInventory $dumpPackage $exactVersion $true
    Reject-DumpSelection 'createdump duplicate runtime dependencies refuse' $noPack
    Write-DumpInventory $dumpPackage '[11.0.1, 11.0.1]'
    Reject-DumpSelection 'createdump never substitutes a different cached version' $noAsset
    Write-DumpInventory $dumpPackage $exactVersion
    Write-DumpList 'unlisted/createdump.exe'
    Reject-DumpSelection 'createdump unlisted runtime asset refuses' $noAsset
    Write-DumpList $dumpRelative 'Managed'
    Reject-DumpSelection 'createdump non-native asset refuses' $noAsset
    Write-DumpList $dumpRelative 'Native' $true
    Reject-DumpSelection 'createdump duplicate asset rows refuse' $noAsset
    Write-DumpList $dumpRelative
    Remove-EXT15OptionalCreateDump -Stage $stage -AssetsPath $assetPath
    Assert-Selection (-not (Test-Path -LiteralPath $dumpStaged)) 'exact root runtime crash-dump helper omitted'
    Assert-Selection ((Get-FileHash -LiteralPath $dumpRestored -Algorithm SHA256).Hash -ceq
        (Get-FileHash -LiteralPath $nestedDump -Algorithm SHA256).Hash -and
        (Test-Path -LiteralPath $other)) 'createdump restored cache and unrelated/nested executables untouched'
    Remove-EXT15OptionalCreateDump -Stage $stage -AssetsPath $assetPath
    Assert-Selection ((Test-Path -LiteralPath $nestedDump) -and (Test-Path -LiteralPath $other)) 'absent root createdump leaves other files alone'
}
finally {
    Remove-Item -LiteralPath $root -Recurse -Force
}
