using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Evidence;

namespace CircuitWeave.Studio.UIv2.Traceability;

public enum TraceRelationStatus { ExactPublished, Unmapped, Ambiguous, NotAvailable }
public enum TraceSourceArtifactStatus { Unmapped, Ambiguous, NotAvailable }
public enum TraceRtlRelationStatus { Unmapped, Ambiguous, NotAvailable }

/// <summary>Source-map correspondence only; opaque source identities and RTL names are not byte/net identities.</summary>
public sealed record TraceRelationRow(string Key, string? GraphNodeId,
    StudioImportedSourceMapping? Mapping, TraceRelationStatus Status, string Reason);

public sealed record TraceabilitySnapshot(string ProjectId, long Revision, string GraphSnapshotId,
    string? SourceMapArtifactId, string? SourceMapSha256, string? GraphArtifactId,
    string? GraphSha256, string Completeness, bool ScopeAdmitted, bool Stale,
    IReadOnlyList<TraceRelationRow> Rows, int TotalRows, bool Truncated)
{
    public bool Admitted => ScopeAdmitted && !Stale && SourceMapSha256 is not null && GraphSha256 is not null;

    public TraceRelationRow? Exact(string? nodeId)
    {
        if (!Admitted || string.IsNullOrEmpty(nodeId)) return null;
        TraceRelationRow[] hits = Rows.Where(r => r.GraphNodeId == nodeId &&
            r.Status == TraceRelationStatus.ExactPublished).Take(2).ToArray();
        return hits.Length == 1 ? hits[0] : null;
    }
}

public sealed record TraceabilityDifference(bool Comparable, int Added, int Removed,
    bool MapShaChanged, bool GraphShaChanged,
    IReadOnlyList<string> AddedNodes, IReadOnlyList<string> RemovedNodes);

/// <summary>
/// Bounded UI projection of the *single* loader-accepted SourceMap and default graph.
/// Both artifacts need exact inspected manifest SHA and byte length. Neither proves RTL.
/// </summary>
public static class TraceabilityProjector
{
    // Current Core publications can exceed 8k explicit Source→HWIR rows. Keep a
    // bounded preview with headroom so those publications remain fully searchable.
    public const int MaxProjectedRows = 16_384;
    public const int PageSize = 24;

    /// <summary>
    /// The current source-map contract has no exact RTL artifact/SHA, revision,
    /// endpoint and lineage binding. A signal-name hint never upgrades this axis.
    /// </summary>
    public static TraceRtlRelationStatus RtlRelation(TraceRelationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Status switch
        {
            TraceRelationStatus.Ambiguous => TraceRtlRelationStatus.Ambiguous,
            TraceRelationStatus.NotAvailable => TraceRtlRelationStatus.NotAvailable,
            _ => TraceRtlRelationStatus.Unmapped
        };
    }

    /// <summary>
    /// SourceMap v1 has no captured-source artifact ID/SHA or digest-domain
    /// binding. Its opaque SourceIdentityDigest cannot establish source bytes.
    /// </summary>
    public static TraceSourceArtifactStatus SourceArtifactRelation(TraceRelationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Status switch
        {
            TraceRelationStatus.Ambiguous => TraceSourceArtifactStatus.Ambiguous,
            TraceRelationStatus.NotAvailable => TraceSourceArtifactStatus.NotAvailable,
            _ => TraceSourceArtifactStatus.Unmapped
        };
    }

    /// <summary>A bounded signal-name hint for inspection; not an admitted relation.</summary>
    public static string? CandidateRtlSignalHint(TraceRelationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        string? signal = row.Status == TraceRelationStatus.ExactPublished
            ? row.Mapping?.RtlSignal : null;
        return string.IsNullOrWhiteSpace(signal) ? null : signal;
    }

    public static IReadOnlyList<TraceRelationRow> Filter(TraceabilitySnapshot snapshot,
        string search, TraceRelationStatus? status)
    {
        if (search.Length > 128) return [];
        return snapshot.Rows.Where(row =>
            (status is null || row.Status == status) &&
            (search.Length == 0 ||
             row.GraphNodeId?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
             row.Mapping?.Source?.RelativePath?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
             row.Mapping?.Source?.Symbol?.Contains(search, StringComparison.OrdinalIgnoreCase) == true))
            .ToArray();
    }

    public static TraceRelationRow? ResolveSelection(TraceabilitySnapshot snapshot,
        IReadOnlyList<TraceRelationRow> filtered, TraceRelationRow? selected, string? definitionNode)
    {
        if (snapshot.Stale) return null;
        if (selected is not null)
            return filtered.FirstOrDefault(row => ReferenceEquals(row, selected));
        TraceRelationRow? exact = snapshot.Exact(definitionNode);
        return exact is null ? null : filtered.FirstOrDefault(row => ReferenceEquals(row, exact));
    }

