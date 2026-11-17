using System.Collections.Immutable;
using System.Diagnostics;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.SnapshotIndex;

public enum SnapshotChange { Added, Removed, Changed }
public sealed record NodeDiff(string Id, SnapshotChange Change, string? OldDigest, string? NewDigest);
public sealed record ArtifactDiff(
    string Id, SnapshotChange Change, string? OldDigest, string? NewDigest);

/// <summary>Independent offsets permit bounded paging without materializing a giant diff.</summary>
public sealed record SnapshotDiffPage(
    ImmutableArray<NodeDiff> Nodes,
    ImmutableArray<ArtifactDiff> Artifacts,
    int TotalNodeChanges,
    int TotalArtifactChanges,
    int? NextNodeOffset,
    int? NextArtifactOffset,
    TimeSpan Duration,
    StudioEvidenceStatus EvidenceStatus = StudioEvidenceStatus.NotRun)
{
    /// <summary>
    /// Graph metadata or edge changes are reported even when node/artifact pages are empty.
    /// This flag represents structural difference, never verification evidence.
    /// </summary>
    public bool GraphChanged { get; init; }
}

/// <summary>Sorted identity merge: O(nodes + artifacts), O(pageSize) additional memory.</summary>
public sealed class SnapshotDiffEngine
{
    private readonly SnapshotIndexLimits _limits;
    public SnapshotDiffEngine(SnapshotIndexLimits? limits = null)
    {
        _limits = limits ?? new();
        _limits.Validate();
    }

    public SnapshotDiffPage DiffPage(
        SnapshotMetadataIndex before, SnapshotMetadataIndex after,
        int nodeOffset = 0, int artifactOffset = 0, int pageSize = 512,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (before.SchemaVersion != SnapshotIndexContract.Version ||
            after.SchemaVersion != SnapshotIndexContract.Version ||
            before.Build.SchemaVersion != SnapshotIndexContract.Version ||
            after.Build.SchemaVersion != SnapshotIndexContract.Version ||
            before.ProjectId != after.ProjectId)
            throw new InvalidDataException("Cannot compare different projects or index schemas.");
        if (nodeOffset < 0 || artifactOffset < 0 || pageSize < 1 ||
            pageSize > _limits.MaxPageSize ||
            before.Nodes.Length > _limits.MaxNodes || after.Nodes.Length > _limits.MaxNodes ||
            before.Artifacts.Length > _limits.MaxArtifacts ||
            after.Artifacts.Length > _limits.MaxArtifacts)
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Diff paging budget exceeded.");
        cancellationToken.ThrowIfCancellationRequested();
        var stopwatch = Stopwatch.StartNew();
        var nodeChanges = ImmutableArray.CreateBuilder<NodeDiff>();
        var artifactChanges = ImmutableArray.CreateBuilder<ArtifactDiff>();
        var nodes = MergeNodes(before.Nodes, after.Nodes, nodeOffset, pageSize,
            nodeChanges, cancellationToken);
        var artifacts = MergeArtifacts(before.Artifacts, after.Artifacts, artifactOffset,
            pageSize, artifactChanges, cancellationToken);
        stopwatch.Stop();
        return new(nodeChanges.ToImmutable(), artifactChanges.ToImmutable(),
            nodes, artifacts, nodeOffset + nodeChanges.Count < nodes
                ? nodeOffset + nodeChanges.Count : null,
            artifactOffset + artifactChanges.Count < artifacts
                ? artifactOffset + artifactChanges.Count : null, stopwatch.Elapsed)
        {
            GraphChanged = !string.Equals(before.GraphDigest, after.GraphDigest,
                StringComparison.Ordinal)
        };
    }

    private static int MergeNodes(
        ImmutableArray<IndexedNode> left, ImmutableArray<IndexedNode> right,
        int skip, int take, ImmutableArray<NodeDiff>.Builder page, CancellationToken ct)
    {
        int l = 0, r = 0, changes = 0;
        while (l < left.Length || r < right.Length)
        {
            if (((l + r) & 1023) == 0) ct.ThrowIfCancellationRequested();
            int cmp = l == left.Length ? 1 : r == right.Length ? -1 :
                StringComparer.Ordinal.Compare(left[l].Id, right[r].Id);
            NodeDiff? diff;
            if (cmp < 0)
            {
                var a = left[l++];
                diff = new(a.Id, SnapshotChange.Removed, a.ContentDigest, null);
            }
            else if (cmp > 0)
            {
                var b = right[r++];
                diff = new(b.Id, SnapshotChange.Added, null, b.ContentDigest);
            }
            else
            {
                var a = left[l++];
                var b = right[r++];
                diff = a.ContentDigest == b.ContentDigest ? null :
                    new NodeDiff(a.Id, SnapshotChange.Changed, a.ContentDigest, b.ContentDigest);
            }
            if (diff is null) continue;
            if (changes >= skip && changes - skip < take) page.Add(diff);
            changes++;
        }
        return changes;
    }

    private static int MergeArtifacts(
        ImmutableArray<IndexedArtifact> left, ImmutableArray<IndexedArtifact> right,
        int skip, int take, ImmutableArray<ArtifactDiff>.Builder page, CancellationToken ct)
    {
        int l = 0, r = 0, changes = 0;
        while (l < left.Length || r < right.Length)
        {
            if (((l + r) & 1023) == 0) ct.ThrowIfCancellationRequested();
            int cmp = l == left.Length ? 1 : r == right.Length ? -1 :
                StringComparer.Ordinal.Compare(left[l].Id, right[r].Id);
            ArtifactDiff? diff;
            if (cmp < 0)
            {
                var a = left[l++];
                diff = new(a.Id, SnapshotChange.Removed, a.Sha256, null);
            }
            else if (cmp > 0)
            {
                var b = right[r++];
                diff = new(b.Id, SnapshotChange.Added, null, b.Sha256);
            }
            else
            {
                var a = left[l++];
                var b = right[r++];
                diff = a == b ? null :
                    new ArtifactDiff(a.Id, SnapshotChange.Changed, a.Sha256, b.Sha256);
            }
            if (diff is null) continue;
            if (changes >= skip && changes - skip < take) page.Add(diff);
            changes++;
        }
        return changes;
    }
}
