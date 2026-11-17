using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;

[assembly: InternalsVisibleTo("CircuitWeave.Studio.SnapshotIndex.Smoke")]

namespace CircuitWeave.Studio.SnapshotIndex;

/// <summary>
/// Revalidates an already accepted session's declared byte pins and root pointer on
/// every read. Does not follow metadata commands or reuse cached proof/status.
/// Cooperative-filesystem protection, not atomic multi-file POSIX/Windows transactions.
/// </summary>
public sealed class SnapshotIndexReader
{
    private readonly SnapshotIndexLimits _limits;
    private readonly SnapshotIndexBuilder _builder;
    private readonly Func<CancellationToken, ValueTask>? _testAfterFirstArtifact;

    public SnapshotIndexReader(SnapshotIndexLimits? limits = null)
        : this(limits, null) { }

    // Deterministic read-race checkpoint used only by the same-assembly smoke test.
    internal SnapshotIndexReader(
        SnapshotIndexLimits? limits, Func<CancellationToken, ValueTask>? afterFirstArtifact)
    {
        _limits = limits ?? new();
        _limits.Validate();
        _builder = new(_limits);
        _testAfterFirstArtifact = afterFirstArtifact;
    }

    public async Task<SnapshotMetadataIndex> ReadAsync(
        StudioWorkspaceSession accepted, SnapshotBuildIdentity identity,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        ArgumentNullException.ThrowIfNull(identity);
        cancellationToken.ThrowIfCancellationRequested();
        SnapshotIndexBuilder.ValidateBuild(identity);
        if (accepted.Graph is null || accepted.Graph.Nodes is null ||
            accepted.Graph.Edges is null ||
            accepted.Graph.Nodes.Count > _limits.MaxNodes ||
            accepted.Graph.Edges.Count > _limits.MaxEdges ||
            accepted.Project is null || accepted.Project.Artifacts is null ||
            accepted.Project.Artifacts.Count > _limits.MaxArtifacts)
            throw new InvalidDataException("Accepted session exceeds structural limits.");
        var timer = Stopwatch.StartNew();
        var projectPath = Path.GetFullPath(accepted.ProjectPath);
        if (!string.Equals(Path.GetFileName(projectPath), "studio.project.json",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Not a studio.project.json pointer.");
        RejectReparse(projectPath);
        var before = await ReadBoundedAsync(projectPath, _limits.MaxManifestBytes,
            cancellationToken).ConfigureAwait(false);
        var beforeHash = Sha(before);
        ValidateManifest(before, accepted.Project);
        if (accepted.Project.Artifacts.Count > _limits.MaxArtifacts)
            throw new InvalidDataException("Too many artifacts.");
        long bytes = before.LongLength;
        int files = 0;
        var inspected = accepted.Artifacts.ToDictionary(a => a.Artifact.Id, StringComparer.Ordinal);
        var root = Path.GetDirectoryName(projectPath)!;
        var locator = new WorkspaceArtifactLocator();
        foreach (var artifact in accepted.Project.Artifacts.OrderBy(a => a.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (artifact.Sha256 is null || artifact.ByteLength is null ||
                !inspected.TryGetValue(artifact.Id, out var observation) ||
                !observation.HasDeclaredDigest ||
                !string.Equals(observation.ActualSha256, artifact.Sha256,
                    StringComparison.Ordinal) || observation.ActualSize != artifact.ByteLength)
                throw new InvalidDataException("Missing accepted artifact byte pin.");
            SnapshotIndexBuilder.CheckSha(artifact.Sha256, "Artifact pin");
            if (artifact.ByteLength > _limits.MaxArtifactBytes ||
                artifact.ByteLength > _limits.MaxTotalArtifactBytes - (bytes - before.LongLength))
                throw new InvalidDataException("Artifact byte budget exceeded.");
            var resolved = locator.ResolveExistingPath(root, artifact);
            // Accepted session must refer to this exact path, not a substituted sibling.
            if (!string.Equals(Path.GetFullPath(observation.AbsolutePath), resolved,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase :
                    StringComparison.Ordinal))
                throw new InvalidDataException("Accepted artifact path changed.");
            var (actualSha, actualBytes) = await HashFileAsync(resolved,
                _limits.MaxArtifactBytes, cancellationToken).ConfigureAwait(false);
            if (actualBytes != artifact.ByteLength ||
                !string.Equals(actualSha, artifact.Sha256, StringComparison.Ordinal))
                throw new InvalidDataException("Artifact bytes no longer match the SHA-256/length pin.");
            // Recheck path links after closing the file. Cannot completely prevent a
            // hostile writer swapping an ordinary path during the open operation.
            locator.ResolveExistingPath(root, artifact);
            bytes += actualBytes;
            files++;
            if (files == 1 && _testAfterFirstArtifact is not null)
                await _testAfterFirstArtifact(cancellationToken).ConfigureAwait(false);
        }
        RejectReparse(projectPath);
        var after = await ReadBoundedAsync(projectPath, _limits.MaxManifestBytes,
            cancellationToken).ConfigureAwait(false);
        bytes += after.LongLength;
        if (!string.Equals(beforeHash, Sha(after), StringComparison.Ordinal))
            throw new InvalidDataException("Root project pointer changed during snapshot indexing.");
        timer.Stop();
        return _builder.Create(accepted, identity, beforeHash, cancellationToken,
            new SnapshotReadTelemetry(bytes, files, timer.Elapsed));
    }

    private static void ValidateManifest(byte[] bytes, StudioProjectManifest accepted)
    {
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        RejectDuplicateProperties(doc.RootElement);
        var current = JsonSerializer.Deserialize<StudioProjectManifest>(bytes, StudioJson.Options)
                      ?? throw new InvalidDataException("Empty project manifest.");
        if (current.SchemaVersion != StudioContractVersions.Project ||
            current.SchemaVersion != accepted.SchemaVersion ||
            current.ProjectId != accepted.ProjectId ||
            current.Title != accepted.Title ||
            current.DefaultGraphArtifactId != accepted.DefaultGraphArtifactId ||
            current.Artifacts is null || accepted.Artifacts is null ||
            current.Artifacts.Count != accepted.Artifacts.Count)
            throw new InvalidDataException("Root project pointer no longer matches accepted project.");
        var byId = new Dictionary<string, StudioArtifactReference>(StringComparer.Ordinal);
        foreach (var a in accepted.Artifacts)
            if (a is null || !byId.TryAdd(a.Id, a))
                throw new InvalidDataException("Duplicate accepted artifact ID.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in current.Artifacts)
            if (a is null || !seen.Add(a.Id) ||
                !byId.TryGetValue(a.Id, out var original) || !a.Equals(original))
                throw new InvalidDataException("Root artifact IDs/pins differ from accepted project.");
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new InvalidDataException("Duplicate JSON metadata key.");
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray())
                RejectDuplicateProperties(child);
    }

    private static void RejectReparse(string path)
    {
        var parent = Path.GetDirectoryName(path)
                     ?? throw new InvalidDataException("Invalid root manifest path.");
        if (!File.Exists(path))
            throw new InvalidDataException("Missing root project pointer.");
        // Checking just the immediate parent misses a symlink/junction higher up
        // the workspace path. Fail closed instead of allowing an aliased workspace.
        for (DirectoryInfo? directory = new DirectoryInfo(parent); directory is not null;
             directory = directory.Parent)
            if (!directory.Exists ||
                (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked workspace ancestor is forbidden.");
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked root project pointer is forbidden.");
    }

    private static async Task<byte[]> ReadBoundedAsync(
        string path, long maxBytes, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 65_536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length > maxBytes)
            throw new InvalidDataException("Manifest exceeds byte budget.");
        using var buffer = new MemoryStream();
        var chunk = new byte[65_536];
        int size;
        while ((size = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) != 0)
        {
            ct.ThrowIfCancellationRequested();
            if (buffer.Length + size > maxBytes)
                throw new InvalidDataException("Manifest grew beyond byte budget.");
            buffer.Write(chunk, 0, size);
        }
        return buffer.ToArray();
    }

    private static async Task<(string Digest, long ByteCount)> HashFileAsync(
        string path, long maxBytes, CancellationToken ct)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 65_536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (file.Length > maxBytes) throw new InvalidDataException("Artifact exceeds byte budget.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var chunk = new byte[65_536];
        long total = 0;
        int read;
        while ((read = await file.ReadAsync(chunk, ct).ConfigureAwait(false)) != 0)
        {
            ct.ThrowIfCancellationRequested();
            total += read;
            if (total > maxBytes) throw new InvalidDataException("Artifact grew beyond byte budget.");
            hash.AppendData(chunk.AsSpan(0, read));
        }
        return (Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), total);
    }

    private static string Sha(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
