# EXT15 unsigned UIv2 candidate: no application restart capability is claimed.
# Remove only the root optional WinAppSDK restart helper from disposable publish
# staging, after joining the restored win-x64 package inventory to exact bytes.
# This does not admit any extra executable to the archive.
# Read the single literal, unconditional UIv2 PackageReference. Fail closed if
# the project changes to a different versioning mechanism; do not infer a pin
# from the restored cache or silently accept whatever version was restored.
function Get-EXT15WindowsAppSdkPin {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ProjectPath)
    [xml]$project = Get-Content -LiteralPath $ProjectPath -Raw
    $refs = @($project.SelectNodes('/Project/ItemGroup/PackageReference') |
        Where-Object { $_.GetAttribute('Include') -ieq 'Microsoft.WindowsAppSDK' })
    if ($refs.Count -ne 1 -or $refs[0].HasAttribute('Condition') -or
        $refs[0].ParentNode.HasAttribute('Condition') -or
        $refs[0].HasAttribute('Update') -or $refs[0].HasAttribute('VersionOverride') -or
        $null -ne $refs[0].SelectSingleNode('Version|VersionOverride')) {
        throw 'EXT15 requires one unconditional literal WindowsAppSDK PackageReference.'
    }
    $pin = $refs[0].GetAttribute('Version')
    if ($pin -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+\z') {
        throw 'EXT15 requires an exact literal WindowsAppSDK version.'
    }
    return $pin
}

