#requires -Version 5.1
# Static roadmap/fixture check only, never claim actual Windows GUI result.
[CmdletBinding()] param()
$ErrorActionPreference = 'Stop'
$qa = $PSScriptRoot
$root = Split-Path $qa -Parent
$spec = Get-Content -LiteralPath (Join-Path $root 'refactoring/UX18-visual-qa-lab.md') -Raw
$m = Get-Content -LiteralPath (Join-Path $qa 'fixtures/ux18-suite.json') -Raw | ConvertFrom-Json
$ids = @([regex]::Matches($spec, '\*\*UX-(\d{3})\*\*') | ForEach-Object { [int]$_.Groups[1].Value })
$expected = @(315..333)
if ($ids.Count -ne 19 -or @(Compare-Object $ids $expected).Count -ne 0) { throw 'FAIL: 19 unique UX18 IDs missing' }
$views = @('Architecture','HWIR Graph','Traceability','Source Map','SystemVerilog',
    'Waveforms','Retire Traces','CPU Inspector','Verification','Physical',
    'IP Providers','Diagnostics','Settings','Engineering Analytics')
$legacy = @('Architecture','HWIR Graph','Source Map','SystemVerilog','Waveforms',
    'Retire Traces','CPU Inspector','Verification','IP Providers','Diagnostics','Settings')
$states = @('NoProject','Loaded','Stale','Blocked','Unqualified')
$tiers = @(0,10,100,884,10000,100000)
if ($m.views.Count -ne $views.Count -or @(Compare-Object $m.views $views).Count -ne 0) { throw 'FAIL: current view matrix' }
if ($m.legacy_views.Count -ne 11 -or @(Compare-Object $m.legacy_views $legacy).Count -ne 0) { throw 'FAIL: original eleven views must be retained' }
if ($m.states.Count -ne 5 -or @(Compare-Object $m.states $states).Count -ne 0) { throw 'FAIL: 5 states' }
if ($m.tiers.Count -ne 6 -or @(Compare-Object $m.tiers $tiers).Count -ne 0) { throw 'FAIL: six tiers' }
if ($m.themes.Count -ne 4 -or $m.dpi_percent.Count -ne 4) { throw 'FAIL: screenshot matrix' }
$r = Get-Content -LiteralPath (Join-Path $qa 'UX18_BASELINE_REPORT.md') -Raw
foreach ($id in $expected) {
    if ($r -notmatch ('UX-' + $id + '\s*\|')) { throw "FAIL: UX-$id not in report matrix" }
}
Write-Output 'PASS: static 19/19 UX IDs, current and 11 legacy views, 5 states, six tiers, four themes, four DPIs and report rows'
Write-Output 'NotRun: native Windows GUI/accessibility/screenshot/performance'
