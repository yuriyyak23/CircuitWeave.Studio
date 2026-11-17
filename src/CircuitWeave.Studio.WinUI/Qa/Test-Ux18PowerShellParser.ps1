#requires -Version 5.1
# Local parse-only regression. Never invokes the Windows UI harness or a tool.
[CmdletBinding()] param()
$ErrorActionPreference = 'Stop'
$scriptFiles = @(
    'Invoke-Ux18WindowsQa.ps1',
    'Compare-Ux18Screenshots.ps1',
    'Get-Ux18CaptureMatrix.ps1',
    'Test-Ux18FixtureContract.ps1'
)
foreach ($name in $scriptFiles) {
    $path = Join-Path $PSScriptRoot $name
    $tokens = $null
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile(
        $path, [ref]$tokens, [ref]$errors)
    if ($null -ne $errors -and $errors.Count -ne 0) {
        foreach ($failure in $errors) {
            Write-Error ("$name line $($failure.Extent.StartLineNumber): " + $failure.Message)
        }
        throw "FAIL: PowerShell parse errors in $name"
    }
    Write-Output "PASS parse $name"
}
Write-Output 'PowerShell parser PASS; runtime/UIA/Narrator are separately NotRun.'
