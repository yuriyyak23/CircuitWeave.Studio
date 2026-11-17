using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.Model;

/// <summary>
/// Compatibility path locator. The returned path is NOT an authorization to open it:
/// another process can replace a component between validation and File.Open.
/// Prefer StudioSecureArtifactReader for security-sensitive consumers.
/// </summary>
public sealed class WorkspaceArtifactLocator : IStudioArtifactLocator
{
    public string ResolveExistingPath(string projectDirectory, StudioArtifactReference artifact)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        string root = ArtifactPathPolicy.GetWorkspaceRoot(projectDirectory);
        string[] segments = ArtifactPathPolicy.ParseRelativePath(artifact.RelativePath);
        string path = Path.GetFullPath(Path.Combine(root, Path.Combine(segments)));
        string prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (!path.StartsWith(prefix, comparison) || !File.Exists(path))
            throw new InvalidDataException("Artifact path escapes workspace or does not exist.");

        string current = root;
        foreach (string segment in segments)
        {
            // Refuse Windows case aliases; otherwise two manifests can name the same file
            // differently. Linux is case-sensitive and uses the exact segment with openat2.
            if (OperatingSystem.IsWindows() &&
                !Directory.EnumerateFileSystemEntries(current).Any(entry =>
                    string.Equals(Path.GetFileName(entry), segment, StringComparison.Ordinal)))
                throw new InvalidDataException("Non-canonical artifact path casing.");

            current = Path.Combine(current, segment);
            FileAttributes attrs = File.GetAttributes(current);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Artifact path traverses a link or junction.");
        }
        if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
            throw new InvalidDataException("Artifact must be a regular file.");
        return path;
    }

    /// <summary>
    /// Refuse lexical aliases (including slash/case variants), even when the
    /// workspace is later opened on a case-insensitive filesystem.
    /// </summary>
    public static void EnsureNoPathCollisions(IEnumerable<StudioArtifactReference> artifacts)
        => ArtifactPathPolicy.EnsureNoPathCollisions(artifacts);
}
