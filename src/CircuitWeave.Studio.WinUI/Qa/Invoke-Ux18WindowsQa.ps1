#requires -Version 5.1
<#
.SYNOPSIS
  Opt-in Windows UIA/screenshot/latency observations against a USER-STARTED Studio.
.DESCRIPTION
  Never starts EDA/tools or loads a project. Does not modify publications.
  Does not claim Narrator, picker, qualified evidence or GPU/render latency tests.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateRange(1,2147483647)][int]$ProcessId,
    [ValidateSet('NoProject','Loaded','Stale','Blocked','Unqualified','WrongDigest','NameOnlyMatch','PassWithoutProof','DifferentPhysicalCorner','MissingPhysicalUnits')][string]$Scenario = 'NoProject',
    [ValidateSet('Light','Dark','System','HighContrast')][string]$Theme = 'System',
    [ValidateSet(100,125,150,200)][int]$ExpectedDpiPercent = 100,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$CaptureScreenshot,
    [switch]$IApproveCaptureOfVisibleContent,
    [switch]$ExerciseNavigation,
    [switch]$ExerciseKeyboard
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne 'Win32NT') {
    throw 'NotRun: actual Windows UI Automation requires a Windows desktop host.'
}
if ($CaptureScreenshot -and -not $IApproveCaptureOfVisibleContent) {
    throw 'Screenshot not captured: add -IApproveCaptureOfVisibleContent after checking on-screen data.'
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing,System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Ux18Win32 {
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
}
'@

$process = Get-Process -Id $ProcessId -ErrorAction Stop
$process.Refresh()
if ($process.HasExited -or $process.MainWindowHandle -eq [IntPtr]::Zero) {
    throw 'NotRun: no visible main WinUI window for the supplied process.'
}
try { $exePath = $process.MainModule.FileName }
catch { throw 'NotRun: unable to verify the supplied process image.' }
if ([IO.Path]::GetFileName($exePath) -ine 'CircuitWeave.Studio.WinUI.exe') {
    throw 'Refusing to inspect a process whose image is not CircuitWeave.Studio.WinUI.exe.'
}
$script:window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
if ($null -eq $script:window) { throw 'NotRun: UIA root not exposed.' }
if ($script:window.Current.Name -notlike '*CircuitWeave*') {
    throw 'Refusing to inspect a window that is not identified as CircuitWeave Studio.'
}

function Refresh-Window {
    $script:window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    if ($null -eq $script:window) { throw 'NotRun: UIA root refresh failed.' }
}
function Find-ExactName([string]$name) {
    $p = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    for ($attempt = 0; $attempt -lt 5; $attempt++) {
        try { return $script:window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $p) }
        catch {
            Refresh-Window
            Start-Sleep -Milliseconds 100
        }
    }
    return $null
}
function Activate-View([string]$name) {
    # UX02 native NavigationView is now the default; the old button bar is fallback.
    $legacy = Find-ExactName ('Open view ' + $name)
    if ($null -ne $legacy) {
        $legacy.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        return 'Legacy buttons'
    }
    $all = $script:window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($element in $all) {
        try {
            if (-not $element.Current.Name.StartsWith($name + ' · ',
                    [StringComparison]::Ordinal)) { continue }
            $pattern = $null
            if ($element.TryGetCurrentPattern(
                [System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern)) {
                ([System.Windows.Automation.SelectionItemPattern]$pattern).Select()
                return 'Native NavigationView'
            }
            if ($element.TryGetCurrentPattern(
                [System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) {
                ([System.Windows.Automation.InvokePattern]$pattern).Invoke()
                return 'Native NavigationView invoke'
            }
        } catch [System.Windows.Automation.ElementNotAvailableException] { continue }
    }
    # Command palette is a second native UI-only path when NavigationView groups
    # are collapsed. Never select a tool/provider command.
    $palette = Find-ExactName 'Open local UI command palette Control K'
    if ($null -ne $palette) {
        $palette.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $search = Find-ExactName 'Search views, tools and navigation actions'
        if ($null -ne $search) {
            $valuePattern = $search.GetCurrentPattern(
                [System.Windows.Automation.ValuePattern]::Pattern)
            $valuePattern.SetValue('Open view: ' + $name)
            for ($attempt = 0; $attempt -lt 20; $attempt++) {
                try {
                    $candidates = $script:window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                        [System.Windows.Automation.Condition]::TrueCondition)
                } catch {
                    Refresh-Window
                    Start-Sleep -Milliseconds 100
                    continue
                }
                foreach ($candidate in $candidates) {
                    try {
                        $label = $candidate.Current.Name
                        if ($candidate.Current.ControlType -eq
                            [System.Windows.Automation.ControlType]::Button -and
                            $label.EndsWith('Open view: ' + $name, [StringComparison]::Ordinal)) {
                            $candidate.GetCurrentPattern(
                                [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                            return 'Native command palette'
                        }
                    } catch [System.Windows.Automation.ElementNotAvailableException] { continue }
                }
                Start-Sleep -Milliseconds 100
            }
        }
    }
    throw "NotRun: no usable UIA navigation for $name; check native groups and command palette."
}
function Wait-ActiveView([string]$name) {
    # Validate the ACTIVE TabView content, rather than merely finding a nav button.
    for ($i = 0; $i -lt 20; $i++) {
        if ($null -ne (Find-ExactName ('Document availability ' + $name))) {
            return $true
        }
        Start-Sleep -Milliseconds 100
    }
    return $false
}
function Percentile([double[]]$numbers, [double]$p) {
    if ($numbers.Length -eq 0) { return $null }
    $sorted = @($numbers | Sort-Object)
    $idx = [int][Math]::Ceiling($p * $sorted.Count) - 1
    return [Math]::Round([double]$sorted[[Math]::Max(0,$idx)], 3)
}
function Safe-UiName([string]$name) {
    if ([string]::IsNullOrWhiteSpace($name)) { return 'NotAvailable' }
    $safe = [regex]::Replace($name, '[\x00-\x1F\x7F]', ' ')
    $safe = [regex]::Replace($safe, '(?i)[a-z]:\\[^\r\n"<>|]*', '[local path]')
    $safe = [regex]::Replace($safe, '\\\\[^\\\s]+\\[^\r\n"<>|]*', '[network path]')
    $safe = [regex]::Replace($safe, '(?i)(?:/Users/|/home/|/mnt/|/tmp/)[^\r\n"<>|]*', '[local path]')
    if ($safe.Length -gt 160) { $safe = $safe.Substring(0, 159) + '…' }
    return $safe.Trim()
}
function ControlView-Count {
    # UIA ControlView sees realized controls, not all logical data items.
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $queue = New-Object 'System.Collections.Generic.Queue[System.Windows.Automation.AutomationElement]'
    $queue.Enqueue($script:window)
    $visited = 0
    $listItems = 0
    while ($queue.Count -gt 0 -and $visited -lt 6000) {
        $current = $queue.Dequeue()
        $visited++
        try {
            if ($current.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem) {
                $listItems++
            }
            $child = $walker.GetFirstChild($current)
            while ($null -ne $child -and ($queue.Count + $visited) -lt 6000) {
                $queue.Enqueue($child)
                $child = $walker.GetNextSibling($child)
            }
        } catch [System.Windows.Automation.ElementNotAvailableException] {
            # Closed/unmounted element; mark tree count as a sample, not a proof.
        }
    }
    return [ordered]@{ controlViewNodes = $visited; visibleListItemNodes = $listItems;
        capped = ($queue.Count -gt 0); cap = 6000 }
}

$reportName = 'UX18-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $ProcessId
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$reportPath = Join-Path $OutputDirectory ($reportName + '.json')
$process.Refresh()
$exeHash = 'NotRun'
$assemblyHash = 'NotRun'
try {
    if (-not [string]::IsNullOrWhiteSpace($exePath)) {
        $exeHash = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash
        # The .NET apphost EXE can be unchanged when the actual managed UI code
        # changes; hash the WinUI assembly as well.
        $assemblyPath = Join-Path (Split-Path -Parent $exePath) 'CircuitWeave.Studio.WinUI.dll'
        if (Test-Path -LiteralPath $assemblyPath -PathType Leaf) {
            $assemblyHash = (Get-FileHash -LiteralPath $assemblyPath -Algorithm SHA256).Hash
        }
    }
} catch { } # Access denied means screenshot reports are not comparable.
$before = [ordered]@{ rssBytes = [long]$process.WorkingSet64;
    privateBytes = [long]$process.PrivateMemorySize64 }
$dpiRaw = [int][Ux18Win32]::GetDpiForWindow($process.MainWindowHandle)
$actualDpi = [int][Math]::Round($dpiRaw * 100.0 / 96.0)
$os = Get-CimInstance Win32_OperatingSystem
$gpu = @(Get-CimInstance Win32_VideoController |
    Select-Object -First 3 | ForEach-Object { $_.Name + ' / driver ' + $_.DriverVersion })
$textScale = 'NotRun'
try {
    $v = Get-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Accessibility' -Name TextScaleFactor -ErrorAction Stop
    $textScale = [int]$v.TextScaleFactor
} catch { }
$csproj = Join-Path $PSScriptRoot '..\CircuitWeave.Studio.WinUI.csproj'
[xml]$project = Get-Content -LiteralPath $csproj -Raw
$packageReferences = @($project.SelectNodes('/Project/ItemGroup/PackageReference'))
function Get-PinnedPackageVersion([string]$packageName) {
    $reference = $packageReferences | Where-Object {
        $_.GetAttribute('Include') -eq $packageName
    } | Select-Object -First 1
    if ($null -eq $reference) { return 'NotFound' }
    $version = $reference.GetAttribute('Version')
    if ([string]::IsNullOrWhiteSpace($version)) { return 'NotPinned' }
    return $version
}
$reactor = Get-PinnedPackageVersion 'Microsoft.UI.Reactor'
$appSdk = Get-PinnedPackageVersion 'Microsoft.WindowsAppSDK'
$observed = [ordered]@{
    uiaRoot = 'PASS'
    dpi = if ($actualDpi -eq $ExpectedDpiPercent) {'PASS'} else {'FAIL'}
    scenarioObservation = 'NotRun (fixture scenario is operator-declared)'
    navigationInvoke = 'NotRun'
    keyboardFocusSample = 'NotRun'
    screenshot = 'NotRun'
    actualNarrator = 'NotRun'
    nativePickerDeniedCancelReturn = 'NotRun'
    paintLatency = 'NotRun'
    filterLatency = 'NotRun'
    scrollLatency = 'NotRun'
    canvasZoomLatency = 'NotRun'
    managedMemoryBytes = 'NotRun'
    unmanagedMemoryBytes = 'NotRun'
    externalEda = 'NotRun'
    declaredThemeVerified = 'NotRun (operator-declared theme, not UIA-observed)'
}
$contrast = [System.Windows.Forms.SystemInformation]::HighContrast
if ($Theme -eq 'HighContrast' -and -not $contrast) {
    $observed.declaredThemeVerified = 'FAIL: High Contrast requested but Windows High Contrast is disabled'
} elseif ($Theme -ne 'HighContrast' -and $contrast) {
    $observed.declaredThemeVerified = 'FAIL: High Contrast is active but a non-High-Contrast theme was declared'
}
if ($Scenario -eq 'NoProject') {
    $observed.scenarioObservation = if ($null -ne (Find-ExactName 'No project')) {'PASS: exact No project label observed'} else {'FAIL: exact No project label absent'}
}
$latencies = New-Object 'System.Collections.Generic.List[double]'
$navigationCases = @()
if ($ExerciseNavigation) {
    foreach ($view in @('Architecture','Source Map','Verification','HWIR Graph','Architecture')) {
        Refresh-Window
        $sw = [Diagnostics.Stopwatch]::StartNew()
        try {
            $mode = Activate-View $view
            if (-not (Wait-ActiveView $view)) {
                throw 'Active TabView document status was not observed by UI Automation.'
            }
            $sw.Stop()
            $latencies.Add($sw.Elapsed.TotalMilliseconds)
            $navigationCases += [ordered]@{ view = $view; control = $mode; result = 'PASS: active document observed' }
        } catch {
            $sw.Stop()
            $navigationCases += [ordered]@{ view = $view; result = 'FAIL'; reason = $_.Exception.Message }
            break
        }
    }
    $observed.navigationInvoke = if ($navigationCases.Count -eq 5 -and
        @($navigationCases | Where-Object { $_.result -eq 'FAIL' }).Count -eq 0) {
        'PASS (UIA active document observed; paint latency NOT measured)'
    } else { 'FAIL: navigation or active document not observed' }
}
$focusNames = @()
if ($ExerciseKeyboard) {
    try {
        if (-not [Ux18Win32]::SetForegroundWindow($process.MainWindowHandle)) {
            throw 'Cannot foreground window'
        }
        for ($k = 0; $k -lt 8; $k++) {
            [System.Windows.Forms.SendKeys]::SendWait('{TAB}')
            Start-Sleep -Milliseconds 70
            $focused = [System.Windows.Automation.AutomationElement]::FocusedElement
            $focusNames += $(if ($null -eq $focused) {'NotAvailable'} else {Safe-UiName $focused.Current.Name})
        }
        [System.Windows.Forms.SendKeys]::SendWait('+{TAB}')
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        $observed.keyboardFocusSample = 'OBSERVED: focus names captured; full traversal and order require manual review'
    } catch { $observed.keyboardFocusSample = 'FAIL: ' + $_.Exception.Message }
}
$tree = ControlView-Count
$shotSha = 'NotRun'
$shotFile = 'NotRun'
if ($CaptureScreenshot) {
    if ([Ux18Win32]::GetForegroundWindow() -ne $process.MainWindowHandle) {
        $null = [Ux18Win32]::SetForegroundWindow($process.MainWindowHandle)
        Start-Sleep -Milliseconds 150
    }
    if ([Ux18Win32]::GetForegroundWindow() -ne $process.MainWindowHandle) {
        throw 'Refused screenshot: Studio is not the foreground window (occlusion risk).'
    }
    $rect = $script:window.Current.BoundingRectangle
    if ($rect.Width -le 0 -or $rect.Height -le 0 -or
        $rect.Width -gt 7680 -or $rect.Height -gt 4320 -or
        $rect.Width * $rect.Height -gt 16777216) {
        $observed.screenshot = 'FAIL: invalid or unbounded window rectangle'
    } else {
        $png = Join-Path $OutputDirectory ($reportName + '.png')
        $bitmap = [System.Drawing.Bitmap]::new([int]$rect.Width, [int]$rect.Height)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.CopyFromScreen([int]$rect.X, [int]$rect.Y, 0, 0, $bitmap.Size)
            $bitmap.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
            $shotSha = (Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash
            $shotFile = [IO.Path]::GetFileName($png)
            $observed.screenshot = 'PASS (raw screenshot only; not a baseline comparison)'
        } finally { $graphics.Dispose(); $bitmap.Dispose() }
    }
}
$process.Refresh()
$after = [ordered]@{ rssBytes = [long]$process.WorkingSet64;
    privateBytes = [long]$process.PrivateMemorySize64 }
$result = [ordered]@{
    schemaVersion = 1; class = 'Windows UI observation, NOT engineering evidence'
    processSelectedByCaller = $true; utc = [DateTime]::UtcNow.ToString('o')
    processId = $ProcessId; processImageName = [IO.Path]::GetFileName($exePath)
    windowTitle = Safe-UiName $script:window.Current.Name
    fixtureScenarioDeclared = $Scenario; themeDeclared = $Theme
    scenarioBasis = 'Operator-declared; only NoProject checks for the exact No project label'
    osHighContrastObserved = $contrast
    dpiPercentExpected = $ExpectedDpiPercent; dpiPercentObserved = $actualDpi
    windowsVersion = $os.Version; windowsBuild = $os.BuildNumber
    reactorPackagePinned = $reactor; windowsAppSdkPackagePinned = $appSdk
    studioExecutableSha256 = $exeHash
    studioAssemblySha256 = $assemblyHash
    gpuNames = $gpu; textScalePercent = $textScale
    memoryBefore = $before; memoryAfter = $after; realizedUiaSample = $tree
    uiaInvokeOnlyMs = [ordered]@{ count = $latencies.Count;
        p50 = Percentile ($latencies.ToArray()) 0.5;
        p95 = Percentile ($latencies.ToArray()) 0.95 }
    keyboardFocusNames = $focusNames
    navigationCases = $navigationCases
    screenshotSha256 = $shotSha; screenshotFileName = $shotFile
    checks = $observed
    limitations = @('No ETW input-to-paint measurement','UIA ControlView count != XAML realized element count',
        'Declared theme and fixture case need operator confirmation','No independent proof is tested',
        'Native picker and Narrator require separate human observation')
}
$result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $reportPath -Encoding UTF8
Write-Host "UX18 UIA report: $reportPath"
Write-Host "Observed DPI $actualDpi% / expected $ExpectedDpiPercent%; screenshot: $($observed.screenshot)"
if (@($observed.Values | Where-Object { $_ -match '^FAIL' }).Count -gt 0) { exit 1 }
