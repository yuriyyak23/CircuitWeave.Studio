using System.Text;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Model.SecureArtifacts;

/// <summary>
/// OS-independent lexical checks shared by the legacy locator and the secure reader.
/// Neither normalization nor File.GetAttributes alone provides TOCTOU protection.
/// </summary>
internal static class ArtifactPathPolicy
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    internal static string GetWorkspaceRoot(string projectDirectory)
    {
        if (string.IsNullOrWhiteSpace(projectDirectory) ||
            !Path.IsPathFullyQualified(projectDirectory) ||
            (OperatingSystem.IsWindows() &&
             (projectDirectory.StartsWith(@"\\?\", StringComparison.Ordinal) ||
              projectDirectory.StartsWith(@"\\.\", StringComparison.Ordinal))) ||
            (!OperatingSystem.IsWindows() && projectDirectory.StartsWith("//", StringComparison.Ordinal)) ||
            !Directory.Exists(projectDirectory))
            throw new ArgumentException("An existing fully-qualified non-device workspace is required.",
                nameof(projectDirectory));

        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDirectory));
        for (DirectoryInfo? ancestor = new(root); ancestor is not null; ancestor = ancestor.Parent)
        {
            if ((ancestor.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Workspace has a linked/junction ancestor.");
        }
        return root;
    }

    internal static string[] ParseRelativePath(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Length > 4096 ||
            relativePath[0] is '/' or '\\' || Path.IsPathRooted(relativePath))
            throw new InvalidDataException("Artifact must use a bounded relative path.");

        // Treat both separator forms as separators, including on Unix. A literal
        // backslash filename is deliberately not addressable via this contract.
        string[] segments = relativePath.Split(['/', '\\'], StringSplitOptions.None);
        foreach (string segment in segments)
        {
            if (segment is "" or "." or ".." || segment.Length > 255 ||
                segment.EndsWith(' ') || segment.EndsWith('.') ||
                segment.Any(c => char.IsControl(c) || c is ':' or '<' or '>' or '"' or
                                   '|' or '?' or '*'))
                throw new InvalidDataException("Artifact contains an ambiguous or unsafe path segment.");

            // Managed UTF-16 may contain lone surrogates. Native Linux openat2
            // receives UTF-8 paths, so prohibit lossy marshaling that could
            // address a different on-disk name from the supplied metadata.
            try { _ = StrictUtf8.GetByteCount(segment); }
            catch (EncoderFallbackException ex)
            {
                throw new InvalidDataException("Artifact path contains malformed Unicode.", ex);
            }

            // Windows device aliases also apply to names with extensions.
            string baseName = segment.Split('.')[0].ToUpperInvariant();
            if (baseName is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                (baseName.Length == 4 &&
                 (baseName.StartsWith("COM", StringComparison.Ordinal) ||
                  baseName.StartsWith("LPT", StringComparison.Ordinal)) &&
                 (baseName[3] is >= '1' and <= '9' or '¹' or '²' or '³')))
                throw new InvalidDataException("Reserved Windows device name in artifact path.");
        }

        if (string.Equals(segments[0], "snapshots", StringComparison.OrdinalIgnoreCase))
        {
            if (segments[0] != "snapshots" || segments.Length < 3 ||
                segments[1].Length != 64 || !segments[1].All(Uri.IsHexDigit))
                throw new InvalidDataException("Snapshot must use snapshots/<sha256>/file.");
        }
        return segments;
    }

    internal static void EnsureNoPathCollisions(IEnumerable<StudioArtifactReference> artifacts)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (StudioArtifactReference artifact in artifacts)
        {
            ArgumentNullException.ThrowIfNull(artifact);
            // Normalization-insensitive filesystems may alias decomposed NFC/NFD
            // spellings even when their raw codepoints differ. Normalization is
            // for duplicate detection only: never rewrite the path that is opened.
            string normalized = string.Join('/',
                ParseRelativePath(artifact.RelativePath).Select(s => s.Normalize(NormalizationForm.FormC)));
            if (!paths.Add(normalized))
                throw new InvalidDataException("Artifact paths collide after normalization.");
        }
    }
}
