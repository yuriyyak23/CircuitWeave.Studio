using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

// Only an approved run supplies these pins. The result reader alone cannot
// establish membership of an artifact in the workspace about to be committed.
public sealed class CSharpHlsScheduledPublication
{
    private readonly StudioCSharpHlsTransitionExpectedV1 expected;
    private readonly string rootId;
    private readonly byte[] stdout;
    private readonly string manifest;

    public CSharpHlsScheduledPublication(ReadOnlyMemory<byte> request, string requestSha256,
        string captureSha256, string imageSha256, string sourceSha256, ReadOnlyMemory<byte> schedule,
        string scheduleSha256, bool emitRtl, int exitCode, ReadOnlyMemory<byte> response,
        string stdoutSha256, string manifestSha256)
    {
        if (exitCode != 0 || response.Length is < 1 or > CSharpHlsTransitionResultReader.MaximumStdoutBytes ||
            schedule.Length is < 1 or > 1024 * 1024 ||
            request.Length is < 1 or > StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes)
            throw new InvalidDataException("Invalid scheduled run or byte bounds.");
        stdout = response.ToArray();
        if (!Same(Convert.ToHexString(SHA256.HashData(stdout)), stdoutSha256))
            throw new InvalidDataException("Scheduled stdout differs from the host capture.");
        manifest = manifestSha256;
        using var document = JsonDocument.Parse(request, new JsonDocumentOptions { MaxDepth = 32 });
        var input = document.RootElement;
        if (!Same(input.GetProperty("captureSha256").GetString(), captureSha256))
            throw new InvalidDataException("Scheduled request is not bound to the selected capture.");
        var companion = input.GetProperty("companion");
        string companionPin = companion.GetProperty("sha256").GetString()!;
        if (companion.GetProperty("base64").GetString() is not { Length: > 0 and <= 1_400_000 } encoded)
            throw new InvalidDataException("Invalid scheduled companion size.");
        using var payload = JsonDocument.Parse(Convert.FromBase64String(encoded), new JsonDocumentOptions { MaxDepth = 16 });
        string snapshot = payload.RootElement.GetProperty("snapshotSha256").GetString()!;
        string pin = requestSha256.ToLowerInvariant();
        var envelope = CSharpHlsRequestEnvelopeReader.Read(request,
            new(StudioCSharpHlsCaptureRequestForm.Scalar, pin, companionPin, snapshot));
        rootId = envelope.SelectedRootId ?? throw new InvalidDataException("Scheduled root is not uniquely bound.");
        expected = new(StudioCSharpHlsTransitionProfile.Scheduled, pin, snapshot, companionPin,
            imageSha256.ToLowerInvariant(), sourceSha256.ToLowerInvariant(), captureSha256.ToLowerInvariant(),
            null, null, emitRtl)
        {
            RetainedSchedule = schedule.ToArray(), ScheduleSha256 = scheduleSha256.ToLowerInvariant()
        };
    }

    public StudioWorkspaceSession Bind(StudioWorkspaceSession session)
    {
        var catalog = session.DesignCatalog ?? CompiledDesignCatalog.Project(session);
        if (catalog is null || !Same(session.ProjectManifestSha256, manifest) ||
            !Same(catalog.ManifestSha256, manifest) || catalog.DesignIndexArtifact is not { } index ||
            catalog.Designs is not [var design] || design.RootId != rootId || design.Key != catalog.DefaultDesign ||
            !Same(catalog.CoreSnapshotSha256, expected.CoreSnapshotSha256) ||
            !Same(catalog.CompanionSha256, expected.CompanionSha256))
            throw new InvalidDataException("Scheduled manifest, index or root differs from the approved run.");

        StudioArtifactInspection Find(string id, StudioArtifactKind kind)
        {
            var matches = session.Artifacts.Where(a => a.Artifact.Id == id && a.Artifact.Kind == kind).Take(2).ToArray();
            return matches is [var match] ? match : throw new InvalidDataException("Missing or ambiguous artifact " + id);
        }
        var provenance = Find("transition-provenance", StudioArtifactKind.CandidateRunProvenance);
        var bytes = CSharpHlsVerifiedPublicationArtifact.Read(session, provenance,
            CSharpHlsTransitionResultReader.MaximumProvenanceBytes, provenance.ActualSha256!);
        var result = CSharpHlsTransitionResultReader.Read(0, stdout, bytes, expected);
        if (result.PublicationStatus != StudioCSharpHlsTransitionPublicationStatus.CandidateOnly ||
            result.EvidenceStatus != StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched ||
            design.Hwir?.ArtifactId != "transition-design" || !Same(design.Hwir.RawSha256, result.HwirSha256) ||
            design.Rtl?.ArtifactId != (expected.ManagedRtlRequested ? "transition-rtl" : null) ||
            !string.Equals(design.Rtl?.RawSha256, result.RtlSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Scheduled publication is blocked or contradicts the indexed artifacts.");
        string prefix = "snapshots/" + result.StudioSnapshotSha256 + "/";
        if (!provenance.Artifact.RelativePath.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException("Scheduled provenance belongs to another snapshot.");
        byte[] Read(string id, StudioArtifactKind kind, string sha, int limit)
        {
            var row = Find(id, kind);
            if (!row.Artifact.RelativePath.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException("Scheduled artifact belongs to another snapshot.");
            return CSharpHlsVerifiedPublicationArtifact.Read(session, row, limit, sha);
        }
        Read("retained-schedule", StudioArtifactKind.CandidateRunProvenance, expected.ScheduleSha256!, 1024 * 1024);
        Read("transition-design", StudioArtifactKind.HardwareIr, result.HwirSha256, 32 * 1024 * 1024);
        if (result.RtlSha256 is { } rtl)
            Read("transition-rtl", StudioArtifactKind.SystemVerilog, rtl, 32 * 1024 * 1024);
        using var indexBytes = JsonDocument.Parse(Read(index.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
            index.RawSha256!, 1024 * 1024));
        if (!Same(indexBytes.RootElement.GetProperty("roots")[0].GetProperty("validatorDigest").GetString(),
                result.ValidatorDigest))
            throw new InvalidDataException("Schedule validator digest differs from the design index.");
        var bound = session with { ScheduledCandidate = result, DesignCatalog = null };
        return bound with { DesignCatalog = CompiledDesignCatalog.Project(bound) };
    }

    private static bool Same(string? left, string? right) => left is { Length: 64 } &&
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
