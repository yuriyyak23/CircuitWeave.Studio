function Get-ContainedFullPath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$Description,
        [Parameter(DontShow = $true)][scriptblock]$AttributeProbe
    )

    $fullRoot = [IO.Path]::GetFullPath($Root)
    $candidatePath = if ([IO.Path]::IsPathRooted($Path)) { $Path } else { Join-Path $fullRoot $Path }
    $fullPath = [IO.Path]::GetFullPath($candidatePath)
    $separator = [IO.Path]::DirectorySeparatorChar
    $alternateSeparator = [IO.Path]::AltDirectorySeparatorChar
    $rootWithoutTrailingSeparator = $fullRoot.TrimEnd($separator, $alternateSeparator)
    $pathWithoutTrailingSeparator = $fullPath.TrimEnd($separator, $alternateSeparator)
    $rootPrefix = $rootWithoutTrailingSeparator + $separator

    $isRoot = [string]::Equals(
        $pathWithoutTrailingSeparator,
        $rootWithoutTrailingSeparator,
        [StringComparison]::OrdinalIgnoreCase
    )
    $isDescendant = $fullPath.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)
    if (-not ($isRoot -or $isDescendant)) {
        throw "$Description escapes its allowed root: $Path"
    }

    $relativePath = if ($isRoot) { '' } else { $fullPath.Substring($rootPrefix.Length) }
    $components = @($relativePath.Split([char[]]@($separator, $alternateSeparator), [StringSplitOptions]::RemoveEmptyEntries))
    $currentPath = $fullRoot
    $pathsToCheck = @($currentPath)
    foreach ($component in $components) {
        $currentPath = Join-Path $currentPath $component
        $pathsToCheck += $currentPath
    }

    foreach ($componentPath in $pathsToCheck) {
        $attributes = $null
        if ($null -ne $AttributeProbe) {
            $attributes = & $AttributeProbe $componentPath
        }
        else {
            try {
                $attributes = [IO.File]::GetAttributes($componentPath)
            }
            catch [IO.FileNotFoundException] { }
            catch [IO.DirectoryNotFoundException] { }
        }

        if ($null -ne $attributes -and (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)) {
            throw "$Description crosses a reparse point: $componentPath"
        }
    }

    return $fullPath
}
