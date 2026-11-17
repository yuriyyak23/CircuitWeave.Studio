#requires -Version 5.1
<#
.SYNOPSIS
  Produce the *planned* Light/Dark/System/HighContrast x 100/125/150/200
  DPI capture matrix for each requested trust-state. All missing cells NotRun.
.DESCRIPTION
  Reads local QA observation reports and their adjacent PNG only. This is not
  a screenshot baseline approval, pixel diff, or hardware verification.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CaptureDirectory,
    [Parameter(Mandatory)][string]$OutputJson
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$qa = $PSScriptRoot
$fixture = Get-Content -LiteralPath (Join-Path $qa 'fixtures/ux18-suite.json') -Raw |
    ConvertFrom-Json
$captures = @()
if (Test-Path -LiteralPath $CaptureDirectory -PathType Container) {
    $reportFiles = @(Get-ChildItem -LiteralPath $CaptureDirectory -File -Filter 'UX18-*.json' |
        Select-Object -First 1001)
    if ($reportFiles.Count -gt 1000) {
        throw 'Capture directory exceeds the 1,000-report safety budget.'
    }
    foreach ($file in $reportFiles) {
        # Reports are local QA metadata, not arbitrary project JSON. Bound the input size.
        if ($file.Length -gt 524288) { continue }
        try {
            $data = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
            if ($data.schemaVersion -ne 1 -or
                $data.class -ne 'Windows UI observation, NOT engineering evidence' -or
                $data.checks.dpi -ne 'PASS' -or
                $data.checks.screenshot -notlike 'PASS (raw screenshot only*' -or
                $data.studioExecutableSha256 -notmatch '^[0-9a-fA-F]{64}$' -or
                $data.studioAssemblySha256 -notmatch '^[0-9a-fA-F]{64}$' -or
                $data.screenshotSha256 -notmatch '^[0-9a-fA-F]{64}$') { continue }
            $name = [string]$data.screenshotFileName
            if ([string]::IsNullOrEmpty($name) -or
                [IO.Path]::GetFileName($name) -ne $name -or
                -not $name.EndsWith('.png',[StringComparison]::OrdinalIgnoreCase)) { continue }
            $png = Join-Path $file.DirectoryName $name
            if (-not (Test-Path -LiteralPath $png -PathType Leaf)) { continue }
            $pngFile = Get-Item -LiteralPath $png -ErrorAction Stop
            if ($pngFile.Length -le 0 -or $pngFile.Length -gt 104857600 -or
                (Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash -ne $data.screenshotSha256) {
                continue
            }
            if ($data.themeDeclared -eq 'HighContrast' -and
                $data.osHighContrastObserved -ne $true) { continue }
            if ($data.themeDeclared -ne 'HighContrast' -and
                $data.osHighContrastObserved -ne $false) { continue }
            $captures += $data
        } catch {
            # Malformed/unavailable report: NotRun, never fabricate a successful case.
        }
    }
}
$cells = @()
foreach ($scenario in $fixture.states) {
    foreach ($theme in $fixture.themes) {
        foreach ($dpi in $fixture.dpi_percent) {
            $selected = @($captures | Where-Object {
                $_.fixtureScenarioDeclared -ceq $scenario -and
                $_.themeDeclared -ceq $theme -and
                $_.dpiPercentObserved -eq $dpi
            })
            $cells += [ordered]@{
                scenario = $scenario
                theme = $theme
                dpiPercent = $dpi
                captureStatus = if ($selected.Count -eq 0) {'NotRun'} else {'CapturedUnreviewed'}
                count = $selected.Count
                note = 'Screenshot presence is not visual regression PASS, semantic proof, or accepted golden.'
            }
        }
    }
}
$unrun = @($cells | Where-Object { $_.captureStatus -eq 'NotRun' }).Count
$result = [ordered]@{
    schemaVersion = 1
    category = 'UX18 planned QA matrix, not producer evidence'
    totalCells = $cells.Count
    capturedUnreviewed = $cells.Count - $unrun
    notRun = $unrun
    requiredViews = $fixture.views
    cells = $cells
}
# Operator explicitly chooses output path. This JSON contains only QA metadata.
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
Write-Output "UX18 capture matrix: $($cells.Count) cells; $unrun NotRun; $($cells.Count-$unrun) captured but NOT reviewed."
