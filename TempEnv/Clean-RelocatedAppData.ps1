#Requires -Version 7.0
param([switch]$Apply)

$ErrorActionPreference = 'Stop'
$base = Join-Path $PSScriptRoot 'Relocated-AppData'
$profiles = Join-Path (Split-Path -Parent $PSScriptRoot) 'samples/HybridCPU'
$references = ((Get-ChildItem -LiteralPath $profiles -Filter '*.local.json' -File |
    Get-Content -Raw) -join "`n")
if ([string]::IsNullOrWhiteSpace($references)) { throw 'Local profiles not found.' }
$registered = @(Get-AppxPackage | ForEach-Object PackageFamilyName)
$cutoff = [datetime]::new(2026, 11, 30)

foreach ($directory in @($PSScriptRoot, $base)) {
    if ((Resolve-Path -LiteralPath $directory).Path -ne $directory -or
        ((Get-Item -LiteralPath $directory).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected directory: $directory"
    }
}

$targets = @(foreach ($group in 'CircuitWeave', 'CircuitWeaveStudio', 'Packages', 'Temp') {
    $parent = Join-Path $base $group
    if ((Resolve-Path -LiteralPath $parent).Path -ne $parent -or
        ((Get-Item -LiteralPath $parent).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected directory: $parent"
    }
    foreach ($item in Get-ChildItem -LiteralPath $parent -Force) {
        $name = $item.Name
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        if ($references.IndexOf($name, [StringComparison]::OrdinalIgnoreCase) -ge 0) { continue }
        $old = switch ($group) {
            'CircuitWeave' { $name -eq 'csharp-hls-generator-route-profile-lockednuget-20261201.json' }
            'CircuitWeaveStudio' {
                ($name -match '^CSharpHls(?:Generator(?:Root|Route)|Producer)-' -and
                    $name -notmatch 'finalhandoff(?:9|10)-|^CSharpHlsGeneratorRoute-2026-12-01-lockednuget$') -or
                    $name -match '^csharp-hls-producer\.local\.pre-|^external-tools\.local\..*(bak|pre-)|^PythonRouteRuntimeStage$'
            }
            'Packages' { $name -match '^circuitweave\.candidate\.[0-9a-f]{32}$' -and $name -notin $registered }
            'Temp' {
                $item.PSIsContainer -and $item.LastWriteTime -lt $cutoff -and
                    $name -notmatch 'checkout|worktree|clean test|WinUI|UIv2|publication|evidence|source.snapshot|capture' -and
                    !(Test-Path -LiteralPath (Join-Path $item.FullName '.git'))
            }
        }
        if ($old) { $item }
    }
})

foreach ($item in $targets) {
    $path = $item.FullName
    if (!$Apply) {
        Write-Output $path
        continue
    }
    $parent = Split-Path -Parent $path
    $fresh = Get-Item -LiteralPath $path -Force
    if ((Split-Path -Parent $parent) -ne $base -or
        (Resolve-Path -LiteralPath $path).Path -ne $path -or
        ($fresh.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        ((Get-Item -LiteralPath $parent).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected deletion target: $path"
    }
    Remove-Item -LiteralPath $path -Recurse -Force
    Write-Output "Deleted: $path"
}
Write-Output "Items: $($targets.Count). Apply: $Apply"
