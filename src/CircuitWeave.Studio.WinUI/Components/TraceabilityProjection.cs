// SPDX-License-Identifier: GPL-3.0-only
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// Immutable UI-only index built AFTER StudioWorkspaceLoader accepts a snapshot.
/// It is not an external selection mapper and never promotes structural correspondence to proof.
/// </summary>
internal enum TraceabilityRelationStatus { ExactPublished, Ambiguous, Unmapped, NotAvailable }

internal sealed record TraceabilityRelationRow(
    string Key, string? GraphNodeId, string? ModuleId,
    StudioImportedSourceMapping? Mapping, TraceabilityRelationStatus Status,
    string Reason, string? SourceMapSha256)
{
    public string Assembly => Mapping?.Assembly ?? "NotAvailable";
    public string SourceFile => Mapping?.Source.RelativePath ?? "NotAvailable";
    public string SourceSymbol => Mapping?.Source.Symbol ?? "NotAvailable";
    public string SourceDigest => Mapping?.SourceIdentityDigest ?? "NotAvailable";
    // Compare typed tuple/record fields instead of concatenated strings (delimiters may occur in source data).
    public bool SameOrigin(TraceabilityRelationRow other) =>
        Mapping is not null && other.Mapping is not null &&
        string.Equals(Mapping.Assembly, other.Mapping.Assembly, StringComparison.Ordinal) &&
        string.Equals(Mapping.SourceIdentityDigest, other.Mapping.SourceIdentityDigest, StringComparison.Ordinal) &&
        Mapping.Source == other.Mapping.Source;
    public string PublishedHwirId => GraphNodeId ?? "NotAvailable";
    // A free-form producer hint cannot override the exact graphNodeId endpoint.
    public string HwirHint => Mapping?.HwirNodeId ?? "NotAvailable";
    public string RtlHint => Mapping?.RtlSignal ?? "NotAvailable";
    public string StatusText => Status switch
    {
        TraceabilityRelationStatus.ExactPublished => "Exact published · STRUCTURAL ONLY · NOT VERIFIED",
        TraceabilityRelationStatus.Ambiguous => "Ambiguous · NO CROSS-PROBE",
        TraceabilityRelationStatus.Unmapped => "Unmapped · NO CORRESPONDENCE",
        _ => "NotAvailable · NO PUBLISHED RELATION"
    };
}

internal sealed record TraceabilityMappingDifference(
    int Added, int Removed, IReadOnlyList<string> AddedKeys, IReadOnlyList<string> RemovedKeys,
    bool SourceMapShaChanged, bool HwirShaChanged, bool ProjectChanged);

internal sealed class TraceabilityProjection
{
    private TraceabilityProjection(string projectId, string graphSnapshotId, string? mapDigest,
        string? hwirDigest, IReadOnlyList<TraceabilityRelationRow> rows, int exactCount, int partitionCount,
        bool publishedMapAvailable, string completeness)
    {
        ProjectId = projectId;
        GraphSnapshotId = graphSnapshotId;
        SourceMapSha256 = mapDigest;
        HwirArtifactSha256 = hwirDigest;
        Rows = rows;
        ExactCount = exactCount;
        PartitionCount = partitionCount;
        PublishedMapAvailable = publishedMapAvailable;
        Completeness = completeness;
    }

    public string ProjectId { get; }
    public string GraphSnapshotId { get; }
    public string? SourceMapSha256 { get; }
    public string? HwirArtifactSha256 { get; }
    public IReadOnlyList<TraceabilityRelationRow> Rows { get; }
    public int ExactCount { get; }
    public int PartitionCount { get; }
    public bool PublishedMapAvailable { get; }
    public string Completeness { get; }
    // UI selections include this exact capture identity AND WorkbenchNavigation.SnapshotRevision.
    public string Identity => ProjectId + "|" + GraphSnapshotId + "|" + (SourceMapSha256 ?? "no-map");

