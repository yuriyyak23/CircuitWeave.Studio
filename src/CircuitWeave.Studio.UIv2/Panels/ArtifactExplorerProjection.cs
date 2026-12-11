using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Panels;

/// <summary>Bounded publication inventory, not file discovery or admission authority.</summary>
internal static class ArtifactExplorerProjection
{
    internal const int MaxInventory = 10_000;
    internal sealed record Row(StudioArtifactReference Declaration,
        StudioArtifactInspection? Inspection, ArtifactDocumentIdentity? Identity);
    internal sealed record Page(IReadOnlyList<Row> Rows, int Matches, int Excluded,
        int Index, bool OverBudget)
    {
        public int PageCount => Matches == 0 ? 0 :
            1 + (Matches - 1) / ProjectExplorerProjection.PageSize;
    }

    internal static Page Read(StudioWorkspaceSession session, long revision, string? query,
        int page, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (session.Project.Artifacts.Count > MaxInventory || session.Artifacts.Count > MaxInventory)
            return new([], 0, 0, 0, true);

        Dictionary<string, int> declarations = new(StringComparer.Ordinal);
        Dictionary<string, StudioArtifactInspection?> inspections = new(StringComparer.Ordinal);
        foreach (StudioArtifactReference a in session.Project.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            if (a is not null && !string.IsNullOrWhiteSpace(a.Id))
                declarations[a.Id] = declarations.GetValueOrDefault(a.Id) + 1;
        }
        foreach (StudioArtifactInspection inspection in session.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            if (inspection?.Artifact is not { } a || string.IsNullOrWhiteSpace(a.Id)) continue;
            if (!inspections.TryAdd(a.Id, inspection)) inspections[a.Id] = null;
        }
        string filter = ProjectExplorerProjection.BoundQuery(query).Trim();
        int index = Math.Max(0, page);
        long offset = (long)index * ProjectExplorerProjection.PageSize;
        int matched = 0, excluded = 0;
        List<Row> visible = new(ProjectExplorerProjection.PageSize);
        foreach (StudioArtifactReference a in session.Project.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            if (a is null || string.IsNullOrWhiteSpace(a.Id) ||
                declarations[a.Id] != 1 || !Enum.IsDefined(a.Kind))
            {
                excluded++;
                continue;
            }
            if (filter.Length > 0 && !Contains(a.Id, filter) &&
                !Contains(a.RelativePath, filter) && !Contains(a.Kind.ToString(), filter)) continue;
            if (matched >= offset && visible.Count < ProjectExplorerProjection.PageSize)
            {
                inspections.TryGetValue(a.Id, out StudioArtifactInspection? inspection);
                // Only visible candidates call the existing identity gate. A missing,
                // ambiguous or wrong digest inspection remains a disabled inventory row.
                ArtifactDocumentIdentity? identity = inspection is not null &&
                    inspection.Artifact == a && inspection.ActualSha256 is { Length: 64 }
                    ? ArtifactDocumentIdentity.Capture(session, revision, inspection) : null;
                visible.Add(new(a, identity is null ? null : inspection, identity));
            }
            matched++;
        }
        token.ThrowIfCancellationRequested();
        return new(visible.ToArray(), matched, excluded, index, false);
    }

    private static bool Contains(string? value, string filter) =>
        value?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true;
}
