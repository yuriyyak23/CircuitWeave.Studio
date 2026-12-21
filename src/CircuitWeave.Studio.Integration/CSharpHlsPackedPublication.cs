using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

public sealed record CSharpHlsPackedRunPins(string ManifestSha256, string RequestSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256)
{
    public ReadOnlyMemory<byte> HostResponse { get; init; }
    public string? HostResponseSha256 { get; init; }
    public int HostExitCode { get; init; }
    public string? CaptureSha256 { get; init; }
}

public static class CSharpHlsPackedPublication
{
    public static void ValidateArtifacts(StudioWorkspaceSession session, CSharpHlsPackedRunPins? run = null)
    {
        StudioArtifactInspection? packed = session.Artifacts.SingleOrDefault(item => item.Artifact.Id == "packed-transition");
        if (packed is null)
        {
            if (run is not null) throw new InvalidDataException("Approved packed run omitted its companion.");
            return;
        }
        if (run is not null && !string.Equals(session.ProjectManifestSha256, run.ManifestSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Packed manifest differs from the approved run.");
        byte[]? stdoutBytes = null;
        if (run is not null)
        {
            if (run.HostResponse.IsEmpty || run.HostResponse.Length > CSharpHlsTransitionResultReader.MaximumStdoutBytes ||
                run.HostResponseSha256 is null)
                throw new InvalidDataException("Packed host response is empty or exceeds its byte bound.");
            stdoutBytes = run.HostResponse.ToArray();
            if (!string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stdoutBytes)),
                    run.HostResponseSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Packed host response differs from its pinned stdout bytes.");
        }

        CompiledDesignCatalog? catalog = CompiledDesignCatalog.Project(session);
        if (catalog is null || catalog.Designs is not [var design] ||
            design.Hwir?.RawSha256 is not { } hwirPin || catalog.CompanionSha256 is not { } companionPin)
            throw new InvalidDataException("Packed publication lacks a pinned catalog entry.");
        StudioArtifactInspection provenance = session.Artifacts.SingleOrDefault(item => item.Artifact.Id == "transition-provenance")
            ?? throw new InvalidDataException("Packed publication lacks transition provenance.");
        string snapshotDirectory = DirectoryOf(packed.Artifact.RelativePath);
        if (snapshotDirectory.Length == 0 || DirectoryOf(provenance.Artifact.RelativePath) != snapshotDirectory)
            throw new InvalidDataException("Packed companion and provenance belong to different publication directories.");
        ReadDesignArtifact(design.Hwir, StudioArtifactKind.HardwareIr);
        if (design.Rtl is { } rtl) ReadDesignArtifact(rtl, StudioArtifactKind.SystemVerilog);
        JsonDocumentOptions options = new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false };
        try
        {
            byte[] companionBytes = CSharpHlsVerifiedPublicationArtifact.Read(session, packed, 65536, companionPin);
            byte[] provenanceBytes = CSharpHlsVerifiedPublicationArtifact.Read(session, provenance,
                CSharpHlsTransitionResultReader.MaximumProvenanceBytes, provenance.ActualSha256!);
            using JsonDocument companion = JsonDocument.Parse(companionBytes, options);
            using JsonDocument evidence = JsonDocument.Parse(provenanceBytes, options);
            JsonElement record = evidence.RootElement;
            if (run is not null)
            {
                StudioCSharpHlsTransitionExpectedV1 expected = new StudioCSharpHlsTransitionExpectedV1(
                    StudioCSharpHlsTransitionProfile.DirectPacked, run.RequestSha256.ToLowerInvariant(),
                    catalog.CoreSnapshotSha256!, companionPin, run.ProducerImageSha256.ToLowerInvariant(),
                    run.ProducerSourceSnapshotSha256.ToLowerInvariant(), run.CaptureSha256?.ToLowerInvariant(), null,
                    null, design.Rtl?.RawSha256 is not null)
                { PackedCompanion = companionBytes };
                StudioCSharpHlsTransitionResultV1 result = CSharpHlsTransitionResultReader.Read(run.HostExitCode, stdoutBytes!,
                    provenanceBytes, expected);
                using JsonDocument responseDocument = JsonDocument.Parse(stdoutBytes!, options);
                JsonElement responseRoot = responseDocument.RootElement;
                if (responseRoot.ValueKind != JsonValueKind.Object ||
                    responseRoot.GetProperty("schema").GetString() != "circuitweave.csharp-hls-compilation-result/v1" ||
                    !Same(responseRoot, "manifestSha256", run.ManifestSha256) ||
                    result.PublicationStatus != StudioCSharpHlsTransitionPublicationStatus.CandidateOnly ||
                    !Same(responseRoot, "hwirSha256", hwirPin) ||
                    !string.Equals(result.RtlSha256, design.Rtl?.RawSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Packed host response differs from the admitted publication.");
            }
            if (record.GetProperty("schema").GetString() != "circuitweave.csharp-hls-packed-transition-candidate/v1" ||
                record.GetProperty("status").GetString() != "CandidateOnly" ||
                !JsonElement.DeepEquals(companion.RootElement, record.GetProperty("transition")) ||
                !Same(record, "companionSha256", companionPin) ||
                !Same(record, "snapshotSha256", catalog.CoreSnapshotSha256) ||
                !Same(record, "hwirSha256", hwirPin) ||
                !Same(record, "rtlSha256", design.Rtl?.RawSha256) ||
                run is not null && (design.Rtl?.RawSha256 is null ||
                    !Same(record, "requestSha256", run.RequestSha256) ||
                    !Same(record, "producerImageSha256", run.ProducerImageSha256) ||
                    !Same(record, "producerSourceSnapshotSha256", run.ProducerSourceSnapshotSha256)))
                throw new InvalidDataException("Packed provenance differs from the companion or indexed artifacts.");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("Malformed packed publication provenance.", ex);
        }

        void ReadDesignArtifact(StudioCatalogArtifact artifact, StudioArtifactKind kind)
        {
            StudioArtifactInspection? inspection = session.Artifacts.SingleOrDefault(item =>
                item.Artifact.Id == artifact.ArtifactId && item.Artifact.Kind == kind);
            if (inspection is null || DirectoryOf(inspection.Artifact.RelativePath) != snapshotDirectory ||
                artifact.RawSha256 is not { } pin)
                throw new InvalidDataException("Packed design artifact belongs to another publication directory.");
            CSharpHlsVerifiedPublicationArtifact.Read(session, inspection, 32 * 1024 * 1024, pin);
        }
    }

    private static string DirectoryOf(string relativePath) =>
        Path.GetDirectoryName(relativePath.Replace('\\', '/')) ?? "";

    private static bool Same(JsonElement record, string property, string? expected) =>
        string.Equals(record.GetProperty(property).GetString(), expected, StringComparison.OrdinalIgnoreCase);
}
