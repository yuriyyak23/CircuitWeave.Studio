namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>File-system policy for saving only new sanitized Graphviz candidates.</summary>
internal static class GraphvizCandidateExportPolicy
{
    internal static bool IsSafeDestination(string destination, string? projectManifest)
    {
        try
        {
            string path = Path.GetFullPath(destination);
            if (!string.Equals(Path.GetExtension(path), ".svg", StringComparison.OrdinalIgnoreCase) ||
                HasReparseComponent(path, leafIsFile: true))
                return false;

            if (string.IsNullOrWhiteSpace(projectManifest)) return true;
            string manifest = Path.GetFullPath(projectManifest);
            // Refuse project paths containing junctions/symlinks instead of relying
            // on lexical containment across aliases.
            if (HasReparseComponent(manifest, leafIsFile: true)) return false;
            string? root = Path.GetDirectoryName(manifest);
            if (string.IsNullOrWhiteSpace(root)) return false;
            string relative = Path.GetRelativePath(root, path);
            return Path.IsPathRooted(relative) || relative == ".." ||
                relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or
            System.Security.SecurityException or NotSupportedException)
        { return false; }
    }

    private static bool HasReparseComponent(string path, bool leafIsFile)
    {
        string current = Path.GetFullPath(path);
        if (leafIsFile)
        {
            if (File.Exists(current) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                return true;
            current = Path.GetDirectoryName(current)
                ?? throw new InvalidDataException("Path has no parent directory.");
        }
        while (true)
        {
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                (attributes & FileAttributes.Directory) == 0)
                return true;
            string? parent = Path.GetDirectoryName(current);
            if (parent is null || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                return false;
            current = parent;
        }
    }
}
