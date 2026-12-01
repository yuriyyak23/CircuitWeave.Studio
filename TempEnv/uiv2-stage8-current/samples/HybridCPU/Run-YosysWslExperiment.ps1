[CmdletBinding()]
param([switch]$ProbeFileLimit, [switch]$ProbeMemoryLimit, [switch]$ProbeCpuLimit,
    [switch]$ProbeIncludeBoundary, [switch]$ProbeTimeout)

$ErrorActionPreference = 'Stop'
$sampleRoot = $PSScriptRoot
$repositoryRoot = (Resolve-Path (Join-Path $sampleRoot '..\..')).Path
$rtlPath = Join-Path $sampleRoot 'scalar_addw.sample.sv'
$manifestPath = Join-Path $sampleRoot 'studio.project.json'
$lockPath = Join-Path $sampleRoot 'yosys-wsl-runtime.lock.json'
$sandboxLockPath = Join-Path $sampleRoot 'yosys-wsl-sandbox.lock.json'
$runtimeRoot = Join-Path $sampleRoot 'yosys-wsl-runtime'
$top = 'scalar_addw_preview'
$expectedRtlSha256 = 'dda2da1cf022c84a18c56ba05dbb85dfbcb8372acb9110c3537878133d3f4ed4'

$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$published = @($manifest.artifacts | Where-Object id -eq 'scalar_addw.sample.sv')
if ($published.Count -ne 1 -or $published[0].sha256 -ne $expectedRtlSha256 -or $published[0].byteLength -ne 262) {
    throw 'Sample publication does not pin the expected RTL.'
}
if ((Get-FileHash -LiteralPath $rtlPath).Hash -ne $expectedRtlSha256) {
    throw 'RTL digest mismatch.'
}

$lock = @(Get-Content -LiteralPath $lockPath -Raw | ConvertFrom-Json)
$files = @(Get-ChildItem -LiteralPath $runtimeRoot -File -Recurse)
if ($lock.Count -ne $files.Count) {
    throw 'Runtime inventory differs from lock.'
}
foreach ($pin in $lock) {
    $path = Join-Path $runtimeRoot ($pin.path.Replace('/', [IO.Path]::DirectorySeparatorChar))
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Pinned file missing: $($pin.path)"
    }
    $file = Get-Item -LiteralPath $path
    if ($file.Length -ne $pin.length -or (Get-FileHash -LiteralPath $path).Hash -ne $pin.sha256) {
        throw "Runtime pin mismatch: $($pin.path)"
    }
}

$wsl = Join-Path $env:WINDIR 'System32\wsl.exe'
$runtimeWsl = '/mnt/c' + $runtimeRoot.Replace('\', '/').Substring(2)
$runtimeLibraryWsl = "$runtimeWsl/usr/lib/x86_64-linux-gnu"
$runtimeLoaderWsl = "$runtimeLibraryWsl/ld-linux-x86-64.so.2"
$sandboxLock = Get-Content -LiteralPath $sandboxLockPath -Raw | ConvertFrom-Json
if ($sandboxLock.schema -ne 'circuitweave.studio.yosys-wsl-sandbox-lock/v1' -or
    $sandboxLock.distribution -ne 'Ubuntu' -or $sandboxLock.bubblewrap.path -ne 'usr/bin/bwrap') {
    throw 'WSL sandbox lock is invalid.'
}
$bwrapPin = $lock | Where-Object path -eq $sandboxLock.bubblewrap.path
if (-not $bwrapPin -or $bwrapPin.sha256 -ne $sandboxLock.bubblewrap.sha256) {
    throw 'Bubblewrap identity differs from its runtime pin.'
}
$bwrapWsl = "$runtimeWsl/$($sandboxLock.bubblewrap.path)"
$bwrapVersion = & $wsl -d $sandboxLock.distribution -- $runtimeLoaderWsl --library-path $runtimeLibraryWsl $bwrapWsl --version
if ($LASTEXITCODE -ne 0 -or $bwrapVersion.Trim() -ne $sandboxLock.bubblewrap.version) {
    throw 'Pinned bubblewrap version check failed.'
}
$rtlWsl = '/mnt/c' + $rtlPath.Replace('\', '/').Substring(2)
$temp = Join-Path ([IO.Path]::GetTempPath()) ('cw-yosys-' + [Guid]::NewGuid().ToString('N'))
$tempWsl = '/mnt/c' + $temp.Replace('\', '/').Substring(2)
New-Item -ItemType Directory -Path $temp | Out-Null
$bwrap = @('--unshare-all', '--as-pid-1', '--die-with-parent', '--proc', '/proc', '--dev', '/dev',
    '--ro-bind', $runtimeWsl, '/runtime', '--dir', '/lib64',
    '--ro-bind', "$runtimeWsl/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", '/lib64/ld-linux-x86-64.so.2',
    '--dir', '/stage', '--ro-bind', $rtlWsl, '/stage/input.sv',
    '--bind', $tempWsl, '/output', '--chdir', '/stage')
$loader = '/lib64/ld-linux-x86-64.so.2'
$libraryPath = '/runtime/usr/lib/x86_64-linux-gnu'
$boundedYosys = 'ulimit -v 2097152; ulimit -t 120; ulimit -f 2048; exec ' +
    $loader + ' --library-path ' + $libraryPath + ' /runtime/usr/bin/prlimit --nproc=64 -- ' +
    $loader + ' --library-path ' + $libraryPath + ' /runtime/usr/bin/yosys '

function Invoke-YosysSandbox([string[]]$SandboxArgs, [string]$Command, [int]$TimeoutSeconds = 180) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $wsl
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in @('-d', 'Ubuntu', '--', $runtimeLoaderWsl, '--library-path', $runtimeLibraryWsl, $bwrapWsl) + $SandboxArgs +
        @($loader, '--library-path', $libraryPath, '/runtime/usr/bin/dash', '-c', $Command)) {
        $start.ArgumentList.Add($argument)
    }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $started = $false
    try {
        if (-not $process.Start()) { throw 'WSL sandbox process did not start.' }
        $started = $true
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $process.Kill($true)
            $process.WaitForExit()
            throw [TimeoutException]::new("WSL Yosys sandbox exceeded $TimeoutSeconds seconds.")
        }
        $stdout = $stdoutTask.GetAwaiter().GetResult()
        $stderr = $stderrTask.GetAwaiter().GetResult()
        if ([Text.Encoding]::UTF8.GetByteCount($stdout) -gt 1048576 -or
            [Text.Encoding]::UTF8.GetByteCount($stderr) -gt 65536) {
            throw 'WSL Yosys sandbox output exceeded its capture limit.'
        }
        return [pscustomobject]@{ ExitCode = $process.ExitCode; Stdout = $stdout; Stderr = $stderr }
    }
    finally {
        if ($started -and -not $process.HasExited) {
            try { $process.Kill($true) } catch [InvalidOperationException] { }
            $process.WaitForExit()
        }
        $process.Dispose()
    }
}

