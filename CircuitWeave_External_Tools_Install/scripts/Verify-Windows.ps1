<# Verify SHA-pinned installed archive receipts and source checkouts. #>
[CmdletBinding()]
param([switch]$Probe, [string]$Destination)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Destination)) {
    $desktop = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
    $Destination = Join-Path $desktop 'CircuitWeave ExTool'
}
& (Join-Path $PSScriptRoot 'Install-Windows.ps1') -Verify -Probe:$Probe -Destination $Destination