function Remove-EXT15OptionalRestartAgent {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Stage,
        [Parameter(Mandatory)][string]$AssetsPath,
        [Parameter(Mandatory)][ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')][string]$WindowsAppSdkPin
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
    $metaKeys = @($target.Keys | Where-Object { $_ -like 'Microsoft.WindowsAppSDK/*' })
    if ($metaKeys.Count -ne 1 -or $metaKeys[0] -cne "Microsoft.WindowsAppSDK/$WindowsAppSdkPin") {
        throw "EXT15 optional restart helper requires the exact pinned WindowsAppSDK $WindowsAppSdkPin target."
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

# The unsigned candidate does not claim .NET runtime crash-dump collection.
# Only the root createdump.exe from the exact restored .NET 11 win-x64
# runtime pack may be omitted. This is local inventory/byte identity, not
# package authenticity or authorization to admit other executables.
function Remove-EXT15OptionalCreateDump {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Stage,
        [Parameter(Mandatory)][string]$AssetsPath
    )
    $ErrorActionPreference = 'Stop'
    $candidate = Join-Path $Stage 'createdump.exe'
    if (-not (Test-Path -LiteralPath $candidate)) { return }

    $file = Get-Item -LiteralPath $candidate -Force
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $file.Length -le 0 -or $file.Length -gt 32MB) {
        throw 'EXT15 optional crash-dump helper is not a bounded regular file.'
    }
    $assetsFile = Get-Item -LiteralPath $AssetsPath -Force
    if ($assetsFile.PSIsContainer -or ($assetsFile.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $assetsFile.Length -le 0 -or $assetsFile.Length -gt 64MB) {
        throw 'EXT15 restore inventory is not a bounded regular file.'
    }
    $assets = Get-Content -LiteralPath $AssetsPath -Raw | ConvertFrom-Json -AsHashtable
    $targetKeys = @($assets['targets'].Keys | Where-Object { $_ -clike 'net11.0-windows*/win-x64' })
    if ($targetKeys.Count -ne 1 -or
        @($assets['targets'].Keys | Where-Object { $_ -clike '*/win-x64' }).Count -ne 1) {
        throw 'EXT15 crash-dump helper requires one restored .NET 11 Windows win-x64 target.'
    }
    $frameworkName = $targetKeys[0].Substring(0, $targetKeys[0].LastIndexOf('/'))
    $frameworks = $assets['project']['frameworks']
    $frameworkKeys = @($frameworks.Keys | Where-Object {
        $_ -ceq $frameworkName -or $frameworks[$_]['targetAlias'] -ceq $frameworkName
    })
    if ($frameworkKeys.Count -ne 1) {
        throw 'EXT15 crash-dump helper requires one matching restored framework.'
    }

    $packName = 'Microsoft.NETCore.App.Runtime.win-x64'
    $dependencies = @($frameworks[$frameworkKeys[0]]['downloadDependencies'] |
        Where-Object { $null -ne $_ -and $_['name'] -ceq $packName })
    # Runtime packs are SDK download dependencies, not ordinary NuGet libraries.
    # Require an exact closed range and a .NET 11 servicing version; never scan
    # arbitrary installed SDK directories or select a convenient cache version.
    if ($dependencies.Count -ne 1 -or
        $dependencies[0]['version'] -cnotmatch '\A\[(11\.0\.[0-9]{1,6})(?:,\s*\1)?\]\z') {
        throw 'EXT15 crash-dump helper requires one exact restored .NET runtime-pack version; no file removed.'
    }
    $version = $Matches[1]
    $relative = 'runtimes/win-x64/native/createdump.exe'
    $candidateSha = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash
    $joins = @()
    foreach ($folder in $assets['packageFolders'].Keys) {
        if (-not [IO.Path]::IsPathFullyQualified($folder)) { continue }
        $pack = Join-Path (Join-Path $folder $packName.ToLowerInvariant()) $version
        $runtimeListPath = Join-Path $pack 'data/RuntimeList.xml'
        $restored = Join-Path $pack $relative
        if (-not (Test-Path -LiteralPath $runtimeListPath -PathType Leaf) -or
            -not (Test-Path -LiteralPath $restored -PathType Leaf)) { continue }
        $runtimeList = Get-Item -LiteralPath $runtimeListPath -Force
        $source = Get-Item -LiteralPath $restored -Force
        if (($runtimeList.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $runtimeList.Length -le 0 -or $runtimeList.Length -gt 4MB -or
            ($source.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $source.Length -ne $file.Length) { continue }

        # Parse only bounded runtime-pack metadata; no DTD or external resolution.
        $settings = [System.Xml.XmlReaderSettings]::new()
        $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
        $settings.XmlResolver = $null
        $settings.MaxCharactersInDocument = 4MB
        $reader = [System.Xml.XmlReader]::Create($runtimeList.FullName, $settings)
        try {
            $document = [System.Xml.XmlDocument]::new()
            $document.XmlResolver = $null
            $document.Load($reader)
        }
        finally { $reader.Dispose() }
        $rows = @($document.SelectNodes('/FileList/File') | Where-Object {
            $_.GetAttribute('Path') -ceq $relative
        })
        if ($rows.Count -ne 1 -or $rows[0].GetAttribute('Type') -cne 'Native') { continue }
        if ((Get-FileHash -LiteralPath $restored -Algorithm SHA256).Hash -ceq $candidateSha) {
            $joins += $restored
        }
    }
    if ($joins.Count -ne 1) {
        throw 'EXT15 crash-dump helper does not match exactly one restored runtime-pack native asset; no file removed.'
    }

    # The script owns a fresh staging directory; no guarantee against hostile
    # concurrent modifications by the same OS user is claimed.
    $current = Get-Item -LiteralPath $candidate -Force
    if ($current.PSIsContainer -or ($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $current.Length -ne $file.Length -or
        (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -cne $candidateSha) {
        throw 'EXT15 crash-dump helper changed during selection.'
    }
    Remove-Item -LiteralPath $candidate
    if (Test-Path -LiteralPath $candidate) { throw 'EXT15 crash-dump helper removal failed.' }
    Write-Output "EXT15_OPTIONAL_RUNTIME_OMITTED: createdump.exe; package=$packName/$version; asset=$relative; bytes=$($file.Length); sha256=$candidateSha; feature=runtime-crash-dump"
}
