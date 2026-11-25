<# Windows-only fixture smoke for the profile generator. Copies PE files; never executes EDA tools. #>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or [Environment]::Is64BitOperatingSystem -ne $true) {
    throw 'BLOCKED: the profile PE fixture smoke requires 64-bit Windows.'
}

$scriptPath = Join-Path $PSScriptRoot 'New-ExternalToolProfile.ps1'
$nativeExe = Join-Path $env:WINDIR 'System32\where.exe'
$nativeDll = Join-Path $env:WINDIR 'System32\kernel32.dll'
$x86Exe = Join-Path $env:WINDIR 'SysWOW64\where.exe'
$x86Dll = Join-Path $env:WINDIR 'SysWOW64\kernel32.dll'
foreach ($source in @($scriptPath, $nativeExe, $nativeDll, $x86Exe, $x86Dll)) {
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing fixture input: $source" }
}

$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ('cw-profile-script-' + [Guid]::NewGuid().ToString('N'))
$suiteRoot = Join-Path $fixtureRoot 'packages\oss-cad-suite'
$bin = Join-Path $suiteRoot 'bin'
$lib = Join-Path $suiteRoot 'lib'
$nextpnrPluginRoot = Join-Path $lib 'qt6\plugins'
$icebox = Join-Path $suiteRoot 'share\icebox'
$output = Join-Path $fixtureRoot 'external-tools.local.json'
$exe = Join-Path $bin 'yosys.exe'
$nextpnrExe = Join-Path $bin 'nextpnr-ice40.exe'
$verilatorExe = Join-Path $bin 'verilator_bin.exe'
$iverilogExe = Join-Path $bin 'iverilog.exe'
$iverilogIvl = Join-Path $lib 'ivl'
$iverilogInclude = Join-Path $iverilogIvl 'include'
$vvpExe = Join-Path $bin 'vvp.exe'
$gtkExe = Join-Path $bin 'gtkwave.exe'
$circtBin = Join-Path $fixtureRoot 'packages\circt\bin'
$circtExe = Join-Path $circtBin 'circt-opt.exe'
$firtoolExe = Join-Path $circtBin 'firtool.exe'
$veribleBin = Join-Path $fixtureRoot 'packages\verible\bin'
$veribleLint = Join-Path $veribleBin 'verible-verilog-lint.exe'
$veribleFormat = Join-Path $veribleBin 'verible-verilog-format.exe'
$graphvizBin = Join-Path $fixtureRoot 'packages\graphviz\bin'
$graphvizPluginRoot = Join-Path $fixtureRoot 'packages\graphviz\lib\graphviz'
$graphvizExe = Join-Path $graphvizBin 'dot.exe'
$graphvizPluginDll = Join-Path $graphvizPluginRoot 'plugins\gvplugin_core.dll'
$graphvizConfig = Join-Path $graphvizPluginRoot 'config6'
$runtimeNames = @('libgcc_s_seh-1.dll', 'libwinpthread-1.dll', 'libstdc++-6.dll', 'libffi-8.dll',
    'libreadline8.dll', 'libtermcap-0.dll', 'tcl86.dll', 'zlib1.dll')

