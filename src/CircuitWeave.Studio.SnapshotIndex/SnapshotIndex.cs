using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;

namespace CircuitWeave.Studio.SnapshotIndex;

/// <summary>Independent, additive adapter; no changes to producer or graph/manifest v1.</summary>
public static class SnapshotIndexContract
{
    public const string Version = "cwstudio.snapshot-index/v1";
}

/// <summary>
/// Explicit, unqualified build identity supplied by the caller. The unreferenced
/// studio-build-state.json is never used as an evidence authority or an implicit key.
/// </summary>
public sealed record SnapshotBuildIdentity(
    string SchemaVersion,
    string BuildId,
    string TargetName,
    string TargetFamily,
    string BackendId,
    string? SourceDigest,
    string? BindingsLockDigest,
    string? ToolchainDigest,
    IReadOnlyList<string> DeclaredSourceIdentities);

public sealed record SnapshotIndexLimits(
    int MaxNodes = 200_000,
    int MaxEdges = 500_000,
    int MaxArtifacts = 10_000,
    int MaxPageSize = 4_096,
    long MaxArtifactBytes = 32L * 1024 * 1024,
    long MaxTotalArtifactBytes = 128L * 1024 * 1024,
    long MaxManifestBytes = 4L * 1024 * 1024)
{
    public void Validate()
    {
        if (MaxNodes is < 1 or > 200_000 || MaxEdges is < 1 or > 500_000 ||
            MaxArtifacts is < 1 or > 10_000 || MaxPageSize is < 1 or > 4_096 ||
            MaxArtifactBytes is < 1 or > 32L * 1024 * 1024 ||
            MaxTotalArtifactBytes < MaxArtifactBytes ||
            MaxTotalArtifactBytes > 128L * 1024 * 1024 ||
            MaxManifestBytes is < 1 or > 4L * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(SnapshotIndexLimits),
                "Snapshot limits must be within fixed safe ceilings.");
    }
}

public sealed record IndexedNode(string Id, string ContentDigest);
public sealed record IndexedArtifact(
    string Id, StudioArtifactKind Kind, string RelativePath, string Sha256, long ByteLength);
public sealed record SnapshotReadTelemetry(long BytesHashed, int FilesHashed, TimeSpan Duration);

/// <summary>Immutable structural metadata, never verification evidence.</summary>
public sealed class SnapshotMetadataIndex
{
    internal SnapshotMetadataIndex(
        string projectId, string manifestId, string graphSnapshotId,
        SnapshotBuildIdentity build, string graphDigest,
        ImmutableArray<IndexedNode> nodes, ImmutableArray<IndexedArtifact> artifacts,
        string cacheDigest, SnapshotReadTelemetry telemetry)
    {
        ProjectId = projectId;
        ManifestId = manifestId;
        GraphSnapshotId = graphSnapshotId;
        Build = build;
        GraphDigest = graphDigest;
        Nodes = nodes;
        Artifacts = artifacts;
        CacheDigest = cacheDigest;
        Telemetry = telemetry;
        // Conservative UTF-16 accounting, not a claim of exact CLR heap consumption.
        // A fixed per-record constant alone can badly undercount long graph IDs and
        // source identities, allowing a small LRU budget to retain large payloads.
        EstimatedBytes = EstimateResidentBytes(projectId, manifestId, graphSnapshotId,
            build, graphDigest, cacheDigest, nodes, artifacts);
    }

    public string SchemaVersion => SnapshotIndexContract.Version;
    public string ProjectId { get; }
    /// <summary>SHA-256 of the root manifest bytes, NOT a producer-assigned ID or proof.</summary>
    public string ManifestId { get; }
    public string GraphSnapshotId { get; }
    public SnapshotBuildIdentity Build { get; }
    public string GraphDigest { get; }
    public ImmutableArray<IndexedNode> Nodes { get; }
    public ImmutableArray<IndexedArtifact> Artifacts { get; }
    public string CacheDigest { get; }
    public long EstimatedBytes { get; }
    public SnapshotReadTelemetry Telemetry { get; }
    public StudioEvidenceStatus EvidenceStatus => StudioEvidenceStatus.NotRun;
    public StudioDocumentTrust Trust => StudioDocumentTrust.StructuralOnly;