    private static StudioArtifactInspection? UniquePinned(StudioWorkspaceSession session,
        StudioArtifactKind kind, string? id = null)
    {
        if (id is not null && string.IsNullOrWhiteSpace(id)) return null;
        StudioArtifactInspection[] matches = session.Artifacts.Where(a => a.Artifact.Kind == kind &&
            (id is null || string.Equals(a.Artifact.Id, id, StringComparison.Ordinal)))
            .Take(2).ToArray();
        if (matches.Length != 1 ||
            session.Project.Artifacts.Count(a => a.Id == matches[0].Artifact.Id) != 1 ||
            session.Artifacts.Count(a => a.Artifact.Id == matches[0].Artifact.Id) != 1 ||
            !EvidenceMatrixProjector.IsManifestMember(session, matches[0]) ||
            !EvidenceMatrixProjector.IsPinned(matches[0])) return null;
        // A second manifest entry for the same kind/ID is not a second admitted origin.
        return matches[0];
    }

    private static bool SafePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !path.Replace('\\', '/').StartsWith('/') &&
        !path.Contains(':') && !path.Any(char.IsControl) &&
        !path.Replace('\\', '/').Split('/').Any(x => x is "" or "." or "..");

    private static bool IsSha(string? sha) => sha is { Length: 64 } && sha.All(char.IsAsciiHexDigit);

