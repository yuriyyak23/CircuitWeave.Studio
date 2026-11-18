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
    ArtifactDocumentIdentity SourceMapDocument, long GraphBytes, long SourceMapBytes);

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
        StudioImportedSourceMap? map = session.SourceMap;
        if (map is null || map.SchemaVersion != StudioContractVersions.SourceMap ||
            map.SnapshotId != graph.ProjectId || map.Mappings is null)
            return null;

        StudioArtifactInspection[] maps = session.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.SourceMap).Take(2).ToArray();
        if (maps.Length != 1) return null;
        StudioArtifactInspection inspected = maps[0];
        if (string.IsNullOrWhiteSpace(inspected.Artifact.Id) ||
            inspected.Artifact.ByteLength is not long declaredBytes ||
            declaredBytes <= 0 || declaredBytes != inspected.ActualSize ||
            !inspected.HasDeclaredDigest || !Sha256(inspected.ActualSha256) ||
            !string.Equals(inspected.Artifact.Sha256, inspected.ActualSha256,
                StringComparison.OrdinalIgnoreCase) ||
            session.Project.Artifacts.Count(a =>
                a.Id == inspected.Artifact.Id && a.Kind == StudioArtifactKind.SourceMap &&
                a.ByteLength == declaredBytes &&
                string.Equals(a.Sha256, inspected.ActualSha256,
                    StringComparison.OrdinalIgnoreCase)) != 1) return null;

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
             mapping.HwirNodeId != graphNodeId))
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

    private static bool Sha256(string? value) =>
        value is { Length: 64 } && value.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static bool SafeRelativePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !Path.IsPathRooted(path) &&
        !path.Contains(':') &&
        !path.Replace('\\', '/').Split('/').Any(segment =>
            segment is "" or "." or "..");
}
