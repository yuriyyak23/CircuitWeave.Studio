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
    public string? CaptureReceiptBytesSha256 { get; init; }
    public ReadOnlyMemory<byte> PackedCompanion { get; init; }
}

public static class CSharpHlsPackedPublication
{
    public static void ValidateArtifacts(StudioWorkspaceSession session, CSharpHlsPackedRunPins? run = null)
    {
        var packed = session.Artifacts.SingleOrDefault(item => item.Artifact.Id == "packed-transition");
        if (packed is null)
        {
            if (run is not null) throw new InvalidDataException("Approved packed run omitted its companion.");
            return;
        }
        if (run is not null && !string.Equals(session.ProjectManifestSha256, run.ManifestSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Packed manifest differs from the approved run.");
        if (run is not null)
        {
            if (run.HostResponse.IsEmpty || run.HostResponseSha256 is null ||
                !string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(run.HostResponse.Span)),
                    run.HostResponseSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Packed host response differs from its pinned stdout bytes.");
        }

        var catalog = CompiledDesignCatalog.Project(session);
        if (catalog is null || catalog.Designs is not [var design] ||
            design.Hwir?.RawSha256 is not { } hwirPin || catalog.CompanionSha256 is not { } companionPin)
            throw new InvalidDataException("Packed publication lacks a pinned catalog entry.");
        var provenance = session.Artifacts.SingleOrDefault(item => item.Artifact.Id == "transition-provenance")
            ?? throw new InvalidDataException("Packed publication lacks transition provenance.");
        string snapshotDirectory = DirectoryOf(packed.Artifact.RelativePath);
        if (snapshotDirectory.Length == 0 || DirectoryOf(provenance.Artifact.RelativePath) != snapshotDirectory)
            throw new InvalidDataException("Packed companion and provenance belong to different publication directories.");
        ReadDesignArtifact(design.Hwir, StudioArtifactKind.HardwareIr);
        if (design.Rtl is { } rtl) ReadDesignArtifact(rtl, StudioArtifactKind.SystemVerilog);
        var options = new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false };
        try
        {
            if (run is not null)
            {
                byte[] companionBytes = CSharpHlsVerifiedPublicationArtifact.Read(session, packed, 65536, companionPin);
                byte[] provenanceBytes = CSharpHlsVerifiedPublicationArtifact.Read(session, provenance,
                    CSharpHlsTransitionResultReader.MaximumProvenanceBytes, provenance.ActualSha256!);
                var expected = new StudioCSharpHlsTransitionExpectedV1(
                    StudioCSharpHlsTransitionProfile.DirectPacked, run.RequestSha256,
                    catalog.CoreSnapshotSha256!, companionPin, run.ProducerImageSha256,
                    run.ProducerSourceSnapshotSha256, run.CaptureSha256, run.CaptureReceiptBytesSha256,
                    null, design.Rtl?.RawSha256 is not null)
                { PackedCompanion = run.PackedCompanion.IsEmpty ? companionBytes : run.PackedCompanion };
                _ = CSharpHlsTransitionResultReader.Read(run.HostExitCode, run.HostResponse.Span,
                    provenanceBytes, expected);
            }
            using var companion = JsonDocument.Parse(
                CSharpHlsVerifiedPublicationArtifact.Read(session, packed, 65536, companionPin), options);
            using var evidence = JsonDocument.Parse(CSharpHlsVerifiedPublicationArtifact.Read(session, provenance,
                CSharpHlsTransitionResultReader.MaximumProvenanceBytes, provenance.ActualSha256!), options);
            var record = evidence.RootElement;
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
            var inspection = session.Artifacts.SingleOrDefault(item =>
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
