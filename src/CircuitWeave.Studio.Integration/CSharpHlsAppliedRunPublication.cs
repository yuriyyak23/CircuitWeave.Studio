using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// Immutable bytes for the three applied-run/v1 documents admitted in one
/// publication inventory. This value records a publication observation only.
/// </summary>
public sealed class StudioAppliedRunPublication
{
    private const int MaximumBytes = CSharpHlsRunPolicyReader.MaximumBytes;
    private static readonly string[] ArtifactIds =
    [
        "csharp-hls-run-policy-session",
        "csharp-hls-run-policy-result",
        "csharp-hls-applied-run"
    ];

    private readonly byte[] sessionBytes;
    private readonly byte[] resultBytes;
    private readonly byte[] envelopeBytes;

    private StudioAppliedRunPublication(byte[] sessionBytes, byte[] resultBytes, byte[] envelopeBytes)
    {
        this.sessionBytes = sessionBytes;
        this.resultBytes = resultBytes;
        this.envelopeBytes = envelopeBytes;
        EnvelopeSha256 = Convert.ToHexStringLower(SHA256.HashData(envelopeBytes));
    }

    /// <summary>Digest of the admitted envelope bytes.</summary>
    public string EnvelopeSha256 { get; }

    /// <summary>
    /// Validates the admitted documents against independently supplied request,
    /// envelope, session, result, inventory, isolation, lock and decision pins. This does
    /// not establish publication authority, a live capability, or permission to
    /// execute an explicit policy route.
    /// </summary>
    public bool TryRead(string expectedEnvelopeSha256, StudioRunPolicyRequestPins requestPins, StudioAppliedRunPinsV1 pins,
        out StudioAppliedRunV1? appliedRun) =>
        CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1(envelopeBytes, expectedEnvelopeSha256,
            sessionBytes, resultBytes, requestPins, pins, out appliedRun);

    internal static async Task<StudioAppliedRunPublication?> CaptureAsync(
        IReadOnlyList<StudioArtifactInspection> inspections,
        IReadOnlyDictionary<string, string> pinnedFiles,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(inspections);
        ArgumentNullException.ThrowIfNull(pinnedFiles);
        token.ThrowIfCancellationRequested();

        Dictionary<string, StudioArtifactInspection> selected = new(StringComparer.Ordinal);
        foreach (StudioArtifactInspection inspection in inspections)
        {
            string id = inspection.Artifact.Id;
            if (!ArtifactIds.Contains(id, StringComparer.Ordinal)) continue;
            if (!selected.TryAdd(id, inspection))
                throw new InvalidDataException("Applied-run inventory contains a duplicate artifact ID.");
        }

        if (selected.Count == 0) return null;
        if (selected.Count != ArtifactIds.Length)
            throw new InvalidDataException("Applied-run inventory contains only part of the atomic document set.");

        byte[][] documents = new byte[ArtifactIds.Length][];
        for (int index = 0; index < ArtifactIds.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            string id = ArtifactIds[index];
            StudioArtifactInspection inspection = selected[id];
            StudioArtifactReference artifact = inspection.Artifact;
            string expectedFileName = id + ".json";
            if (artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
                !string.Equals(artifact.RelativePath.Replace('\\', '/').Split('/').Last(), expectedFileName, StringComparison.Ordinal) ||
                !inspection.HasDeclaredDigest || !IsSha256(artifact.Sha256) ||
                !string.Equals(artifact.Sha256, inspection.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                artifact.ByteLength is not { } expectedLength || expectedLength is < 1 or > MaximumBytes ||
                inspection.ActualSize != expectedLength || !pinnedFiles.TryGetValue(id, out string? capturedPath))
                throw new InvalidDataException("Applied-run inventory identity, pin, or size is invalid.");

            byte[] bytes = await StudioWorkspaceLoader.ReadBoundedAsync(capturedPath, MaximumBytes, token)
                .ConfigureAwait(false);
            if (bytes.LongLength != expectedLength ||
                !string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), artifact.Sha256,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Captured applied-run bytes differ from their admitted inventory pin.");
            ValidateJson(bytes);
            documents[index] = bytes;
        }

        token.ThrowIfCancellationRequested();
        return new StudioAppliedRunPublication(documents[0], documents[1], documents[2]);
    }

    private static void ValidateJson(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Applied-run document must be a JSON object.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Applied-run document is malformed or exceeds its JSON depth limit.", error);
        }
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