    public static TraceabilityProjection Build(StudioWorkspaceSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        StudioImportedSourceMap? map = session.SourceMap;
        StudioArtifactInspection[] mapArtifacts = session.Artifacts
            .Where(x => x.Artifact.Kind == StudioArtifactKind.SourceMap).ToArray();
        // Exact published rows require an independently inspected, declared artifact SHA.
        bool pinned = mapArtifacts.Length == 1 && mapArtifacts[0].HasDeclaredDigest &&
            IsSha(mapArtifacts[0].ActualSha256) &&
            string.Equals(mapArtifacts[0].Artifact.Sha256, mapArtifacts[0].ActualSha256,
                StringComparison.OrdinalIgnoreCase);
        string? mapSha = pinned ? mapArtifacts[0].ActualSha256 : null;
        // HWIR artifact SHA is a separate admitted byte identity, never an inferred
        // source→RTL or HWIR→physical relationship.
        // The loader imports Project.DefaultGraphArtifactId, NOT an arbitrary
        // HardwareIr: multiple HWIR artifacts are allowed within one publication.
        StudioArtifactInspection[] hwirArtifacts = session.Artifacts
            .Where(x => x.Artifact.Kind == StudioArtifactKind.HardwareIr &&
                x.Artifact.Id == session.Project.DefaultGraphArtifactId).ToArray();
        string? hwirSha = hwirArtifacts.Length == 1 && hwirArtifacts[0].HasDeclaredDigest &&
            IsSha(hwirArtifacts[0].ActualSha256) &&
            string.Equals(hwirArtifacts[0].ActualSha256, hwirArtifacts[0].Artifact.Sha256,
                StringComparison.OrdinalIgnoreCase) ? hwirArtifacts[0].ActualSha256 : null;
        Dictionary<string, StudioGraphNode[]> nodes = session.Graph.Nodes.GroupBy(n => n.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        IReadOnlyList<StudioImportedSourceMapping> mappings = map?.Mappings ?? Array.Empty<StudioImportedSourceMapping>();
        Dictionary<string, int> counts = mappings.Where(x => x is not null).GroupBy(x => x.GraphNodeId,
            StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        // Same published source location with contradictory identity digests is ambiguous.
        Dictionary<(string Assembly, string Repository, string Commit, string File, int? Line, int? Column, string? Symbol), int> locationDigests = mappings.Where(x => x is not null && x.Source is not null)
            .GroupBy(SourceLocationKey)
            .ToDictionary(g => g.Key, g => g.Select(x => x.SourceIdentityDigest)
                .Distinct(StringComparer.Ordinal).Count());
        List<TraceabilityRelationRow> rows = new();
        HashSet<string> mappedNodes = new(StringComparer.Ordinal);
        bool scopeCurrent = map is not null &&
            map.SchemaVersion == StudioContractVersions.SourceMap &&
            string.Equals(map.SnapshotId, session.Project.ProjectId, StringComparison.Ordinal);
        for (int i = 0; i < mappings.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StudioImportedSourceMapping? item = mappings[i];
            if (item is null || item.Source is null || string.IsNullOrEmpty(item.GraphNodeId))
            {
                rows.Add(new("invalid:" + i, null, null, item,
                    TraceabilityRelationStatus.Ambiguous, "Malformed published row", mapSha));
                continue;
            }
            mappedNodes.Add(item.GraphNodeId);
            nodes.TryGetValue(item.GraphNodeId, out StudioGraphNode[]? matches);
            StudioGraphNode? node = matches is { Length: 1 } ? matches[0] : null;
            bool conflicting = counts.GetValueOrDefault(item.GraphNodeId) != 1 ||
                locationDigests.GetValueOrDefault(SourceLocationKey(item)) != 1 ||
                matches is { Length: > 1 } ||
                (node?.Source is not null && node.Source != item.Source);
            // "ExactPublished" must never be shown without BOTH the admitted
            // source-map bytes and the exact default HWIR bytes behind these nodes.
            bool valid = scopeCurrent && pinned && hwirSha is not null &&
                IsSha(item.SourceIdentityDigest) &&
                SafeRelativePath(item.Source.RelativePath) && item.Source.Repository.Length > 0 &&
                !string.IsNullOrEmpty(item.Source.Commit) && !string.IsNullOrEmpty(item.Assembly) &&
                item.Source.Line is null or > 0 && item.Source.Column is null or > 0;
            TraceabilityRelationStatus status = conflicting
                ? TraceabilityRelationStatus.Ambiguous :
                !valid || node is null ? TraceabilityRelationStatus.Unmapped :
                TraceabilityRelationStatus.ExactPublished;
            string reason = conflicting ? "Duplicate/conflicting source identity or graph origin" :
                !scopeCurrent ? "Source map is missing or belongs to another project" :
                !pinned ? "No admitted source-map artifact SHA; structural hint only" :
                hwirSha is null ? "Default HWIR artifact SHA unavailable; relation not admitted" :
                !valid ? "Incomplete/unsafe source identity or location" :
                node is null ? "Target graph node not present in accepted graph" :
                "Published source-map graphNodeId, source identity and inspected artifact SHA";
            rows.Add(new(item.GraphNodeId + ":" + i, item.GraphNodeId,
                node?.ModuleId, item, status, reason, mapSha));
        }
        foreach (StudioGraphNode node in session.Graph.Nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!mappedNodes.Contains(node.Id))
            {
                // Missing source-map evidence is NOT the same as an unmapped node
                // within a published, pinned source-map inventory.
                bool admittedInventory = scopeCurrent && pinned && hwirSha is not null;
                rows.Add(new("unmapped:" + node.Id, node.Id, node.ModuleId, null,
                    admittedInventory ? TraceabilityRelationStatus.Unmapped :
                        TraceabilityRelationStatus.NotAvailable,
                    admittedInventory ?
                        "No correspondence published for this graph node in the admitted map" :
                        "No compatible admitted source-map/default-HWIR pair; coverage unknown", mapSha));
            }
        }
        int exact = rows.Count(r => r.Status == TraceabilityRelationStatus.ExactPublished);
        int partitions = rows.Where(r => r.Status == TraceabilityRelationStatus.ExactPublished)
            .Select(r => r.Assembly).Distinct(StringComparer.Ordinal).Count();
        return new(session.Project.ProjectId, session.Graph.SnapshotId, mapSha,
            hwirSha, rows.AsReadOnly(), exact, partitions, map is not null,
            map?.Completeness ?? "NotAvailable");
    }

    /// <summary>Only UI identity diffs. No semantic equivalence or cross-snapshot link inferred.</summary>
    public static TraceabilityMappingDifference Compare(
        TraceabilityProjection baseline, TraceabilityProjection current)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(current);
        // Compare typed correspondence rows independently from the enclosing
        // artifact SHA. A change of container bytes is shown separately: it
        // neither invents row changes nor proves two artifacts equivalent.
        static MappingIdentity Fingerprint(TraceabilityRelationRow row) =>
            new(row.GraphNodeId, row.Mapping?.SourceIdentityDigest, row.Mapping?.Source,
                row.Mapping?.Assembly, row.Mapping?.HwirNodeId, row.Mapping?.RtlSignal,
                row.Status);
        HashSet<MappingIdentity> oldKeys = baseline.Rows.Select(Fingerprint).ToHashSet();
        HashSet<MappingIdentity> newKeys = current.Rows.Select(Fingerprint).ToHashSet();
        MappingIdentity[] added = newKeys.Except(oldKeys).OrderBy(x => x.GraphNodeId, StringComparer.Ordinal).ToArray();
        MappingIdentity[] removed = oldKeys.Except(newKeys).OrderBy(x => x.GraphNodeId, StringComparer.Ordinal).ToArray();
        return new(added.Length, removed.Length,
            Array.AsReadOnly(added.Take(16).Select(x => x.ToString()).ToArray()),
            Array.AsReadOnly(removed.Take(16).Select(x => x.ToString()).ToArray()),
            !string.Equals(baseline.SourceMapSha256, current.SourceMapSha256, StringComparison.Ordinal),
            !string.Equals(baseline.HwirArtifactSha256, current.HwirArtifactSha256, StringComparison.Ordinal),
            !string.Equals(baseline.ProjectId, current.ProjectId, StringComparison.Ordinal));
    }

    private sealed record MappingIdentity(string? GraphNodeId, string? SourceDigest,
        StudioSourceLocation? Location, string? Assembly, string? HwirId,
        string? RtlHint, TraceabilityRelationStatus Status);

    private static (string Assembly, string Repository, string Commit, string File,
        int? Line, int? Column, string? Symbol) SourceLocationKey(StudioImportedSourceMapping x) =>
        (x.Assembly, x.Source.Repository, x.Source.Commit, x.Source.RelativePath,
            x.Source.Line, x.Source.Column, x.Source.Symbol);
    private static bool SafeRelativePath(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.StartsWith('/') &&
        !value.Contains(':') && !value.Any(char.IsControl) &&
        !value.Replace('\\', '/').Split('/').Any(s => s is "" or "." or "..");
    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
