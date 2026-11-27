using System.Collections.Immutable;

namespace CircuitWeave.Studio.SourceExport;

/// <summary>Explicitly approved local read roots for passive discovery. Creating this object
/// does not grant consent; callers must obtain it before broadening the input directory.</summary>
public sealed class WorkspaceScope
{
    private static readonly StringComparer Paths = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public WorkspaceScope(string workspaceRoot, IEnumerable<string>? additionalRoots = null)
    {
        WorkspaceRoot = NormalizeRoot(workspaceRoot);
        ApprovedRoots = (additionalRoots ?? []).Prepend(WorkspaceRoot).Select(NormalizeRoot)
            .Distinct(Paths).ToImmutableArray();
    }

    public string WorkspaceRoot { get; }
    public ImmutableArray<string> ApprovedRoots { get; }

    private static string NormalizeRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A workspace root is required.", nameof(path));
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException(full);
        if (new DriveInfo(Path.GetPathRoot(full)!).DriveType != DriveType.Fixed)
            throw new InvalidDataException("Only fixed local read roots are supported.");
        for (string? p = full; p is not null; p = Path.GetDirectoryName(p))
            if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked read root refused: " + p);
        return full;
    }

    internal bool Contains(string path) => ApprovedRoots.Any(root =>
        Paths.Equals(root, path) || path.StartsWith(Path.EndsInDirectorySeparator(root)
            ? root : root + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
}

/// <summary>Reference denied before reading it. Paths are intended for local display only.</summary>
public sealed class WorkspaceScopeException : IOException
{
    internal WorkspaceScopeException(string referringProject, string originalReference,
        string resolvedPath, ImmutableArray<string> approvedRoots)
        : base("Reference is outside approved workspace roots. Choose a workspace root or explicitly approve an additional directory.")
    { ReferringProject = referringProject; OriginalReference = originalReference;
      ResolvedPath = resolvedPath; ApprovedRoots = approvedRoots; }
    public string Code => "CWSE1001";
    public string ReferringProject { get; }
    public string OriginalReference { get; }
    public string ResolvedPath { get; }
    public ImmutableArray<string> ApprovedRoots { get; }
    public string Reason => "Reference is outside approved read roots.";
    public string SuggestedAction => "Choose a workspace root or explicitly approve an additional directory, then retry.";
}