    private static long EstimateResidentBytes(
        string projectId, string manifestId, string graphSnapshotId,
        SnapshotBuildIdentity build, string graphDigest, string cacheDigest,
        ImmutableArray<IndexedNode> nodes, ImmutableArray<IndexedArtifact> artifacts)
    {
        static long StringBytes(string? value) => value is null ? 0L :
            checked(32L + 2L * value.Length);
        long bytes = 512;
        foreach (var value in new[] { projectId, manifestId, graphSnapshotId,
                     graphDigest, cacheDigest, build.SchemaVersion, build.BuildId,
                     build.TargetName, build.TargetFamily, build.BackendId,
                     build.SourceDigest, build.BindingsLockDigest, build.ToolchainDigest })
            bytes = checked(bytes + StringBytes(value));
        foreach (var node in nodes)
            bytes = checked(bytes + 64L + StringBytes(node.Id) + StringBytes(node.ContentDigest));
        foreach (var artifact in artifacts)
            bytes = checked(bytes + 80L + StringBytes(artifact.Id) +
                StringBytes(artifact.RelativePath) + StringBytes(artifact.Sha256));
        foreach (var identity in build.DeclaredSourceIdentities)
            bytes = checked(bytes + 24L + StringBytes(identity));
        return bytes;
    }
}

/// <summary>Index from an already accepted session; never reads or evaluates source/RTL/traces.</summary>
public sealed class SnapshotIndexBuilder
{
    private readonly SnapshotIndexLimits _limits;

    public SnapshotIndexBuilder(SnapshotIndexLimits? limits = null)
    {
        _limits = limits ?? new();
        _limits.Validate();
    }

