$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'Select-EXT15UiV2Payload.ps1')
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
function Write-Inventory([string]$PackageKey, [string]$Asset) {
    $target = @{ 'Microsoft.WindowsAppSDK/2.7.0' = @{} }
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
function Reject-Selection([string]$Message) {
    $refused = $false
    try { Remove-EXT15OptionalRestartAgent -Stage $stage -AssetsPath $assetPath }
    catch {
        if ($_.Exception.Message -notlike '*does not match exactly one approved restored SDK package identity*') { throw }
        $refused = $true
    }
    Assert-Selection ($refused -and (Test-Path -LiteralPath $staged)) $Message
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
    Write-Inventory $package $relative
    Remove-EXT15OptionalRestartAgent -Stage $stage -AssetsPath $assetPath
    Assert-Selection (-not (Test-Path -LiteralPath $staged)) 'exact optional restored asset removed from staging'
    Assert-Selection ((Test-Path -LiteralPath $restored) -and (Test-Path -LiteralPath $other)) 'restore cache and unexpected executable untouched'
    Remove-EXT15OptionalRestartAgent -Stage $stage -AssetsPath $assetPath
    Assert-Selection (Test-Path -LiteralPath $other) 'absent optional asset does not remove other files'
}
finally {
    Remove-Item -LiteralPath $root -Recurse -Force
}
