param(
    [Parameter(Mandatory)][string]$RuntimeDirectory,
    [Parameter(Mandatory)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($RuntimeDirectory).TrimEnd([IO.Path]::DirectorySeparatorChar)
$destination = [IO.Path]::GetFullPath($OutputPath)
if (-not [IO.Directory]::Exists($root)) { throw 'Runtime directory does not exist.' }
if ([IO.File]::Exists($destination) -or [IO.Directory]::Exists($destination)) { throw 'Output exists; refusing overwrite.' }
for ($item = [IO.DirectoryInfo]::new($root); $null -ne $item; $item = $item.Parent) {
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Linked path refused: $($item.FullName)" }
}
$pending = [Collections.Generic.Stack[string]]::new()
$pending.Push($root)
$files = [Collections.Generic.List[object]]::new()
[long]$total = 0
while ($pending.Count -gt 0) {
    foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($pending.Pop())) {
        $attr = [IO.File]::GetAttributes($entry)
        if (($attr -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Linked entry refused: $entry" }
        if (($attr -band [IO.FileAttributes]::Directory) -ne 0) { $pending.Push($entry); continue }
        $relative = [IO.Path]::GetRelativePath($root, $entry).Replace('\', '/')
        if ($relative -notmatch '\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z' -or @($relative.Split('/') | Where-Object { $_ -in @('.', '..') }).Count) { throw "Invalid path: $relative" }
        $length = ([IO.FileInfo]::new($entry)).Length
        if ($length -gt 64MB -or ($total += $length) -gt 256MB -or $files.Count -ge 1024) { throw 'Runtime exceeds its bounds.' }
        $files.Add([ordered]@{ path = $relative; length = $length; sha256 = (Get-FileHash -LiteralPath $entry -Algorithm SHA256).Hash })
    }
}
if (-not ($files | Where-Object { $_.path -ceq 'HardwareBridge.Intel8080.AddMlir' })) { throw 'Bridge entrypoint is absent.' }
$lock = [ordered]@{ schema = 'studio.intel8080-bridge-runtime-lock/v1'; entrypoint = 'HardwareBridge.Intel8080.AddMlir'; files = @($files | Sort-Object path) }
$json = $lock | ConvertTo-Json -Depth 5
$stream = [IO.FileStream]::new($destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try {
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes($json + "`n")
    $stream.Write($bytes, 0, $bytes.Length)
    $stream.Flush($true)
} finally { $stream.Dispose() }
Write-Output ("Lock SHA-256: " + (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash + ' · files: ' + $files.Count)
