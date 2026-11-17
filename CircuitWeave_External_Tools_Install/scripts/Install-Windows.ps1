<#
.SYNOPSIS
Install or plan external CircuitWeave tools on Windows 10/11 using SHA-pinned archives.
.DESCRIPTION
Does not modify PATH, run Studio or install tools on project-open. Requires Python 3.12+.
#>
[CmdletBinding()]
param(
    [ValidateSet('core','ip','viewers','catalog','all')][string]$Profile = 'core',
    [switch]$Install,
    [switch]$Verify,
    [switch]$Probe,
    [switch]$BuildSource,
    [switch]$Catalog,
    # The default is resolved after parameter binding because $PSScriptRoot is
    # not available while PowerShell evaluates parameter default expressions.
    [string]$Destination
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Destination)) {
    $desktop = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
    $Destination = Join-Path $desktop 'CircuitWeave ExTool'
}
$scriptFile = Join-Path $PSScriptRoot 'install.py'
if (!(Test-Path -LiteralPath $scriptFile)) { throw "Missing $scriptFile" }
$python = @(if (Get-Command py -ErrorAction SilentlyContinue) { 'py'; '-3' }
            elseif (Get-Command python -ErrorAction SilentlyContinue) { 'python' }
            else { throw 'Python 3.12+ required. Install Python separately before running this script.' })
$argv = @($scriptFile, '--profile', $Profile, '--dest', $Destination)
if ($Install) { $argv += '--execute' }
if ($Verify) { $argv += '--verify' }
if ($Probe) { $argv += '--probe' }
if ($BuildSource) { $argv += '--build-source' }
if ($Catalog) { $argv += '--catalog' }
$command = $python[0]
$prefix = @()
if ($python.Count -gt 1) { $prefix = @($python | Select-Object -Skip 1) }
& $command @prefix @argv
if ($LASTEXITCODE -ne 0) { throw "External tool bootstrap failed: exit code $LASTEXITCODE" }
