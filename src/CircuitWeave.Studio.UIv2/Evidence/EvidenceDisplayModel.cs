using CircuitWeave.Studio.UIv2.Safety;

namespace CircuitWeave.Studio.UIv2.Evidence;

public sealed record EvidenceDisplayModel(string ArtifactId, string ReportDigest,
    DisplayTrust Trust, string? Note)
{
    public bool IsProof => false;

    public static EvidenceDisplayModel FromInspectedReport(
        string id, string digest) =>
        new(id, digest, DisplayTrust.Unqualified,
            "Inspected bytes only; independent evidence admission is not provided by UIv2.");
}

