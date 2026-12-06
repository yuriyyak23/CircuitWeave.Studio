# EXT15 unsigned UIv2 candidate: no application restart capability is claimed.
# Remove only the root optional WinAppSDK restart helper from disposable publish
# staging, after joining the restored win-x64 package inventory to exact bytes.
# This does not admit any extra executable to the archive.
function Remove-EXT15OptionalRestartAgent {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Stage,
        [Parameter(Mandatory)][string]$AssetsPath
    )
    $ErrorActionPreference = 'Stop'
    $candidate = Join-Path $Stage 'RestartAgent.exe'
    if (-not (Test-Path -LiteralPath $candidate)) { return }

    $file = Get-Item -LiteralPath $candidate -Force
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $file.Length -le 0 -or $file.Length -gt 32MB) {
        throw 'EXT15 optional restart helper is not a bounded regular file.'
    }
    $assetsFile = Get-Item -LiteralPath $AssetsPath
    if ($assetsFile.PSIsContainer -or ($assetsFile.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $assetsFile.Length -gt 64MB) {
        throw 'EXT15 restore inventory is not a bounded regular file.'
    }
    $assets = Get-Content -LiteralPath $AssetsPath -Raw | ConvertFrom-Json -AsHashtable
    # Require the actual pinned meta-package and a single win-x64 target.
    $targetKeys = @($assets.targets.Keys | Where-Object { $_ -clike '*/win-x64' })
    if ($targetKeys.Count -ne 1) { throw 'EXT15 requires one restored win-x64 target.' }
    $target = $assets.targets[$targetKeys[0]]
    if (-not $target.Contains('Microsoft.WindowsAppSDK/2.7.0')) {
        throw 'EXT15 optional restart helper requires the pinned WindowsAppSDK 2.7.0 target.'
    }
    $allowedPaths = @(
        'runtimes-framework/win-x64/native/RestartAgent.exe',
        'runtimes/win-x64/native/RestartAgent.exe',
        'runtimes/win10-x64/native/RestartAgent.exe'
    )
    $candidateSha = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash
    $joins = @()
    foreach ($key in $target.Keys) {
        # The source package must be the SDK meta-package or its Foundation
        # component, not an arbitrary transitive package or arbitrary filename.
        if ($key -notmatch '^(Microsoft\.WindowsAppSDK|Microsoft\.WindowsAppSDK\.Foundation)/[0-9][A-Za-z0-9.+-]*$') { continue }
        $library = $assets.libraries[$key]
        if ($null -eq $library -or $library.type -cne 'package' -or
            $library.path -cne $key.ToLowerInvariant()) { continue }
        foreach ($relative in $allowedPaths) {
            if ($library.files -cnotcontains $relative) { continue }
            foreach ($folder in $assets.packageFolders.Keys) {
                if (-not [IO.Path]::IsPathFullyQualified($folder)) { continue }
                $restored = Join-Path (Join-Path $folder $library.path) $relative
                if (-not (Test-Path -LiteralPath $restored -PathType Leaf)) { continue }
                $source = Get-Item -LiteralPath $restored -Force
                if (($source.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    $source.Length -ne $file.Length) { continue }
                $sha = (Get-FileHash -LiteralPath $restored -Algorithm SHA256).Hash
                if ($sha -ceq $candidateSha) {
                    $joins += [pscustomobject]@{ Package = $key; Asset = $relative }
                }
            }
        }
    }
    $packages = @($joins | Select-Object -ExpandProperty Package -Unique)
    if ($packages.Count -ne 1) {
        throw 'EXT15 restart helper does not match exactly one approved restored SDK package identity; no file removed.'
    }
    # Recheck the staged bytes immediately before deletion. This is a trusted
    # local staging directory, not protection against same-user concurrent edits.
    if ((Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -cne $candidateSha) {
        throw 'EXT15 restart helper changed during selection.'
    }
    foreach ($join in $joins | Sort-Object Package, Asset -Unique) {
        Write-Output "EXT15_OPTIONAL_RUNTIME_OMITTED: RestartAgent.exe; package=$($join.Package); asset=$($join.Asset); bytes=$($file.Length); sha256=$candidateSha; feature=AppInstance.Restart"
    }
    Remove-Item -LiteralPath $candidate
    if (Test-Path -LiteralPath $candidate) { throw 'EXT15 restart helper removal failed.' }
}
