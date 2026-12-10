<#
.SYNOPSIS
Audits the exact pinned local runtime tools used by the non-WinUI HybridCPU/Actual8080 flows.
.DESCRIPTION
Default mode hashes configured executable/runtime pins and checks standalone WSL file locks.
It never invokes Yosys, OpenROAD, CIRCT, simulation tools, network access, or installers.
-Repair is deliberately fail-closed and currently performs a read-only repair preflight:
it inventories only already-present archives from external-tools-toolchain-lock.json. No files
are copied or replaced. A later repair implementation may stage a package only when the exact
archive pin, complete per-file size/SHA map, and an accepted atomic replacement/backup contract
are all available. Current blocked WSL Yosys/OpenROAD/OpenSTA routes lack exact complete sources,
so -Repair reports EvidenceUnavailable and preserves all existing bytes.
-SelfTest exercises synthetic exact/missing/length/SHA lock checks in a temporary directory.
.EXAMPLE
pwsh -NoProfile -File samples/HybridCPU/Verify-And-RepairRuntimeTools.ps1
.EXAMPLE
pwsh -NoProfile -File samples/HybridCPU/Verify-And-RepairRuntimeTools.ps1 -Repair -ReportPath TempEnv/runtime-tools/repair-preflight.json
#>
[CmdletBinding()]
param(
    [switch]$Repair,
    [switch]$SelfTest,
    [string]$ReportPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-Sha256([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Test-Pin([string]$Path, [string]$ExpectedSha256, [Nullable[long]]$ExpectedLength = $null) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return [pscustomobject]@{ State = 'Missing'; LengthMatches = $false; ShaMatches = $false; ActualLength = $null; ActualSha256 = $null }
    }
    $item = Get-Item -LiteralPath $Path
    $actualSha = Get-Sha256 $Path
    $lengthMatches = $null -eq $ExpectedLength -or $item.Length -eq [long]$ExpectedLength
    $shaMatches = [string]::Equals($actualSha, $ExpectedSha256, [StringComparison]::OrdinalIgnoreCase)
    $state = if ($lengthMatches -and $shaMatches) { 'Exact' } elseif (-not $lengthMatches -and -not $shaMatches) { 'LengthAndShaMismatch' } elseif (-not $lengthMatches) { 'LengthMismatch' } else { 'ShaMismatch' }
    [pscustomobject]@{ State = $state; LengthMatches = $lengthMatches; ShaMatches = $shaMatches; ActualLength = [long]$item.Length; ActualSha256 = $actualSha }
}

function Test-PinSet([string]$Root, $Pins, [string]$PathProperty, [string]$ShaProperty, [string]$LengthProperty) {
    $counts = [ordered]@{ PinCount = 0; Exact = 0; Missing = 0; LengthMismatch = 0; ShaMismatch = 0; BothMismatch = 0 }
    $failures = [System.Collections.Generic.List[object]]::new()
    foreach ($pin in $Pins) {
        $relative = [string]$pin.$PathProperty
        if ([string]::IsNullOrWhiteSpace($relative) -or [IO.Path]::IsPathRooted($relative) -or $relative.Contains('..')) {
            throw "Unsafe relative pin path in lock: $relative"
        }
        $path = Join-Path $Root ($relative.Replace('/', [IO.Path]::DirectorySeparatorChar))
        $expectedLength = if ($LengthProperty -and $null -ne $pin.$LengthProperty) { [Nullable[long]]([long]$pin.$LengthProperty) } else { $null }
        $check = Test-Pin $path ([string]$pin.$ShaProperty) $expectedLength
        $counts.PinCount++
        switch ($check.State) {
            'Exact' { $counts.Exact++ }
            'Missing' { $counts.Missing++; $failures.Add([pscustomobject]@{ Path = $relative; State = $check.State }) }
            'LengthMismatch' { $counts.LengthMismatch++; $failures.Add([pscustomobject]@{ Path = $relative; State = $check.State; ActualLength = $check.ActualLength }) }
            'ShaMismatch' { $counts.ShaMismatch++; $failures.Add([pscustomobject]@{ Path = $relative; State = $check.State; ActualSha256 = $check.ActualSha256 }) }
            'LengthAndShaMismatch' { $counts.BothMismatch++; $failures.Add([pscustomobject]@{ Path = $relative; State = $check.State; ActualLength = $check.ActualLength; ActualSha256 = $check.ActualSha256 }) }
            default { throw "Unexpected pin state $($check.State)" }
        }
    }
    [pscustomobject]@{ Counts = [pscustomobject]$counts; Failures = @($failures) }
}

function Get-TreeIdentity([string]$Root) {
    if (-not (Test-Path -LiteralPath $Root -PathType Container)) {
        return [pscustomobject]@{ State = 'Missing'; FileCount = 0; TotalBytes = 0L; IdentitySha256 = $null }
    }
    $files = [System.Collections.Generic.List[object]]::new()
    [long]$totalBytes = 0
    foreach ($file in Get-ChildItem -LiteralPath $Root -File -Recurse -Force -ErrorAction Stop) {
        if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Refusing runtime identity calculation through a reparse point: $($file.FullName)"
        }
        $relative = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\', '/')
        $sha = Get-Sha256 $file.FullName
        $files.Add([pscustomobject]@{ Relative = $relative; Length = [long]$file.Length; Sha256 = $sha })
        $totalBytes += [long]$file.Length
    }
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $lines = [string[]]@($files | ForEach-Object { $_.Relative + ':' + ([long]$_.Length).ToString($culture) + ':' + $_.Sha256.ToUpperInvariant() })
    [Array]::Sort($lines, [StringComparer]::Ordinal)
    $canonical = [string]::Join("`n", $lines) + "`n"
    $bytes = [Text.Encoding]::UTF8.GetBytes($canonical)
    $identity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
    [pscustomobject]@{ State = 'Enumerated'; FileCount = $files.Count; TotalBytes = $totalBytes; IdentitySha256 = $identity }
}

