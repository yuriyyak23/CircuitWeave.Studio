<#
.SYNOPSIS
Creates a Studio-local profile from a verified external-tools installation.
.DESCRIPTION
The default installation root is the sibling Desktop\\CircuitWeave ExTool folder.
This script reads the install report and hashes native executables; it neither
launches EDA tools nor downloads anything. The resulting profile is a setup
convenience only. Studio still verifies bytes and requires a user action for
every external launch.
#>
[CmdletBinding()]
param(
    [string]$ExToolRoot,
    [string]$OutputPath,
    [string]$GtkWaveVersion = '4.0.0-prealpha',
    [string]$YosysVersion = '0.70+368',
    [string]$VvpVersion = '14.0 (devel) (s20260301-948-gbd5af2914-dirty)',
    [string]$IverilogVersion = 'Icarus Verilog version 14.0 (devel) (s20260301-948-gbd5af2914-dirty)',
    [string]$VerilatorVersion = '5.055 devel (9040f8666)'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ExToolRoot)) {
    $desktop = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
    $ExToolRoot = Join-Path $desktop 'CircuitWeave ExTool'
}
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'config\external-tools.local.json'
}

$root = (Resolve-Path -LiteralPath $ExToolRoot -ErrorAction Stop).Path
if ($YosysVersion -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z') { throw 'Invalid -YosysVersion.' }
if ($VvpVersion -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+() -]{0,127}\z') { throw 'Invalid -VvpVersion.' }
if ($IverilogVersion -notmatch '\AIcarus Verilog version [A-Za-z0-9][A-Za-z0-9._+() -]{0,110}\z') { throw 'Invalid -IverilogVersion.' }
if ($VerilatorVersion -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+() -]{0,127}\z') { throw 'Invalid -VerilatorVersion.' }
if ((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw "Blocked: ExTool root must not be a reparse point: $root"
}
$reportPath = Join-Path $root 'installation-report.json'
if (!(Test-Path -LiteralPath $reportPath -PathType Leaf)) { throw "Missing installation report: $reportPath" }
$report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
if ($report.schema -ne 'circuitweave.install-report/v1' -or $null -eq $report.entries) {
    throw 'Blocked: unsupported installation-report schema.'
}
$studioRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..') -ErrorAction Stop).Path
$lockPath = Join-Path $studioRoot 'CircuitWeave_External_Tools_Install\toolchain-lock.json'
$toolchainLock = Get-Content -LiteralPath $lockPath -Raw | ConvertFrom-Json
$circtLockedVersion = [string]$toolchainLock.archives.circt.version
$circtLockedArchiveSha256 = [string]$toolchainLock.archives.circt.assets.'windows-x64'.sha256
if ($circtLockedVersion -ne 'firtool-1.163.0' -or $circtLockedArchiveSha256 -notmatch '\A[0-9a-fA-F]{64}\z') {
    throw 'Blocked: unsupported locked CIRCT package identity for firtool profile generation.'
}

$entries = @()
$gtkWaveRuntime = $null
$yosysRuntime = $null
$vvpRuntime = $null
$iverilogRuntime = $null
$verilatorRuntime = $null
$circtRuntime = $null
$circtFirtoolRuntime = $null
$graphvizRuntime = $null
$nextpnrIce40TargetData = $null
$nextpnrIce40Runtime = $null
function Assert-NativeX64Pe([string]$path, [bool]$expectDll) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
        try {
            $h = $pe.PEHeaders
            if ($null -eq $h.PEHeader -or $h.PEHeader.Magic -ne [System.Reflection.PortableExecutable.PEMagic]::PE32Plus -or
                $h.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64 -or
                $h.IsDll -ne $expectDll -or $null -ne $h.CorHeader) {
                throw "Blocked: expected a native AMD64 PE32+ file of the expected type: $path"
            }
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
}
foreach ($id in @('slang-server', 'verible', 'oss-cad-suite', 'circt')) {
    $entryProperty = $report.entries.PSObject.Properties[$id]
    $item = if ($null -eq $entryProperty) { $null } else { $entryProperty.Value }
    if ($null -eq $item -or $item.kind -ne 'binary-archive' -or [string]::IsNullOrWhiteSpace($item.executable)) { continue }
    $exe = [IO.Path]::GetFullPath([string]$item.executable)
    if ($id -eq 'circt' -and [IO.Path]::GetFileName($exe) -ine 'circt-opt.exe') {
        throw 'Blocked: the circt profile ID is reserved for circt-opt.exe; use a distinct profile ID for another CIRCT executable.'
    }
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
        Write-Warning "Skipping ${id}: executable is absent: $exe"; continue
    }
    $rootPrefix = $root.TrimEnd('\') + '\'
    if (!$exe.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Blocked: ${id} executable is outside ExTool root: $exe"
    }
    $hash = if ($id -eq 'circt') { $null } else { (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToUpperInvariant() }
    if ($id -eq 'circt') {
        $circtBin = Split-Path -Parent $exe
        # Inspect every component below the selected root before enumerating.
        $relative = [IO.Path]::GetRelativePath($root, $circtBin)
        $component = $root
        foreach ($part in $relative.Split([IO.Path]::DirectorySeparatorChar)) {
            if ($part -eq '.') { continue }
            $component = Join-Path $component $part
            if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Blocked: CIRCT runtime path contains a reparse point.'
            }
        }
        $exeItem = Get-Item -LiteralPath $exe -Force
        if (($exeItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $exeItem.Length -le 0 -or $exeItem.Length -gt 256MB) {
            throw 'Blocked: CIRCT executable is linked or outside size policy.'
        }
        Assert-NativeX64Pe $exe $false
        $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToUpperInvariant()
        $circtFiles = [ordered]@{ 'circt-opt.exe' = $hash }
        $circtNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        [void]$circtNames.Add('circt-opt.exe')
        $circtBytes = $exeItem.Length
        $visited = 0
        foreach ($path in [IO.Directory]::EnumerateFileSystemEntries($circtBin)) {
            if (++$visited -gt 4096) { throw 'Blocked: CIRCT bin entry limit exceeded.' }
            if ([IO.Path]::GetExtension($path) -ine '.dll') { continue }
            $file = Get-Item -LiteralPath $path -Force
            if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                $file.Name.Length -gt 128 -or $file.Name -notmatch '\A[A-Za-z0-9._+-]+\.dll\z' -or
                $file.Length -le 0 -or $file.Length -gt 256MB -or !$circtNames.Add($file.Name)) {
                throw "Blocked: unsupported CIRCT runtime DLL: $path"
            }
            if ($circtFiles.Count -ge 33) { throw 'Blocked: CIRCT runtime DLL count exceeds 32.' }
            $circtBytes += $file.Length
            if ($circtBytes -gt 512MB) { throw 'Blocked: CIRCT runtime exceeds 512 MiB.' }
            Assert-NativeX64Pe $path $true
            $circtFiles[$file.Name] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
        }
        $circtKeys = [string[]]@($circtFiles.Keys)
        [Array]::Sort($circtKeys, [StringComparer]::Ordinal)
        $circtCanonical = [string]::Join("`n", @($circtKeys | ForEach-Object { $_ + ':' + $circtFiles[$_] })) + "`n"
        $circtIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($circtCanonical)))
        $circtRuntime = [ordered]@{ libraryDirectory = [IO.Path]::GetFullPath($circtBin); identitySha256 = $circtIdentity; fileSha256 = $circtFiles }

        # `circt-opt.exe` and `firtool.exe` are distinct capabilities. A profile may
        # observe the sibling only when the report identifies the exact locked CIRCT
        # package; neither its archive digest nor the old CIRCT executable pin is reused.
        $firtoolReportProperty = $report.entries.PSObject.Properties['circt-firtool']
        $firtoolReport = if ($null -eq $firtoolReportProperty) { $null } else { $firtoolReportProperty.Value }
        if ([string]$item.version -eq $circtLockedVersion -and
            [string]$item.sha256 -ieq $circtLockedArchiveSha256) {
            $firtoolCandidate = Join-Path $circtBin 'firtool.exe'
            if (Test-Path -LiteralPath $firtoolCandidate -PathType Leaf) {
                $firtoolCandidate = [IO.Path]::GetFullPath($firtoolCandidate)
                if (!$firtoolCandidate.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase) -or
                    [IO.Path]::GetFileName($firtoolCandidate) -ine 'firtool.exe') {
                    throw 'Blocked: firtool candidate is outside the declared installation root or has the wrong name.'
                }
                $component = $root
                foreach ($part in [IO.Path]::GetRelativePath($root, $firtoolCandidate).Split([IO.Path]::DirectorySeparatorChar)) {
                    if ($part -eq '.') { continue }
                    $component = Join-Path $component $part
                    if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                        throw 'Blocked: firtool path contains a reparse point.'
                    }
                }
                $firtoolItem = Get-Item -LiteralPath $firtoolCandidate -Force
                if ($firtoolItem.PSIsContainer -or $firtoolItem.Length -le 0 -or $firtoolItem.Length -gt 256MB) {
                    throw 'Blocked: firtool executable is outside the supported size policy.'
                }
                Assert-NativeX64Pe $firtoolCandidate $false
                $firtoolHash = (Get-FileHash -LiteralPath $firtoolCandidate -Algorithm SHA256).Hash.ToUpperInvariant()
                if ($null -ne $firtoolReport) {
                    $firtoolReportExecutable = [IO.Path]::GetFullPath([string]$firtoolReport.executable)
                    if ($firtoolReport.kind -ne 'binary-archive' -or $firtoolReport.status -ne 'extracted' -or
                        $firtoolReport.packageId -ne 'circt' -or [string]$firtoolReport.version -cne $circtLockedVersion -or
                        [string]$firtoolReport.sha256 -ine $circtLockedArchiveSha256 -or
                        [string]$firtoolReportExecutable -ine $firtoolCandidate -or
                        [string]$firtoolReport.path -ine [string]$item.path -or
                        [string]$firtoolReport.archive -ine [string]$item.archive -or
                        [string]$firtoolReport.executableSha256 -ine $firtoolHash) {
                        throw 'Blocked: circt-firtool installation observation is stale or does not match the locked sibling.'
                    }
                }

                $firtoolFiles = [ordered]@{ 'firtool.exe' = $firtoolHash }
                $firtoolNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
                [void]$firtoolNames.Add('firtool.exe')
                $firtoolBytes = $firtoolItem.Length
                $firtoolVisited = 0
                foreach ($path in [IO.Directory]::EnumerateFileSystemEntries($circtBin)) {
                    if (++$firtoolVisited -gt 4096) { throw 'Blocked: firtool runtime entry limit exceeded.' }
                    if ([IO.Path]::GetExtension($path) -ine '.dll') { continue }
                    $file = Get-Item -LiteralPath $path -Force
                    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                        $file.Name.Length -gt 128 -or $file.Name -notmatch '\A[A-Za-z0-9._+-]+\.dll\z' -or
                        $file.Length -le 0 -or $file.Length -gt 256MB -or !$firtoolNames.Add($file.Name)) {
                        throw "Blocked: unsupported firtool runtime DLL: $path"
                    }
                    if ($firtoolFiles.Count -ge 33) { throw 'Blocked: firtool runtime DLL count exceeds 32.' }
                    $firtoolBytes += $file.Length
                    if ($firtoolBytes -gt 512MB) { throw 'Blocked: firtool runtime exceeds 512 MiB.' }
                    Assert-NativeX64Pe $path $true
                    # Hash again for this distinct runtime identity; do not copy circtRuntime pins.
                    $firtoolFiles[$file.Name] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
                }
                $firtoolKeys = [string[]]@($firtoolFiles.Keys)
                [Array]::Sort($firtoolKeys, [StringComparer]::Ordinal)
                $firtoolCanonical = [string]::Join("`n", @($firtoolKeys | ForEach-Object { $_ + ':' + $firtoolFiles[$_] })) + "`n"
                $firtoolIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($firtoolCanonical)))
                $circtFirtoolRuntime = [ordered]@{ libraryDirectory = [IO.Path]::GetFullPath($circtBin); identitySha256 = $firtoolIdentity; fileSha256 = $firtoolFiles }
                $entries += [ordered]@{ id = 'circt-firtool'; version = $circtLockedVersion; executable = $firtoolCandidate; sha256 = $firtoolHash }
            } elseif ($null -ne $firtoolReport) {
                throw 'Blocked: firtool is declared in the installation report but the sibling executable is missing.'
            }
        } elseif ($null -ne $firtoolReport) {
            throw 'Blocked: circt-firtool report entry does not belong to the locked CIRCT release.'
        }
    }
    $entries += [ordered]@{ id = $id; version = [string]$item.version; executable = $exe; sha256 = $hash }
    if ($id -eq 'verible') {
        # The formatter ships beside the pinned lint executable but is not a
        # separate installation-report item. Pin it explicitly when present;
        # absence keeps the existing lint capability available.
        $formatExe = Join-Path (Split-Path -Parent $exe) 'verible-verilog-format.exe'
        if (Test-Path -LiteralPath $formatExe -PathType Leaf) {
            $formatExe = [IO.Path]::GetFullPath($formatExe)
            if (!$formatExe.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Blocked: Verible formatter is outside ExTool root.'
            }
            $component = $root
            foreach ($part in [IO.Path]::GetRelativePath($root, $formatExe).Split([IO.Path]::DirectorySeparatorChar)) {
                if ($part -eq '.') { continue }
                $component = Join-Path $component $part
                if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw 'Blocked: Verible formatter path contains a reparse point.'
                }
            }
            $formatStream = [IO.File]::Open($formatExe, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            try {
                $formatPe = [System.Reflection.PortableExecutable.PEReader]::new($formatStream,
                    [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
                try {
                    $formatHeaders = $formatPe.PEHeaders
                    if ($null -eq $formatHeaders.PEHeader -or
                        $formatHeaders.PEHeader.Magic -ne [System.Reflection.PortableExecutable.PEMagic]::PE32Plus -or
                        $formatHeaders.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64 -or
                        $formatHeaders.IsDll -or $null -ne $formatHeaders.CorHeader) {
                        throw 'Blocked: Verible formatter must be a native AMD64 PE32+ executable.'
                    }
                } finally { $formatPe.Dispose() }
            } finally { $formatStream.Dispose() }
            $formatItem = Get-Item -LiteralPath $formatExe -Force
            if ($formatItem.Length -le 0 -or $formatItem.Length -gt 256MB) {
                throw 'Blocked: Verible formatter size is outside policy.'
            }
            $formatHash = (Get-FileHash -LiteralPath $formatExe -Algorithm SHA256).Hash.ToUpperInvariant()
            $entries += [ordered]@{ id = 'verible-format'; version = [string]$item.version; executable = $formatExe; sha256 = $formatHash }
        }
    }
    if ($id -eq 'oss-cad-suite') {
        # Stage 08 inventory only. Pin the locked PE static-import closure and
        # the two candidate HX8K files. Qt's dynamic plugin closure, target
        # readiness and executable host authorization remain separate gates.
        $lockedSuite = $toolchainLock.archives.'oss-cad-suite'
        $nextpnrExe = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $exe) 'nextpnr-ice40.exe'))
        $nextpnrItem = Get-Item -LiteralPath $nextpnrExe -ErrorAction Stop
        $declaredPackageRoot = [IO.Path]::GetFullPath([string]$item.path)
        if ($item.kind -ne 'binary-archive' -or $item.status -ne 'extracted' -or
            [string]$item.version -cne [string]$lockedSuite.version -or
            [string]$item.sha256 -ine [string]$lockedSuite.assets.'windows-x64'.sha256 -or
            !$nextpnrExe.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase) -or
            !$nextpnrExe.StartsWith($declaredPackageRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or
            $nextpnrItem.PSIsContainer -or ($nextpnrItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $nextpnrItem.Length -le 0 -or $nextpnrItem.Length -gt 512MB) {
            throw 'Blocked: nextpnr-ice40 is absent, linked, outside the locked extracted OSS CAD Suite, or outside size policy.'
        }
        $component = $root
        foreach ($part in [IO.Path]::GetRelativePath($root, $nextpnrExe).Split([IO.Path]::DirectorySeparatorChar)) {
            if ($part -eq '.') { continue }
            $component = Join-Path $component $part
            if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Blocked: nextpnr-ice40 path contains a reparse point.'
            }
        }
        Assert-NativeX64Pe $nextpnrExe $false
        $nextpnrHash = (Get-FileHash -LiteralPath $nextpnrExe -Algorithm SHA256).Hash.ToUpperInvariant()
        $icebox = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent (Split-Path -Parent $nextpnrExe)) 'share\icebox'))
        if (!$icebox.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Blocked: nextpnr-ice40 HX8K data directory is outside the selected package root.'
        }
        $iceboxItem = Get-Item -LiteralPath $icebox -Force -ErrorAction Stop
        if (!$iceboxItem.PSIsContainer -or ($iceboxItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Blocked: nextpnr-ice40 HX8K data directory is missing or linked.'
        }
        $iceboxFiles = [ordered]@{}
        $iceboxTotalBytes = 0L
        foreach ($name in @('chipdb-8k.txt', 'timings_hx8k.txt')) {
            $dataPath = Join-Path $icebox $name
            $dataItem = Get-Item -LiteralPath $dataPath -Force -ErrorAction Stop
            if ($dataItem.PSIsContainer -or ($dataItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                $dataItem.Length -le 0 -or $dataItem.Length -gt 64MB -or
                ($iceboxTotalBytes += $dataItem.Length) -gt 64MB) {
                throw "Blocked: nextpnr-ice40 HX8K data file is linked or outside size policy: $dataPath"
            }
            $component = $root
            foreach ($part in [IO.Path]::GetRelativePath($root, $dataPath).Split([IO.Path]::DirectorySeparatorChar)) {
                if ($part -eq '.') { continue }
                $component = Join-Path $component $part
                if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw 'Blocked: nextpnr-ice40 HX8K data path contains a reparse point.'
                }
            }
            $iceboxFiles[$name] = (Get-FileHash -LiteralPath $dataPath -Algorithm SHA256).Hash.ToUpperInvariant()
        }
        $iceboxKeys = [string[]]@($iceboxFiles.Keys)
        [Array]::Sort($iceboxKeys, [StringComparer]::Ordinal)
        $iceboxCanonical = [String]::Join("`n", @($iceboxKeys | ForEach-Object { $_ + ':' + $iceboxFiles[$_] })) + "`n"
        $iceboxIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($iceboxCanonical)))
        $nextpnrIce40TargetData = [ordered]@{ iceboxDirectory = $icebox; identitySha256 = $iceboxIdentity; fileSha256 = $iceboxFiles }

        $nextpnrSuiteRoot = [IO.Path]::GetFullPath((Split-Path -Parent (Split-Path -Parent $nextpnrExe)))
        $nextpnrLib = Join-Path $nextpnrSuiteRoot 'lib'
        if ((Get-Item -LiteralPath $nextpnrLib -Force -ErrorAction Stop).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Blocked: nextpnr runtime library directory is a reparse point.'
        }
        $nextpnrRuntimeFiles = [ordered]@{ 'bin/nextpnr-ice40.exe' = $nextpnrHash }
        $nextpnrRuntimeBytes = [long]$nextpnrItem.Length
        $nextpnrRuntimeNames = @($lockedSuite.runtimeDependencies.'nextpnr-ice40-windows-x64')
        if ($nextpnrRuntimeNames.Count -ne 33 -or @($nextpnrRuntimeNames | Sort-Object -Unique).Count -ne 33) {
            throw 'Blocked: locked nextpnr-ice40 runtime DLL allowlist is missing or ambiguous.'
        }
        foreach ($name in $nextpnrRuntimeNames) {
            if ([IO.Path]::GetFileName([string]$name) -cne [string]$name -or [IO.Path]::GetExtension([string]$name) -ine '.dll') {
                throw 'Blocked: invalid locked nextpnr runtime DLL name.'
            }
            $dllPath = Join-Path $nextpnrLib $name
            $dll = Get-Item -LiteralPath $dllPath -Force -ErrorAction Stop
            if ($dll.PSIsContainer -or ($dll.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                $dll.Length -le 0 -or $dll.Length -gt 256MB -or
                ($nextpnrRuntimeBytes += $dll.Length) -gt 512MB) {
                throw "Blocked: nextpnr runtime DLL is linked or outside aggregate size policy: $dllPath"
            }
            $component = $root
            foreach ($part in [IO.Path]::GetRelativePath($root, $dllPath).Split([IO.Path]::DirectorySeparatorChar)) {
                if ($part -eq '.') { continue }
                $component = Join-Path $component $part
                if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw 'Blocked: nextpnr runtime DLL path contains a reparse point.'
                }
            }
            Assert-NativeX64Pe $dllPath $true
            $nextpnrRuntimeFiles['lib/' + $name] = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash.ToUpperInvariant()
        }

        $nextpnrPluginRoot = Join-Path $nextpnrLib 'qt6\plugins'
        if ((Get-Item -LiteralPath $nextpnrPluginRoot -Force -ErrorAction Stop).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Blocked: nextpnr Qt plugin root is a reparse point.'
        }
        $nextpnrPluginNames = @($lockedSuite.runtimeDependencies.'nextpnr-ice40-qt-plugin-windows-x64')
        if ($nextpnrPluginNames.Count -ne 16 -or @($nextpnrPluginNames | Sort-Object -Unique).Count -ne 16) {
            throw 'Blocked: locked nextpnr Qt plugin allowlist is missing or ambiguous.'
        }
        $pluginFiles = @(Get-ChildItem -LiteralPath $nextpnrPluginRoot -File -Recurse -Force -ErrorAction Stop)
        $pluginDirectories = @(Get-ChildItem -LiteralPath $nextpnrPluginRoot -Directory -Recurse -Force -ErrorAction Stop)
        if ($pluginFiles.Count -ne $nextpnrPluginNames.Count -or $pluginDirectories.Count -ne 7) {
            throw 'Blocked: nextpnr Qt plugin tree contains missing or unexpected files/directories.'
        }
        $expectedPluginDirectories = @('generic', 'imageformats', 'networkinformation', 'platforms', 'sqldrivers', 'styles', 'tls')
        $observedPluginDirectories = @($pluginDirectories | ForEach-Object {
            [IO.Path]::GetRelativePath($nextpnrPluginRoot, $_.FullName).Replace('\', '/')
        })
        if (@(Compare-Object $expectedPluginDirectories $observedPluginDirectories -CaseSensitive).Count -ne 0) {
            throw 'Blocked: nextpnr Qt plugin directory layout differs from the locked layout.'
        }
        $observedPluginNames = @($pluginFiles | ForEach-Object {
            [IO.Path]::GetRelativePath($nextpnrPluginRoot, $_.FullName).Replace('\', '/')
        })
        if (@(Compare-Object $nextpnrPluginNames $observedPluginNames -CaseSensitive).Count -ne 0) {
            throw 'Blocked: nextpnr Qt plugin files differ from the exact locked inventory.'
        }
        foreach ($name in $nextpnrPluginNames) {
            $pluginPath = Join-Path $nextpnrPluginRoot ($name.Replace('/', '\'))
            $plugin = Get-Item -LiteralPath $pluginPath -Force -ErrorAction Stop
            if ($plugin.PSIsContainer -or ($plugin.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                $plugin.Length -le 0 -or $plugin.Length -gt 256MB -or
                ($nextpnrRuntimeBytes += $plugin.Length) -gt 512MB) {
                throw "Blocked: nextpnr Qt plugin is linked or outside aggregate size policy: $pluginPath"
            }
            $component = $root
            foreach ($part in [IO.Path]::GetRelativePath($root, $pluginPath).Split([IO.Path]::DirectorySeparatorChar)) {
                if ($part -eq '.') { continue }
                $component = Join-Path $component $part
                if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw 'Blocked: nextpnr Qt plugin path contains a reparse point.'
                }
            }
            Assert-NativeX64Pe $pluginPath $true
            $nextpnrRuntimeFiles['lib/qt6/plugins/' + $name] = (Get-FileHash -LiteralPath $pluginPath -Algorithm SHA256).Hash.ToUpperInvariant()
        }
        $pythonLibrary = Join-Path $nextpnrLib 'python3.11'
        $pythonRootItem = Get-Item -LiteralPath $pythonLibrary -Force -ErrorAction Stop
        if (-not $pythonRootItem.PSIsContainer -or ($pythonRootItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Blocked: nextpnr embedded Python library root is missing or linked.'
        }
        $pythonFiles = @(Get-ChildItem -LiteralPath $pythonLibrary -File -Recurse -Force -ErrorAction Stop)
        $pythonDirectories = @(Get-ChildItem -LiteralPath $pythonLibrary -Directory -Recurse -Force -ErrorAction Stop)
        if ($pythonFiles.Count -lt 1 -or $pythonFiles.Count -gt 12000 -or ($pythonFiles.Count + $pythonDirectories.Count) -gt 20000) {
            throw 'Blocked: nextpnr embedded Python tree is empty or exceeds inventory entry bounds.'
        }
        foreach ($pythonDirectory in $pythonDirectories) {
            if ($pythonDirectory.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Blocked: nextpnr embedded Python tree contains a linked directory.' }
        }
        $pythonPins = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
        $pythonPathsIgnoreCase = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        [long]$pythonTotalBytes = 0
        foreach ($pythonFile in $pythonFiles) {
            if ($pythonFile.Attributes -band [IO.FileAttributes]::ReparsePoint -or $pythonFile.Length -lt 0 -or
                $pythonFile.Length -gt 64MB -or ($pythonTotalBytes += $pythonFile.Length) -gt 320MB) {
                throw "Blocked: nextpnr embedded Python file is linked or outside bounded inventory policy: $($pythonFile.FullName)"
            }
            $relative = [IO.Path]::GetRelativePath($pythonLibrary, $pythonFile.FullName).Replace('\', '/')
            if (!$pythonPathsIgnoreCase.Add($relative)) { throw 'Blocked: nextpnr embedded Python tree has a case-colliding path.' }
            $component = $root
            foreach ($part in [IO.Path]::GetRelativePath($root, $pythonFile.FullName).Split([IO.Path]::DirectorySeparatorChar)) {
                if ($part -eq '.') { continue }
                $component = Join-Path $component $part
                if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw 'Blocked: nextpnr embedded Python path contains a reparse point.'
                }
            }
            $pythonPins.Add($relative, $pythonFile.Length.ToString([Globalization.CultureInfo]::InvariantCulture) + ':' +
                (Get-FileHash -LiteralPath $pythonFile.FullName -Algorithm SHA256).Hash.ToUpperInvariant())
        }
        $pythonKeys = [string[]]@($pythonPins.Keys)
        [Array]::Sort($pythonKeys, [StringComparer]::Ordinal)
        $pythonCanonical = [String]::Join("`n", @($pythonKeys | ForEach-Object { $_ + ':' + $pythonPins[$_] })) + "`n"
        $pythonIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($pythonCanonical)))
        if (($nextpnrRuntimeBytes + $pythonTotalBytes) -gt 768MB) { throw 'Blocked: nextpnr static and Python runtime exceeds aggregate inventory limit.' }
        $nextpnrRuntimeKeys = [string[]]@($nextpnrRuntimeFiles.Keys)
        [Array]::Sort($nextpnrRuntimeKeys, [StringComparer]::Ordinal)
        $nextpnrRuntimeCanonical = [String]::Join("`n", @($nextpnrRuntimeKeys | ForEach-Object { $_ + ':' + $nextpnrRuntimeFiles[$_] })) + "`n"
        $nextpnrRuntimeIdentityBase = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($nextpnrRuntimeCanonical)))
        $nextpnrRuntimeIdentityCanonical = $nextpnrRuntimeIdentityBase + "`npython3.11/tree:" + $pythonFiles.Count.ToString([Globalization.CultureInfo]::InvariantCulture) + ':' + $pythonTotalBytes.ToString([Globalization.CultureInfo]::InvariantCulture) + ':' + $pythonIdentity + "`n"
        $nextpnrRuntimeIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($nextpnrRuntimeIdentityCanonical)))
        $nextpnrIce40Runtime = [ordered]@{ suiteRoot = $nextpnrSuiteRoot; identitySha256 = $nextpnrRuntimeIdentity; fileSha256 = $nextpnrRuntimeFiles; pythonLibraryDirectory = $pythonLibrary; pythonTreeIdentitySha256 = $pythonIdentity; pythonFileCount = $pythonFiles.Count; pythonTotalBytes = $pythonTotalBytes }
        $entries += [ordered]@{
            id = 'nextpnr-ice40'; version = 'bundle-' + [string]$lockedSuite.version
            executable = $nextpnrExe; sha256 = $nextpnrHash
        }

        $yosysLibraries = @('libgcc_s_seh-1.dll', 'libwinpthread-1.dll', 'libstdc++-6.dll', 'libffi-8.dll',
            'libreadline8.dll', 'libtermcap-0.dll', 'tcl86.dll', 'zlib1.dll')
        $yosysLib = Join-Path (Split-Path -Parent (Split-Path -Parent $exe)) 'lib'
        if ((Get-Item -LiteralPath $yosysLib).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Blocked: Yosys library directory is a reparse point.' }
        $yosysFiles = [ordered]@{ 'yosys.exe' = $hash }
        $yosysBytes = (Get-Item -LiteralPath $exe).Length
        foreach ($name in $yosysLibraries) {
            $path = Join-Path $yosysLib $name
            if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing pinned Yosys runtime DLL: $path" }
            $file = Get-Item -LiteralPath $path
            if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -le 0 -or $file.Length -gt 256MB) {
                throw "Blocked: Yosys runtime DLL is linked or outside size policy: $path"
            }
            $yosysBytes += $file.Length
            if ($yosysBytes -gt 1GB) { throw 'Yosys runtime exceeds inventory size limit.' }
            $yosysFiles[$name] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
        }
        $yosysKeys = [string[]]@($yosysFiles.Keys)
        [Array]::Sort($yosysKeys, [StringComparer]::Ordinal)
        $yosysCanonical = [string]::Join("`n", @($yosysKeys | ForEach-Object { $_ + ':' + $yosysFiles[$_] })) + "`n"
        $yosysIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes($yosysCanonical)))
        $yosysRuntime = [ordered]@{ libraryDirectory = [IO.Path]::GetFullPath($yosysLib); identitySha256 = $yosysIdentity; expectedVersion = $YosysVersion; fileSha256 = $yosysFiles }

        # Icarus compiler discovery is inventory-only: `iverilog -V` can invoke
        # helpers, so it is not registered as a launch capability here. Its exact
        # locked sibling declaration gates both the inventory pin and vvp runtime.
        $iverilogReportProperty = $report.entries.PSObject.Properties['iverilog']
        $iverilogReport = if ($null -eq $iverilogReportProperty) { $null } else { $iverilogReportProperty.Value }
        if ($null -ne $iverilogReport) {
            $lockedSuite = $toolchainLock.archives.'oss-cad-suite'
            $lockedSuiteVersion = [string]$lockedSuite.version
            $lockedSuiteSha = [string]$lockedSuite.assets.'windows-x64'.sha256
            $iverilogExe = [IO.Path]::GetFullPath([string]$iverilogReport.executable)
            $suiteRoot = [IO.Path]::GetFullPath([string]$item.path)
            $suiteArchive = [IO.Path]::GetFullPath([string]$item.archive)
            if ($item.version -cne $lockedSuiteVersion -or $item.sha256 -ine $lockedSuiteSha -or
                $iverilogReport.kind -ne 'binary-archive' -or $iverilogReport.status -ne 'extracted' -or
                $iverilogReport.packageId -ne 'oss-cad-suite' -or [string]$iverilogReport.version -cne $lockedSuiteVersion -or
                [string]$iverilogReport.sha256 -ine $lockedSuiteSha -or
                [IO.Path]::GetFullPath([string]$iverilogReport.path) -ine $suiteRoot -or
                [IO.Path]::GetFullPath([string]$iverilogReport.archive) -ine $suiteArchive -or
                [IO.Path]::GetFileName($iverilogExe) -ine 'iverilog.exe' -or
                [string]::IsNullOrWhiteSpace([string]$iverilogReport.executableSha256)) {
                throw 'Blocked: iverilog installation observation is stale or does not match the locked OSS CAD Suite sibling.'
            }
            $expectedIverilogExe = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $exe) 'iverilog.exe'))
            if ($iverilogExe -ine $expectedIverilogExe) { throw 'Blocked: iverilog.exe report path is not the exact sibling of the locked OSS CAD Suite.' }
            if (!(Test-Path -LiteralPath $iverilogExe -PathType Leaf)) { throw 'Blocked: declared iverilog.exe is absent.' }
            $iverilogItem = Get-Item -LiteralPath $iverilogExe -Force
            if (($iverilogItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $iverilogItem.Length -le 0 -or $iverilogItem.Length -gt 256MB) {
                throw 'Blocked: iverilog executable is linked or outside size policy.'
            }
            $stream = [IO.File]::Open($iverilogExe, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            try {
                $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
                try {
                    $headers = $pe.PEHeaders
                    if ($null -eq $headers.PEHeader -or $headers.PEHeader.Magic -ne [System.Reflection.PortableExecutable.PEMagic]::PE32Plus -or
                        $headers.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64 -or
                        $headers.IsDll -or $null -ne $headers.CorHeader) {
                        throw 'Blocked: iverilog.exe must be a native AMD64 PE32+ executable.'
                    }
                } finally { $pe.Dispose() }
            } finally { $stream.Dispose() }
            $iverilogHash = (Get-FileHash -LiteralPath $iverilogExe -Algorithm SHA256).Hash.ToUpperInvariant()
            if ($iverilogHash -ine [string]$iverilogReport.executableSha256) { throw 'Blocked: stale iverilog executable hash in installation report.' }
            $entries += [ordered]@{ id = 'iverilog'; version = [string]$iverilogReport.version; executable = $iverilogExe; sha256 = $iverilogHash }

            # Version-only identity: exact compiler, all shipped lib/ivl support
            # files, and the three statically observed GNU runtime DLLs. This is
            # a bounded package inventory, not a loader trace or source approval.
            $iverilogBin = Split-Path -Parent $iverilogExe
            $iverilogSuiteRoot = [IO.Path]::GetFullPath((Split-Path -Parent $iverilogBin))
            $iverilogLib = Join-Path $iverilogSuiteRoot 'lib'
            $iverilogIvl = Join-Path $iverilogLib 'ivl'
            $suiteRelative = [IO.Path]::GetRelativePath($suiteRoot, $iverilogSuiteRoot)
            if ([IO.Path]::IsPathRooted($suiteRelative) -or $suiteRelative -eq '..' -or
                $suiteRelative.StartsWith('..' + [IO.Path]::DirectorySeparatorChar, [StringComparison]::Ordinal)) {
                throw 'Blocked: iverilog runtime is outside the exact locked suite package.'
            }
            foreach ($runtimeDir in @($iverilogBin, $iverilogLib, $iverilogIvl)) {
                if (!(Test-Path -LiteralPath $runtimeDir -PathType Container) -or
                    ((Get-Item -LiteralPath $runtimeDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw "Blocked: Icarus runtime directory is absent or linked: $runtimeDir"
                }
                $relativeDir = [IO.Path]::GetRelativePath($root, $runtimeDir)
                if ([IO.Path]::IsPathRooted($relativeDir) -or $relativeDir -eq '..' -or
                    $relativeDir.StartsWith('..' + [IO.Path]::DirectorySeparatorChar, [StringComparison]::Ordinal)) {
                    throw 'Blocked: Icarus runtime directory is outside the declared install root.'
                }
                $component = $root
                foreach ($part in $relativeDir.Split([IO.Path]::DirectorySeparatorChar)) {
                    if ($part -eq '.') { continue }
                    $component = Join-Path $component $part
                    if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                        throw 'Blocked: Icarus runtime path contains a reparse point.'
                    }
                }
            }
            $iverilogFiles = [ordered]@{ 'bin/iverilog.exe' = $iverilogHash }
            $iverilogBytes = [long]$iverilogItem.Length
            $iverilogEntries = 0
            $pendingIvlDirectories = [Collections.Generic.Stack[string]]::new()
            $pendingIvlDirectories.Push($iverilogIvl)
            while ($pendingIvlDirectories.Count -gt 0) {
                $currentIvlDirectory = $pendingIvlDirectories.Pop()
                foreach ($path in [IO.Directory]::EnumerateFileSystemEntries($currentIvlDirectory)) {
                    if (++$iverilogEntries -gt 256) { throw 'Blocked: Icarus support-tree entry limit exceeded.' }
                    $attributes = [IO.File]::GetAttributes($path)
                    if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Blocked: Icarus support tree contains a reparse point.' }
                    $isDirectory = [bool]($attributes -band [IO.FileAttributes]::Directory)
                    $relative = [IO.Path]::GetRelativePath($iverilogLib, $path).Replace('\', '/')
                    if ([IO.Path]::IsPathRooted($relative) -or $relative.Split('/') -contains '..' -or
                        $relative.Split('/') -contains '.' -or $relative.StartsWith('/', [StringComparison]::Ordinal)) {
                        throw 'Blocked: Icarus support tree contains an unsafe relative path.'
                    }
                    $key = 'lib/' + $relative
                    if ($isDirectory) {
                        if ($key -cne 'lib/ivl/include') { throw 'Blocked: Icarus support tree contains an unexpected directory.' }
                        $pendingIvlDirectories.Push($path)
                        continue
                    }
                    $name = [IO.Path]::GetFileName($path)
                    $extension = [IO.Path]::GetExtension($name)
                    if ($extension -notin @('.conf', '.exe', '.tgt', '.vams', '.vpi') -or
                        $name.Length -gt 128 -or $name -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+-]{0,127}\.(?:conf|exe|tgt|vams|vpi)\z') {
                        throw "Blocked: unsupported Icarus support file: $key"
                    }
                    if ($iverilogFiles.Count -ge 128) { throw 'Blocked: Icarus runtime file-count bound exceeded.' }
                    $file = Get-Item -LiteralPath $path -Force
                    if ($file.PSIsContainer -or $file.Length -le 0 -or $file.Length -gt 256MB) {
                        throw "Blocked: linked or oversized Icarus support file: $key"
                    }
                    $iverilogBytes += [long]$file.Length
                    if ($iverilogBytes -gt 512MB) { throw 'Blocked: Icarus runtime exceeds 512 MiB.' }
                    $nativeImage = $extension -ieq '.exe' -or $extension -ieq '.tgt' -or $extension -ieq '.vpi'
                    if ($nativeImage) {
                        $fileStream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
                        try {
                            $pe = [System.Reflection.PortableExecutable.PEReader]::new($fileStream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
                            try {
                                $headers = $pe.PEHeaders
                                $expectDll = $extension -ine '.exe'
                                if ($null -eq $headers.PEHeader -or $headers.PEHeader.Magic -ne [System.Reflection.PortableExecutable.PEMagic]::PE32Plus -or
                                    $headers.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64 -or
                                    $headers.IsDll -ne $expectDll -or $null -ne $headers.CorHeader) {
                                    throw "Blocked: Icarus support image must be native AMD64 PE32+ of the expected type: $key"
                                }
                            } finally { $pe.Dispose() }
                        } finally { $fileStream.Dispose() }
                    }
                    $iverilogFiles[$key] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
                }
            }
            foreach ($required in @('lib/ivl/ivl.exe', 'lib/ivl/ivlpp.exe', 'lib/ivl/vhdlpp.exe')) {
                if (!$iverilogFiles.Contains($required)) { throw "Blocked: Icarus support tree is incomplete: $required" }
            }
            foreach ($name in @('libgcc_s_seh-1.dll', 'libstdc++-6.dll', 'libwinpthread-1.dll')) {
                $path = Join-Path $iverilogLib $name
                if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Blocked: missing Icarus runtime DLL: $name" }
                $file = Get-Item -LiteralPath $path -Force
                if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -le 0 -or $file.Length -gt 256MB) {
                    throw "Blocked: linked or oversized Icarus runtime DLL: $name"
                }
                $iverilogBytes += [long]$file.Length
                if ($iverilogBytes -gt 512MB) { throw 'Blocked: Icarus runtime exceeds 512 MiB.' }
                $fileStream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
                try {
                    $pe = [System.Reflection.PortableExecutable.PEReader]::new($fileStream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
                    try {
                        $headers = $pe.PEHeaders
                        if ($null -eq $headers.PEHeader -or $headers.PEHeader.Magic -ne [System.Reflection.PortableExecutable.PEMagic]::PE32Plus -or
                            $headers.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64 -or
                            !$headers.IsDll -or $null -ne $headers.CorHeader) {
                            throw "Blocked: Icarus runtime file must be native AMD64 PE32+ DLL: $name"
                        }
                    } finally { $pe.Dispose() }
                } finally { $fileStream.Dispose() }
                $iverilogFiles['lib/' + $name] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
            }
            if ($iverilogFiles.Count -gt 128) { throw 'Blocked: Icarus runtime file-count bound exceeded.' }
            $iverilogKeys = [string[]]@($iverilogFiles.Keys)
            [Array]::Sort($iverilogKeys, [StringComparer]::Ordinal)
            $iverilogCanonical = [string]::Join("`n", @($iverilogKeys | ForEach-Object { $_ + ':' + $iverilogFiles[$_] })) + "`n"
            $iverilogIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($iverilogCanonical)))
            $iverilogRuntime = [ordered]@{ suiteRoot = $iverilogSuiteRoot; identitySha256 = $iverilogIdentity; expectedVersion = $IverilogVersion; fileSha256 = $iverilogFiles }

            $vvpExe = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $iverilogExe) 'vvp.exe'))
            if (!(Test-Path -LiteralPath $vvpExe -PathType Leaf)) { throw 'Blocked: declared vvp.exe is absent.' }
            $vvpBin = Split-Path -Parent $vvpExe
            $vvpLib = Join-Path (Split-Path -Parent $vvpBin) 'lib'
            $runtimeDirs = @($vvpBin, $vvpLib)
            foreach ($runtimeDir in $runtimeDirs) {
                if (!(Test-Path -LiteralPath $runtimeDir -PathType Container) -or
                    ((Get-Item -LiteralPath $runtimeDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw "Blocked: vvp runtime directory is absent or linked: $runtimeDir"
                }
                $relative = [IO.Path]::GetRelativePath($root, $runtimeDir)
                $component = $root
                foreach ($part in $relative.Split([IO.Path]::DirectorySeparatorChar)) {
                    if ($part -eq '.') { continue }
                    $component = Join-Path $component $part
                    if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                        throw "Blocked: vvp runtime path contains a reparse point: $component"
                    }
                }
            }
            $vvpRelative = [IO.Path]::GetRelativePath($suiteRoot, $vvpExe)
            if ([IO.Path]::IsPathRooted($vvpRelative) -or $vvpRelative -eq '..' -or
                $vvpRelative.StartsWith('..' + [IO.Path]::DirectorySeparatorChar, [StringComparison]::Ordinal)) {
                throw 'Blocked: vvp.exe is outside the exact declared OSS CAD Suite package.'
            }
            $vvpFiles = [ordered]@{}
            $vvpTotal = 0L
            $vvpNames = @(
                [pscustomobject]@{ Key = 'bin/vvp.exe'; Path = $vvpExe; Dll = $false },
                [pscustomobject]@{ Key = 'bin/libvvp-1.dll'; Path = (Join-Path $vvpBin 'libvvp-1.dll'); Dll = $true },
                [pscustomobject]@{ Key = 'lib/libgcc_s_seh-1.dll'; Path = (Join-Path $vvpLib 'libgcc_s_seh-1.dll'); Dll = $true },
                [pscustomobject]@{ Key = 'lib/libreadline8.dll'; Path = (Join-Path $vvpLib 'libreadline8.dll'); Dll = $true },
                [pscustomobject]@{ Key = 'lib/libstdc++-6.dll'; Path = (Join-Path $vvpLib 'libstdc++-6.dll'); Dll = $true },
                [pscustomobject]@{ Key = 'lib/libwinpthread-1.dll'; Path = (Join-Path $vvpLib 'libwinpthread-1.dll'); Dll = $true },
                [pscustomobject]@{ Key = 'lib/libtermcap-0.dll'; Path = (Join-Path $vvpLib 'libtermcap-0.dll'); Dll = $true }
            )
            foreach ($runtimeFile in $vvpNames) {
                if (!(Test-Path -LiteralPath $runtimeFile.Path -PathType Leaf)) { throw "Blocked: missing vvp runtime file: $($runtimeFile.Key)" }
                $file = Get-Item -LiteralPath $runtimeFile.Path -Force
                if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -le 0 -or $file.Length -gt 256MB) {
                    throw "Blocked: linked or oversized vvp runtime file: $($runtimeFile.Key)"
                }
                $stream = [IO.File]::Open($runtimeFile.Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
                try {
                    $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
                    try {
                        $headers = $pe.PEHeaders
                        if ($null -eq $headers.PEHeader -or $headers.PEHeader.Magic -ne [System.Reflection.PortableExecutable.PEMagic]::PE32Plus -or
                            $headers.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64 -or
                            $headers.IsDll -ne $runtimeFile.Dll -or $null -ne $headers.CorHeader) {
                            throw "Blocked: vvp runtime file must be native AMD64 PE32+ of the expected type: $($runtimeFile.Key)"
                        }
                    } finally { $pe.Dispose() }
                } finally { $stream.Dispose() }
                $vvpTotal += $file.Length
                if ($vvpTotal -gt 512MB) { throw 'Blocked: vvp runtime exceeds 512 MiB.' }
                $vvpFiles[$runtimeFile.Key] = (Get-FileHash -LiteralPath $runtimeFile.Path -Algorithm SHA256).Hash.ToUpperInvariant()
            }
            $reportedVvpHash = (Get-FileHash -LiteralPath $vvpExe -Algorithm SHA256).Hash.ToUpperInvariant()
            $vvpKeys = [string[]]@($vvpFiles.Keys)
            [Array]::Sort($vvpKeys, [StringComparer]::Ordinal)
            $vvpCanonical = [string]::Join("`n", @($vvpKeys | ForEach-Object { $_ + ':' + $vvpFiles[$_] })) + "`n"
            $vvpIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($vvpCanonical)))
            $vvpRuntime = [ordered]@{ binDirectory = [IO.Path]::GetFullPath($vvpBin); libraryDirectory = [IO.Path]::GetFullPath($vvpLib); expectedVersion = $VvpVersion; identitySha256 = $vvpIdentity; fileSha256 = $vvpFiles }
            $entries += [ordered]@{ id = 'vvp'; version = [string]$iverilogReport.version; executable = $vvpExe; sha256 = $reportedVvpHash }
        }

        # Verilator is limited to a fixed version observation. Pin the exact
        # locked sibling executable and every direct DLL in suite bin/lib; the
        # resulting inventory is not complete loader closure or source approval.
        $verilatorReportProperty = $report.entries.PSObject.Properties['verilator']
        $verilatorReport = if ($null -eq $verilatorReportProperty) { $null } else { $verilatorReportProperty.Value }
        if ($null -ne $verilatorReport) {
            $lockedSuite = $toolchainLock.archives.'oss-cad-suite'
            $lockedSuiteVersion = [string]$lockedSuite.version
            $lockedSuiteSha = [string]$lockedSuite.assets.'windows-x64'.sha256
            $suiteRoot = [IO.Path]::GetFullPath([string]$item.path)
            $suiteArchive = [IO.Path]::GetFullPath([string]$item.archive)
            $verilatorExe = [IO.Path]::GetFullPath([string]$verilatorReport.executable)
            $expectedVerilatorExe = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $exe) 'verilator_bin.exe'))
            if ($item.version -cne $lockedSuiteVersion -or $item.sha256 -ine $lockedSuiteSha -or
                $verilatorReport.kind -ne 'binary-archive' -or $verilatorReport.status -ne 'extracted' -or
                $verilatorReport.packageId -ne 'oss-cad-suite' -or [string]$verilatorReport.version -cne $lockedSuiteVersion -or
                [string]$verilatorReport.sha256 -ine $lockedSuiteSha -or
                [IO.Path]::GetFullPath([string]$verilatorReport.path) -ine $suiteRoot -or
                [IO.Path]::GetFullPath([string]$verilatorReport.archive) -ine $suiteArchive -or
                $verilatorExe -ine $expectedVerilatorExe) {
                throw 'Blocked: Verilator installation observation is stale or not the exact locked OSS CAD Suite sibling.'
            }
            $bin = Split-Path -Parent $verilatorExe
            $lib = Join-Path (Split-Path -Parent $bin) 'lib'
            foreach ($runtimeDirectory in @($bin, $lib)) {
                if (!(Test-Path -LiteralPath $runtimeDirectory -PathType Container) -or
                    ((Get-Item -LiteralPath $runtimeDirectory -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw "Blocked: Verilator runtime directory is absent or linked: $runtimeDirectory"
                }
                $component = $root
                foreach ($part in [IO.Path]::GetRelativePath($root, $runtimeDirectory).Split([IO.Path]::DirectorySeparatorChar)) {
                    if ($part -eq '.') { continue }
                    $component = Join-Path $component $part
                    if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                        throw 'Blocked: Verilator runtime path contains a reparse point.'
                    }
                }
            }
            $verilatorExeItem = Get-Item -LiteralPath $verilatorExe -Force
            if (($verilatorExeItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                $verilatorExeItem.Length -le 0 -or $verilatorExeItem.Length -gt 256MB) {
                throw 'Blocked: Verilator executable is linked or outside size policy.'
            }
            Assert-NativeX64Pe $verilatorExe $false
            $verilatorHash = (Get-FileHash -LiteralPath $verilatorExe -Algorithm SHA256).Hash.ToUpperInvariant()
            if ([string]$verilatorReport.executableSha256 -ine $verilatorHash) {
                throw 'Blocked: stale Verilator executable hash in installation report.'
            }
            $verilatorFiles = [ordered]@{ 'bin/verilator_bin.exe' = $verilatorHash }
            $flatNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            [void]$flatNames.Add('verilator_bin.exe')
            $totalBytes = [long]$verilatorExeItem.Length
            $visited = 0
            foreach ($runtimeDirectory in @($bin, $lib)) {
                foreach ($path in [IO.Directory]::EnumerateFileSystemEntries($runtimeDirectory)) {
                    if (++$visited -gt 8192) { throw 'Blocked: Verilator runtime directory entry limit exceeded.' }
                    $attributes = [IO.File]::GetAttributes($path)
                    if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Blocked: Verilator runtime contains linked entries.' }
                    if (($attributes -band [IO.FileAttributes]::Directory) -or [IO.Path]::GetExtension($path) -ine '.dll') { continue }
                    $file = Get-Item -LiteralPath $path -Force
                    $name = $file.Name
                    if ($name -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+-]{0,127}\.dll\z' -or !$flatNames.Add($name) -or
                        $file.Length -le 0 -or $file.Length -gt 256MB) {
                        throw "Blocked: unsupported, colliding or oversized Verilator DLL: $path"
                    }
                    if ($verilatorFiles.Count -ge 512) { throw 'Blocked: Verilator runtime file-count bound exceeded.' }
                    $totalBytes += $file.Length
                    if ($totalBytes -gt 512MB) { throw 'Blocked: Verilator runtime exceeds 512 MiB.' }
                    Assert-NativeX64Pe $path $true
                    $prefix = if ($runtimeDirectory -ieq $bin) { 'bin/' } else { 'lib/' }
                    $verilatorFiles[$prefix + $name] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
                }
            }
            if ($verilatorFiles.Count -lt 2) { throw 'Blocked: Verilator runtime has no direct suite DLL pins.' }
            $verilatorKeys = [string[]]@($verilatorFiles.Keys)
            [Array]::Sort($verilatorKeys, [StringComparer]::Ordinal)
            $verilatorCanonical = [string]::Join("`n", @($verilatorKeys | ForEach-Object { $_ + ':' + $verilatorFiles[$_] })) + "`n"
            $verilatorIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($verilatorCanonical)))
            $verilatorRuntime = [ordered]@{ binDirectory = [IO.Path]::GetFullPath($bin); libraryDirectory = [IO.Path]::GetFullPath($lib); expectedVersion = $VerilatorVersion; identitySha256 = $verilatorIdentity; fileSha256 = $verilatorFiles }
            $entries += [ordered]@{ id = 'verilator'; version = [string]$verilatorReport.version; executable = $verilatorExe; sha256 = $verilatorHash }
        }

        if ($GtkWaveVersion -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z') { throw 'Invalid -GtkWaveVersion.' }
        $bin = Split-Path -Parent $exe
        $suite = Split-Path -Parent $bin
        $gtkExe = Join-Path $bin 'gtkwave.exe'
        $lib = Join-Path $suite 'lib'
        if ((Test-Path -LiteralPath $gtkExe -PathType Leaf) -and (Test-Path -LiteralPath $lib -PathType Container)) {
            foreach ($runtimeDirectory in @($bin, $lib)) {
                if ((Get-Item -LiteralPath $runtimeDirectory).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw "Blocked: GTKWave runtime directory must not be a reparse point: $runtimeDirectory"
                }
            }
            $gtkExe = (Resolve-Path -LiteralPath $gtkExe -ErrorAction Stop).Path
            if (!$gtkExe.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Blocked: GTKWave is outside ExTool root.' }
            $exeStream = [IO.File]::Open($gtkExe, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            try {
                $peReader = [System.Reflection.PortableExecutable.PEReader]::new($exeStream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
                try {
                    $headers = $peReader.PEHeaders
                    if ($null -eq $headers.PEHeader -or $headers.PEHeader.Magic -ne [System.Reflection.PortableExecutable.PEMagic]::PE32Plus -or
                        $headers.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64 -or $headers.IsDll -or $null -ne $headers.CorHeader) {
                        throw 'Blocked: GTKWave executable must be a native AMD64 PE32+ apphost.'
                    }
                } finally { $peReader.Dispose() }
            } finally { $exeStream.Dispose() }
            $gtkExeHash = (Get-FileHash -LiteralPath $gtkExe -Algorithm SHA256).Hash.ToUpperInvariant()
            $entries += [ordered]@{ id = 'gtkwave'; version = $GtkWaveVersion; executable = $gtkExe; sha256 = $gtkExeHash }
            $runtimeFiles = [ordered]@{ 'bin/gtkwave.exe' = $gtkExeHash }
            $runtimeKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            [void]$runtimeKeys.Add('bin/gtkwave.exe')
            $runtimeBytes = (Get-Item -LiteralPath $gtkExe).Length
            $runtimeDlls = [Collections.Generic.List[object]]::new()
            $visitedRuntimeEntries = 0
            foreach ($child in [IO.Directory]::EnumerateFileSystemEntries($bin)) {
                if (++$visitedRuntimeEntries -gt 16384) { throw 'Blocked: GTKWave runtime entry limit exceeded.' }
                $attributes = [IO.File]::GetAttributes($child)
                if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Blocked: GTKWave runtime contains a linked entry: $child" }
                if (($attributes -band [IO.FileAttributes]::Directory) -eq 0 -and [IO.Path]::GetExtension($child) -ieq '.dll') {
                    $runtimeDlls.Add([pscustomobject]@{ Key = 'bin/' + [IO.Path]::GetFileName($child); Path = $child })
                }
            }
            $pending = [Collections.Generic.Stack[object]]::new()
            $pending.Push([pscustomobject]@{ Path = $lib; Depth = 0 })
            while ($pending.Count -gt 0) {
                $node = $pending.Pop()
                foreach ($child in [IO.Directory]::EnumerateFileSystemEntries($node.Path)) {
                    if (++$visitedRuntimeEntries -gt 16384) { throw 'Blocked: GTKWave runtime entry limit exceeded.' }
                    $attributes = [IO.File]::GetAttributes($child)
                    if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Blocked: GTKWave runtime contains a linked entry: $child" }
                    if ($attributes -band [IO.FileAttributes]::Directory) {
                        if ($node.Depth -ge 32) { throw 'Blocked: GTKWave runtime directory depth exceeds 32.' }
                        $pending.Push([pscustomobject]@{ Path = $child; Depth = $node.Depth + 1 })
                    } elseif ([IO.Path]::GetExtension($child) -ieq '.dll') {
                        $relative = [IO.Path]::GetRelativePath($lib, $child).Replace('\', '/')
                        if ($relative -notmatch '\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\.dll\z') {
                            throw "Blocked: unsupported GTKWave runtime DLL path: $child"
                        }
                        $runtimeDlls.Add([pscustomobject]@{ Key = 'lib/' + $relative; Path = $child })
                    }
                }
            }
            foreach ($runtimeDll in $runtimeDlls) {
                    $file = Get-Item -LiteralPath $runtimeDll.Path -Force
                    if ($file.Name.Length -gt 128 -or $file.Name -notmatch '\A[A-Za-z0-9._+-]+\.dll\z' -or
                        ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Blocked: unsupported GTKWave runtime DLL: $($file.FullName)" }
                    if ($file.Length -le 0 -or $file.Length -gt 256MB) { throw "Blocked: GTKWave DLL size outside policy: $($file.FullName)" }
                    $dllStream = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
                    try {
                        $peReader = [System.Reflection.PortableExecutable.PEReader]::new($dllStream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
                        try {
                            $headers = $peReader.PEHeaders
                            if ($null -eq $headers.PEHeader -or $headers.PEHeader.Magic -ne [System.Reflection.PortableExecutable.PEMagic]::PE32Plus -or
                                $headers.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64 -or -not $headers.IsDll -or $null -ne $headers.CorHeader) {
                                throw "Blocked: GTKWave runtime must be a native AMD64 PE32+ DLL: $($file.FullName)"
                            }
                        } finally { $peReader.Dispose() }
                    } finally { $dllStream.Dispose() }
                    $runtimeBytes += $file.Length
                    if ($runtimeBytes -gt 1GB -or $runtimeFiles.Count -ge 1025) { throw 'GTKWave runtime exceeds inventory limits.' }
                    if (!$runtimeKeys.Add($runtimeDll.Key)) { throw "Blocked: case-aliased GTKWave runtime file name: $($runtimeDll.Key)" }
                    $runtimeFiles[$runtimeDll.Key] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToUpperInvariant()
            }
            if ($runtimeFiles.Count -lt 2) { throw 'GTKWave runtime DLL inventory is empty.' }
            $keys = [string[]]@($runtimeFiles.Keys)
            [Array]::Sort($keys, [StringComparer]::Ordinal)
            $canonical = [string]::Join("`n", @($keys | ForEach-Object { $_ + ':' + $runtimeFiles[$_] })) + "`n"
            $identityBytes = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical))
            $identity = [Convert]::ToHexString($identityBytes)
            $gtkWaveRuntime = [ordered]@{ libraryDirectory = [IO.Path]::GetFullPath($lib); identitySha256 = $identity; fileSha256 = $runtimeFiles }
        }
    }
}
# Graphviz is optional. Only an installation-report declaration can make it a
# profile candidate; downloaded archives and source trees are never consulted.
$graphvizProperty = $report.entries.PSObject.Properties['graphviz']
$graphvizItem = if ($null -eq $graphvizProperty) { $null } else { $graphvizProperty.Value }
if ($null -ne $graphvizItem -and $graphvizItem.kind -eq 'binary-archive' -and
    -not [string]::IsNullOrWhiteSpace([string]$graphvizItem.executable)) {
    if ([string]$graphvizItem.version -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z') {
        throw 'Blocked: Graphviz version pin must be an exact safe token.'
    }
    $dot = [IO.Path]::GetFullPath([string]$graphvizItem.executable)
    if ([IO.Path]::GetFileName($dot) -ine 'dot.exe') { throw 'Blocked: graphviz profile ID is reserved for dot.exe.' }
    $rootPrefix = $root.TrimEnd('\') + '\'
    if (!$dot.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Blocked: Graphviz dot.exe is outside ExTool root.' }
    if (!(Test-Path -LiteralPath $dot -PathType Leaf)) { throw "Blocked: declared Graphviz executable is absent: $dot" }
    $dotItem = Get-Item -LiteralPath $dot -Force
    if (($dotItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $dotItem.Length -le 0 -or $dotItem.Length -gt 256MB) {
        throw 'Blocked: Graphviz executable is linked or outside size policy.'
    }
    Assert-NativeX64Pe $dot $false
    $bin = Split-Path -Parent $dot
    $install = Split-Path -Parent $bin
    $pluginValue = if ($graphvizItem.PSObject.Properties['pluginDirectory']) { [string]$graphvizItem.pluginDirectory }
        elseif ($graphvizItem.PSObject.Properties['gvbindir']) { [string]$graphvizItem.gvbindir }
        else { Join-Path (Join-Path $install 'lib') 'graphviz' }
    $pluginRoot = [IO.Path]::GetFullPath($pluginValue)
    $pluginRelative = [IO.Path]::GetRelativePath($install, $pluginRoot)
    if ([IO.Path]::IsPathRooted($pluginRelative) -or $pluginRelative -eq '..' -or
        $pluginRelative.StartsWith('..' + [IO.Path]::DirectorySeparatorChar, [StringComparison]::Ordinal)) {
        throw 'Blocked: Graphviz plugin/config directory must be inside the installation root.'
    }
    if (!(Test-Path -LiteralPath $pluginRoot -PathType Container)) { throw "Blocked: Graphviz plugin/config directory is absent: $pluginRoot" }
    foreach ($checkPath in @($bin, $dot, $pluginRoot)) {
        $relative = [IO.Path]::GetRelativePath($root, $checkPath)
        $component = $root
        foreach ($part in $relative.Split([IO.Path]::DirectorySeparatorChar)) {
            if ($part -eq '.') { continue }
            $component = Join-Path $component $part
            if ((Get-Item -LiteralPath $component -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Blocked: Graphviz runtime path contains a reparse point: $component"
            }
        }
    }
    $gvFiles = [ordered]@{ 'bin/dot.exe' = (Get-FileHash -LiteralPath $dot -Algorithm SHA256).Hash.ToUpperInvariant() }
    $gvNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $gvBytes = [long]$dotItem.Length
    $binVisited = 0
    foreach ($path in [IO.Directory]::EnumerateFileSystemEntries($bin)) {
        if (++$binVisited -gt 8192) { throw 'Blocked: Graphviz bin entry limit exceeded.' }
        $attributes = [IO.File]::GetAttributes($path)
        if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Blocked: Graphviz bin contains linked entry: $path" }
        if (($attributes -band [IO.FileAttributes]::Directory) -or [IO.Path]::GetExtension($path) -ine '.dll') { continue }
        $file = Get-Item -LiteralPath $path -Force
        if ($file.Name -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+-]{0,123}\.dll\z' -or !$gvNames.Add($file.Name) -or
            $file.Length -le 0 -or $file.Length -gt 256MB) { throw "Blocked: unsupported Graphviz direct DLL: $path" }
        Assert-NativeX64Pe $path $true
        $gvBytes += $file.Length
        if ($gvBytes -gt 1GB -or $gvFiles.Count -ge 2048) { throw 'Blocked: Graphviz direct runtime exceeds inventory bounds.' }
        $gvFiles['bin/' + $file.Name] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
    }
    $pending = [Collections.Generic.Stack[object]]::new()
    $pending.Push([pscustomobject]@{ Path = $pluginRoot; Relative = ''; Depth = 0 })
    $visited = 0
    $pluginFileCount = 0
    while ($pending.Count -gt 0) {
        $node = $pending.Pop()
        foreach ($path in [IO.Directory]::EnumerateFileSystemEntries($node.Path)) {
            if (++$visited -gt 8192) { throw 'Blocked: Graphviz plugin/config entry limit exceeded.' }
            $name = [IO.Path]::GetFileName($path)
            if ($name -notmatch '\A[A-Za-z0-9][A-Za-z0-9._+ -]{0,127}\z' -or $name.EndsWith(' ') -or $name.EndsWith('.')) {
                throw "Blocked: unsupported Graphviz plugin path: $path"
            }
            $attributes = [IO.File]::GetAttributes($path)
            if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Blocked: Graphviz plugin tree contains linked entry: $path" }
            $relative = if ($node.Relative.Length -eq 0) { $name } else { $node.Relative + '/' + $name }
            if ($attributes -band [IO.FileAttributes]::Directory) {
                if ($node.Depth -ge 32) { throw 'Blocked: Graphviz plugin/config depth exceeds 32.' }
                $pending.Push([pscustomobject]@{ Path = $path; Relative = $relative; Depth = $node.Depth + 1 })
                continue
            }
            $pluginFileCount++
            $file = Get-Item -LiteralPath $path -Force
            if ($file.Length -le 0 -or $file.Length -gt 256MB) { throw "Blocked: Graphviz plugin file size outside policy: $path" }
            $gvBytes += $file.Length
            if ($gvBytes -gt 1GB -or $gvFiles.Count -ge 2048) { throw 'Blocked: Graphviz runtime exceeds inventory bounds.' }
            if ([IO.Path]::GetExtension($path) -ieq '.dll') { Assert-NativeX64Pe $path $true }
            $key = 'plugins/' + $relative
            if ($gvFiles.Contains($key)) { throw "Blocked: duplicate Graphviz runtime path: $key" }
            $gvFiles[$key] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
        }
    }
    if ($pluginFileCount -eq 0 -or @($gvFiles.Keys | Where-Object { $_ -match '\Aplugins/(?:[^/]+/)*config[0-9]*\z' }).Count -eq 0) {
        throw 'Blocked: Graphviz plugin/config directory must contain a configN index and files.'
    }
    $gvKeys = [string[]]@($gvFiles.Keys)
    [Array]::Sort($gvKeys, [StringComparer]::Ordinal)
    $gvCanonical = [string]::Join("`n", @($gvKeys | ForEach-Object { $_ + ':' + $gvFiles[$_] })) + "`n"
    $gvIdentity = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($gvCanonical)))
    $graphvizRuntime = [ordered]@{ pluginDirectory = $pluginRoot; identitySha256 = $gvIdentity; fileSha256 = $gvFiles }
    $entries += [ordered]@{ id = 'graphviz'; version = [string]$graphvizItem.version; executable = $dot; sha256 = $gvFiles['bin/dot.exe'] }
}
if ($entries.Count -eq 0) { throw 'No installed native external tools were found in the report.' }

$target = [IO.Path]::GetFullPath($OutputPath)
$directory = Split-Path -Parent $target
New-Item -ItemType Directory -Force -Path $directory | Out-Null
$json = [ordered]@{
    schema = 'circuitweave.studio.external-tools-profile/v1'
    installationReport = $reportPath
    generatedUtc = [DateTime]::UtcNow.ToString('O')
    tools = $entries
    executionLimits = [ordered]@{
        'circt' = [ordered]@{ maximumDurationMilliseconds = 10000; maximumOutputBytesPerStream = 65536; maximumInputBytes = 1024; maximumArtifactBytes = 1048576 }
        'circt-firtool' = [ordered]@{ maximumDurationMilliseconds = 10000; maximumOutputBytesPerStream = 65536; maximumInputBytes = 1024; maximumArtifactBytes = 1048576 }
        'graphviz' = [ordered]@{ maximumDurationMilliseconds = 30000; maximumOutputBytesPerStream = 1048576; maximumInputBytes = 4194304; maximumArtifactBytes = 4194304 }
        'gtkwave' = [ordered]@{ maximumDurationMilliseconds = 60000; maximumOutputBytesPerStream = 65536; maximumInputBytes = 65536; maximumArtifactBytes = 4194304 }
        'iverilog' = [ordered]@{ maximumDurationMilliseconds = 20000; maximumOutputBytesPerStream = 131072; maximumInputBytes = 1024; maximumArtifactBytes = 1048576 }
        'nextpnr-ice40' = [ordered]@{ maximumDurationMilliseconds = 15000; maximumOutputBytesPerStream = 16384; maximumInputBytes = 1024; maximumArtifactBytes = 1048576 }
        'slang-server' = [ordered]@{ maximumDurationMilliseconds = 120000; maximumOutputBytesPerStream = 8388608; maximumInputBytes = 117440512; maximumArtifactBytes = 67108864 }
        'verible' = [ordered]@{ maximumDurationMilliseconds = 10000; maximumOutputBytesPerStream = 262144; maximumInputBytes = 262144; maximumArtifactBytes = 4194304 }
        'verilator' = [ordered]@{ maximumDurationMilliseconds = 15000; maximumOutputBytesPerStream = 65536; maximumInputBytes = 1024; maximumArtifactBytes = 1048576 }
        'yosys' = [ordered]@{ maximumDurationMilliseconds = 20000; maximumOutputBytesPerStream = 1048576; maximumInputBytes = 1048576; maximumArtifactBytes = 67108864 }
        'vvp' = [ordered]@{ maximumDurationMilliseconds = 10000; maximumOutputBytesPerStream = 65536; maximumInputBytes = 1024; maximumArtifactBytes = 1048576 }
    }
}
if ($null -ne $gtkWaveRuntime) { $json['gtkWaveRuntime'] = $gtkWaveRuntime }
if ($null -ne $yosysRuntime) { $json['yosysRuntime'] = $yosysRuntime }
if ($null -ne $circtRuntime) { $json['circtRuntime'] = $circtRuntime }
if ($null -ne $circtFirtoolRuntime) { $json['circtFirtoolRuntime'] = $circtFirtoolRuntime }
if ($null -ne $graphvizRuntime) { $json['graphvizRuntime'] = $graphvizRuntime }
if ($null -ne $iverilogRuntime) { $json['iverilogRuntime'] = $iverilogRuntime }
if ($null -ne $vvpRuntime) { $json['vvpRuntime'] = $vvpRuntime }
if ($null -ne $verilatorRuntime) { $json['verilatorRuntime'] = $verilatorRuntime }
if ($null -ne $nextpnrIce40TargetData) { $json['nextpnrIce40TargetData'] = $nextpnrIce40TargetData }
if ($null -ne $nextpnrIce40Runtime) { $json['nextpnrIce40Runtime'] = $nextpnrIce40Runtime }
$json = $json | ConvertTo-Json -Depth 5
$temporary = Join-Path $directory ('.' + [IO.Path]::GetFileName($target) + '.' + [Guid]::NewGuid().ToString('N') + '.tmp')
try {
    [IO.File]::WriteAllText($temporary, $json + [Environment]::NewLine, (New-Object Text.UTF8Encoding($false)))
    Move-Item -LiteralPath $temporary -Destination $target -Force
}
finally {
    if (Test-Path -LiteralPath $temporary -PathType Leaf) { Remove-Item -LiteralPath $temporary -Force }
}
Write-Host "Wrote local Studio tool profile: $target"
Write-Host "Included $($entries.Count) native tools. Archive hashes in installation-report.json are not executable hashes."
if (@($entries | Where-Object id -eq 'nextpnr-ice40').Count -eq 1) {
    Write-Host 'Included the locked nextpnr-ice40 executable, PE import DLLs, and exact Qt plugin inventory as passive pins; OS/runtime qualification, target readiness and execution remain separate.'
}
if ($null -ne $nextpnrIce40Runtime) {
    Write-Host "Included nextpnr-ice40 composite runtime identity $($nextpnrIce40Runtime.identitySha256) ($($nextpnrIce40Runtime.fileSha256.Count) static files + $($nextpnrIce40Runtime.pythonFileCount) Python files / $($nextpnrIce40Runtime.pythonTotalBytes) bytes); this is inventory, not a host action."
}
if ($null -ne $nextpnrIce40TargetData) {
    Write-Host "Included two candidate HX8K data-file pins $($nextpnrIce40TargetData.identitySha256); target selection and physical readiness are not established."
}
if ($null -ne $gtkWaveRuntime) { Write-Host "Included GTKWave direct EXE/DLL runtime identity $($gtkWaveRuntime.identitySha256). Version pin: $GtkWaveVersion (override with -GtkWaveVersion)." }
if ($null -ne $yosysRuntime) { Write-Host "Included Yosys and eight fixed runtime DLL pins: $($yosysRuntime.identitySha256)." }
if ($null -ne $circtRuntime) { Write-Host "Included CIRCT direct runtime inventory identity $($circtRuntime.identitySha256)." }
if ($null -ne $circtFirtoolRuntime) { Write-Host "Included separate firtool executable and direct DLL inventory identity $($circtFirtoolRuntime.identitySha256); this is inventory, not execution authorization." }
if ($null -ne $graphvizRuntime) { Write-Host "Included bounded Graphviz dot/DLL/plugin inventory identity $($graphvizRuntime.identitySha256). This is not complete loader closure or launch authorization." }
if ($null -ne $vvpRuntime) { Write-Host "Included vvp runtime file identity $($vvpRuntime.identitySha256). Version string is a candidate from executable bytes, not observed CLI output; this is not launch authorization." }
if ($null -ne $iverilogRuntime) { Write-Host "Included bounded Icarus version-only package identity $($iverilogRuntime.identitySha256). The candidate CLI version is not observed output or launch authorization." }
if ($null -ne $verilatorRuntime) { Write-Host "Included Verilator direct suite-bin/lib DLL inventory $($verilatorRuntime.identitySha256). The fixed version action remains explicit-consent, bounded and unqualified; this inventory is not complete loader closure or source permission." }
