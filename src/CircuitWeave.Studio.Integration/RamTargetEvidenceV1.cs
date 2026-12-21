using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamTargetSubject
{
    public StudioRamPhysicalPins Physical { get; }
    public string RequestSha256 { get; }
    public string SnapshotSha256 { get; }
    public string ConstraintsSha256 { get; }
    public string RtlSha256 { get; }

    private StudioRamTargetSubject(StudioRamPhysicalPins physical, string requestSha256,
        string snapshotSha256, string constraintsSha256, string rtlSha256)
    {
        Physical = physical;
        RequestSha256 = requestSha256;
        SnapshotSha256 = snapshotSha256;
        ConstraintsSha256 = constraintsSha256;
        RtlSha256 = rtlSha256;
    }

    public bool HasSameImplementation(StudioRamTargetSubject other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Physical.HwirSha256 == other.Physical.HwirSha256 && RtlSha256 == other.RtlSha256;
    }

    public static StudioRamTargetSubject FromPinnedComparison(StudioRamPhysicalPins physical,
        StudioRamVariantComparisonV1 comparison)
    {
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        ArgumentNullException.ThrowIfNull(physical);
        ArgumentNullException.ThrowIfNull(comparison);
        if (comparison.Schema != StudioRamVariantComparisonReaderV1.Schema || comparison.Status != "CandidateOnly" ||
            comparison.TargetMeasurements != "EvidenceUnavailable" ||
            !Pin(comparison.RequestSha256) || !Pin(comparison.SnapshotSha256) ||
            comparison.Rows.IsDefault || comparison.Rows.Length != 1 || comparison.Rows[0] is not { } row ||
            string.IsNullOrWhiteSpace(physical.Selection) || physical.Selection.Length > 256 ||
            physical.Selection.Any(char.IsControl) || row.Selection != physical.Selection ||
            comparison.BirSha256 != physical.BirSha256 || row.ArchitectureCheckpointSha256 != physical.ArchitectureCheckpointSha256 ||
            row.HwirCheckpointSha256 != physical.HwirCheckpointSha256 || row.HwirSha256 != physical.HwirSha256 ||
            row.TargetEvidenceId is not null || !Pin(physical.BirSha256) || !Pin(physical.BirCheckpointSha256) ||
            !Pin(physical.ArchitectureCheckpointSha256) || !Pin(physical.HwirCheckpointSha256) ||
            !Pin(physical.HwirSha256) || !Pin(row.ConstraintsSha256) || !Pin(row.RtlSha256))
            throw new InvalidDataException("RAM target subject differs from the pinned candidate.");
        return new(physical, comparison.RequestSha256, comparison.SnapshotSha256, row.ConstraintsSha256, row.RtlSha256!);
    }
}

/// <summary>Candidate-bound diagnostic provenance. Independent origin and SBOM evidence remain unavailable.</summary>
public sealed record RamTargetEvidenceV1
{
    public const string SchemaId = "circuitweave.ram-target-evidence/v1";
    public const int MaximumBytes = 256 * 1024;
    public string Schema => SchemaId;
    public string Status => "EvidenceUnavailable";
    public string EvidenceId { get; }
    public StudioRamTargetSubject Subject { get; }
    public OpenRoadRunProvenanceV1 Provenance { get; }
    public string ProvenanceSha256 { get; }

    private RamTargetEvidenceV1(StudioRamTargetSubject subject, OpenRoadRunProvenanceV1 provenance, string digest)
    {
        Subject = subject;
        Provenance = provenance;
        ProvenanceSha256 = digest;
        EvidenceId = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Schema = SchemaId, Subject = subject, ProvenanceSha256 = digest }, JsonSerializerOptions.Web)));
    }

    public static RamTargetEvidenceV1 Bind(StudioRamTargetSubject subject, ReadOnlyMemory<byte> provenanceBytes,
        string provenanceSha256)
    {
        ArgumentNullException.ThrowIfNull(subject);
        OpenRoadRunProvenanceV1 provenance = OpenRoadRunProvenanceV1.Read(provenanceBytes, provenanceSha256);
        if (subject.RtlSha256 != provenance.SourceSha256)
            throw new InvalidDataException("OpenROAD source differs from the selected RAM RTL.");
        return new(subject, provenance, provenanceSha256);
    }

    public byte[] Encode()
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(this, JsonSerializerOptions.Web);
        return bytes.Length <= MaximumBytes ? bytes :
            throw new InvalidDataException("RAM target evidence exceeds its byte limit.");
    }
}