function Invoke-SelfTest {
    $root = Join-Path ([IO.Path]::GetTempPath()) ('cw-runtime-selftest-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $root | Out-Null
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes('pinned-runtime-self-test')
        $file = Join-Path $root 'bin/tool.exe'
        New-Item -ItemType Directory -Path (Split-Path $file -Parent) | Out-Null
        [IO.File]::WriteAllBytes($file, $bytes)
        $sha = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
        $good = Test-Pin $file $sha $bytes.Length
        if ($good.State -ne 'Exact') { throw 'Synthetic exact pin did not pass.' }
        $wrongLength = Test-Pin $file $sha ($bytes.Length + 1)
        if ($wrongLength.State -ne 'LengthMismatch') { throw 'Synthetic length mutation was not detected.' }
        $wrongSha = Test-Pin $file ('0' * 64) $bytes.Length
        if ($wrongSha.State -ne 'ShaMismatch') { throw 'Synthetic SHA mutation was not detected.' }
        $missing = Test-Pin (Join-Path $root 'bin/missing.exe') $sha $bytes.Length
        if ($missing.State -ne 'Missing') { throw 'Synthetic missing file was not detected.' }
        $pins = @([pscustomobject]@{ path = 'bin/tool.exe'; sha = $sha; bytes = $bytes.Length })
        $set = Test-PinSet $root $pins 'path' 'sha' 'bytes'
        if ($set.Counts.Exact -ne 1 -or $set.Counts.PinCount -ne 1) { throw 'Synthetic pin-set positive failed.' }
        Write-Output 'PASS runtime pin self-test: exact, missing, length, SHA and lock-set cases.'
    }
    finally {
        if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
    }
}

if ($SelfTest) {
    Invoke-SelfTest
    exit 0
}

$sampleRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$sample = Get-Content -LiteralPath (Join-Path $sampleRoot 'external-tools.local.json') -Raw | ConvertFrom-Json
$toolchainLockPath = Join-Path $sampleRoot 'external-tools-toolchain-lock.json'
$toolchainLock = Get-Content -LiteralPath $toolchainLockPath -Raw | ConvertFrom-Json
$runtimeReports = [System.Collections.Generic.List[object]]::new()
$incomplete = [System.Collections.Generic.List[string]]::new()

function Add-LocalMapReport([string]$Name, [string]$Root, $Pins, [switch]$YosysExecutableSpecialCase) {
    $count = [ordered]@{ PinCount = 0; Exact = 0; Missing = 0; LengthMismatch = 0; ShaMismatch = 0; BothMismatch = 0 }
    $bad = [System.Collections.Generic.List[object]]::new()
    foreach ($pin in $Pins.PSObject.Properties) {
        $count.PinCount++
        $path = if ($YosysExecutableSpecialCase -and $pin.Name -eq 'yosys.exe') {
            [string](($sample.tools | Where-Object id -eq 'oss-cad-suite' | Select-Object -First 1).executable)
        } elseif ($Name -eq 'gtkWaveRuntime' -and $pin.Name.StartsWith('bin/', [StringComparison]::Ordinal)) {
            $gtk = $sample.tools | Where-Object id -eq 'gtkwave' | Select-Object -First 1
            Join-Path (Split-Path $gtk.executable -Parent) $pin.Name.Substring(4).Replace('/', '\')
        } elseif ($Name -in @('vvpRuntime', 'verilatorRuntime') -and $pin.Name.StartsWith('bin/', [StringComparison]::Ordinal)) {
            Join-Path $Root ($pin.Name.Replace('/', '\'))
        } else {
            Join-Path $Root ($pin.Name.Replace('/', '\'))
        }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            $count.Missing++
            $bad.Add([pscustomobject]@{ Path = $pin.Name; State = 'Missing' })
            continue
        }
        $actual = Get-Sha256 $path
        if ([string]::Equals($actual, [string]$pin.Value, [StringComparison]::OrdinalIgnoreCase)) { $count.Exact++ }
        else { $count.ShaMismatch++; $bad.Add([pscustomobject]@{ Path = $pin.Name; State = 'ShaMismatch'; ActualSha256 = $actual }) }
    }
    $state = if ($count.Missing -eq 0 -and $count.ShaMismatch -eq 0) { 'Exact' } else { 'Blocked' }
    $runtimeReports.Add([pscustomobject]@{ Name = $Name; Root = $Root; Source = 'external-tools.local.json.fileSha256'; State = $state; Counts = [pscustomobject]$count; Failures = @($bad) })
    if ($state -ne 'Exact') { $incomplete.Add($Name) }
}

# Windows runtime roots. Runtime maps intentionally use different bases: GTKWave's bin paths
# resolve beside its configured executable; VVP/Verilator paths are suite-relative; other maps
# are rooted at their configured library/suite/target directory. Yosys executable is special.
foreach ($name in @('gtkWaveRuntime', 'yosysRuntime', 'circtRuntime', 'circtFirtoolRuntime', 'iverilogRuntime', 'vvpRuntime', 'verilatorRuntime', 'nextpnrIce40TargetData', 'nextpnrIce40Runtime')) {
    $config = $sample.$name
    $root = switch ($name) {
        'gtkWaveRuntime' { Split-Path $config.libraryDirectory -Parent; break }
        'yosysRuntime' { $config.libraryDirectory; break }
        'circtRuntime' { $config.libraryDirectory; break }
        'circtFirtoolRuntime' { $config.libraryDirectory; break }
        'iverilogRuntime' { $config.suiteRoot; break }
        'vvpRuntime' { Split-Path $config.binDirectory -Parent; break }
        'verilatorRuntime' { Split-Path $config.binDirectory -Parent; break }
        'nextpnrIce40TargetData' { $config.iceboxDirectory; break }
        'nextpnrIce40Runtime' { $config.suiteRoot; break }
    }
    Add-LocalMapReport $name $root $config.fileSha256 -YosysExecutableSpecialCase:($name -eq 'yosysRuntime')
}

# Check each selected executable independently; some runtime maps intentionally omit a full tool path.
foreach ($tool in $sample.tools) {
    if ([string]::IsNullOrWhiteSpace([string]$tool.executable) -or [string]::IsNullOrWhiteSpace([string]$tool.sha256)) {
        $runtimeReports.Add([pscustomobject]@{ Name = "tool:$($tool.id)"; Root = [string]$tool.executable; Source = 'external-tools.local.json.tools'; State = 'EvidenceUnavailable'; Counts = $null; Failures = @(@{ State = 'ExecutableOrShaPinMissing' }) })
        $incomplete.Add("tool:$($tool.id)")
        continue
    }
    $check = Test-Pin ([string]$tool.executable) ([string]$tool.sha256)
    $counts = [pscustomobject]@{ PinCount = 1; Exact = [int]($check.State -eq 'Exact'); Missing = [int]($check.State -eq 'Missing'); LengthMismatch = 0; ShaMismatch = [int]($check.State -eq 'ShaMismatch'); BothMismatch = 0 }
    $state = if ($check.State -eq 'Exact') { 'Exact' } else { 'Blocked' }
    $runtimeReports.Add([pscustomobject]@{ Name = "tool:$($tool.id)"; Root = [string]$tool.executable; Source = 'external-tools.local.json.tools'; State = $state; Counts = $counts; Failures = @(@{ State = $check.State; ExpectedSha256 = [string]$tool.sha256; ActualSha256 = $check.ActualSha256 }) })
    if ($state -ne 'Exact') { $incomplete.Add("tool:$($tool.id)") }
}

# The bundled nextpnr Python runtime has a separate whole-tree identity and count/byte pins.
$pythonTree = Get-TreeIdentity ([string]$sample.nextpnrIce40Runtime.pythonLibraryDirectory)
$pythonMatches = $pythonTree.FileCount -eq [int]$sample.nextpnrIce40Runtime.pythonFileCount -and
    $pythonTree.TotalBytes -eq [long]$sample.nextpnrIce40Runtime.pythonTotalBytes -and
    [string]::Equals($pythonTree.IdentitySha256, [string]$sample.nextpnrIce40Runtime.pythonTreeIdentitySha256, [StringComparison]::OrdinalIgnoreCase)
$pythonState = if ($pythonMatches) { 'Exact' } elseif ($pythonTree.State -eq 'Missing') { 'EvidenceUnavailable' } else { 'Blocked' }
$runtimeReports.Add([pscustomobject]@{ Name = 'nextpnrIce40Runtime.pythonTree'; Root = [string]$sample.nextpnrIce40Runtime.pythonLibraryDirectory; Source = 'external-tools.local.json.pythonTreeIdentitySha256'; State = $pythonState; Counts = [pscustomobject]@{ PinCount = [int]$sample.nextpnrIce40Runtime.pythonFileCount; Exact = [int]$pythonMatches; Missing = 0; LengthMismatch = 0; ShaMismatch = [int](-not $pythonMatches); BothMismatch = 0; ActualFileCount = $pythonTree.FileCount; ActualTotalBytes = $pythonTree.TotalBytes }; Failures = if ($pythonMatches) { @() } else { @(@{ State = $pythonState; ExpectedFileCount = $sample.nextpnrIce40Runtime.pythonFileCount; ExpectedTotalBytes = $sample.nextpnrIce40Runtime.pythonTotalBytes; ExpectedIdentitySha256 = $sample.nextpnrIce40Runtime.pythonTreeIdentitySha256; ActualIdentitySha256 = $pythonTree.IdentitySha256 }) } })
if (-not $pythonMatches) { $incomplete.Add('nextpnrIce40Runtime.pythonTree') }

# The WSL Yosys local map and length/SHA lock are separate evidence surfaces and are reported separately.
$yosysRoot = [string]$sample.yosysWslRuntime.runtimeDirectory
Add-LocalMapReport 'yosysWslRuntime.configMap' $yosysRoot $sample.yosysWslRuntime.fileSha256
$yosysLockPath = Join-Path $sampleRoot 'yosys-wsl-runtime.lock.json'
$yosysLockPins = Get-Content -LiteralPath $yosysLockPath -Raw | ConvertFrom-Json
$yosysPinSet = Test-PinSet $yosysRoot $yosysLockPins 'path' 'sha256' 'length'
$yosysCounts = $yosysPinSet.Counts
$yosysState = if ($yosysCounts.Missing -eq 0 -and $yosysCounts.LengthMismatch -eq 0 -and $yosysCounts.ShaMismatch -eq 0 -and $yosysCounts.BothMismatch -eq 0) { 'Exact' } else { 'Blocked' }
$runtimeReports.Add([pscustomobject]@{ Name = 'yosysWslRuntime.lock'; Root = $yosysRoot; Source = 'samples/HybridCPU/yosys-wsl-runtime.lock.json'; State = $yosysState; Counts = $yosysCounts; Failures = $yosysPinSet.Failures })
if ($yosysState -ne 'Exact') { $incomplete.Add('yosysWslRuntime.lock') }

# Extra lock files consumed by the WSL runtimes. Verify their exact lock SHA before interpreting pins.
$wslLocks = @(
    [pscustomobject]@{ Name = 'yosysWslSandbox'; Path = (Join-Path $sampleRoot 'yosys-wsl-sandbox.lock.json'); ExpectedSha = $null; Root = $yosysRoot; Kind = 'single-file'; RelativePath = 'usr/bin/bwrap'; Sha = [string]$sample.yosysWslRuntime.fileSha256.'usr/bin/bwrap' },
    [pscustomobject]@{ Name = 'openroadWslRuntime'; Path = [string]$sample.openroadWslRuntime.lockFilePath; ExpectedSha = [string]$sample.openroadWslRuntime.lockFileSha256; Root = [string]$sample.openroadWslRuntime.runtimeDirectory; Kind = 'runtime-lock' },
    [pscustomobject]@{ Name = 'nextpnrWslRuntime'; Path = [string]$sample.nextpnrWslRuntime.lockFilePath; ExpectedSha = [string]$sample.nextpnrWslRuntime.lockFileSha256; Root = [string]$sample.nextpnrWslRuntime.runtimeDirectory; Kind = 'runtime-lock' },
    [pscustomobject]@{ Name = 'openStaWslRuntime'; Path = [string]$sample.openStaWslRuntime.lockFilePath; ExpectedSha = [string]$sample.openStaWslRuntime.lockFileSha256; Root = [string]$sample.openStaWslRuntime.runtimeDirectory; Kind = 'runtime-lock' }
)
foreach ($lockSpec in $wslLocks) {
    if (-not (Test-Path -LiteralPath $lockSpec.Path -PathType Leaf)) {
        $runtimeReports.Add([pscustomobject]@{ Name = $lockSpec.Name; Root = $lockSpec.Root; Source = $lockSpec.Path; State = 'EvidenceUnavailable'; Counts = $null; Failures = @(@{ State = 'LockFileMissing'; ExpectedSha256 = $lockSpec.ExpectedSha }) })
        $incomplete.Add($lockSpec.Name)
        continue
    }
    if ($lockSpec.Kind -eq 'single-file') {
        $lockDoc = Get-Content -LiteralPath $lockSpec.Path -Raw | ConvertFrom-Json
        $pin = Test-Pin (Join-Path $lockSpec.Root $lockSpec.RelativePath) $lockSpec.Sha
        $counts = [pscustomobject]@{ PinCount = 1; Exact = [int]($pin.State -eq 'Exact'); Missing = [int]($pin.State -eq 'Missing'); LengthMismatch = 0; ShaMismatch = [int]($pin.State -eq 'ShaMismatch'); BothMismatch = 0 }
        $state = if ($pin.State -eq 'Exact') { 'Exact' } else { 'Blocked' }
        $runtimeReports.Add([pscustomobject]@{ Name = $lockSpec.Name; Root = $lockSpec.Root; Source = $lockSpec.Path; State = $state; Counts = $counts; Failures = @(@{ Path = $lockSpec.RelativePath; State = $pin.State }) })
        if ($state -ne 'Exact') { $incomplete.Add($lockSpec.Name) }
        continue
    }
    $lockPin = Test-Pin $lockSpec.Path $lockSpec.ExpectedSha
    if ($lockPin.State -ne 'Exact') {
        $runtimeReports.Add([pscustomobject]@{ Name = $lockSpec.Name; Root = $lockSpec.Root; Source = $lockSpec.Path; State = 'LockPinMismatch'; Counts = $null; Failures = @(@{ State = $lockPin.State; ExpectedSha256 = $lockSpec.ExpectedSha; ActualSha256 = $lockPin.ActualSha256 }) })
        $incomplete.Add($lockSpec.Name)
        continue
    }
    $lockDoc = Get-Content -LiteralPath $lockSpec.Path -Raw | ConvertFrom-Json
    $pins = if ($lockDoc.runtimeFiles) { $lockDoc.runtimeFiles } else { $lockDoc.files }
    if (-not $pins) {
        $runtimeReports.Add([pscustomobject]@{ Name = $lockSpec.Name; Root = $lockSpec.Root; Source = $lockSpec.Path; State = 'EvidenceUnavailable'; Counts = $null; Failures = @(@{ State = 'LockSchemaHasNoRuntimePins' }) })
        $incomplete.Add($lockSpec.Name)
        continue
    }
    $pathProperty = if ($pins[0].PSObject.Properties.Name -contains 'path') { 'path' } else { 'relativePath' }
    $shaProperty = if ($pins[0].PSObject.Properties.Name -contains 'sha256') { 'sha256' } else { 'sha256' }
    $lengthProperty = if ($pins[0].PSObject.Properties.Name -contains 'bytes') { 'bytes' } elseif ($pins[0].PSObject.Properties.Name -contains 'length') { 'length' } else { '' }
    $pinSet = Test-PinSet $lockSpec.Root $pins $pathProperty $shaProperty $lengthProperty
    $c = $pinSet.Counts
    $state = if ($c.Missing -eq 0 -and $c.LengthMismatch -eq 0 -and $c.ShaMismatch -eq 0 -and $c.BothMismatch -eq 0) { 'Exact' } else { 'Blocked' }
    $runtimeReports.Add([pscustomobject]@{ Name = $lockSpec.Name; Root = $lockSpec.Root; Source = $lockSpec.Path; State = $state; Counts = $c; Failures = $pinSet.Failures })
    if ($state -ne 'Exact') { $incomplete.Add($lockSpec.Name) }
}

# Runtime package archive availability is informational. This script never downloads packages.
$archiveReports = [System.Collections.Generic.List[object]]::new()
$ossCadExe = [string](($sample.tools | Where-Object id -eq 'oss-cad-suite' | Select-Object -First 1).executable)
$suiteRoot = Split-Path (Split-Path $ossCadExe -Parent) -Parent
$packageRoot = Split-Path (Split-Path $suiteRoot -Parent) -Parent
$studioRoot = Split-Path (Split-Path $sampleRoot -Parent) -Parent
$tempEnvRoot = Join-Path $studioRoot 'TempEnv'
$searchRoots = @($packageRoot, $tempEnvRoot) | Where-Object { Test-Path -LiteralPath $_ -PathType Container }
foreach ($archiveName in $toolchainLock.archives.PSObject.Properties.Name) {
    $archive = $toolchainLock.archives.$archiveName
    foreach ($asset in $archive.assets.PSObject.Properties) {
        $uri = [Uri]$asset.Value.url
        $fileName = [IO.Path]::GetFileName($uri.AbsolutePath)
        $matches = [System.Collections.Generic.List[object]]::new()
        foreach ($searchRoot in $searchRoots) {
            foreach ($candidate in Get-ChildItem -LiteralPath $searchRoot -File -Filter $fileName -Recurse -ErrorAction SilentlyContinue) {
                $actual = Get-Sha256 $candidate.FullName
                if ([string]::Equals($actual, [string]$asset.Value.sha256, [StringComparison]::OrdinalIgnoreCase)) {
                    $matches.Add([pscustomobject]@{ Path = $candidate.FullName; Sha256 = $actual })
                } else {
                    $matches.Add([pscustomobject]@{ Path = $candidate.FullName; Sha256 = $actual; State = 'HashMismatch' })
                }
            }
        }
        $exact = @($matches | Where-Object { $_.Sha256 -ieq [string]$asset.Value.sha256 })
        $archiveReports.Add([pscustomobject]@{ Package = $archiveName; Version = $archive.version; Asset = $asset.Name; FileName = $fileName; ExpectedSha256 = [string]$asset.Value.sha256; State = if ($exact.Count -gt 0) { 'ExactArchiveAvailable' } elseif ($matches.Count -gt 0) { 'EvidenceUnavailable:FoundButHashMismatch' } else { 'EvidenceUnavailable:ArchiveAbsent' }; Matches = @($matches) })
    }
}

$summary = [pscustomobject]@{
    schema = 'circuitweave.runtime-tool-audit/v1'
    generatedUtc = [DateTime]::UtcNow.ToString('o')
    repairRequested = [bool]$Repair
    repairApplied = $false
    repairStatus = if ($Repair) { 'EvidenceUnavailable: no complete exact package source and per-file restore contract is present for blocked WSL runtimes; no files changed' } else { 'NotRequested' }
    configurationPath = (Join-Path $sampleRoot 'external-tools.local.json')
    toolchainLockPath = $toolchainLockPath
    tools = @($runtimeReports)
    archives = @($archiveReports)
    overall = if (@($runtimeReports | Where-Object State -ne 'Exact').Count -eq 0) { 'Exact' } else { 'BlockedOrEvidenceUnavailable' }
    runtimeOwner = 'HybridCPU external-toolchain custodian (Yuriy)'
    recheckCondition = 'Provide the exact pinned package/archive and missing OpenROAD/OpenSTA lock/runtime trees, then rerun this script without changing pin files.'
}

if ($Repair) { Write-Warning $summary.repairStatus }
$summary.tools | ForEach-Object {
    $c = if ($_.Counts) { "pins=$($_.Counts.PinCount) exact=$($_.Counts.Exact) missing=$($_.Counts.Missing) length=$($_.Counts.LengthMismatch) sha=$($_.Counts.ShaMismatch) both=$($_.Counts.BothMismatch)" } else { '' }
    Write-Output ("{0}: {1}; root={2}; {3}" -f $_.Name, $_.State, $_.Root, $c)
}
Write-Output ("Overall: {0}; repairApplied={1}; repairStatus={2}" -f $summary.overall, $summary.repairApplied, $summary.repairStatus)
if ($ReportPath) {
    $fullReport = [IO.Path]::GetFullPath($ReportPath)
    $reportDirectory = Split-Path $fullReport -Parent
    if (-not (Test-Path -LiteralPath $reportDirectory -PathType Container)) { New-Item -ItemType Directory -Path $reportDirectory | Out-Null }
    $summary | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $fullReport -Encoding utf8
    Write-Output "Report: $fullReport"
}
if ($summary.overall -ne 'Exact') { exit 2 }
exit 0
