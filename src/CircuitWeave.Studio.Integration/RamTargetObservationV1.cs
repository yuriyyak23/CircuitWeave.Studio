using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Diagnostic facts from a completed experimental run. These values do not
/// establish target acceptance, independent provenance, or equivalence.</summary>
public sealed class RamTargetObservationV1
{
    public const string SchemaId = "circuitweave.ram-target-observation/v1";
    public const int MaximumBytes = 256 * 1024;
    public string Schema => SchemaId;
    public string Status => "EvidenceUnavailable";
    public string RunStatus => "CompletedUnqualified";
    public string ObservationId { get; }
    public RamTargetEvidenceV1 Evidence { get; }
    public StudioRamCandidateReviewPin Candidate { get; }
    public double? CellAreaUm2 { get; }
    public double? UtilizationPercent { get; }
    public int? CellCount { get; }
    public double? ExperimentalSlackNs { get; }
    public string ExperimentalSdcSha256 => Evidence.Provenance.ExperimentalSdcSha256;

    private RamTargetObservationV1(RamTargetEvidenceV1 evidence, StudioRamCandidateReviewPin candidate,
        double? cellAreaUm2, double? utilizationPercent, int? cellCount, double? experimentalSlackNs)
    {
        Evidence = evidence;
        Candidate = candidate;
        CellAreaUm2 = cellAreaUm2;
        UtilizationPercent = utilizationPercent;
        CellCount = cellCount;
        ExperimentalSlackNs = experimentalSlackNs;
        ObservationId = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = SchemaId, evidence.EvidenceId, candidate.CompilerInvocation, candidate.CandidateSha256,
            cellAreaUm2, utilizationPercent, cellCount, experimentalSlackNs
        }, JsonSerializerOptions.Web)));
    }

    /// <summary>The caller binds the candidate pin to the admitted publication before
    /// execution and supplies only values parsed from the successful pinned run.</summary>
    public static RamTargetObservationV1 Bind(RamTargetEvidenceV1 evidence, StudioRamCandidateReviewPin pin,
        double? cellAreaUm2, double? utilizationPercent, int? cellCount, double? experimentalSlackNs)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(pin);
        if (!pin.MatchesAdmittedSubject(evidence.Subject) ||
            evidence.Subject.RtlSha256 != evidence.Provenance.SourceSha256 ||
            cellAreaUm2 is { } area && (!double.IsFinite(area) || area < 0) ||
            utilizationPercent is { } utilization && (!double.IsFinite(utilization) || utilization is < 0 or > 100) ||
            cellCount is < 0 || experimentalSlackNs is { } slack && !double.IsFinite(slack))
            throw new InvalidDataException("Invalid RAM target observation identity or metrics.");
        return new(evidence, pin, cellAreaUm2, utilizationPercent, cellCount, experimentalSlackNs);
    }

    public byte[] Encode()
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(this, JsonSerializerOptions.Web);
        return bytes.Length <= MaximumBytes ? bytes :
            throw new InvalidDataException("RAM target observation exceeds its byte limit.");
    }
}
