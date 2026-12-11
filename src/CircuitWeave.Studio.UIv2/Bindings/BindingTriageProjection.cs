namespace CircuitWeave.Studio.UIv2.Bindings;

/// <summary>Counts authored and structurally inspected rows. No IP resolution, evidence or provider qualification.</summary>
public sealed record BindingTriageGroup(
    string Key, string Label, int Total, int Blocked, int Unknown, int Proposed,
    string Origin, string FirstBindingId)
{
    // Exact producer-declared version, not a qualified provider or pinned package identity.
    public string? ProviderVersion { get; init; }
}

public sealed record BindingTriageSnapshot(
    int Total, int Blocked, int Unknown, int Proposed, int LockIssues,
    int MissingProviders,
    IReadOnlyList<BindingTriageGroup> Reasons,
    IReadOnlyList<BindingTriageGroup> Providers)
{
    public static BindingTriageSnapshot Empty { get; } = new(0, 0, 0, 0, 0, 0, [], []);
}

/// <summary>
/// Stable exact-ID groups over one already accepted bounded matrix; local authoring diagnostics only.
/// Provider names are grouping labels, NEVER deduplicated or treated as a qualified provider identity.
/// </summary>
public static class BindingTriageProjection
{
    public const int MaxVisibleGroups = 16;

    public static BindingTriageSnapshot Build(BindingMatrixSnapshot? matrix)
    {
        if (matrix?.Availability != BindingMatrixAvailability.Inspected)
            return BindingTriageSnapshot.Empty;

        IReadOnlyList<BindingMatrixRow> rows = matrix.Rows;
        // Bounded by the existing accepted matrix budget. Refuse a forged, unbounded projection.
        if (rows.Count > BindingMatrixProjection.MaxRows)
            return BindingTriageSnapshot.Empty;
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (BindingMatrixRow row in rows)
        {
            if (row is null || string.IsNullOrWhiteSpace(row.BindingId) ||
                string.IsNullOrWhiteSpace(row.ReasonCode) ||
                !string.Equals(row.ManifestArtifactId, matrix.ManifestArtifactId, StringComparison.Ordinal) ||
                !string.Equals(row.ManifestSha256, matrix.ManifestSha256, StringComparison.OrdinalIgnoreCase) ||
                row.Resolution is not (BindingMatrixResolution.Blocked or
                    BindingMatrixResolution.Unknown or BindingMatrixResolution.Proposed) ||
                !ids.Add(row.BindingId))
                return BindingTriageSnapshot.Empty;
        }

        BindingTriageGroup Group(string key, string label, string origin,
            IEnumerable<BindingMatrixRow> members)
        {
            int total = 0, blocked = 0, unknown = 0, proposed = 0;
            string? first = null;
            foreach (BindingMatrixRow row in members)
            {
                total++;
                if (row.Resolution == BindingMatrixResolution.Blocked) blocked++;
                else if (row.Resolution == BindingMatrixResolution.Unknown) unknown++;
                else proposed++;
                if (first is null || string.CompareOrdinal(row.BindingId, first) < 0)
                    first = row.BindingId;
            }
            return new(key, label, total, blocked, unknown, proposed, origin, first ?? "");
        }

        BindingTriageGroup[] reasons = rows
            .GroupBy(row => row.ReasonCode, StringComparer.Ordinal)
            .Select(g => Group(g.Key, g.Key, g.First().ReasonOrigin, g))
            .OrderByDescending(x => x.Blocked)
            .ThenByDescending(x => x.Unknown)
            .ThenByDescending(x => x.Total)
            .ThenBy(x => x.Key, StringComparer.Ordinal).ToArray();

        // Do not collapse the same declared ID across two authored versions.
        // Tuple equality preserves ordinal, case-sensitive identity without delimiter collisions.
        BindingTriageGroup[] providers = rows
            .GroupBy(row => (Id: row.ProviderId,
                Version: row.Entry.Implementation.ProviderVersion ?? ""))
            .Select(g => Group(g.Key.Id,
                (g.Key.Id.Length == 0 ? "Provider not published" : g.Key.Id) +
                    " / " + (g.Key.Version.Length == 0 ? "version N/A" : g.Key.Version),
                "Declared ID/version only · not independently qualified", g)
                with { ProviderVersion = g.Key.Version })
            .OrderByDescending(x => x.Blocked)
            .ThenByDescending(x => x.Unknown)
            .ThenByDescending(x => x.Total)
            .ThenBy(x => x.Key, StringComparer.Ordinal)
            .ThenBy(x => x.ProviderVersion, StringComparer.Ordinal).ToArray();

        return new(rows.Count,
            rows.Count(x => x.Resolution == BindingMatrixResolution.Blocked),
            rows.Count(x => x.Resolution == BindingMatrixResolution.Unknown),
            rows.Count(x => x.Resolution == BindingMatrixResolution.Proposed),
            rows.Count(x => x.Entry.LockMatch != CircuitWeave.Studio.BindingsExplorer.BindingLockMatch.ManifestMatched),
            rows.Count(x => string.IsNullOrEmpty(x.ProviderId)),
            reasons, providers);
    }
}