    public SnapshotMetadataIndex Create(
        StudioWorkspaceSession accepted, SnapshotBuildIdentity build,
        string manifestSha256, CancellationToken cancellationToken = default,
        SnapshotReadTelemetry? telemetry = null)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        ArgumentNullException.ThrowIfNull(build);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateBuild(build);
        CheckSha(manifestSha256, "Manifest SHA-256");
        var project = accepted.Project;
        var graph = accepted.Graph;
        if (project.SchemaVersion != StudioContractVersions.Project ||
            graph.SchemaVersion != StudioContractVersions.Graph ||
            string.IsNullOrWhiteSpace(project.ProjectId) ||
            string.IsNullOrWhiteSpace(graph.SnapshotId) ||
            graph.Nodes is null || graph.Edges is null || project.Artifacts is null)
            throw new InvalidDataException("Unsupported snapshot schema or identity.");
        if (graph.Nodes.Count > _limits.MaxNodes || graph.Edges.Count > _limits.MaxEdges ||
            project.Artifacts.Count > _limits.MaxArtifacts ||
            project.Artifacts.Any(a => a is null))
            throw new InvalidDataException("Snapshot index limits exceeded.");
        if (StudioSnapshotValidator.Validate(graph).Count != 0)
            throw new InvalidDataException("Invalid graph structure.");
        if (accepted.Artifacts is null || accepted.Artifacts.Count != project.Artifacts.Count)
            throw new InvalidDataException("Accepted artifact inspections are incomplete.");
        var projectArtifactIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var artifact in project.Artifacts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (artifact is null || string.IsNullOrWhiteSpace(artifact.Id) ||
                !projectArtifactIds.Add(artifact.Id))
                throw new InvalidDataException("Duplicate or empty project artifact identity.");
        }

        var sourceIds = build.DeclaredSourceIdentities.OrderBy(x => x, StringComparer.Ordinal).ToImmutableArray();
        if (sourceIds.Distinct(StringComparer.Ordinal).Count() != sourceIds.Length)
            throw new InvalidDataException("Duplicate declared source identity.");
        if (accepted.SourceMap is { } map)
        {
            if (map.SchemaVersion != StudioContractVersions.SourceMap ||
                map.SnapshotId != project.ProjectId ||
                map.Completeness is not ("partial" or "complete") ||
                map.Mappings is null || map.Mappings.Count > _limits.MaxNodes)
                throw new InvalidDataException("Stale or unsupported source map.");
            var nodeIds = graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
            var mappingIds = new HashSet<string>(StringComparer.Ordinal);
            var mappedSourceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in map.Mappings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (m is null || !nodeIds.Contains(m.GraphNodeId) ||
                    !mappingIds.Add(m.GraphNodeId) ||
                    m.Source is null || string.IsNullOrWhiteSpace(m.Source.Repository) ||
                    string.IsNullOrWhiteSpace(m.Source.Commit) ||
                    string.IsNullOrWhiteSpace(m.Source.RelativePath) ||
                    string.IsNullOrWhiteSpace(m.SourceIdentityDigest))
                    throw new InvalidDataException("Stale source map graph/source identity.");
                mappedSourceIds.Add(m.SourceIdentityDigest);
            }
            // A partial source map need not cover every declared source. Even a
            // "complete" graph mapping is not a promise about unused source files.
            // Every *mapped* identity must nevertheless be declared by this build.
            if (!mappedSourceIds.IsSubsetOf(sourceIds))
                throw new InvalidDataException("Stale source map: undeclared source identity.");
        }

        var inspected = new Dictionary<string, StudioArtifactInspection>(StringComparer.Ordinal);
        foreach (var item in accepted.Artifacts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (item is null || !inspected.TryAdd(item.Artifact.Id, item))
                throw new InvalidDataException("Duplicate accepted artifact inspection.");
        }
        var artifacts = ImmutableArray.CreateBuilder<IndexedArtifact>(project.Artifacts.Count);
        long bytes = 0;
        foreach (var a in project.Artifacts.OrderBy(a => a.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (a is null || string.IsNullOrWhiteSpace(a.Id) ||
                a.ByteLength is null || a.Sha256 is null ||
                !inspected.TryGetValue(a.Id, out var observation) ||
                !a.Equals(observation.Artifact) || !observation.HasDeclaredDigest ||
                !string.Equals(a.Sha256, observation.ActualSha256, StringComparison.Ordinal) ||
                observation.ActualSize != a.ByteLength || a.ByteLength > _limits.MaxArtifactBytes)
                throw new InvalidDataException("Artifact pin/inspection mismatch.");
            CheckSha(a.Sha256, "Artifact SHA-256");
            bytes = checked(bytes + a.ByteLength.Value);
            if (bytes > _limits.MaxTotalArtifactBytes)
                throw new InvalidDataException("Total artifact bytes exceeded.");
            artifacts.Add(new(a.Id, a.Kind, a.RelativePath, a.Sha256, a.ByteLength.Value));
        }

        if (inspected.Count != projectArtifactIds.Count ||
            inspected.Keys.Any(id => !projectArtifactIds.Contains(id)))
            throw new InvalidDataException("Unexpected accepted artifact inspection.");

        var nodeBuilder = ImmutableArray.CreateBuilder<IndexedNode>(graph.Nodes.Count);
        foreach (var node in graph.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            nodeBuilder.Add(new(node.Id, DigestNode(node)));
        }
        var nodes = nodeBuilder.MoveToImmutable();
        using var graphHash = new HashWriter();
        graphHash.Add("graph-metadata/v1");
        graphHash.Add(graph.SchemaVersion);
        graphHash.Add(graph.SnapshotId);
        graphHash.Add(graph.TopModuleId);
        graphHash.Add(graph.Title);
        graphHash.Add(graph.Notice);
        graphHash.Add(graph.Trust.ToString());
        graphHash.Add(graph.Provenance is null ? "absent" : "present");
        if (graph.Provenance is { } provenance)
        {
            // Informational only: an untrusted VerificationDigest cannot prove anything.
            graphHash.Add(provenance.SourceDigest);
            graphHash.Add(provenance.BindingsLockDigest);
            graphHash.Add(provenance.HwirDigest);
            graphHash.Add(provenance.RtlDigest);
            graphHash.Add(provenance.ToolchainDigest);
            graphHash.Add(provenance.VerificationDigest);
        }
        graphHash.Add("nodes");
        graphHash.Add(nodes.Length.ToString(CultureInfo.InvariantCulture));
        foreach (var node in nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            graphHash.Add(node.Id);
            graphHash.Add(node.ContentDigest);
        }
        graphHash.Add("edges");
        graphHash.Add(graph.Edges.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var edge in graph.Edges.OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            graphHash.Add(edge.Id);
            graphHash.Add(edge.FromId);
            graphHash.Add(edge.ToId);
            graphHash.Add(edge.Kind.ToString());
            graphHash.Add(edge.Label);
        }
        var graphDigest = graphHash.Finish();
        var frozen = build with { DeclaredSourceIdentities = sourceIds };
        using var key = new HashWriter();
        foreach (var field in new[] { SnapshotIndexContract.Version, project.ProjectId,
                     manifestSha256, graph.SnapshotId, graphDigest,
                     build.BuildId, build.TargetName, build.TargetFamily, build.BackendId,
                     build.SourceDigest, build.BindingsLockDigest, build.ToolchainDigest })
            key.Add(field);
        key.Add("declared-source-identities");
        key.Add(sourceIds.Length.ToString(CultureInfo.InvariantCulture));
        foreach (var sourceId in sourceIds) key.Add(sourceId);
        key.Add("artifacts");
        key.Add(artifacts.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var a in artifacts)
        {
            key.Add(a.Id);
            key.Add(a.Kind.ToString());
            key.Add(a.RelativePath);
            key.Add(a.Sha256);
            key.Add(a.ByteLength.ToString(CultureInfo.InvariantCulture));
        }
        return new SnapshotMetadataIndex(project.ProjectId, manifestSha256, graph.SnapshotId,
            frozen, graphDigest, nodes, artifacts.MoveToImmutable(), key.Finish(),
            telemetry ?? new SnapshotReadTelemetry(0, 0, TimeSpan.Zero));
    }

    private static string DigestNode(StudioGraphNode node)
    {
        using var hash = new HashWriter();
        hash.Add(node.Id);
        hash.Add(node.DisplayName);
        hash.Add(node.Kind.ToString());
        hash.Add(node.ModuleId);
        hash.Add(node.Width);
        if (node.Source is { } source)
        {
            hash.Add("source");
            hash.Add(source.Repository);
            hash.Add(source.Commit);
            hash.Add(source.RelativePath);
            hash.Add(source.Line?.ToString(CultureInfo.InvariantCulture));
            hash.Add(source.Column?.ToString(CultureInfo.InvariantCulture));
            hash.Add(source.Symbol);
        }
        else hash.Add(null);
        hash.Add(node.Properties is null ? "properties-absent" : "properties-present");
        if (node.Properties is not null)
        {
            hash.Add(node.Properties.Count.ToString(CultureInfo.InvariantCulture));
            foreach (var (k, v) in node.Properties.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                hash.Add(k);
                hash.Add(v);
            }
        }
        return hash.Finish();
    }

    internal static void ValidateBuild(SnapshotBuildIdentity b)
    {
        if (b.SchemaVersion != SnapshotIndexContract.Version ||
            string.IsNullOrWhiteSpace(b.BuildId) ||
            string.IsNullOrWhiteSpace(b.TargetName) ||
            string.IsNullOrWhiteSpace(b.TargetFamily) ||
            string.IsNullOrWhiteSpace(b.BackendId) ||
            b.DeclaredSourceIdentities is null || b.DeclaredSourceIdentities.Count > 100_000 ||
            b.DeclaredSourceIdentities.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 512) ||
            new[] { b.BuildId, b.TargetName, b.TargetFamily, b.BackendId }
                .Any(s => s.Length > 512))
            throw new InvalidDataException("Unknown index schema or incomplete build identity.");
        foreach (var digest in new[] { b.SourceDigest, b.BindingsLockDigest, b.ToolchainDigest })
            if (digest is not null) CheckSha(digest, "Declared digest");
    }

    internal static void CheckSha(string sha, string field)
    {
        if (sha is not { Length: 64 } || sha.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException(field + " must be lowercase SHA-256 hex.");
    }
}

internal sealed class HashWriter : IDisposable
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    public void Add(string? value)
    {
        Span<byte> prefix = stackalloc byte[4];
        if (value is null)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(prefix, -1);
            _hash.AppendData(prefix);
            return;
        }
        var bytes = Encoding.UTF8.GetBytes(value);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length);
        _hash.AppendData(prefix);
        _hash.AppendData(bytes);
    }
    public string Finish() => Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();
    public void Dispose() => _hash.Dispose();
}
