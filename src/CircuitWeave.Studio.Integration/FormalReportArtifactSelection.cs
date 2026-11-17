using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Explicit handoff of one manifest-bound formal report to the inert report reader.</summary>
public sealed record StudioFormalReportArtifactSelection(string ProjectId, long SnapshotRevision,
    string ArtifactId, string AbsolutePath, string Sha256, long ByteLength, string ToolId)
{
    public static StudioFormalReportArtifactSelection Capture(StudioWorkspaceSession workspace,
        StudioFormalRunCandidate candidate, long snapshotRevision, string? warning)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(candidate);
        if (warning is not null || workspace.FormalRunCandidates?.Contains(candidate) != true)
            throw new InvalidDataException("Formal report candidate is stale or not part of the active workspace snapshot.");
        StudioArtifactInspection[] matches = workspace.Artifacts.Where(item =>
            item.Artifact.Id == candidate.ReportArtifactId).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != StudioArtifactKind.VerificationReport ||
            !string.Equals(Path.GetExtension(matches[0].Artifact.RelativePath), ".json", StringComparison.OrdinalIgnoreCase) ||
            !matches[0].HasDeclaredDigest || matches[0].ActualSize <= 0 ||
            matches[0].ActualSize != matches[0].Artifact.ByteLength ||
            !string.Equals(matches[0].ActualSha256, matches[0].Artifact.Sha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(matches[0].ActualSha256, candidate.ReportSha256, StringComparison.OrdinalIgnoreCase) ||
            !Path.IsPathFullyQualified(matches[0].AbsolutePath))
            throw new InvalidDataException("Formal report artifact is missing, duplicated, unsupported or stale in the active manifest.");
        string projectRoot = Path.GetDirectoryName(Path.GetFullPath(workspace.ProjectPath))!;
        string manifestPath = Path.GetFullPath(Path.Combine(projectRoot,
            matches[0].Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!SamePath(manifestPath, matches[0].AbsolutePath))
            throw new InvalidDataException("Formal report resolved path differs from its manifest-relative identity.");
        return new(workspace.Project.ProjectId, snapshotRevision, matches[0].Artifact.Id,
            Path.GetFullPath(matches[0].AbsolutePath), matches[0].ActualSha256.ToLowerInvariant(),
            matches[0].ActualSize, candidate.ToolId);
    }

    public bool IsCurrent(StudioWorkspaceSession? workspace, long snapshotRevision, string? warning)
    {
        if (warning is not null || workspace is null || snapshotRevision != SnapshotRevision ||
            workspace.Project.ProjectId != ProjectId ||
            workspace.FormalRunCandidates?.Any(candidate => candidate.ToolId == ToolId &&
                candidate.ReportArtifactId == ArtifactId &&
                string.Equals(candidate.ReportSha256, Sha256, StringComparison.OrdinalIgnoreCase)) != true)
            return false;
        StudioArtifactInspection[] matches = workspace.Artifacts.Where(item => item.Artifact.Id == ArtifactId).ToArray();
        return matches.Length == 1 && matches[0].Artifact.Kind == StudioArtifactKind.VerificationReport &&
            string.Equals(Path.GetExtension(matches[0].Artifact.RelativePath), ".json", StringComparison.OrdinalIgnoreCase) &&
            matches[0].HasDeclaredDigest && matches[0].ActualSize == ByteLength &&
            matches[0].Artifact.ByteLength == ByteLength &&
            string.Equals(matches[0].ActualSha256, Sha256, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(matches[0].Artifact.Sha256, Sha256, StringComparison.OrdinalIgnoreCase) &&
            SamePath(matches[0].AbsolutePath, AbsolutePath);
    }

    private static bool SamePath(string left, string right)
    {
        try { return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        { return false; }
    }
}
