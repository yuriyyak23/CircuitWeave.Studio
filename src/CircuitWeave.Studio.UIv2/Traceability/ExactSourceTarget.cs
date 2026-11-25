using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Traceability;

/// <summary>
/// Two inspected immutable document identities; an association, not a
/// verified Roslyn/RTL relation or authorization for cross-stage navigation.
/// </summary>
public sealed record ExactSourceTarget(
    string GraphNodeId, string Repository, string Commit, string RelativePath,
    int? Line, int? Column, ArtifactDocumentIdentity GraphDocument,
    ArtifactDocumentIdentity SourceMapDocument, long GraphBytes, long SourceMapBytes)
{
    public string ProjectId => GraphDocument.ProjectId;
    public long Revision => GraphDocument.Revision;
    public string GraphArtifactId => GraphDocument.ArtifactId;
    public string GraphSha256 => GraphDocument.Sha256;
    public string SourceMapArtifactId => SourceMapDocument.ArtifactId;
    public string SourceMapSha256 => SourceMapDocument.Sha256;
    public bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale) =>
        session is not null && Equals(ExactSourceTargets.Resolve(session, GraphNodeId, revision, stale));
}

public static class ExactSourceTargets
{
    /// <summary>
    /// Fail closed on duplicate graph IDs, missing map, digest/size conflicts
    /// and incomplete coordinates; never inspect new files or infer a source.
    /// </summary>
    public static ExactSourceTarget? Resolve(
        StudioWorkspaceSession? session, long revision, string? graphNodeId)
    {
        if (session is null || revision < 0 || string.IsNullOrWhiteSpace(graphNodeId))
            return null;
        (HwirGraphCapture? graph, _) = HwirGraphCapture.Inspect(session, revision);
        if (graph is null || session.Graph.Nodes.Count(n =>
            string.Equals(n.Id, graphNodeId, StringComparison.Ordinal)) != 1)
            return null;
        StudioArtifactInspection[] graphEntries = session.Artifacts.Where(a =>
            string.Equals(a.Artifact.Id, graph.ArtifactId, StringComparison.Ordinal))
            .Take(2).ToArray();
        if (graphEntries.Length != 1 ||
            !HasUniquePinnedArtifactMember(session, graphEntries[0]) ||
            !string.Equals(graphEntries[0].ActualSha256, graph.Sha256,
                StringComparison.OrdinalIgnoreCase) ||
            graphEntries[0].ActualSize != graph.Size) return null;
        StudioImportedSourceMap? map = session.SourceMap;
        if (map is null || map.SchemaVersion != StudioContractVersions.SourceMap ||
            map.SnapshotId != graph.ProjectId || map.Mappings is null)
            return null;

        StudioArtifactInspection[] maps = session.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.SourceMap).Take(2).ToArray();
        if (maps.Length != 1) return null;
        StudioArtifactInspection inspected = maps[0];
        if (!HasUniquePinnedArtifactMember(session, inspected) ||
            inspected.Artifact.ByteLength is not long declaredBytes ||
            declaredBytes <= 0 || declaredBytes != inspected.ActualSize ||
            inspected.Artifact.Kind != StudioArtifactKind.SourceMap) return null;

        StudioImportedSourceMapping[] matches = map.Mappings.Where(m =>
            m is not null && m.GraphNodeId == graphNodeId).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Source is null ||
            !Sha256(matches[0].SourceIdentityDigest)) return null;
        StudioImportedSourceMapping mapping = matches[0];
        StudioSourceLocation source = mapping.Source;
        if (string.IsNullOrWhiteSpace(source.Repository) ||
            string.IsNullOrWhiteSpace(source.Commit) ||
            !SafeRelativePath(source.RelativePath) ||
            source.Line is <= 0 || source.Column is <= 0 ||
            (mapping.HwirNodeId is { Length: > 0 } &&
             !MatchesHwirHint(mapping.HwirNodeId, graphNodeId)))
            return null;
        StudioGraphNode node = session.Graph.Nodes.Single(n => n.Id == graphNodeId);
        if (node.Source is not null && node.Source != source) return null;

        return new(graphNodeId, source.Repository, source.Commit, source.RelativePath,
            source.Line, source.Column,
            new(graph.ProjectId, revision, graph.ArtifactId, graph.Sha256),
            new(graph.ProjectId, revision, inspected.Artifact.Id,
                inspected.ActualSha256.ToLowerInvariant()),
            graph.Size, inspected.ActualSize);
    }

    /// <summary>F12 requires admitted document identities and one exact graph-node origin row.</summary>
    public static ExactSourceTarget? Resolve(StudioWorkspaceSession session,
        string? graphNodeId, long revision, bool stale)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (stale) return null;
        ExactSourceTarget? strict = Resolve(session, revision, graphNodeId);
        if (strict is null || strict.Line is not > 0) return null;
        TraceabilitySnapshot snapshot = TraceabilityProjector.Build(session, revision, stale);
        TraceRelationRow? row = snapshot.Exact(graphNodeId);
        if (row?.Mapping?.Source is not { Line: > 0 } ||
            snapshot.GraphArtifactId != strict.GraphArtifactId ||
            snapshot.SourceMapArtifactId != strict.SourceMapArtifactId ||
            !string.Equals(snapshot.GraphSha256, strict.GraphSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(snapshot.SourceMapSha256, strict.SourceMapSha256, StringComparison.OrdinalIgnoreCase))
            return null;
        return strict;
    }

    private static bool Sha256(string? value) =>
        value is { Length: 64 } && value.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static bool HasUniquePinnedArtifactMember(StudioWorkspaceSession session,
        StudioArtifactInspection inspected) =>
        !string.IsNullOrWhiteSpace(inspected.Artifact.Id) &&
        inspected.Artifact.ByteLength is long size && size > 0 &&
        inspected.HasDeclaredDigest && size == inspected.ActualSize &&
        Sha256(inspected.Artifact.Sha256) && Sha256(inspected.ActualSha256) &&
        string.Equals(inspected.Artifact.Sha256, inspected.ActualSha256,
            StringComparison.OrdinalIgnoreCase) &&
        session.Artifacts.Count(a => a.Artifact.Id == inspected.Artifact.Id) == 1 &&
        session.Project.Artifacts.Count(a => a.Id == inspected.Artifact.Id) == 1 &&
        session.Project.Artifacts.Count(a => a == inspected.Artifact) == 1;

    private static bool SafeRelativePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !Path.IsPathRooted(path) &&
        !path.Contains(':') &&
        !path.Replace('\\', '/').Split('/').Any(segment =>
            segment is "" or "." or "..");

    internal static bool MatchesHwirHint(string hwirNodeId, string graphNodeId) =>
        string.Equals(hwirNodeId, graphNodeId, StringComparison.Ordinal) ||
        graphNodeId.StartsWith("hwir:", StringComparison.Ordinal) &&
        string.Equals(hwirNodeId, graphNodeId["hwir:".Length..], StringComparison.Ordinal);
}