    public static TraceabilitySnapshot Build(StudioWorkspaceSession? session, long revision, bool stale)
    {
        if (session is null) return new("", revision, "", null, null, null, null,
            "NotAvailable", false, stale, [], 0, false);

        StudioArtifactInspection? mapArtifact = UniquePinned(session, StudioArtifactKind.SourceMap);
        StudioArtifactInspection? graphArtifact = UniquePinned(session, StudioArtifactKind.HardwareIr,
            session.Project.DefaultGraphArtifactId);
        // A missing default graph ID must not silently select a different HardwareIr.
        if (string.IsNullOrWhiteSpace(session.Project.DefaultGraphArtifactId)) graphArtifact = null;
        StudioImportedSourceMap? map = session.SourceMap;
        bool scope = map is not null &&
            map.SchemaVersion == StudioContractVersions.SourceMap &&
            string.Equals(map.SnapshotId, session.Project.ProjectId, StringComparison.Ordinal) &&
            session.Graph.SchemaVersion == StudioContractVersions.Graph;
        bool admitted = !stale && scope && mapArtifact is not null && graphArtifact is not null;
        IReadOnlyList<StudioImportedSourceMapping> mappings = map?.Mappings ?? [];
        Dictionary<string, int> nodeCounts = mappings.Where(m => m is not null &&
            !string.IsNullOrWhiteSpace(m.GraphNodeId)).GroupBy(m => m.GraphNodeId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        ILookup<string, StudioGraphNode> graphById = session.Graph.Nodes.ToLookup(n => n.Id, StringComparer.Ordinal);
        HashSet<string> mapped = new(StringComparer.Ordinal);
        List<TraceRelationRow> rows = new();
        int total = 0;
        foreach (StudioImportedSourceMapping mapping in mappings)
        {
            string? id = mapping?.GraphNodeId;
            StudioSourceLocation? source = mapping?.Source;
            if (id is not null) mapped.Add(id);
            int ordinal = total++;
            if (rows.Count == MaxProjectedRows) continue;

            bool malformed = mapping is null || source is null ||
                string.IsNullOrWhiteSpace(id);
            IEnumerable<StudioGraphNode> candidates = malformed ? [] : graphById[id!];
            int candidateCount = candidates.Count();
            bool ambiguous = !malformed &&
                (nodeCounts.GetValueOrDefault(id!) != 1 || candidateCount > 1);
            StudioGraphNode? node = candidateCount == 1 ? candidates.First() : null;
            if (node?.Source is not null && source is not null && node.Source != source)
                ambiguous = true;
            bool identity = !malformed && mapping is not null && source is not null &&
                IsSha(mapping.SourceIdentityDigest) &&
                (string.IsNullOrEmpty(mapping.HwirNodeId) ||
                 ExactSourceTargets.MatchesHwirHint(mapping.HwirNodeId, id!)) &&
                !string.IsNullOrWhiteSpace(mapping.Assembly) &&
                !string.IsNullOrWhiteSpace(source.Repository) &&
                !string.IsNullOrWhiteSpace(source.Commit) &&
                SafePath(source.RelativePath) &&
                source.Line is null or > 0 && source.Column is null or > 0;
            TraceRelationStatus status = ambiguous || malformed ? TraceRelationStatus.Ambiguous :
                !admitted ? TraceRelationStatus.NotAvailable :
                node is null || !identity ? TraceRelationStatus.Unmapped :
                TraceRelationStatus.ExactPublished;
            string reason = status switch
            {
                TraceRelationStatus.Ambiguous => "Duplicate graph-node identity, contradictory source origin or malformed row; cross-probe blocked.",
                TraceRelationStatus.NotAvailable => stale ? "Stale revision; revalidate publication." :
                    "Source-map/default graph missing, unpinned or outside accepted project scope.",
                TraceRelationStatus.Unmapped => mapping?.HwirNodeId is { Length: > 0 } hwirHint &&
                    !ExactSourceTargets.MatchesHwirHint(hwirHint, id!)
                        ? "Declared HWIR endpoint conflicts with graph-node ID; no inferred link."
                        : "Source identity invalid or graph node absent; no inferred link.",
                _ => "Unique inspected source-map correspondence to the default graph; structural, not proof."
            };
            rows.Add(new("map:" + ordinal, id, mapping, status, reason));
        }
        foreach (StudioGraphNode node in session.Graph.Nodes)
        {
            if (mapped.Contains(node.Id)) continue;
            int ordinal = total++;
            if (rows.Count == MaxProjectedRows) continue;
            bool duplicateId = graphById[node.Id].Count() > 1;
            rows.Add(new("graph:" + ordinal, node.Id, null,
                duplicateId ? TraceRelationStatus.Ambiguous :
                    admitted ? TraceRelationStatus.Unmapped : TraceRelationStatus.NotAvailable,
                duplicateId ? "Duplicate graph node ID; cross-probe blocked." :
                    admitted ? "No source row published for this graph node." :
                    "No admitted source-map/default-graph pair; coverage unknown."));
        }
        return new(session.Project.ProjectId, revision, session.Graph.SnapshotId,
            mapArtifact?.Artifact.Id, mapArtifact?.ActualSha256, graphArtifact?.Artifact.Id,
            graphArtifact?.ActualSha256, map?.Completeness ?? "NotAvailable",
            admitted, stale, rows.AsReadOnly(), total, total > rows.Count);
    }

    private sealed record Fingerprint(string? NodeId, StudioSourceLocation? Source,
        string? Assembly, string? Digest, string? Role, string? HwirHint, string? RtlHint,
        TraceRelationStatus Status);

    public static TraceabilityDifference Compare(TraceabilitySnapshot left, TraceabilitySnapshot right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        bool compatible = left.Admitted && right.Admitted && !left.Truncated && !right.Truncated &&
            !string.IsNullOrEmpty(left.SourceMapSha256) && !string.IsNullOrEmpty(right.SourceMapSha256) &&
            !string.IsNullOrEmpty(left.GraphSha256) && !string.IsNullOrEmpty(right.GraphSha256) &&
            string.Equals(left.ProjectId, right.ProjectId, StringComparison.Ordinal);
        bool mapChanged = !string.Equals(left.SourceMapSha256, right.SourceMapSha256, StringComparison.OrdinalIgnoreCase);
        bool graphChanged = !string.Equals(left.GraphSha256, right.GraphSha256, StringComparison.OrdinalIgnoreCase);
        if (!compatible) return new(false, 0, 0, mapChanged, graphChanged, [], []);
        static Fingerprint Key(TraceRelationRow r) => new(r.GraphNodeId, r.Mapping?.Source,
            r.Mapping?.Assembly, r.Mapping?.SourceIdentityDigest, r.Mapping?.Role,
            r.Mapping?.HwirNodeId, r.Mapping?.RtlSignal, r.Status);
        HashSet<Fingerprint> before = left.Rows.Where(r => r.Mapping is not null).Select(Key).ToHashSet();
        HashSet<Fingerprint> after = right.Rows.Where(r => r.Mapping is not null).Select(Key).ToHashSet();
        Fingerprint[] added = after.Except(before).ToArray();
        Fingerprint[] removed = before.Except(after).ToArray();
        return new(true, added.Length, removed.Length, mapChanged, graphChanged,
            added.Take(8).Select(r => r.NodeId ?? "NotAvailable").ToArray(),
            removed.Take(8).Select(r => r.NodeId ?? "NotAvailable").ToArray());
    }
}
