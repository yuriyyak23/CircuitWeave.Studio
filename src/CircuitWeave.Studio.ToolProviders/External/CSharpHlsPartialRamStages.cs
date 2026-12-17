using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Diagnostic snapshot of a failed run's retained, digest-checked artifacts.</summary>
public sealed class CSharpHlsPartialRamStage
{
    private readonly byte[] content;

    internal CSharpHlsPartialRamStage(string stage, string checkpointSha256, byte[] content)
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
        return Encoding.UTF8.GetString(content, start, end - start);
    }

    // Both neighboring pages use the same boundary, including for multi-byte UTF-8.
    private int Boundary(int index)
    {
        int offset = Math.Min(index * PageBytes, content.Length);
        while (offset > 0 && offset < content.Length && (content[offset] & 0xc0) == 0x80) offset--;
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
            throw new InvalidDataException("Failed RAM stage lineage differs from the approved input.");

        var bir = await ReadAsync(partial.Bir, [0, 1]).ConfigureAwait(false);
        var architecture = await ReadAsync(partial.Architecture, [0, 1, 2]).ConfigureAwait(false);
        var hwir = await ReadAsync(partial.Hwir, [0, 1, 2, 4]).ConfigureAwait(false);
        if (!architecture.Keys.Take(bir.Keys.Length).SequenceEqual(bir.Keys) ||
            !hwir.Keys.Take(architecture.Keys.Length).SequenceEqual(architecture.Keys))
            throw new InvalidDataException("Failed RAM checkpoints do not form a single stage lineage.");

        using var architectureDoc = JsonDocument.Parse(architecture.Payload, PartialStageJson);
        var physical = architectureDoc.RootElement;
        if (physical.GetProperty("Schema").GetString() != "circuitweave.memory-architecture-checkpoint/v3" ||
            physical.GetProperty("Implementation").GetString() != "transaction-fsm/v1" ||
            !EqualDigest(physical.GetProperty("Bir").GetString() ?? "", partial.Bir.CheckpointSha256) ||
            (physical.TryGetProperty("TemporalUnit", out var opcode) ? opcode.GetString() : null) !=
                (intent.Search is null ? intent.SharedOpcode : failedSelection == "dedicated" ? null : failedSelection))
            throw new InvalidDataException("Failed RAM Architecture does not bind the approved allocation and BIR.");
        using var hwirDoc = JsonDocument.Parse(hwir.Payload, PartialStageJson);
        var retainedHwir = hwirDoc.RootElement;
        if (retainedHwir.GetProperty("Schema").GetString() != "circuitweave.memory-hwir-checkpoint/v1" ||
            !EqualDigest(retainedHwir.GetProperty("Architecture").GetString() ?? "", partial.Architecture.CheckpointSha256))
            throw new InvalidDataException("Failed RAM HWIR does not bind the retained Architecture.");
        byte[] artifact = ReadPinnedPayload(retainedHwir.GetProperty("Bytes"), partial.ArtifactSha256);
        using var artifactDoc = JsonDocument.Parse(artifact, PartialStageJson);
        if (artifactDoc.RootElement.GetProperty("schemaVersion").GetString() != "hwir/v0.1")
            throw new InvalidDataException("Failed RAM HWIR has an unsupported schema.");
        token.ThrowIfCancellationRequested();
        return Array.AsReadOnly(new CSharpHlsPartialRamStage[]
        {
            new(partial.Bir.Stage, partial.Bir.CheckpointSha256, bir.Payload),
            new(partial.Architecture.Stage, partial.Architecture.CheckpointSha256, architecture.Payload),
            new(partial.Hwir.Stage, partial.Hwir.CheckpointSha256, artifact)
        });

        async Task<(string[] Keys, byte[] Payload)> ReadAsync(StudioCSharpHlsPartialStage stage, int[] steps)
        {
            string path = Path.Combine(root, stage.CheckpointSha256.ToLowerInvariant() + ".cw-stage");
            byte[] bytes = await ReadRamCatalogFileAsync(path, MaximumPartialStageBytes, token).ConfigureAwait(false);
            if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), stage.CheckpointSha256))
                throw new InvalidDataException("Failed RAM checkpoint bytes differ from their reported pin.");
            using var document = JsonDocument.Parse(bytes, PartialStageJson);
            var entry = document.RootElement;
            if (entry.GetProperty("Schema").GetString() != "circuitweave.compiler-stage-manifest/v1")
                throw new InvalidDataException("Unsupported failed RAM checkpoint envelope.");
            var graph = entry.GetProperty("Graph").GetProperty("Keys");
            if (graph.GetArrayLength() != steps.Length)
                throw new InvalidDataException("Failed RAM checkpoint stage count differs from its lineage.");
            var keys = new string[steps.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                var row = graph[i];
                string? key = row.GetProperty("Digest").GetString();
                var parents = row.GetProperty("Dependencies");
                if (row.GetProperty("Step").GetInt32() != steps[i] ||
                    key is not { Length: 64 } || !key.All(char.IsAsciiHexDigitLower) ||
                    keys.Take(i).Contains(key, StringComparer.Ordinal) ||
                    parents.GetArrayLength() != (i == 0 ? 0 : 1) ||
                    i > 0 && parents[0].GetString() != keys[i - 1])
                    throw new InvalidDataException("Failed RAM stage DAG has incompatible keys or dependencies.");
                keys[i] = key;
            }
            return (keys, ReadPinnedPayload(entry.GetProperty("Payload"), entry.GetProperty("PayloadSha256").GetString() ?? ""));
        }
    }

    private static byte[] ReadPinnedPayload(JsonElement encoded, string expected)
    {
        if (!encoded.TryGetBytesFromBase64(out byte[]? bytes) || bytes.Length == 0 ||
            !EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), expected))
            throw new InvalidDataException("Failed RAM stage payload differs from its digest pin.");
        return bytes;
    }
}
