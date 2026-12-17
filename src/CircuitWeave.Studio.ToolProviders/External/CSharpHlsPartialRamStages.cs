using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Diagnostic snapshot of a failed run's retained, digest-checked artifacts.</summary>
public sealed class CSharpHlsPartialRamStage
{
    private readonly ReadOnlyMemory<byte> content;

    internal CSharpHlsPartialRamStage(string stage, string checkpointSha256, ReadOnlyMemory<byte> content)
    {
        Stage = stage;
        CheckpointSha256 = checkpointSha256;
        this.content = content;
    }

    public string Stage { get; }
    public string CheckpointSha256 { get; }
    public int ByteLength => content.Length;

    private const int PageBytes = 16 * 1024;
    public int PageCount => (content.Length + PageBytes - 1) / PageBytes;

    public string ReadPage(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, PageCount);
        int start = Boundary(index);
        int end = Boundary(index + 1);
        return Encoding.UTF8.GetString(content.Span[start..end]);
    }

    // Both neighboring pages use the same boundary, including for multi-byte UTF-8.
    private int Boundary(int index)
    {
        int offset = Math.Min(index * PageBytes, content.Length);
        while (offset > 0 && offset < content.Length && (content.Span[offset] & 0xc0) == 0x80) offset--;
        return offset;
    }

    public string Preview() => PageCount == 0 ? "" :
        ReadPage(0) + (PageCount > 1 ? "\n… Preview limited to 16 KiB." : "");
}

public static partial class CSharpHlsProducerHost
{
    private const int MaximumPartialStageBytes = 8 * 1024 * 1024;
    private static readonly JsonDocumentOptions PartialStageJson = new()
        { AllowDuplicateProperties = false, MaxDepth = 64 };

    private static async Task<IReadOnlyList<CSharpHlsPartialRamStage>> ReadPartialRamStagesAsync(
        string root, StudioCSharpHlsPartialArtifacts partial, CSharpHlsMemoryBirInput intent,
        string? failedSelection, CancellationToken token)
    {
        if (intent.ResumeCheckpoint is { } approved && !EqualDigest(approved.Sha256, partial.Bir.CheckpointSha256) ||
            (intent.Search is { } search
                ? failedSelection is null || !search.Includes(failedSelection)
                : failedSelection is not null && failedSelection != (intent.SharedOpcode ?? "dedicated")))
            throw new InvalidDataException("RAM stage lineage differs from the approved input.");

        var lineage = await ReadRamLineageAsync(root, partial.Bir.CheckpointSha256, partial.Architecture.CheckpointSha256,
            partial.Hwir.CheckpointSha256, partial.ArtifactSha256,
            intent.Search is null ? intent.SharedOpcode : failedSelection == "dedicated" ? null : failedSelection,
            MaximumPartialStageBytes, token, expectedBir: intent.PhysicalPlan?.Metrics.BirSha256).ConfigureAwait(false);
        return Array.AsReadOnly(new CSharpHlsPartialRamStage[]
        {
            new(partial.Bir.Stage, partial.Bir.CheckpointSha256, lineage.BirPayload),
            new(partial.Architecture.Stage, partial.Architecture.CheckpointSha256, lineage.ArchitecturePayload),
            new(partial.Hwir.Stage, partial.Hwir.CheckpointSha256, lineage.Artifact)
        });
    }

    private sealed record RamLineage(byte[] BirPayload, byte[] ArchitecturePayload, byte[] Artifact,
        byte[] ArchitectureManifest, byte[] HwirManifest);

