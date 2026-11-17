// SPDX-License-Identifier: GPL-3.0-only
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components;

namespace CircuitWeave.Studio.WinUI.Accessibility;

/// <summary>
/// F12 is allowed to reveal an already-published, unique source location in the
/// existing read-only Traceability view. It does NOT infer RTL/net/physical
/// source locations from matching names, tool receipts or a synthetic graph.
/// </summary>
internal static class Ux14ExactDefinition
{
    internal static TraceabilityRelationRow? Resolve(
        TraceabilityProjection? projection,
        StudioWorkspaceSession? accepted,
        string? selectedNodeId,
        bool stale)
    {
        if (stale || projection is null || accepted is null ||
            string.IsNullOrEmpty(selectedNodeId) ||
            !string.Equals(projection.ProjectId, accepted.Project.ProjectId, StringComparison.Ordinal) ||
            !string.Equals(projection.GraphSnapshotId, accepted.Graph.SnapshotId, StringComparison.Ordinal) ||
            string.IsNullOrEmpty(projection.SourceMapSha256))
            return null;

        // Match the single admitted, digest-checked published source-map.
        // No source-map digest means no exact keyboard jump.
        StudioArtifactInspection[] sourceMaps = accepted.Artifacts.Where(a => a.Artifact.Kind == StudioArtifactKind.SourceMap)
            .Take(2).ToArray();
        if (sourceMaps.Length != 1 || !sourceMaps[0].HasDeclaredDigest ||
            !string.Equals(sourceMaps[0].ActualSha256, projection.SourceMapSha256,
                StringComparison.Ordinal) ||
            !string.Equals(sourceMaps[0].Artifact.Sha256, projection.SourceMapSha256,
                StringComparison.Ordinal))
            return null;

        // Exactly one admitted row; a declared source line is necessary for
        // "definition". A published display name alone is never a target.
        TraceabilityRelationRow[] matching = projection.Rows.Where(r =>
                r.Status == TraceabilityRelationStatus.ExactPublished &&
                string.Equals(r.GraphNodeId, selectedNodeId, StringComparison.Ordinal) &&
                r.Mapping?.Source.Line is > 0 &&
                string.Equals(r.SourceMapSha256, projection.SourceMapSha256, StringComparison.Ordinal))
            .Take(2).ToArray();
        return matching.Length == 1 ? matching[0] : null;
    }
}
