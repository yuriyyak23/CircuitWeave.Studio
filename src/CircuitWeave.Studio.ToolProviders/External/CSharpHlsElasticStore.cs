using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model.SecureArtifacts;
using System.Text.Json;
using System.Security.Cryptography;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Reads one opaque Core-issued stage entry. The caller must pin the
/// address independently and Core must validate its graph against the current
/// compilation. Byte integrity alone grants no retained ownership.</summary>
internal static class CSharpHlsElasticStore
{
    internal static string ParentAddress(CSharpHlsStageCheckpoint entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (entry.Bytes.Length is < 1 or > 32 * 1024 * 1024 ||
            Convert.ToHexStringLower(SHA256.HashData(entry.Bytes.Span)) != entry.Sha256)
            throw new InvalidDataException("Elastic checkpoint address mismatch.");
        var options = new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false };
        using var outer = JsonDocument.Parse(entry.Bytes, options);
        var root = outer.RootElement;
        if (!root.GetProperty("Schema").ValueEquals("circuitweave.compiler-stage-manifest/v1") ||
            root.GetProperty("Graph").GetProperty("Keys").GetArrayLength() != 7)
            throw new InvalidDataException("Expected a Core Elastic stage manifest.");
        var payload = root.GetProperty("Payload").GetBytesFromBase64();
        token.ThrowIfCancellationRequested();
        if (!root.GetProperty("PayloadSha256").ValueEquals(Convert.ToHexStringLower(SHA256.HashData(payload))))
            throw new InvalidDataException("Elastic payload digest mismatch.");
        using var inner = JsonDocument.Parse(payload, options);
        if (!inner.RootElement.GetProperty("Schema").ValueEquals("circuitweave.elastic-checkpoint/v1") ||
            inner.RootElement.GetProperty("CoreCheckpointSha256").GetString() is not { Length: 64 } pin ||
            !pin.All(char.IsAsciiHexDigitLower) || pin == entry.Sha256)
            throw new InvalidDataException("Missing or invalid Elastic RTL parent address.");
        return pin;
    }

    internal static async Task<byte[]> ReadAsync(string stageStoreRoot, string pin,
        IReadOnlyList<CSharpHlsStageKey> expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (pin is not { Length: 64 } || !pin.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Invalid Core stage address.");
        using var tree = StudioSecureFileTree.Open(stageStoreRoot);
        var reference = new StudioArtifactReference(pin, StudioArtifactKind.CandidateRunProvenance,
            pin + ".cw-stage", pin);
        var verified = await new StudioSecureArtifactReader().ReadFromTreeAsync(tree, reference,
            StudioSecureArtifactReader.HardMaximumBytes, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        using var doc = JsonDocument.Parse(verified.Content, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        var root = doc.RootElement;
        var keys = root.GetProperty("Graph").GetProperty("Keys");
        if (!root.GetProperty("Schema").ValueEquals("circuitweave.compiler-stage-manifest/v1") ||
            keys.GetArrayLength() != expected.Count ||
            !root.GetProperty("PayloadSha256").ValueEquals(Convert.ToHexStringLower(
                SHA256.HashData(root.GetProperty("Payload").GetBytesFromBase64()))))
            throw new InvalidDataException("Stage envelope differs from the Core result.");
        for (int i = 0; i < expected.Count; i++)
        {
            var key = keys[i];
            if (key.GetProperty("Step").GetInt32() != (expected[i].Stage == "Elastic" ? 7 : i) ||
                !key.GetProperty("Digest").ValueEquals(expected[i].Sha256) ||
                !key.GetProperty("Dependencies").EnumerateArray().Select(d => d.GetString()).SequenceEqual(expected[i].Dependencies))
                throw new InvalidDataException("Checkpoint lineage differs from the Core result.");
        }
        token.ThrowIfCancellationRequested();
        return verified.Content.ToArray();
    }
}