function UiSafetyPolicyPreview([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) { return 'no stderr' }
    $flat = ($Value -replace '[\r\n\t]+', ' ').Trim()
    return $flat.Substring(0, [Math]::Min(180, $flat.Length))
}

try {
    $versionResult = Invoke-YosysSandbox $bwrap ($boundedYosys + '-V')
    $version = $versionResult.Stdout.Trim()
    if ($versionResult.ExitCode -ne 0 -or $version -notmatch '^Yosys 0\.52 \(git sha1 fee39a3284c90249e1d9684cf6944ffbbcbb8f90\)$') {
        throw 'Pinned Yosys version check failed.'
    }
    if ($ProbeFileLimit) {
        $limited = $boundedYosys.Replace('ulimit -f 2048', 'ulimit -f 1') +
            "-Q -T -q -p 'read_verilog -sv input.sv; hierarchy -check -top $top; proc; opt; write_json /output/limit-probe.json'"
        $limitResult = Invoke-YosysSandbox $bwrap $limited
        $limitExit = $limitResult.ExitCode
        $limitPath = Join-Path $temp 'limit-probe.json'
        if (-not (Test-Path -LiteralPath $limitPath) -or (Get-Item -LiteralPath $limitPath).Length -ne 512) {
            throw 'Output-file resource limit did not cap the probe at 512 bytes.'
        }
        $limitJsonValid = $true
        try { Get-Content -LiteralPath $limitPath -Raw | ConvertFrom-Json | Out-Null }
        catch { $limitJsonValid = $false }
        if ($limitJsonValid) { throw 'Truncated output passed JSON parsing.' }
        Write-Output "Output-file limit probe · capped at 512 bytes · incomplete JSON rejected · process exit $limitExit"
    }
    if ($ProbeMemoryLimit) {
        $limitedMemory = $boundedYosys.Replace('ulimit -v 2097152', 'ulimit -v 16384') +
            "-Q -T -q -p 'read_verilog -sv input.sv; hierarchy -check -top $top; proc; opt; write_json /output/memory-probe.json'"
        $memoryResult = Invoke-YosysSandbox $bwrap $limitedMemory
        $memoryPath = Join-Path $temp 'memory-probe.json'
        $memoryJsonValid = $false
        if (Test-Path -LiteralPath $memoryPath) {
            try {
                $memoryJson = Get-Content -LiteralPath $memoryPath -Raw | ConvertFrom-Json
                $memoryJsonValid = $null -ne $memoryJson.modules.$top
            }
            catch { $memoryJsonValid = $false }
        }
        if ($memoryJsonValid) { throw 'Yosys completed a valid result beyond the 32 MiB address-space probe limit.' }
        Write-Output "Address-space limit probe · 16 MiB ceiling refused complete JSON · process exit $($memoryResult.ExitCode) · $(UiSafetyPolicyPreview $memoryResult.Stderr)"
    }
    if ($ProbeCpuLimit) {
        $cpuId = [Guid]::NewGuid().ToString('N')
        $cpuCommand = 'ulimit -v 2097152; ulimit -t 1; ulimit -f 2048; exec ' +
            $loader + ' --library-path ' + $libraryPath + ' /runtime/usr/bin/prlimit --nproc=64 -- ' +
            $loader + ' --library-path ' + $libraryPath + ' /runtime/usr/bin/dash -c "while :; do :; done # CW_' + $cpuId + '"'
        $cpuWatch = [Diagnostics.Stopwatch]::StartNew()
        $cpuResult = Invoke-YosysSandbox $bwrap $cpuCommand 10
        $cpuWatch.Stop()
        $cpuOutput = $cpuResult.Stdout + $cpuResult.Stderr
        if ($cpuWatch.Elapsed.TotalSeconds -ge 8 -or
            ($cpuResult.ExitCode -eq 0 -and $cpuOutput -notmatch 'CPU time limit exceeded')) {
            throw 'CPU-time limit probe did not stop the synthetic busy loop.'
        }
        Start-Sleep -Milliseconds 500
        $cpuRemaining = & $wsl -d Ubuntu -- /usr/bin/pgrep -fa ("[C]W_" + $cpuId)
        if ($LASTEXITCODE -eq 0) { throw 'CPU-limited WSL sandbox process remains alive.' }
        if ($LASTEXITCODE -ne 1) { throw 'Could not verify the CPU-limited WSL sandbox process tree.' }
        Write-Output "CPU-time limit probe · RLIMIT_CPU stopped loop in $([Math]::Round($cpuWatch.Elapsed.TotalSeconds, 1)) s · no tagged process remained"
    }
    if ($ProbeTimeout) {
        $probeId = [Guid]::NewGuid().ToString('N')
        $hangCommand = 'ulimit -v 2097152; ulimit -t 120; ulimit -f 2048; exec ' +
            $loader + ' --library-path ' + $libraryPath + " /runtime/usr/bin/dash -c 'while :; do :; done # CW_$probeId'"
        $timedOut = $false
        try { $null = Invoke-YosysSandbox $bwrap $hangCommand 2 }
        catch [TimeoutException] { $timedOut = $true }
        if (-not $timedOut) { throw 'Wall-clock timeout probe unexpectedly completed.' }
        Start-Sleep -Milliseconds 500
        $remaining = & $wsl -d Ubuntu -- /usr/bin/pgrep -fa ("[C]W_" + $probeId)
        if ($LASTEXITCODE -eq 0) { throw 'Timed-out WSL sandbox process remains alive.' }
        if ($LASTEXITCODE -ne 1) { throw 'Could not verify the timed-out WSL sandbox process tree.' }
        Write-Output 'Wall-clock limit probe · timeout enforced at 2 seconds · no tagged sandbox process remained'
    }
    if ($ProbeIncludeBoundary) {
        $fixture = Join-Path $temp 'include-boundary'
        New-Item -ItemType Directory -Path $fixture | Out-Null
        $headerPath = Join-Path $fixture 'x.svh'
        $probePath = Join-Path $fixture 'probe.sv'
        $tick = [char]96
        [IO.File]::WriteAllText($headerPath, ($tick + 'define CW_PROBE_MARK 1' + [Environment]::NewLine), [Text.Encoding]::ASCII)
        $probeText = $tick + 'include "x.svh"' + [Environment]::NewLine +
            'module include_probe(output y); assign y=' + $tick + 'CW_PROBE_MARK; endmodule' + [Environment]::NewLine
        [IO.File]::WriteAllText($probePath, $probeText, [Text.Encoding]::ASCII)
        $probeWsl = '/mnt/c/' + $probePath.Substring(3).Replace('\', '/')
        $headerWsl = '/mnt/c/' + $headerPath.Substring(3).Replace('\', '/')
        $includeArgs = @('--unshare-all', '--as-pid-1', '--die-with-parent', '--proc', '/proc', '--dev', '/dev',
            '--ro-bind', $runtimeWsl, '/runtime', '--dir', '/lib64',
            '--ro-bind', "$runtimeWsl/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", '/lib64/ld-linux-x86-64.so.2',
            '--dir', '/stage', '--ro-bind', $probeWsl, '/stage/input.sv',
            '--ro-bind', $headerWsl, '/stage/x.svh', '--chdir', '/stage')
        $positiveCommand = $boundedYosys + "-Q -T -q -p 'read_verilog -sv input.sv; hierarchy -check -top include_probe; proc; opt; write_json'"
        $positive = Invoke-YosysSandbox $includeArgs $positiveCommand
        if ($positive.ExitCode -ne 0) { throw 'Staged include positive control failed: ' + $positive.Stderr }
        $positiveJson = $positive.Stdout | ConvertFrom-Json
        if ($null -eq $positiveJson.modules.include_probe) { throw 'Staged include result omitted the expected module.' }

        $everyone = [Security.Principal.SecurityIdentifier]::new('S-1-1-0')
        $headerAcl = Get-Acl -LiteralPath $headerPath
        $wideRule = [Security.AccessControl.FileSystemAccessRule]::new($everyone,
            [Security.AccessControl.FileSystemRights]::Modify, [Security.AccessControl.AccessControlType]::Allow)
        $headerAcl.SetAccessRule($wideRule)
        Set-Acl -LiteralPath $headerPath -AclObject $headerAcl
        $everyoneAccess = (Get-Acl -LiteralPath $headerPath).Access |
            Where-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value -eq 'S-1-1-0' -and $_.AccessControlType -eq 'Allow' }
        if (-not $everyoneAccess -or -not ($everyoneAccess.FileSystemRights -match 'Modify|FullControl')) {
            throw 'Outside include fixture does not have the expected broad ACL.'
        }
        $outsidePath = $headerPath.Replace('\', '/')
        $outsideWsl = '/mnt/c/' + $outsidePath.Substring(3)
        $outsideText = $tick + 'include "' + $outsideWsl + '"' + [Environment]::NewLine +
            'module include_probe(output y); assign y=' + $tick + 'CW_PROBE_MARK; endmodule' + [Environment]::NewLine
        [IO.File]::WriteAllText($probePath, $outsideText, [Text.Encoding]::ASCII)
        $outsideProbeWsl = '/mnt/c/' + $probePath.Substring(3).Replace('\', '/')
        $outsideArgs = @('--unshare-all', '--as-pid-1', '--die-with-parent', '--proc', '/proc', '--dev', '/dev',
            '--ro-bind', $runtimeWsl, '/runtime', '--dir', '/lib64',
            '--ro-bind', "$runtimeWsl/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", '/lib64/ld-linux-x86-64.so.2',
            '--dir', '/stage', '--ro-bind', $outsideProbeWsl, '/stage/input.sv', '--chdir', '/stage')
        $outsideCommand = $boundedYosys + "-Q -T -q -p 'read_verilog -sv input.sv; hierarchy -check -top include_probe; proc; opt; write_json'"
        $outside = Invoke-YosysSandbox $outsideArgs $outsideCommand
        $outsideOutput = $outside.Stdout + $outside.Stderr
        if ($outside.ExitCode -eq 0 -or $outsideOutput -notmatch 'Can.t open include file') {
            throw 'Wide-ACL outside include was not refused for the expected reason.'
        }
        Write-Output 'Include boundary · staged include PASS · Everyone Modify outside include DENIED'
    }
    $digests = @()
    foreach ($run in 1..2) {
        $name = "run-$run.json"
        $command = "read_verilog -sv input.sv; hierarchy -check -top $top; proc; opt; write_json /output/$name"
        $boundedCommand = $boundedYosys + "-Q -T -q -p '$command'"
        $runResult = Invoke-YosysSandbox $bwrap $boundedCommand
        if ($runResult.ExitCode -ne 0) { throw "Yosys run $run failed: $($runResult.Stderr)" }
        $outputPath = Join-Path $temp $name
        if ((Get-Item -LiteralPath $outputPath).Length -gt 1048576) { throw 'Yosys output exceeds 1 MiB.' }
        $json = Get-Content -LiteralPath $outputPath -Raw | ConvertFrom-Json -AsHashtable
        if (-not $json.modules.ContainsKey($top)) { throw 'Output top is missing.' }
        $summary = @($json.modules[$top].cells.Values | Group-Object type | ForEach-Object { "$($_.Name)=$($_.Count)" })
        Write-Output "Run $run · $version · top $top · cells $($summary -join ', ')"
        $digests += (Get-FileHash -LiteralPath $outputPath).Hash
    }
    if ($digests[0] -ne $digests[1]) { throw 'Repeated JSON digests differ.' }
    Write-Output "Repeated JSON SHA-256 · $($digests[0])"
    Write-Output 'Limits · 180 s wall · 120 CPU s · 2 GiB address space/process · 64 processes · 1 MiB/file'
    Write-Output "Sandbox · $($sandboxLock.bubblewrap.version) · SHA-256 $($sandboxLock.bubblewrap.sha256)"
    Write-Output 'StructuralOnly · independent verification NotRun · area/timing/power/P&R NotRun'
}
finally {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}

