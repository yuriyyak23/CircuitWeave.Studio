using CircuitWeave.Studio.Model.SecureArtifacts;
using System.Text.Json;
using System.Security.Cryptography;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Reads one opaque Core-issued stage entry. The caller must pin the
/// address independently and Core must validate its graph against the current
/// compilation. Byte integrity alone grants no retained ownership.</summary>
internal static class CSharpHlsElasticStore
{
    private static readonly JsonDocumentOptions Strict = new() { MaxDepth = 32, AllowDuplicateProperties = false };

    internal static string ParentAddress(CSharpHlsStageCheckpoint entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (entry.Bytes.Length is < 1 or > CSharpHlsProducerHost.MaximumStageCheckpointBytes ||
            Convert.ToHexStringLower(SHA256.HashData(entry.Bytes.Span)) != entry.Sha256)
            throw new InvalidDataException("Elastic checkpoint address mismatch.");
        using JsonDocument outer = JsonDocument.Parse(entry.Bytes, Strict);
        JsonElement root = outer.RootElement;
        if (!root.GetProperty("Schema").ValueEquals("circuitweave.compiler-stage-manifest/v1") ||
            root.GetProperty("Graph").GetProperty("Keys").GetArrayLength() != 7)
            throw new InvalidDataException("Expected a Core Elastic stage manifest.");
        byte[] payload = root.GetProperty("Payload").GetBytesFromBase64();
        token.ThrowIfCancellationRequested();
        if (!root.GetProperty("PayloadSha256").ValueEquals(Convert.ToHexStringLower(SHA256.HashData(payload))))
            throw new InvalidDataException("Elastic payload digest mismatch.");
        using JsonDocument inner = JsonDocument.Parse(payload, Strict);
        if (!inner.RootElement.GetProperty("Schema").ValueEquals("circuitweave.elastic-checkpoint/v1") ||
            inner.RootElement.GetProperty("CoreCheckpointSha256").GetString() is not { Length: 64 } pin ||
            !pin.All(char.IsAsciiHexDigitLower) || pin == entry.Sha256)
            throw new InvalidDataException("Missing or invalid Elastic RTL parent address.");
        return pin;
    }

    // Both manifests have already been checked against the selected addresses
    // and stage keys. Bind the report to their actual artifact and sidecar bytes.
    internal static void RequireResult(CSharpHlsStageObservation result, byte[] checkpoint, ReadOnlyMemory<byte> parent,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (result.Elastic is not { RtlParent: { } rtlParent } elastic)
            throw new InvalidDataException("Missing retained Elastic result or RTL parent.");
        using JsonDocument envelope = OpenPayload(checkpoint);
        using JsonDocument parentPayload = OpenPayload(parent);
        JsonElement saved = envelope.RootElement;
        JsonElement core = parentPayload.RootElement;
        if (!saved.GetProperty("Schema").ValueEquals("circuitweave.elastic-checkpoint/v1") ||
            !saved.GetProperty("CoreCheckpointSha256").ValueEquals(rtlParent.Sha256) ||
            !saved.GetProperty("ArchitectureSha256").ValueEquals(elastic.ArchitectureSha256) ||
            !saved.GetProperty("WrapperModule").ValueEquals(elastic.Module) ||
            saved.GetProperty("OutputStages").GetInt32() != elastic.OutputStages ||
            Hash(saved.GetProperty("Wrapper")) != elastic.WrapperSha256 ||
            Hash(core.GetProperty("Hwir")) != result.HwirSha256 ||
            Hash(core.GetProperty("Rtl")) != result.RtlSha256)
            throw new InvalidDataException("Elastic result differs from the retained wrapper or RTL parent.");

        byte[] retainedSidecar = saved.GetProperty("Sidecar").GetBytesFromBase64();
        if (!elastic.Replayed)
        {
            if (!retainedSidecar.AsSpan().SequenceEqual(elastic.Handshake.Span))
                throw new InvalidDataException("Elastic result differs from the retained handshake.");
        }
        else
        {
            // Replay emits a new invocation but preserves the rest of the handshake.
            using JsonDocument retained = JsonDocument.Parse(retainedSidecar, Strict);
            using JsonDocument reported = JsonDocument.Parse(elastic.Handshake, Strict);
            JsonElement prior = retained.RootElement;
            JsonElement current = reported.RootElement;
            Guid original = prior.GetProperty("invocation").GetGuid();
            if (original == Guid.Empty || original == result.Invocation ||
                prior.EnumerateObject().Count() != current.EnumerateObject().Count() ||
                prior.EnumerateObject().Any(field => field.Name != "invocation" &&
                    (!current.TryGetProperty(field.Name, out JsonElement value) || !JsonElement.DeepEquals(field.Value, value))))
                throw new InvalidDataException("Elastic replay changed the retained handshake or invocation.");
        }
        token.ThrowIfCancellationRequested();

        static JsonDocument OpenPayload(ReadOnlyMemory<byte> manifest)
        {
            using JsonDocument document = JsonDocument.Parse(manifest, Strict);
            return JsonDocument.Parse(document.RootElement.GetProperty("Payload").GetBytesFromBase64(), Strict);
        }
        static string Hash(JsonElement artifact) => Convert.ToHexStringLower(SHA256.HashData(artifact.GetBytesFromBase64()));
    }

    internal static async Task<byte[]> ReadAsync(string stageStoreRoot, string pin,
        IReadOnlyList<CSharpHlsStageKey> expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (pin is not { Length: 64 } || !pin.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Invalid Core stage address.");
        using StudioSecureFileTree tree = StudioSecureFileTree.Open(stageStoreRoot);
        await using FileStream file = tree.OpenRegularRead(pin + ".cw-stage");
        long length = file.Length;
        if (length is < 1 or > CSharpHlsProducerHost.MaximumStageCheckpointBytes)
            throw new InvalidDataException("Core stage entry exceeds its byte budget.");
        byte[] bytes = new byte[(int)length];
        await file.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (file.ReadByte() != -1 || Convert.ToHexStringLower(SHA256.HashData(bytes)) != pin)
            throw new InvalidDataException("Core stage entry differs from its address.");
        token.ThrowIfCancellationRequested();
        using JsonDocument doc = JsonDocument.Parse(bytes, Strict);
        JsonElement root = doc.RootElement;
        JsonElement keys = root.GetProperty("Graph").GetProperty("Keys");
        if (!root.GetProperty("Schema").ValueEquals("circuitweave.compiler-stage-manifest/v1") ||
            keys.GetArrayLength() != expected.Count ||
            !root.GetProperty("PayloadSha256").ValueEquals(Convert.ToHexStringLower(
                SHA256.HashData(root.GetProperty("Payload").GetBytesFromBase64()))))
            throw new InvalidDataException("Stage envelope differs from the Core result.");
        for (int i = 0; i < expected.Count; i++)
        {
            JsonElement key = keys[i];
            if (key.GetProperty("Step").GetInt32() != (expected[i].Stage == "Elastic" ? 7 : i) ||
                !key.GetProperty("Digest").ValueEquals(expected[i].Sha256) ||
                !key.GetProperty("Dependencies").EnumerateArray().Select(d => d.GetString()).SequenceEqual(expected[i].Dependencies))
                throw new InvalidDataException("Checkpoint lineage differs from the Core result.");
        }
        token.ThrowIfCancellationRequested();
        return bytes;
    }
}