    private static async Task<RamLineage> ReadRamLineageAsync(string root, string birPin, string architecturePin,
        string hwirPin, string artifactPin, string? policy, int limit, CancellationToken token,
        Func<string, byte[]>? retained = null, string? expectedBir = null)
    {
        var bir = await ReadAsync(birPin, [0, 1]).ConfigureAwait(false);
        var architecture = await ReadAsync(architecturePin, [0, 1, 2]).ConfigureAwait(false);
        var hwir = await ReadAsync(hwirPin, [0, 1, 2, 4]).ConfigureAwait(false);
        if (!architecture.Keys.Take(bir.Keys.Length).SequenceEqual(bir.Keys) ||
            !hwir.Keys.Take(architecture.Keys.Length).SequenceEqual(architecture.Keys))
            throw new InvalidDataException("RAM checkpoints do not form a single stage lineage.");

        using var architectureDoc = JsonDocument.Parse(architecture.Payload, PartialStageJson);
        var physical = architectureDoc.RootElement;
        if (physical.EnumerateObject().Count() != (policy is null ? 4 : 5) ||
            physical.GetProperty("Schema").GetString() != "circuitweave.memory-architecture-checkpoint/v3" ||
            physical.GetProperty("Allocation") is not { ValueKind: JsonValueKind.Object } allocation ||
            allocation.GetProperty("Opcode").GetString() != policy ||
            expectedBir is not null && !EqualDigest(allocation.GetProperty("BirSha256").GetString() ?? "", expectedBir) ||
            allocation.TryGetProperty("MemorySchedule", out _) ||
            physical.GetProperty("Implementation").GetString() != "transaction-fsm/v1" ||
            !EqualDigest(physical.GetProperty("Bir").GetString() ?? "", birPin) ||
            (physical.TryGetProperty("TemporalUnit", out var opcode) ? opcode.GetString() : null) !=
                policy)
            throw new InvalidDataException("RAM Architecture does not bind the approved allocation and BIR.");
        using var hwirDoc = JsonDocument.Parse(hwir.Payload, PartialStageJson);
        var retainedHwir = hwirDoc.RootElement;
        if (retainedHwir.EnumerateObject().Count() != 5 ||
            retainedHwir.GetProperty("Ports").ValueKind != JsonValueKind.Array ||
            retainedHwir.GetProperty("Nodes").ValueKind != JsonValueKind.Array ||
            retainedHwir.GetProperty("Schema").GetString() != "circuitweave.memory-hwir-checkpoint/v1" ||
            !EqualDigest(retainedHwir.GetProperty("Architecture").GetString() ?? "", architecturePin))
            throw new InvalidDataException("RAM HWIR does not bind the retained Architecture.");
        byte[] artifact = ReadPinnedPayload(retainedHwir.GetProperty("Bytes"), artifactPin);
        using var artifactDoc = JsonDocument.Parse(artifact, PartialStageJson);
        if (artifactDoc.RootElement.GetProperty("schemaVersion").GetString() != "hwir/v0.1")
            throw new InvalidDataException("RAM HWIR has an unsupported schema.");
        token.ThrowIfCancellationRequested();
        return new(bir.Payload, architecture.Payload, artifact, architecture.Manifest, hwir.Manifest);

        async Task<(string[] Keys, byte[] Payload, byte[] Manifest)> ReadAsync(string pin, int[] steps)
        {
            token.ThrowIfCancellationRequested();
            if (pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit))
                throw new InvalidDataException("Malformed RAM stage digest.");
            byte[] bytes = retained is null
                ? await ReadRamCatalogFileAsync(Path.Combine(root, pin.ToLowerInvariant() + ".cw-stage"), limit, token).ConfigureAwait(false)
                : retained(pin);
            if (bytes.Length < 1 || bytes.Length > limit)
                throw new InvalidDataException("RAM stage exceeds the manifest size limit.");
            if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), pin))
                throw new InvalidDataException("RAM checkpoint bytes differ from their reported pin.");
            using var document = JsonDocument.Parse(bytes, PartialStageJson);
            var entry = document.RootElement;
            if (entry.EnumerateObject().Count() != 4 || entry.GetProperty("Graph").EnumerateObject().Count() != 1 ||
                entry.GetProperty("Schema").GetString() != "circuitweave.compiler-stage-manifest/v1")
                throw new InvalidDataException("Unsupported RAM checkpoint envelope.");
            var graph = entry.GetProperty("Graph").GetProperty("Keys");
            if (graph.GetArrayLength() != steps.Length)
                throw new InvalidDataException("RAM checkpoint stage count differs from its lineage.");
            var keys = new string[steps.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                var row = graph[i];
                string? key = row.GetProperty("Digest").GetString();
                var parents = row.GetProperty("Dependencies");
                if (row.EnumerateObject().Count() != 3 || row.GetProperty("Step").GetInt32() != steps[i] ||
                    key is not { Length: 64 } || !key.All(char.IsAsciiHexDigitLower) ||
                    keys.Take(i).Contains(key, StringComparer.Ordinal) ||
                    parents.GetArrayLength() != (i == 0 ? 0 : 1) ||
                    i > 0 && parents[0].GetString() != keys[i - 1])
                    throw new InvalidDataException("RAM stage DAG has incompatible keys or dependencies.");
                keys[i] = key;
            }
            return (keys, ReadPinnedPayload(entry.GetProperty("Payload"), entry.GetProperty("PayloadSha256").GetString() ?? ""), bytes);
        }
    }

    private static byte[] ReadPinnedPayload(JsonElement encoded, string expected)
    {
        if (!encoded.TryGetBytesFromBase64(out byte[]? bytes) || bytes.Length == 0 ||
            !EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), expected))
            throw new InvalidDataException("RAM stage payload differs from its digest pin.");
        return bytes;
    }
}
