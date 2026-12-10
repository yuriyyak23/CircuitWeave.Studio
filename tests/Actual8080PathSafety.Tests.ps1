$ErrorActionPreference = 'Stop'

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$helper = Join-Path $repoRoot 'samples/Actual8080/Actual8080PathSafety.ps1'
. $helper

$tempRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot 'TempEnv'))
$testRoot = Join-Path $tempRoot ('actual8080-path-safety-' + [Guid]::NewGuid().ToString('N'))
$insidePath = Join-Path $testRoot 'candidate-projects/project.json'
$siblingPath = $testRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + '-sibling/outside.json'
$parentPath = Join-Path $testRoot '../outside.json'
[IO.Directory]::CreateDirectory($testRoot) | Out-Null

try {
    if ((Get-ContainedFullPath -Path $testRoot -Root $testRoot -Description 'root equality') -ne $testRoot) {
        throw 'The allowed root itself was not accepted.'
    }
    if ((Get-ContainedFullPath -Path $insidePath -Root $testRoot -Description 'absolute in-root file') -ne [IO.Path]::GetFullPath($insidePath)) {
        throw 'An absolute in-root file was not accepted.'
    }

    Push-Location $testRoot
    try {
        if ((Get-ContainedFullPath -Path '.\candidate-projects\relative.json' -Root (Get-Location).Path -Description 'relative in-root file') -ne [IO.Path]::GetFullPath((Join-Path $testRoot '.\candidate-projects\relative.json'))) {
            throw 'A relative in-root file was not accepted.'
        }
    }
    finally {
        Pop-Location
    }

    $uncRoot = '\\cw-test-server\share\actual8080'
    $noAttributes = { param($componentPath) $null }
    if ((Get-ContainedFullPath -Path ($uncRoot + '\candidate.json') -Root $uncRoot -Description 'UNC in-root file' -AttributeProbe $noAttributes) -ne [IO.Path]::GetFullPath($uncRoot + '\candidate.json')) {
        throw 'A UNC in-root file was not accepted.'
    }
    $uncSiblingRefused = $false
    try {
        Get-ContainedFullPath -Path ($uncRoot + '-sibling\outside.json') -Root $uncRoot -Description 'UNC sibling-prefix test' -AttributeProbe $noAttributes | Out-Null
    }
    catch {
        if ($_.Exception.Message -notmatch 'escapes its allowed root') { throw }
        $uncSiblingRefused = $true
    }
    if (-not $uncSiblingRefused) { throw 'A sibling-prefix UNC path was accepted.' }

    $junctionPath = [IO.Path]::GetFullPath((Join-Path $testRoot 'candidate-projects\junction'))
    $junctionProbe = {
        param($componentPath)
        if ([string]::Equals($componentPath, $junctionPath, [StringComparison]::OrdinalIgnoreCase)) {
            return ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)
        }
        return [IO.FileAttributes]::Normal
    }.GetNewClosure()
    $junctionRefused = $false
    try {
        Get-ContainedFullPath -Path (Join-Path $junctionPath 'payload.bin') -Root $testRoot -Description 'injected junction test' -AttributeProbe $junctionProbe | Out-Null
    }
    catch {
        if ($_.Exception.Message -notmatch 'crosses a reparse point') { throw }
        $junctionRefused = $true
    }
    if (-not $junctionRefused) { throw 'An injected junction component was accepted.' }

    $rootProbe = { param($componentPath) [IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint }
    $rootReparseRefused = $false
    try {
        Get-ContainedFullPath -Path (Join-Path $testRoot 'inside.bin') -Root $testRoot -Description 'injected root reparse test' -AttributeProbe $rootProbe | Out-Null
    }
    catch {
        if ($_.Exception.Message -notmatch 'crosses a reparse point') { throw }
        $rootReparseRefused = $true
    }
    if (-not $rootReparseRefused) { throw 'A reparse-point allowed root was accepted.' }

    $finalPath = [IO.Path]::GetFullPath((Join-Path $testRoot 'final-link.bin'))
    $finalProbe = {
        param($componentPath)
        if ([string]::Equals($componentPath, $finalPath, [StringComparison]::OrdinalIgnoreCase)) {
            return ([IO.FileAttributes]::Archive -bor [IO.FileAttributes]::ReparsePoint)
        }
        return [IO.FileAttributes]::Directory
    }.GetNewClosure()
    $finalReparseRefused = $false
    try {
        Get-ContainedFullPath -Path $finalPath -Root $testRoot -Description 'injected final reparse test' -AttributeProbe $finalProbe | Out-Null
    }
    catch {
        if ($_.Exception.Message -notmatch 'crosses a reparse point') { throw }
        $finalReparseRefused = $true
    }
    if (-not $finalReparseRefused) { throw 'A reparse-point final path was accepted.' }

    foreach ($escapePath in @($siblingPath, $parentPath, '..\actual8080-path-safety-sibling\outside.json', '\\cw-test-server\share\actual8080-sibling\outside.json')) {
        $refused = $false
        try {
            Get-ContainedFullPath -Path $escapePath -Root $testRoot -Description 'negative path test' | Out-Null
        }
        catch {
            if ($_.Exception.Message -notmatch 'escapes its allowed root') { throw }
            $refused = $true
        }
        if (-not $refused) {
            throw "Escaping path was accepted: $escapePath"
        }
    }
}
finally {
    $testRootPrefix = $tempRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if (-not $testRoot.StartsWith($testRootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Temporary test directory escaped TempEnv; refusing cleanup.'
    }
    Remove-Item -LiteralPath $testRoot -Force
}

Write-Host 'PASS: root equality, relative/absolute in-root paths and UNC child accepted; sibling/parent escapes plus injected junction, root and final reparse points refused.'
