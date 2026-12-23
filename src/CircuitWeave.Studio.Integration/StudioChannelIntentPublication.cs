using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Captured optional channel declarations. Disclosure requires an independent intent pin.</summary>
public sealed class StudioChannelIntentPublication
{
    private readonly byte[]? sidecar;
    private readonly byte[]? intent;
    private readonly byte[]? hwir;
    private readonly string? sidecarSha256;
    private readonly string? hwirSha256;

    private StudioChannelIntentPublication(string problem) => CaptureProblem = problem;

    private StudioChannelIntentPublication(byte[] sidecar, string sidecarSha256, byte[] intent,
        byte[] hwir, string hwirSha256)
    {
        this.sidecar = sidecar;
        this.sidecarSha256 = sidecarSha256;
        this.intent = intent;
        this.hwir = hwir;
        this.hwirSha256 = hwirSha256;
    }

    public string? CaptureProblem { get; }

    /// <summary>Validates declarations without asserting handshake behavior or IP provenance.</summary>
    public IReadOnlyList<StudioDeclaredChannelIntent> Read(string independentSequentialIntentSha256,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (CaptureProblem is not null)
            throw new InvalidDataException(CaptureProblem);
        return StudioChannelIntentReader.Read(sidecar!, sidecarSha256!, hwir!, hwirSha256!,
            intent!, independentSequentialIntentSha256, token);
    }

    internal static async Task<StudioChannelIntentPublication?> CaptureAsync(
        IReadOnlyList<StudioArtifactInspection> inspections, IReadOnlyDictionary<string, string> pinnedFiles,
        StudioGraphSnapshot graph, CancellationToken token)
    {
        const string sidecarId = "csharp-hls-channel-intent";
        const string intentId = "csharp-hls-sequential-intent";
        token.ThrowIfCancellationRequested();
        if (!inspections.Any(item => item.Artifact.Id == sidecarId || item.Artifact.Id == intentId))
            return null;
        try
        {
            StudioArtifactInspection Select(string id)
            {
                StudioArtifactInspection[] matches = inspections.Where(item => item.Artifact.Id == id).Take(2).ToArray();
                if (matches.Length != 1 || matches[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
                    Path.GetFileName(matches[0].Artifact.RelativePath.Replace('\\', '/')) != id + ".json")
                    throw new InvalidDataException("Channel declarations require both uniquely named intent documents.");
                return matches[0];
            }

            async Task<byte[]> Capture(StudioArtifactInspection item, int maximumBytes)
            {
                if (!item.HasDeclaredDigest || item.ActualSize is < 1 || item.ActualSize > maximumBytes ||
                    item.Artifact.ByteLength != item.ActualSize ||
                    !string.Equals(item.Artifact.Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                    !pinnedFiles.TryGetValue(item.Artifact.Id, out string? path))
                    throw new InvalidDataException("Channel declaration artifact lacks exact bounded inventory pins.");
                byte[] bytes = await StudioWorkspaceLoader.ReadBoundedAsync(path, maximumBytes, token).ConfigureAwait(false);
                if (bytes.LongLength != item.ActualSize || !string.Equals(
                    Convert.ToHexStringLower(SHA256.HashData(bytes)), item.ActualSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Captured channel declaration artifact differs from its inventory.");
                return bytes;
            }

            StudioArtifactInspection sidecarItem = Select(sidecarId);
            StudioArtifactInspection intentItem = Select(intentId);
            string? canonicalPin = graph.Provenance?.HwirDigest;
            StudioArtifactInspection[] canonical = inspections.Where(item =>
                item.Artifact.Kind == StudioArtifactKind.HardwareIr && canonicalPin is not null &&
                string.Equals(item.ActualSha256, canonicalPin, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (graph.SchemaVersion != StudioContractVersions.GraphV2 || graph.Hierarchy is null || canonical.Length != 1)
                throw new InvalidDataException("Channel declarations require a unique admitted canonical hierarchy.");
            byte[] sidecarBytes = await Capture(sidecarItem, StudioChannelIntentReader.MaximumIntentBytes).ConfigureAwait(false);
            byte[] intentBytes = await Capture(intentItem, StudioChannelIntentReader.MaximumIntentBytes).ConfigureAwait(false);
            byte[] hwirBytes = await Capture(canonical[0], StudioChannelIntentReader.MaximumCanonicalHwirBytes).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return new(sidecarBytes, sidecarItem.ActualSha256.ToLowerInvariant(), intentBytes,
                hwirBytes, canonicalPin!.ToLowerInvariant());
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or System.Security.SecurityException)
        {
            token.ThrowIfCancellationRequested();
            return new(error.Message);
        }
    }
}