function Assert([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL: $message" }
    Write-Host "PASS: $message"
}

function Assert-Blocked([string]$name, [scriptblock]$action) {
    $blocked = $false
    try { & $action | Out-Null }
    catch { $blocked = $true }
    if (-not $blocked) { throw "FAIL: generator accepted $name" }
    $current = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
    if ($current -cne $script:baselineHash) { throw "FAIL: generator replaced the prior profile after refusing $name" }
    Write-Host "PASS: refuses $name and preserves the prior profile"
}

try {
    $studioRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
    $lockedCirct = (Get-Content -LiteralPath (Join-Path $studioRoot 'CircuitWeave_External_Tools_Install\toolchain-lock.json') -Raw | ConvertFrom-Json).archives.circt
    $lockedOss = (Get-Content -LiteralPath (Join-Path $studioRoot 'CircuitWeave_External_Tools_Install\toolchain-lock.json') -Raw | ConvertFrom-Json).archives.'oss-cad-suite'
    New-Item -ItemType Directory -Path $bin, $lib, $icebox, $iverilogInclude, $circtBin, $veribleBin, $graphvizBin,
        (Split-Path -Parent $graphvizPluginDll) -Force | Out-Null
    Copy-Item -LiteralPath $nativeExe -Destination $exe
    Copy-Item -LiteralPath $nativeExe -Destination $nextpnrExe
    foreach ($name in $lockedOss.runtimeDependencies.'nextpnr-ice40-windows-x64') {
        Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $lib $name)
    }
    foreach ($pluginName in $lockedOss.runtimeDependencies.'nextpnr-ice40-qt-plugin-windows-x64') {
        $pluginPath = Join-Path $nextpnrPluginRoot ($pluginName.Replace('/', '\'))
        New-Item -ItemType Directory -Path (Split-Path -Parent $pluginPath) -Force | Out-Null
        Copy-Item -LiteralPath $nativeDll -Destination $pluginPath
    }
    New-Item -ItemType Directory -Path (Join-Path $lib 'python3.11\encodings') -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $lib 'python3.11\encodings\fixture.pyc'), 'inert embedded Python fixture', [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $icebox 'chipdb-8k.txt'), 'bounded chip database fixture', [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $icebox 'timings_hx8k.txt'), 'bounded timing fixture', [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $nativeExe -Destination $verilatorExe
    Copy-Item -LiteralPath $nativeExe -Destination $iverilogExe
    foreach ($name in @('ivl.exe', 'ivlpp.exe', 'vhdlpp.exe')) {
        Copy-Item -LiteralPath $nativeExe -Destination (Join-Path $iverilogIvl $name)
    }
    foreach ($name in @('blif.conf', 'flow.tgt', 'constants.vams')) {
        $destination = if ($name -eq 'constants.vams') { Join-Path $iverilogInclude $name } else { Join-Path $iverilogIvl $name }
        if ($name -eq 'flow.tgt') { Copy-Item -LiteralPath $nativeDll -Destination $destination }
        else { [IO.File]::WriteAllText($destination, 'inert Icarus package fixture', [Text.UTF8Encoding]::new($false)) }
    }
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $iverilogIvl 'system.vpi')
    foreach ($name in @('libgcc_s_seh-1.dll', 'libstdc++-6.dll', 'libwinpthread-1.dll')) {
        Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $lib $name)
    }
    Copy-Item -LiteralPath $nativeExe -Destination $vvpExe
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $bin 'libvvp-1.dll')
    foreach ($name in @('libgcc_s_seh-1.dll', 'libreadline8.dll', 'libstdc++-6.dll', 'libwinpthread-1.dll', 'libtermcap-0.dll')) {
        Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $lib $name)
    }
    Copy-Item -LiteralPath $nativeExe -Destination $gtkExe
    Copy-Item -LiteralPath $nativeExe -Destination $circtExe
    Copy-Item -LiteralPath $nativeExe -Destination $firtoolExe
    Copy-Item -LiteralPath $nativeExe -Destination $veribleLint
    Copy-Item -LiteralPath $nativeExe -Destination $veribleFormat
    Copy-Item -LiteralPath $nativeExe -Destination $graphvizExe
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $graphvizBin 'gvc.dll')
    Copy-Item -LiteralPath $nativeDll -Destination $graphvizPluginDll
    [IO.File]::WriteAllText($graphvizConfig, "fixture plugin index`ngvplugin_core.dll`n", [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $circtBin 'runtime.dll')
    foreach ($name in $runtimeNames) { Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $lib $name) }
    $nestedGtkLib = Join-Path $lib 'plugins\nested'
    New-Item -ItemType Directory -Path $nestedGtkLib -Force | Out-Null
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $nestedGtkLib 'runtime-nested.dll')
    $report = [ordered]@{
        schema = 'circuitweave.install-report/v1'
        entries = [ordered]@{
            'verible' = [ordered]@{ kind = 'binary-archive'; version = 'fixture-verible'; executable = $veribleLint }
            'oss-cad-suite' = [ordered]@{
                kind = 'binary-archive'
                version = $lockedOss.version
                packageId = 'oss-cad-suite'
                status = 'extracted'
                sha256 = $lockedOss.assets.'windows-x64'.sha256
                archive = (Join-Path $fixtureRoot 'cache\oss-cad-suite.tgz')
                path = $suiteRoot
                executable = $exe
                executableSha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToUpperInvariant()
            }
            'verilator' = [ordered]@{
                kind = 'binary-archive'; version = $lockedOss.version
                packageId = 'oss-cad-suite'; status = 'extracted'
                sha256 = $lockedOss.assets.'windows-x64'.sha256
                archive = (Join-Path $fixtureRoot 'cache\oss-cad-suite.tgz')
                path = $suiteRoot; executable = $verilatorExe
                executableSha256 = (Get-FileHash -LiteralPath $verilatorExe -Algorithm SHA256).Hash.ToUpperInvariant()
            }
            'circt' = [ordered]@{
                kind = 'binary-archive'; version = $lockedCirct.version; executable = $circtExe
                path = (Join-Path $fixtureRoot 'packages\circt')
                archive = (Join-Path $fixtureRoot 'cache\circt-firtool-1.163.0-windows-x64.zip')
                sha256 = $lockedCirct.assets.'windows-x64'.sha256
            }
            'graphviz' = [ordered]@{ kind = 'binary-archive'; version = 'fixture-1'; executable = $graphvizExe; pluginDirectory = $graphvizPluginRoot }
        }
    }
    $circtArchive = $report.entries.circt.archive
    New-Item -ItemType Directory -Path (Split-Path -Parent $circtArchive) -Force | Out-Null
    [IO.File]::WriteAllText($circtArchive, 'archive hash is declaration metadata in this inert fixture', [Text.UTF8Encoding]::new($false))
    $report.entries['circt-firtool'] = [ordered]@{
        kind = 'binary-archive'; status = 'extracted'; version = $lockedCirct.version
        packageId = 'circt'; sha256 = $lockedCirct.assets.'windows-x64'.sha256
        archive = $circtArchive; path = $report.entries.circt.path
        executable = $firtoolExe
        executableSha256 = (Get-FileHash -LiteralPath $firtoolExe -Algorithm SHA256).Hash.ToUpperInvariant()
    }
    $report.entries['iverilog'] = [ordered]@{
        kind = 'binary-archive'; status = 'extracted'; version = $lockedOss.version
        packageId = 'oss-cad-suite'; sha256 = $lockedOss.assets.'windows-x64'.sha256
        archive = $report.entries.'oss-cad-suite'.archive; path = $suiteRoot
        executable = $iverilogExe
        executableSha256 = (Get-FileHash -LiteralPath $iverilogExe -Algorithm SHA256).Hash.ToUpperInvariant()
    }
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))

    & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output | Out-Null
    $profile = Get-Content -LiteralPath $output -Raw | ConvertFrom-Json
    Assert ($profile.tools.Count -eq 11) 'generates executable pins including a distinct passive nextpnr-ice40 pin and existing tool/runtime entries'
    $nextpnrPin = @($profile.tools | Where-Object id -eq 'nextpnr-ice40')
    Assert ($nextpnrPin.Count -eq 1 -and $nextpnrPin[0].version -eq ('bundle-' + $lockedOss.version) -and
        $nextpnrPin[0].executable -eq $nextpnrExe -and
        $nextpnrPin[0].sha256 -eq (Get-FileHash -LiteralPath $nextpnrExe -Algorithm SHA256).Hash.ToUpperInvariant()) `
        'pins the exact locked nextpnr-ice40 AMD64 executable'
    Assert ($profile.executionLimits.'nextpnr-ice40'.maximumDurationMilliseconds -eq 15000 -and
        $profile.executionLimits.'nextpnr-ice40'.maximumOutputBytesPerStream -eq 16384 -and
        $profile.executionLimits.'nextpnr-ice40'.maximumInputBytes -eq 1024 -and
        $profile.executionLimits.'nextpnr-ice40'.maximumArtifactBytes -eq 1048576) `
        'writes explicit bounded limits for the fixed nextpnr identity action'
    $nextpnrRuntime = $profile.nextpnrIce40Runtime
    Assert ($nextpnrRuntime.suiteRoot -eq $suiteRoot -and
        @($nextpnrRuntime.fileSha256.PSObject.Properties).Count -eq 50 -and
        $nextpnrRuntime.fileSha256.'bin/nextpnr-ice40.exe' -eq $nextpnrPin[0].sha256 -and
        $nextpnrRuntime.fileSha256.'lib/Qt6Core.dll' -eq (Get-FileHash -LiteralPath (Join-Path $lib 'Qt6Core.dll') -Algorithm SHA256).Hash.ToUpperInvariant() -and
        $nextpnrRuntime.fileSha256.'lib/qt6/plugins/platforms/qwindows.dll' -eq (Get-FileHash -LiteralPath (Join-Path $lib 'qt6\plugins\platforms\qwindows.dll') -Algorithm SHA256).Hash.ToUpperInvariant()) `
        'pins the locked nextpnr executable, PE import DLL closure, and exact Qt plugin tree'
    $nextKeys = [string[]]@($nextpnrRuntime.fileSha256.PSObject.Properties.Name)
    [Array]::Sort($nextKeys, [StringComparer]::Ordinal)
    $nextCanonical = [string]::Join("`n", @($nextKeys | ForEach-Object { $_ + ':' + $nextpnrRuntime.fileSha256.$_ })) + "`n"
    $nextExpected = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($nextCanonical)))
    $nextExpected = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(
        $nextExpected + "`npython3.11/tree:" + $nextpnrRuntime.pythonFileCount.ToString([Globalization.CultureInfo]::InvariantCulture) + ':' +
        $nextpnrRuntime.pythonTotalBytes.ToString([Globalization.CultureInfo]::InvariantCulture) + ':' + $nextpnrRuntime.pythonTreeIdentitySha256 + "`n")))
    Assert ($nextpnrRuntime.identitySha256 -ceq $nextExpected) 'nextpnr runtime identity binds static files and embedded Python tree'
    Assert ($nextpnrRuntime.pythonLibraryDirectory -eq (Join-Path $lib 'python3.11') -and
        $nextpnrRuntime.pythonFileCount -eq 1 -and $nextpnrRuntime.pythonTotalBytes -gt 0 -and
        $nextpnrRuntime.pythonTreeIdentitySha256 -match '^[0-9A-F]{64}$') `
        'pins embedded Python tree by bounded aggregate identity, file count and bytes'
    Assert ($profile.nextpnrIce40TargetData.iceboxDirectory -eq $icebox -and
        @($profile.nextpnrIce40TargetData.fileSha256.PSObject.Properties).Count -eq 2 -and
        $profile.nextpnrIce40TargetData.fileSha256.'chipdb-8k.txt' -eq (Get-FileHash -LiteralPath (Join-Path $icebox 'chipdb-8k.txt') -Algorithm SHA256).Hash.ToUpperInvariant() -and
        $profile.nextpnrIce40TargetData.fileSha256.'timings_hx8k.txt' -eq (Get-FileHash -LiteralPath (Join-Path $icebox 'timings_hx8k.txt') -Algorithm SHA256).Hash.ToUpperInvariant()) `
        'pins exactly the two candidate HX8K data files separately from static runtime identity'
    $formatPin = @($profile.tools | Where-Object id -eq 'verible-format')
    Assert ($formatPin.Count -eq 1 -and $formatPin[0].version -eq 'fixture-verible' -and
        $formatPin[0].executable -eq $veribleFormat -and $formatPin[0].sha256 -eq (Get-FileHash -LiteralPath $veribleFormat -Algorithm SHA256).Hash.ToUpperInvariant()) `
        'pins the sibling Verible formatter with its own executable identity'
    Assert ($profile.gtkWaveRuntime.fileSha256.'bin/gtkwave.exe'.Length -eq 64) 'pins GTKWave apphost bytes'
    Assert (@($profile.gtkWaveRuntime.fileSha256.PSObject.Properties).Count -ge 2) 'pins the direct GTKWave DLL inventory'
    Assert ($profile.gtkWaveRuntime.fileSha256.'lib/plugins/nested/runtime-nested.dll'.Length -eq 64) 'pins nested GTKWave lib DLLs like the runtime checker'
    Assert (@($profile.yosysRuntime.fileSha256.PSObject.Properties).Count -eq 9) 'pins Yosys executable and eight fixed DLLs'
    Assert (@($profile.tools | Where-Object id -eq 'verilator').Count -eq 1 -and
        (@($profile.tools | Where-Object id -eq 'verilator')[0]).executable -eq $verilatorExe -and
        (@($profile.tools | Where-Object id -eq 'verilator')[0]).sha256 -eq (Get-FileHash -LiteralPath $verilatorExe -Algorithm SHA256).Hash.ToUpperInvariant() -and
        $profile.verilatorRuntime.expectedVersion -eq '5.055 devel (9040f8666)' -and
        @($profile.verilatorRuntime.fileSha256.PSObject.Properties).Count -ge 10 -and
        @($profile.verilatorRuntime.fileSha256.PSObject.Properties).Count -le 64 -and
        $profile.verilatorRuntime.fileSha256.'bin/verilator_bin.exe'.Length -eq 64 -and
        $profile.verilatorRuntime.fileSha256.'bin/libvvp-1.dll'.Length -eq 64 -and
        $profile.verilatorRuntime.fileSha256.'lib/libstdc++-6.dll'.Length -eq 64 -and
        $profile.executionLimits.verilator.maximumDurationMilliseconds -eq 15000 -and
        $profile.executionLimits.verilator.maximumInputBytes -eq 1024) `
        'pins Verilator as a distinct package sibling with direct suite DLL inventory and bounded version-only limits'
    Assert (@($profile.vvpRuntime.fileSha256.PSObject.Properties).Count -eq 7 -and
        $profile.vvpRuntime.fileSha256.'bin/vvp.exe'.Length -eq 64 -and
        $profile.vvpRuntime.fileSha256.'bin/libvvp-1.dll'.Length -eq 64 -and
        $profile.vvpRuntime.fileSha256.'lib/libgcc_s_seh-1.dll'.Length -eq 64 -and
        $profile.vvpRuntime.expectedVersion -eq '14.0 (devel) (s20260301-948-gbd5af2914-dirty)' -and
        (@($profile.tools | Where-Object id -eq 'vvp').Count -eq 1) -and
        ((@($profile.tools | Where-Object id -eq 'vvp')[0]).version -eq $lockedOss.version) -and
        $profile.vvpRuntime.identitySha256 -cne $profile.yosysRuntime.identitySha256) `
        'pins a separate vvp executable/package version and recursive DLL identity; candidate CLI version stays unobserved'
    Assert (@($profile.tools | Where-Object id -eq 'iverilog').Count -eq 1 -and
        (@($profile.tools | Where-Object id -eq 'iverilog')[0]).version -eq $lockedOss.version -and
        (@($profile.tools | Where-Object id -eq 'iverilog')[0]).executable -eq $iverilogExe -and
        $profile.iverilogRuntime.suiteRoot -eq $suiteRoot -and
        $profile.iverilogRuntime.expectedVersion -eq 'Icarus Verilog version 14.0 (devel) (s20260301-948-gbd5af2914-dirty)' -and
        @($profile.iverilogRuntime.fileSha256.PSObject.Properties).Count -eq 11 -and
        $profile.iverilogRuntime.fileSha256.'bin/iverilog.exe'.Length -eq 64 -and
        $profile.iverilogRuntime.fileSha256.'lib/ivl/ivl.exe'.Length -eq 64 -and
        $profile.iverilogRuntime.fileSha256.'lib/ivl/include/constants.vams'.Length -eq 64 -and
        $profile.iverilogRuntime.fileSha256.'lib/libstdc++-6.dll'.Length -eq 64 -and
        $profile.executionLimits.iverilog.maximumDurationMilliseconds -eq 20000 -and
        $profile.executionLimits.iverilog.maximumOutputBytesPerStream -eq 131072 -and
        $profile.executionLimits.iverilog.maximumInputBytes -eq 1024 -and
        $profile.executionLimits.iverilog.maximumArtifactBytes -eq 1048576) `
        'pins Icarus version-only executable, complete bounded support tree, fixed GNU DLLs and execution limits'
    $ivlKeys = [string[]]@($profile.iverilogRuntime.fileSha256.PSObject.Properties.Name)
    [Array]::Sort($ivlKeys, [StringComparer]::Ordinal)
    $ivlCanonical = [string]::Join("`n", @($ivlKeys | ForEach-Object { $_ + ':' + $profile.iverilogRuntime.fileSha256.$_ })) + "`n"
    $ivlExpected = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($ivlCanonical)))
    Assert ($profile.iverilogRuntime.identitySha256 -ceq $ivlExpected) 'Icarus runtime identity matches the C# ordinal key:uppercase SHA-256 canonical format'
    Assert ($profile.executionLimits.vvp.maximumDurationMilliseconds -eq 10000 -and
        $profile.executionLimits.vvp.maximumOutputBytesPerStream -eq 65536 -and
        $profile.executionLimits.vvp.maximumInputBytes -eq 1024) 'persists bounded vvp version-inspection limits'
    Assert (@($profile.circtRuntime.fileSha256.PSObject.Properties).Count -eq 2) 'pins CIRCT executable and direct DLL'
    $firtoolPin = @($profile.tools | Where-Object id -eq 'circt-firtool')
    Assert ($firtoolPin.Count -eq 1 -and $firtoolPin[0].version -eq $lockedCirct.version -and
        $firtoolPin[0].executable -eq $firtoolExe -and
        $firtoolPin[0].sha256 -eq (Get-FileHash -LiteralPath $firtoolExe -Algorithm SHA256).Hash.ToUpperInvariant()) `
        'pins firtool as a distinct observed executable identity'
    Assert (@($profile.circtFirtoolRuntime.fileSha256.PSObject.Properties).Count -eq 2 -and
        $profile.circtFirtoolRuntime.fileSha256.'firtool.exe'.Length -eq 64 -and
        $profile.circtFirtoolRuntime.fileSha256.'runtime.dll'.Length -eq 64 -and
        $profile.circtFirtoolRuntime.identitySha256 -cne $profile.circtRuntime.identitySha256) `
        'independently pins firtool executable plus direct DLL runtime identity'
    Assert ($profile.graphvizRuntime.pluginDirectory -eq $graphvizPluginRoot -and
        @($profile.graphvizRuntime.fileSha256.PSObject.Properties).Count -eq 4 -and
        $profile.graphvizRuntime.fileSha256.'bin/dot.exe'.Length -eq 64 -and
        $profile.graphvizRuntime.fileSha256.'plugins/config6'.Length -eq 64 -and
        $profile.graphvizRuntime.fileSha256.'plugins/plugins/gvplugin_core.dll'.Length -eq 64) `
        'pins Graphviz dot, direct bin DLL, plugin index and plugin DLL'
    $gvKeys = [string[]]@($profile.graphvizRuntime.fileSha256.PSObject.Properties.Name)
    [Array]::Sort($gvKeys, [StringComparer]::Ordinal)
    $gvCanonical = [string]::Join("`n", @($gvKeys | ForEach-Object { $_ + ':' + $profile.graphvizRuntime.fileSha256.$_ })) + "`n"
    $gvExpected = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($gvCanonical)))
    Assert ($profile.graphvizRuntime.identitySha256 -ceq $gvExpected -and
        $profile.executionLimits.graphviz.maximumDurationMilliseconds -eq 30000 -and
        $profile.executionLimits.graphviz.maximumInputBytes -eq 4194304) 'persists deterministic Graphviz runtime identity and bounded execution limits'
    Assert ($profile.executionLimits.circt.maximumDurationMilliseconds -eq 10000 -and
        $profile.executionLimits.circt.maximumOutputBytesPerStream -eq 65536 -and
        $profile.executionLimits.circt.maximumInputBytes -eq 1024 -and
        $profile.executionLimits.circt.maximumArtifactBytes -eq 1048576) 'persists bounded CIRCT execution limits'
    Assert ($profile.executionLimits.'circt-firtool'.maximumDurationMilliseconds -eq 10000 -and
        $profile.executionLimits.'circt-firtool'.maximumOutputBytesPerStream -eq 65536 -and
        $profile.executionLimits.'circt-firtool'.maximumInputBytes -eq 1024 -and
        $profile.executionLimits.'circt-firtool'.maximumArtifactBytes -eq 1048576) 'persists bounded firtool version-probe limits'
    $runtimeKeys = [string[]]@($profile.circtRuntime.fileSha256.PSObject.Properties.Name)
    [Array]::Sort($runtimeKeys, [StringComparer]::Ordinal)
    $canonical = [string]::Join("`n", @($runtimeKeys | ForEach-Object { $_ + ':' + $profile.circtRuntime.fileSha256.$_ })) + "`n"
    $expected = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))
    Assert ($profile.circtRuntime.identitySha256 -ceq $expected) 'CIRCT identity uses ordinal canonical file pins'
    $script:baselineHash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
    $ossArchiveSha = $report.entries.'oss-cad-suite'.sha256
    $report.entries.'oss-cad-suite'.sha256 = '0' * 64
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'unlocked OSS CAD Suite archive declaration for nextpnr-ice40' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    $report.entries.'oss-cad-suite'.sha256 = $ossArchiveSha
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $verilatorObservation = $report.entries.verilator | ConvertTo-Json -Depth 5 -Compress
    $report.entries.verilator.executableSha256 = ('0' * 64)
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'stale Verilator executable observation' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    $report.entries.verilator = $verilatorObservation | ConvertFrom-Json
    $report.entries.verilator.executable = $exe
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'Verilator report aliased to Yosys executable' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    $report.entries.verilator = $verilatorObservation | ConvertFrom-Json
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $savedVvpObservation = $report.entries.iverilog | ConvertTo-Json -Depth 5 -Compress
    $report.entries.Remove('iverilog')
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $missingVvpOutput = Join-Path $fixtureRoot 'missing-vvp-profile.json'
    & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $missingVvpOutput | Out-Null
    $missingVvpProfile = Get-Content -LiteralPath $missingVvpOutput -Raw | ConvertFrom-Json
    Assert (@($missingVvpProfile.tools | Where-Object id -eq 'vvp').Count -eq 0 -and
        @($missingVvpProfile.tools | Where-Object id -eq 'iverilog').Count -eq 0 -and
        $null -eq $missingVvpProfile.PSObject.Properties['vvpRuntime'] -and
        $null -eq $missingVvpProfile.PSObject.Properties['iverilogRuntime']) 'missing Icarus declaration does not infer runtime pins from sibling files'
    $report.entries['iverilog'] = $savedVvpObservation | ConvertFrom-Json
    $report.entries.iverilog.executableSha256 = ('0' * 64)
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'stale iverilog executable observation' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    $report.entries.iverilog = $savedVvpObservation | ConvertFrom-Json
    $report.entries.iverilog.executable = $exe
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'iverilog report aliased to Yosys executable' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    $report.entries.iverilog = $savedVvpObservation | ConvertFrom-Json
    $report.entries.iverilog.executable = Join-Path $env:TEMP 'outside-iverilog.exe'
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'iverilog report path outside package' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    $report.entries.iverilog = $savedVvpObservation | ConvertFrom-Json
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $ivlpp = Join-Path $iverilogIvl 'ivlpp.exe'
    Remove-Item -LiteralPath $ivlpp -Force
    Assert-Blocked 'missing required Icarus helper executable' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeExe -Destination $ivlpp
    $unsupportedIvl = Join-Path $iverilogIvl 'user-hook.ps1'
    [IO.File]::WriteAllText($unsupportedIvl, 'must not be admitted', [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'unsupported Icarus support-tree file type' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Remove-Item -LiteralPath $unsupportedIvl -Force
    $unexpectedIvlDirectory = Join-Path $iverilogIvl 'hooks'
    New-Item -ItemType Directory -Path $unexpectedIvlDirectory | Out-Null
    [IO.File]::WriteAllText((Join-Path $unexpectedIvlDirectory 'hook.conf'), 'not an allowed support subtree', [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'unexpected Icarus support subtree' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Remove-Item -LiteralPath $unexpectedIvlDirectory -Recurse -Force
    Remove-Item -LiteralPath (Join-Path $lib 'libstdc++-6.dll') -Force
    Assert-Blocked 'missing Icarus GNU runtime DLL' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $lib 'libstdc++-6.dll')
    Remove-Item -LiteralPath (Join-Path $lib 'libstdc++-6.dll') -Force
    Assert-Blocked 'missing vvp runtime DLL' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $lib 'libstdc++-6.dll')
    Copy-Item -LiteralPath $x86Dll -Destination (Join-Path $bin 'libvvp-1.dll') -Force
    Assert-Blocked 'wrong-architecture vvp runtime DLL' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $bin 'libvvp-1.dll') -Force
    $secondOutput = Join-Path $fixtureRoot 'second-profile.json'
    & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $secondOutput | Out-Null
    $second = Get-Content -LiteralPath $secondOutput -Raw | ConvertFrom-Json
    Assert ($second.circtRuntime.identitySha256 -ceq $expected) 'CIRCT identity is reproducible across profile generations'
    $report.entries.Remove('circt-firtool')
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $legacyReportOutput = Join-Path $fixtureRoot 'legacy-report-profile.json'
    & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $legacyReportOutput | Out-Null
    $legacyReportProfile = Get-Content -LiteralPath $legacyReportOutput -Raw | ConvertFrom-Json
    $legacyFirtoolRows = @($legacyReportProfile.tools | Where-Object id -eq 'circt-firtool')
    Assert ($legacyFirtoolRows.Count -eq 1) `
        'derives separate firtool identity from the exact locked CIRCT package for an older report'
    $report.entries['circt-firtool'] = [ordered]@{
        kind = 'binary-archive'; status = 'extracted'; version = $lockedCirct.version
        packageId = 'circt'; sha256 = $lockedCirct.assets.'windows-x64'.sha256
        archive = $circtArchive; path = (Join-Path $fixtureRoot 'packages\circt')
        executable = $firtoolExe
        executableSha256 = (Get-FileHash -LiteralPath $firtoolExe -Algorithm SHA256).Hash.ToUpperInvariant()
    }
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $report.entries.graphviz.version = 'fixture version with spaces'
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'malformed Graphviz version pin' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    $report.entries.graphviz.version = 'fixture-1'
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $report.entries.'circt-firtool'.executableSha256 = ('0' * 64)
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'stale firtool installation observation' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    $report.entries.'circt-firtool'.executableSha256 = (Get-FileHash -LiteralPath $firtoolExe -Algorithm SHA256).Hash.ToUpperInvariant()
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $circtVersion = $report.entries.circt.version
    $report.entries.circt.version = 'wrong-release'
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'unlocked CIRCT release for firtool' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    $report.entries.circt.version = $circtVersion
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $x86Exe -Destination $firtoolExe -Force
    $report.entries.'circt-firtool'.executableSha256 = (Get-FileHash -LiteralPath $firtoolExe -Algorithm SHA256).Hash.ToUpperInvariant()
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'wrong-architecture firtool executable' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeExe -Destination $firtoolExe -Force
    $report.entries.'circt-firtool'.executableSha256 = (Get-FileHash -LiteralPath $firtoolExe -Algorithm SHA256).Hash.ToUpperInvariant()
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    $declaredFirtool = $report.entries.'circt-firtool'
    $report.entries.Remove('circt-firtool')
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Remove-Item -LiteralPath $firtoolExe -Force
    $missingFirtoolOutput = Join-Path $fixtureRoot 'missing-firtool-profile.json'
    & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $missingFirtoolOutput | Out-Null
    $missingFirtoolProfile = Get-Content -LiteralPath $missingFirtoolOutput -Raw | ConvertFrom-Json
    $missingFirtoolRows = @($missingFirtoolProfile.tools | Where-Object id -eq 'circt-firtool')
    $remainingCirctRows = @($missingFirtoolProfile.tools | Where-Object id -eq 'circt')
    Assert ($missingFirtoolRows.Count -eq 0 -and $remainingCirctRows.Count -eq 1) `
        'missing firtool sibling omits only the distinct optional capability'
    Copy-Item -LiteralPath $nativeExe -Destination $firtoolExe
    $report.entries['circt-firtool'] = $declaredFirtool
    [IO.File]::WriteAllText((Join-Path $fixtureRoot 'installation-report.json'),
        ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $x86Exe -Destination $veribleFormat -Force
    Assert-Blocked 'wrong-architecture Verible formatter' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeExe -Destination $veribleFormat -Force
    Copy-Item -LiteralPath $x86Exe -Destination $graphvizExe -Force
    Assert-Blocked 'wrong-architecture Graphviz executable' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeExe -Destination $graphvizExe -Force
    Remove-Item -LiteralPath $graphvizConfig -Force
    Assert-Blocked 'Graphviz plugin tree without config index' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    [IO.File]::WriteAllText($graphvizConfig, "fixture plugin index`ngvplugin_core.dll`n", [Text.UTF8Encoding]::new($false))
    Remove-Item -LiteralPath (Join-Path $circtBin 'runtime.dll')
    & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $secondOutput | Out-Null
    $static = Get-Content -LiteralPath $secondOutput -Raw | ConvertFrom-Json
    Assert (@($static.circtRuntime.fileSha256.PSObject.Properties).Count -eq 1) 'executable-only CIRCT runtime is supported'
    Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $circtBin 'runtime.dll')
    $script:baselineHash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash

    [IO.File]::WriteAllText($circtExe, 'not a PE image')
    Assert-Blocked 'malformed CIRCT executable' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeExe -Destination $circtExe -Force
    $circtDll = Join-Path $circtBin 'runtime.dll'
    Copy-Item -LiteralPath $x86Dll -Destination $circtDll -Force
    Assert-Blocked 'wrong-architecture CIRCT DLL' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeExe -Destination $circtDll -Force
    Assert-Blocked 'executable masquerading as CIRCT DLL' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeDll -Destination $circtDll -Force
    Copy-Item -LiteralPath $x86Exe -Destination $circtExe -Force
    Assert-Blocked 'wrong-architecture CIRCT executable' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    Copy-Item -LiteralPath $nativeExe -Destination $circtExe -Force
    foreach ($i in 1..32) { Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $circtBin ("extra{0:D2}.dll" -f $i)) }
    Assert-Blocked 'more than 32 CIRCT DLLs' { & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output }
    foreach ($i in 1..32) { Remove-Item -LiteralPath (Join-Path $circtBin ("extra{0:D2}.dll" -f $i)) }

    [IO.File]::WriteAllText($gtkExe, 'not a PE image', [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'malformed GTKWave executable' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeExe -Destination $gtkExe -Force

    $badDll = Join-Path $lib 'malformed.dll'
    [IO.File]::WriteAllText($badDll, 'not a PE image', [Text.UTF8Encoding]::new($false))
    Assert-Blocked 'malformed GTKWave DLL' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Remove-Item -LiteralPath $badDll -Force

    Copy-Item -LiteralPath $x86Exe -Destination $gtkExe -Force
    Assert-Blocked 'wrong-architecture GTKWave executable' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeExe -Destination $gtkExe -Force

    $script:baselineHash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
    Remove-Item -LiteralPath $nextpnrExe -Force
    Assert-Blocked 'missing locked nextpnr-ice40 executable' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeExe -Destination $nextpnrExe
    $timingsPath = Join-Path $icebox 'timings_hx8k.txt'
    Remove-Item -LiteralPath $timingsPath -Force
    Assert-Blocked 'missing HX8K timing data file' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    [IO.File]::WriteAllText($timingsPath, 'bounded timing fixture', [Text.UTF8Encoding]::new($false))
    $nextpnrDll = Join-Path $lib 'Qt6Core.dll'
    Remove-Item -LiteralPath $nextpnrDll -Force
    Assert-Blocked 'missing locked nextpnr runtime DLL' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeDll -Destination $nextpnrDll
    Copy-Item -LiteralPath $x86Dll -Destination $nextpnrDll -Force
    Assert-Blocked 'wrong-architecture nextpnr runtime DLL' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeDll -Destination $nextpnrDll -Force
    $nextpnrPlugin = Join-Path $lib 'qt6\plugins\platforms\qwindows.dll'
    Remove-Item -LiteralPath $nextpnrPlugin -Force
    Assert-Blocked 'missing locked nextpnr Qt platform plugin' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeDll -Destination $nextpnrPlugin
    Copy-Item -LiteralPath $x86Dll -Destination $nextpnrPlugin -Force
    Assert-Blocked 'wrong-architecture nextpnr Qt platform plugin' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeDll -Destination $nextpnrPlugin -Force
    $unexpectedPlugin = Join-Path $lib 'qt6\plugins\platforms\unlocked-plugin.dll'
    Copy-Item -LiteralPath $nativeDll -Destination $unexpectedPlugin
    Assert-Blocked 'unexpected nextpnr Qt plugin file' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Remove-Item -LiteralPath $unexpectedPlugin -Force
    Copy-Item -LiteralPath $x86Exe -Destination $nextpnrExe -Force
    Assert-Blocked 'x86 nextpnr-ice40 executable' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeExe -Destination $nextpnrExe -Force

    $wrongArchitectureDll = Join-Path $lib 'wrong-architecture.dll'
    Copy-Item -LiteralPath $x86Dll -Destination $wrongArchitectureDll
    Assert-Blocked 'wrong-architecture GTKWave DLL' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Remove-Item -LiteralPath $wrongArchitectureDll -Force

    $exeMasqueradingAsDll = Join-Path $bin 'not-a-dll.dll'
    Copy-Item -LiteralPath $nativeExe -Destination $exeMasqueradingAsDll
    Assert-Blocked 'PE executable named as a GTKWave DLL' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Remove-Item -LiteralPath $exeMasqueradingAsDll -Force

    $missing = Join-Path $lib $runtimeNames[0]
    Remove-Item -LiteralPath $missing -Force
    Assert-Blocked 'missing pinned Yosys runtime DLL' {
        & $scriptPath -ExToolRoot $fixtureRoot -OutputPath $output
    }
    Copy-Item -LiteralPath $nativeDll -Destination $missing

    Write-Host 'PASS: profile generator fixture positives and negatives complete; no EDA executable launched.'
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
