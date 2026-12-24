[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedRomSha256,
    [ValidateRange(1, 10000000)][int]$MaxEdges = 100000
)
$ErrorActionPreference = 'Stop'
$romFile = (Resolve-Path -LiteralPath $RomPath).Path
if (-not [System.IO.File]::Exists($romFile)) { throw 'ROM must be a file.' }
$stream = [System.IO.File]::OpenRead($romFile)
try {
    $length = $stream.Length
    if ($length -lt 1 -or $length -gt 65536) { throw 'ROM must contain 1 to 65536 bytes.' }
    $rom = [byte[]]::new([int]$length)
    $offset = 0
    while ($offset -lt $rom.Length) {
        $read = $stream.Read($rom, $offset, $rom.Length - $offset)
        if ($read -eq 0) { throw 'ROM ended before its declared length.' }
        $offset += $read
    }
    if ($stream.ReadByte() -ne -1) { throw 'ROM length changed while reading.' }
} finally {
    $stream.Dispose()
}
$sha = [System.Security.Cryptography.SHA256]::Create()
try { $actualSha = [System.BitConverter]::ToString($sha.ComputeHash($rom)).Replace('-', '').ToLowerInvariant() }
finally { $sha.Dispose() }
if ($actualSha -ne $ExpectedRomSha256.ToLowerInvariant()) { throw 'ROM SHA-256 mismatch.' }
$dll = Join-Path $PSScriptRoot 'source/emu8080.Core/bin/Release/net11.0/emu8080.Core.dll'
if (-not [System.IO.File]::Exists($dll)) { throw 'Build emu8080.Core in Release with --no-restore first.' }
Add-Type -Path $dll
$result = [emu8080.Core.ClockedCpuExecution]::Run($rom, $MaxEdges)
$result | ConvertTo-Json -Depth 5
