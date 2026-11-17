using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.HybridCpuInspector;

/// <summary>
/// Fail-closed reader for the S15 consumer-side cwstudio.cpu-probes/v1 adapter.
/// This is NOT a claim that a producer already publishes this schema. Callers
/// must supply the expected snapshot/artifact identity and digest independently
/// of the file being read. File integrity is not independent CPU verification.
/// No metadata-specified executable, command, path or plugin is ever used.
/// </summary>
public sealed class CpuProbeReader
{
    public const string SchemaVersion = "cwstudio.cpu-probes/v1";
    public const int MaximumBytes = 2 * 1024 * 1024;
    public const int MaximumObservations = 20_000;

    public async Task<StudioLoadResult<CpuInspectionSnapshot>> ReadAsync(
        string artifactPath, CpuProbeArtifact expectedArtifact,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(artifactPath);
        ArgumentNullException.ThrowIfNull(expectedArtifact);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            ValidateExpectedArtifact(expectedArtifact);
            // A leaf-only check can be bypassed with a symlinked parent directory.
            // The trusted workspace loader must still pin the root/opened handle:
            // this path check does NOT eliminate check/open races.
            var fullPath = Path.GetFullPath(artifactPath);
            RejectReparseComponents(fullPath, cancellationToken);

            await using var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read,
                FileShare.Read, 8192, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length == 0 || file.Length > MaximumBytes ||
                file.Length != expectedArtifact.ByteLength)
                throw new InvalidDataException("Probe artifact byte length mismatch or exceeds limit.");
            using var buffer = new MemoryStream((int)file.Length);
            var chunk = new byte[8192];
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = await file.ReadAsync(chunk.AsMemory(), cancellationToken);
                if (read == 0) break;
                if (buffer.Length + read > MaximumBytes ||
                    buffer.Length + read > expectedArtifact.ByteLength)
                    throw new InvalidDataException("Probe artifact grew past declared bounds.");
                buffer.Write(chunk, 0, read);
            }
            var bytes = buffer.ToArray();
            if (bytes.LongLength != expectedArtifact.ByteLength)
                throw new InvalidDataException("Probe artifact byte length changed during read.");
            var digest = Convert.ToHexString(SHA256.HashData(bytes));
            if (!digest.Equals(expectedArtifact.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Probe artifact SHA-256 mismatch (byte integrity only).");

            using var document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow });
            RejectDuplicateJsonProperties(document.RootElement, cancellationToken);
            var snapshot = Parse(document.RootElement,
                expectedArtifact with { Sha256 = digest.ToLowerInvariant() }, cancellationToken);
            return new StudioLoadResult<CpuInspectionSnapshot>(snapshot, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or ArgumentException or
            UnauthorizedAccessException or OverflowException)
        {
            return new StudioLoadResult<CpuInspectionSnapshot>(null, "CPU probes blocked: " + ex.Message);
        }
    }

    private static void RejectReparseComponents(string fullPath, CancellationToken token)
    {
        // Traverse from the selected file up to its filesystem root. This rejects
        // an existing symlink/junction in *any* path component, not only the leaf.
        // It is defense in depth, not a substitute for workspace-root anchoring.
        for (string? part = fullPath; part is not null; part = Path.GetDirectoryName(part))
        {
            token.ThrowIfCancellationRequested();
            if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse point in CPU probe artifact path refused.");
        }
    }

    private static CpuInspectionSnapshot Parse(
        JsonElement root, CpuProbeArtifact artifact, CancellationToken token)
    {
        Shape(root,
            ["schemaVersion", "snapshotId", "artifactId", "probeSetId", "disposition",
                "contexts", "lanes", "probes"]);
        if (RequiredString(root, "schemaVersion") != SchemaVersion)
            throw new InvalidDataException("Unsupported CPU probe schema version.");
        if (RequiredString(root, "disposition") != "candidateUnqualified")
            throw new InvalidDataException("Forged qualified/Passed probe disposition refused.");
        if (RequiredString(root, "snapshotId") != artifact.SnapshotId ||
            RequiredString(root, "artifactId") != artifact.ArtifactId ||
            RequiredString(root, "probeSetId") != artifact.ProbeSetId)
            throw new InvalidDataException("CPU probe snapshot/artifact/probe-set identity mismatch.");

        var tags = new HashSet<string>(StringComparer.Ordinal);
        var contextsJson = RequiredArray(root, "contexts");
        if (contextsJson.GetArrayLength() != 4)
            throw new InvalidDataException("Expected exactly 4 declared SMT contexts.");
        var contexts = ImmutableArray.CreateBuilder<CpuSmtContext>(4);
        var contextIds = new HashSet<int>();
        foreach (var item in contextsJson.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            Shape(item, ["contextId", "sourceTag"]);
            var id = RequiredInt(item, "contextId", 0, 3);
            var tag = UniqueTag(item, "sourceTag", tags);
            if (!contextIds.Add(id)) throw new InvalidDataException("Duplicate SMT context ID.");
            contexts.Add(new CpuSmtContext(id, tag));
        }
        var lanesJson = RequiredArray(root, "lanes");
        if (lanesJson.GetArrayLength() != 8)
            throw new InvalidDataException("Missing lane probe declaration: expected lanes 0..7.");
        var lanes = ImmutableArray.CreateBuilder<CpuIssueLane>(8);
        var laneIds = new HashSet<int>();
        foreach (var item in lanesJson.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            Shape(item, ["laneId", "laneType", "hardPinned", "sourceTag"]);
            var id = RequiredInt(item, "laneId", 0, 7);
            var laneType = ReadLaneType(RequiredString(item, "laneType"));
            if (laneType != CpuInspectorTopology.ExpectedLaneType(id))
                throw new InvalidDataException("Lane declared type disagrees with CPU topology.");
            var hardPinned = RequiredBoolean(item, "hardPinned");
            if (hardPinned && id != 6)
                throw new InvalidDataException("HardPinned is only legal for sourced lane 6.");
            var tag = UniqueTag(item, "sourceTag", tags);
            if (!laneIds.Add(id)) throw new InvalidDataException("Duplicate lane ID.");
            lanes.Add(new CpuIssueLane(id, laneType, hardPinned, tag));
        }
        var probesJson = RequiredArray(root, "probes");
        if (probesJson.GetArrayLength() > MaximumObservations)
            throw new InvalidDataException("Too many CPU probe observations.");
        var observations = ImmutableArray.CreateBuilder<CpuProbeObservation>(probesJson.GetArrayLength());
        // The v1 format has no delta-cycle/event-order field. Two records for the
        // same signal at the same timestamp cannot be distinguished, even if their
        // sourceTag values differ. Reject them rather than inflating the heatmap
        // or displaying contradictory register/operation values as hardware facts.
        var seenSignalSamples = new HashSet<(string SignalId, long Timestamp)>();
        long lastCycle = -1, lastTimestamp = -1, lastRetire = -1;
        foreach (var item in probesJson.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            Shape(item,
                ["origin", "sourceTag", "signalId", "contextId", "laneId",
                    "laneType", "cycle", "timestamp", "kind"],
                ["state", "operation", "registerName", "registerValue", "trapCode", "retireSequence"]);
            if (RequiredString(item, "origin") != "probe")
                throw new InvalidDataException("Inferred/artificial scheduler or CPU event refused.");
            var sourceTag = UniqueTag(item, "sourceTag", tags);
            var signalId = RequiredString(item, "signalId");
            RequireToken(signalId, "signalId");
            var contextId = RequiredInt(item, "contextId", 0, 3);
            var laneId = RequiredInt(item, "laneId", 0, 7);
            var type = ReadLaneType(RequiredString(item, "laneType"));
            if (type != CpuInspectorTopology.ExpectedLaneType(laneId))
                throw new InvalidDataException("Event lane type contradicts source lane declaration.");
            var cycle = RequiredLong(item, "cycle");
            var timestamp = RequiredLong(item, "timestamp");
            if (cycle < 0 || timestamp < 0 || cycle < lastCycle || timestamp < lastTimestamp)
                throw new InvalidDataException("Inconsistent/non-monotonic probe cycle or timestamp.");
            if (!seenSignalSamples.Add((signalId, timestamp)))
                throw new InvalidDataException(
                    "Duplicate/ambiguous signal sample at the same timestamp refused.");
            lastCycle = cycle;
            lastTimestamp = timestamp;
            var kind = ReadKind(RequiredString(item, "kind"));
            if (kind == CpuProbeKind.Lsu && laneId is not (4 or 5) ||
                kind == CpuProbeKind.DmaMatrixTile && laneId != 6 ||
                kind == CpuProbeKind.BranchSystem && laneId != 7)
                throw new InvalidDataException("Subsystem probe is assigned to an incompatible lane.");
            var state = OptionalString(item, "state");
            var operation = OptionalString(item, "operation");
            var reg = OptionalString(item, "registerName");
            var value = OptionalString(item, "registerValue");
            var trap = OptionalString(item, "trapCode");
            var retire = OptionalLong(item, "retireSequence");
            if ((state is not null && kind is not (CpuProbeKind.Scheduler or CpuProbeKind.Lsu or CpuProbeKind.DmaMatrixTile)) ||
                (operation is not null && kind is not (CpuProbeKind.Issue or CpuProbeKind.Lsu or
                    CpuProbeKind.DmaMatrixTile or CpuProbeKind.BranchSystem)) ||
                ((reg is not null || value is not null) && kind is not (CpuProbeKind.Srf or CpuProbeKind.Retire)) ||
                (reg is null) != (value is null) ||
                (trap is not null && kind != CpuProbeKind.Trap) ||
                (retire is not null && kind != CpuProbeKind.Retire))
                throw new InvalidDataException("Probe payload does not match subsystem kind.");
            if (kind == CpuProbeKind.Srf && reg is null ||
                kind == CpuProbeKind.Trap && trap is null ||
                kind == CpuProbeKind.Retire && retire is null)
                throw new InvalidDataException("Required SRF/trap/retire payload missing.");
            if (retire.HasValue)
            {
                if (retire.Value < 0 || retire.Value <= lastRetire)
                    throw new InvalidDataException("Duplicate, negative or non-monotonic retire sequence.");
                lastRetire = retire.Value;
            }
            var provenance = new CpuProbeProvenance(artifact, sourceTag, signalId);
            observations.Add(new CpuProbeObservation(kind, contextId, laneId, type,
                cycle, timestamp, provenance, state, operation, reg, value, trap, retire));
        }
        return new CpuInspectionSnapshot(CpuInspectionMode.ImportedTrace,
            "HybridCPU source-tagged CPU probes (UNQUALIFIED)", artifact.SnapshotId,
            contexts.OrderBy(x => x.ContextId).ToImmutableArray(),
            lanes.OrderBy(x => x.LaneId).ToImmutableArray(),
            observations.MoveToImmutable(), artifact);
    }

    private static void ValidateExpectedArtifact(CpuProbeArtifact artifact)
    {
        RequireToken(artifact.ArtifactId, nameof(artifact.ArtifactId));
        RequireToken(artifact.SnapshotId, nameof(artifact.SnapshotId));
        RequireToken(artifact.ProbeSetId, nameof(artifact.ProbeSetId));
        if (artifact.ByteLength <= 0 || artifact.ByteLength > MaximumBytes ||
            artifact.Sha256 is null || artifact.Sha256.Length != 64 ||
            !artifact.Sha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
            throw new InvalidDataException("Expected artifact must carry bounded length and SHA-256.");
    }

    private static void RejectDuplicateJsonProperties(JsonElement element, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!keys.Add(property.Name))
                    throw new InvalidDataException("Duplicate JSON property: " + property.Name);
                RejectDuplicateJsonProperties(property.Value, token);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
                RejectDuplicateJsonProperties(child, token);
        }
    }

    private static void Shape(JsonElement item, string[] required, string[]? optional = null)
    {
        if (item.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected CPU probe object.");
        foreach (var name in required)
            if (!item.TryGetProperty(name, out _))
                throw new InvalidDataException("Missing required CPU probe property: " + name);
        foreach (var property in item.EnumerateObject())
            if (!required.Contains(property.Name, StringComparer.Ordinal) &&
                (optional is null || !optional.Contains(property.Name, StringComparer.Ordinal)))
                throw new InvalidDataException("Unknown/unsupported CPU probe property: " + property.Name);
    }

    private static JsonElement RequiredArray(JsonElement item, string property)
    {
        var value = item.GetProperty(property);
        if (value.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Expected array: " + property);
        return value;
    }

    private static string RequiredString(JsonElement item, string property)
    {
        var value = item.GetProperty(property);
        if (value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Expected string: " + property);
        var str = value.GetString()!;
        if (str.Length == 0 || str.Length > 256 || str.Any(char.IsControl))
            throw new InvalidDataException("Missing/invalid bounded string: " + property);
        return str;
    }

    private static string? OptionalString(JsonElement item, string property) =>
        item.TryGetProperty(property, out _) ? RequiredString(item, property) : null;

    private static int RequiredInt(JsonElement item, string property, int min, int max)
    {
        var el = item.GetProperty(property);
        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out var value) ||
            value < min || value > max)
            throw new InvalidDataException("Out-of-range " + property);
        return value;
    }

    private static long RequiredLong(JsonElement item, string property)
    {
        var el = item.GetProperty(property);
        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt64(out var value))
            throw new InvalidDataException("Invalid 64-bit " + property);
        return value;
    }

    private static long? OptionalLong(JsonElement item, string property) =>
        item.TryGetProperty(property, out _) ? RequiredLong(item, property) : null;

    private static bool RequiredBoolean(JsonElement item, string property) =>
        item.GetProperty(property).ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("Expected boolean: " + property)
        };

    private static string UniqueTag(JsonElement item, string property, HashSet<string> tags)
    {
        var tag = RequiredString(item, property);
        RequireToken(tag, property);
        if (!tags.Add(tag)) throw new InvalidDataException("Duplicate CPU probe source tag: " + tag);
        return tag;
    }

    private static void RequireToken(string? token, string field)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 128 ||
            !token.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or
                >= '0' and <= '9' or '_' or '-' or ':' or '.' or '/' or '#'))
            throw new InvalidDataException("Invalid source identity token: " + field);
    }

    private static CpuLaneType ReadLaneType(string name) => name switch
    {
        "ALU" => CpuLaneType.Alu,
        "LSU" => CpuLaneType.Lsu,
        "DMA/MatrixTile" => CpuLaneType.DmaMatrixTile,
        "Branch/System" => CpuLaneType.BranchSystem,
        _ => throw new InvalidDataException("Unrecognized declared lane type.")
    };

    private static CpuProbeKind ReadKind(string name) => name switch
    {
        "issue" => CpuProbeKind.Issue,
        "scheduler" => CpuProbeKind.Scheduler,
        "srf" => CpuProbeKind.Srf,
        "lsu" => CpuProbeKind.Lsu,
        "dmaMatrixTile" => CpuProbeKind.DmaMatrixTile,
        "branchSystem" => CpuProbeKind.BranchSystem,
        "trap" => CpuProbeKind.Trap,
        "retire" => CpuProbeKind.Retire,
        _ => throw new InvalidDataException("Unrecognized CPU probe kind.")
    };
}
