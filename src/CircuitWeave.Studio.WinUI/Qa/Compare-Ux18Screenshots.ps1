#requires -Version 5.1
<#
.SYNOPSIS
  Local screenshot regression check; NEVER auto-promotes a captured screenshot.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$BaselinePng,
    [Parameter(Mandatory)][string]$CurrentPng,
    [string]$BaselineReport,
    [string]$CurrentReport,
    [switch]$ReviewedBaseline,
    [ValidateRange(0,255)][int]$ChannelTolerance = 8,
    [ValidateRange(0,1)][double]$MaxChangedFraction = 0.002
)
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne 'Win32NT') {
    throw 'NotRun: screenshot comparison requires Windows System.Drawing.'
}
Add-Type -AssemblyName System.Drawing
# Pixel identity without linked source reports is not an evidence-backed baseline.
if (-not $ReviewedBaseline) {
    throw 'NotComparable: explicit -ReviewedBaseline is required; never auto-approve captured screenshots.'
}
if ([string]::IsNullOrWhiteSpace($BaselineReport) -or
    [string]::IsNullOrWhiteSpace($CurrentReport)) {
    throw 'NotComparable: both JSON observation reports are required.'
}
foreach ($reportPath in @($BaselineReport,$CurrentReport)) {
    $reportFile = Get-Item -LiteralPath $reportPath -ErrorAction Stop
    if ($reportFile.Length -le 0 -or $reportFile.Length -gt 524288) {
        throw 'NotComparable: observation report exceeds the 512 KiB input budget.'
    }
}
$baselineMeta = Get-Content -LiteralPath $BaselineReport -Raw | ConvertFrom-Json
$currentMeta = Get-Content -LiteralPath $CurrentReport -Raw | ConvertFrom-Json
$fields = @('schemaVersion','class','fixtureScenarioDeclared','windowTitle',
    'windowsVersion','windowsBuild','reactorPackagePinned','windowsAppSdkPackagePinned',
    'studioExecutableSha256','studioAssemblySha256','dpiPercentObserved','textScalePercent',
    'themeDeclared','osHighContrastObserved','gpuNames')
foreach ($meta in @($baselineMeta,$currentMeta)) {
    if ($meta.schemaVersion -ne 1 -or
        $meta.class -ne 'Windows UI observation, NOT engineering evidence' -or
        $meta.checks.screenshot -notlike 'PASS (raw screenshot only*' -or
        $meta.studioExecutableSha256 -notmatch '^[0-9a-fA-F]{64}$' -or
        $meta.studioAssemblySha256 -notmatch '^[0-9a-fA-F]{64}$') {
        throw 'NotComparable: malformed report, unobserved screenshot, or unknown binary fingerprint.'
    }
}
foreach ($field in $fields) {
    $x = ConvertTo-Json -InputObject $baselineMeta.$field -Depth 5 -Compress
    $y = ConvertTo-Json -InputObject $currentMeta.$field -Depth 5 -Compress
    if ($x -ne $y) { throw "NotComparable: environment fingerprint differs at $field." }
}
foreach ($pair in @(
    @{ Meta = $baselineMeta; File = $BaselinePng },
    @{ Meta = $currentMeta; File = $CurrentPng }
)) {
    $meta = $pair.Meta
    $path = $pair.File
    $imageFile = Get-Item -LiteralPath $path -ErrorAction Stop
    if ($imageFile.Length -le 0 -or $imageFile.Length -gt 104857600) {
        throw 'NotComparable: screenshot input exceeds 100 MiB safety budget.'
    }
    if ([IO.Path]::GetFileName($path) -ne $meta.screenshotFileName -or
        $meta.screenshotSha256 -notmatch '^[0-9a-fA-F]{64}$' -or
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $meta.screenshotSha256) {
        throw 'NotComparable: PNG name or SHA-256 does not match its capture report.'
    }
}
$comparable = $true
# Limit locally supplied PNGs before Bitmap decodes them; the producer also
# bounds screenshots to 16 megapixels.
foreach ($imagePath in @($BaselinePng,$CurrentPng)) {
    $fi = Get-Item -LiteralPath $imagePath -ErrorAction Stop
    if ($fi.Length -le 0 -or $fi.Length -gt 104857600) {
        throw 'NotComparable: screenshot input exceeds 100 MiB safety budget.'
    }
}
$originalA = [System.Drawing.Bitmap]::FromFile((Resolve-Path -LiteralPath $BaselinePng).Path)
$originalB = [System.Drawing.Bitmap]::FromFile((Resolve-Path -LiteralPath $CurrentPng).Path)
try {
    if ([long]$originalA.Width * [long]$originalA.Height -gt 16777216 -or
        [long]$originalB.Width * [long]$originalB.Height -gt 16777216) {
        throw 'NotComparable: screenshot exceeds 16 megapixels.'
    }
    if ($originalA.Width -ne $originalB.Width -or $originalA.Height -ne $originalB.Height) {
        throw "FAIL: screenshot dimensions differ ($($originalA.Size) vs $($originalB.Size))."
    }
    $rectangle = [System.Drawing.Rectangle]::new(0,0,$originalA.Width,$originalA.Height)
    $a = $originalA.Clone($rectangle,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $b = $originalB.Clone($rectangle,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $da = $a.LockBits($rectangle,[System.Drawing.Imaging.ImageLockMode]::ReadOnly,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $db = $b.LockBits($rectangle,[System.Drawing.Imaging.ImageLockMode]::ReadOnly,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $lengthA = [Math]::Abs($da.Stride) * $a.Height
            $lengthB = [Math]::Abs($db.Stride) * $b.Height
            $bytesA = New-Object byte[] $lengthA
            $bytesB = New-Object byte[] $lengthB
            [Runtime.InteropServices.Marshal]::Copy($da.Scan0,$bytesA,0,$lengthA)
            [Runtime.InteropServices.Marshal]::Copy($db.Scan0,$bytesB,0,$lengthB)
            $changed = 0L; $sum = 0L
            for ($y=0; $y -lt $a.Height; $y++) {
                $offsetA = $y * [Math]::Abs($da.Stride)
                $offsetB = $y * [Math]::Abs($db.Stride)
                for ($x=0; $x -lt $a.Width; $x++) {
                    $hit = $false
                    for ($c=0; $c -lt 3; $c++) {
                        $diff = [Math]::Abs([int]$bytesA[$offsetA+4*$x+$c] -
                                            [int]$bytesB[$offsetB+4*$x+$c])
                        $sum += $diff
                        if ($diff -gt $ChannelTolerance) { $hit = $true }
                    }
                    if ($hit) { $changed++ }
                }
            }
        } finally { $a.UnlockBits($da); $b.UnlockBits($db) }
    } finally { $a.Dispose(); $b.Dispose() }
    $pixels = [long]$originalA.Width * $originalA.Height
    $fraction = $changed / [double]$pixels
    $avg = [Math]::Round($sum / [double]($pixels * 3),4)
    $pass = $fraction -le $MaxChangedFraction
    [pscustomobject]@{
        status = if ($pass -and $comparable) {'PASS'} elseif ($pass) {'PARTIAL: fingerprint NotRun'} else {'FAIL'}
        changedPixels = $changed; totalPixels = $pixels
        changedFraction = [Math]::Round($fraction,6)
        averageChannelDelta = $avg; channelTolerance = $ChannelTolerance
        maxChangedFraction = $MaxChangedFraction; comparableFingerprint = $comparable
    } | Format-List
    if (-not $pass) { exit 1 }
} finally { $originalA.Dispose(); $originalB.Dispose() }
