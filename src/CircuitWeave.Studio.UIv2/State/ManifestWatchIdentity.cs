namespace CircuitWeave.Studio.UIv2.State;

/// <summary>Scopes an opt-in manifest watch to the exact accepted UI session and revision.</summary>
public sealed class ManifestWatchIdentity
{
    private readonly object _session;

    public string ProjectId { get; }
    public long Revision { get; }
    public string ManifestPath { get; }

    public ManifestWatchIdentity(object session, string projectId, long revision, string manifestPath)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        if (string.IsNullOrWhiteSpace(projectId)) throw new ArgumentException("Project identity is required.", nameof(projectId));
        if (revision < 1) throw new ArgumentOutOfRangeException(nameof(revision));
        ProjectId = projectId;
        Revision = revision;
        ManifestPath = Path.GetFullPath(manifestPath);
    }

    public bool Matches(object? session, string? projectId, long revision, string? manifestPath) =>
        ReferenceEquals(_session, session) && revision == Revision &&
        string.Equals(ProjectId, projectId, StringComparison.Ordinal) &&
        manifestPath is not null && PathsEqual(ManifestPath, manifestPath);

    public bool Matches(ManifestWatchIdentity? other) => other is not null &&
        ReferenceEquals(_session, other._session) && Revision == other.Revision &&
        string.Equals(ProjectId, other.ProjectId, StringComparison.Ordinal) &&
        PathsEqual(ManifestPath, other.ManifestPath);

    private static bool PathsEqual(string left, string right)
    {
        string fullRight;
        try { fullRight = Path.GetFullPath(right); }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        { return false; }
        return string.Equals(left, fullRight,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
