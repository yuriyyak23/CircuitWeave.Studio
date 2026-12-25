[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedRomSha256,
    [ValidateRange(1, 10000000)][int]$MaxEdges = 100000,
    [ValidateRange(0, 65535)][int]$LoadAddress = 0,
    [ValidateRange(0, 65535)][int]$InitialPc = 0,
    [string]$PortReadsPath,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedPortReadsSha256,
    [ValidateSet('Clocked', 'Managed')][string]$ExecutionModel = 'Clocked',
    [ValidateRange(1, 10000000)][int]$MaxSteps = 512,
    [ValidateRange(0, 65535)][int]$InitialAF = 0,
    [ValidateRange(0, 65535)][int]$InitialBC = 0,
    [ValidateRange(0, 65535)][int]$InitialDE = 0,
    [ValidateRange(0, 65535)][int]$InitialHL = 0,
    [ValidateRange(0, 65535)][int]$InitialSP = 0
)
$ErrorActionPreference = 'Stop'
$romFile = (Resolve-Path -LiteralPath $RomPath).Path
if (-not [System.IO.File]::Exists($romFile)) { throw 'ROM must be a file.' }
$stream = [System.IO.File]::OpenRead($romFile)
try {
    $length = $stream.Length
    if ($length -lt 1 -or $length -gt (65536 - $LoadAddress)) {
        throw 'ROM must fit in the 64 KiB address space at LoadAddress.'
    }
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
$portReadsArg = '-'
$portReadsShaArg = '-'
if ([string]::IsNullOrWhiteSpace($PortReadsPath) -xor [string]::IsNullOrWhiteSpace($ExpectedPortReadsSha256)) {
    throw 'PortReadsPath and ExpectedPortReadsSha256 must be supplied together.'
}
if (-not [string]::IsNullOrWhiteSpace($PortReadsPath)) {
    $portReadsFile = (Resolve-Path -LiteralPath $PortReadsPath).Path
    if (-not [System.IO.File]::Exists($portReadsFile)) { throw 'Port read trace must be a file.' }
    $actualPortReadsSha = (Get-FileHash -LiteralPath $portReadsFile -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualPortReadsSha -ne $ExpectedPortReadsSha256.ToLowerInvariant()) { throw 'Port read trace SHA-256 mismatch.' }
    $portReadsArg = $portReadsFile
    $portReadsShaArg = $actualPortReadsSha
}
$runner = Join-Path $PSScriptRoot 'Run-Actual8080-Clocked.fsx'
if (-not [System.IO.File]::Exists($runner)) { throw 'Clocked runner entry is missing.' }
$hasInitialState = $InitialAF -ne 0 -or $InitialBC -ne 0 -or $InitialDE -ne 0 -or $InitialHL -ne 0 -or $InitialSP -ne 0
if ($ExecutionModel -eq 'Clocked' -and $hasInitialState) {
    throw 'Clocked execution does not accept a nonzero initial architectural state.'
}
$runnerArguments = @($romFile, $actualSha, $MaxEdges, $LoadAddress, $InitialPc, $portReadsArg, $portReadsShaArg, $ExecutionModel.ToLowerInvariant(), $MaxSteps)
if ($hasInitialState) {
    $runnerArguments += @($InitialAF, $InitialBC, $InitialDE, $InitialHL, $InitialSP)
}
$dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
& $dotnet fsi --quiet --exec $runner -- @runnerArguments
if ($LASTEXITCODE -ne 0) { throw "Clocked runner exit $LASTEXITCODE." }
