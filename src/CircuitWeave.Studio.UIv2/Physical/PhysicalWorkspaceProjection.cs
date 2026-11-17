using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Physical;

/// <summary>
/// Passive, bounded projection of an ALREADY accepted workspace. These are
/// prerequisites and manifest candidates, never producer physical report admission.
/// </summary>
public enum PhysicalPrerequisiteState { Unknown, Absent, Inspected, NotSupported, Stale }

public sealed record PhysicalPrerequisite(
    string Name, PhysicalPrerequisiteState State, string Detail, string NextStep);

public sealed record PhysicalReportCandidate(
    string ArtifactId, string Format, string ObservedSha256, long ObservedBytes,
    string Inspection);

public sealed record PhysicalWorkspaceData(
    bool HasProject, bool Stale, string ProjectId,
    IReadOnlyList<PhysicalPrerequisite> Prerequisites,
    IReadOnlyList<PhysicalReportCandidate> ReportCandidates,
    int TotalReportCandidates, bool InventoryIncomplete,
    string ArtifactState, string ExecutionState, string EvidenceState, string ToolState)
{
    // No physical producer/consumer report admission exists in UIv2.
    // A matching name, SHA, tool or manifest media type cannot enable these.
    public bool HasAdmittedPhysicalReport => false;
    public bool CanDisplayMetrics => false;
    public bool CanCompareReports => false;
    public bool CanClaimSignoff => false;
}

public static class PhysicalWorkspaceProjection
{
    public const int MaxInspectedArtifacts = 4096;
    public const int MaxVisibleCandidates = 32;

    // Existing EXT13 report formats are *candidate hints*, not an UIv2 admission schema.
    // Never parse the files or infer target/corner/SDC/lib from a media-type label.
    public static bool IsKnownPhysicalCandidate(StudioArtifactReference artifact) =>
        artifact.Kind == StudioArtifactKind.VerificationReport &&
        artifact.MediaType is ("opensta/wns-tns-text/v1" or
            "openroad/placement-text/v1" or "nextpnr/fpga-text/v1");

    public static PhysicalWorkspaceData Build(StudioWorkspaceSession? session, bool stale)
    {
        if (session is null)
            return new(false, false, "",
                Prerequisites(PhysicalPrerequisiteState.Unknown,
                    "No accepted project. Open a studio.project.json publication.",
                    "No manifest to inspect."),
                [], 0, false, "Absent · NoProject", "Unknown · no project",
                "Unknown · no accepted evidence", "NotInspected · catalog only");

        // The StudioWorkspaceLoader alone admits this immutable session. Never
        // re-open files, guess a report from a path, or scan an unbounded inventory.
        var inspected = session.Artifacts.Take(MaxInspectedArtifacts).ToArray();
        bool incomplete = session.Artifacts.Count > MaxInspectedArtifacts;
        var netlists = inspected.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.YosysNetlist).ToArray();
        var reports = inspected.Where(a => IsKnownPhysicalCandidate(a.Artifact)).ToArray();

        var duplicateIds = reports.GroupBy(a => a.Artifact.Id, StringComparer.Ordinal)
            .Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);
        var duplicateHashes = reports.Where(a => IsSha256(a.ActualSha256))
            .GroupBy(a => a.ActualSha256, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        bool uniqueNetlist = netlists.Any(n => HasExactManifestIntegrity(n) &&
            netlists.Count(x => string.Equals(x.Artifact.Id, n.Artifact.Id,
                StringComparison.Ordinal) ||
                string.Equals(x.ActualSha256, n.ActualSha256,
                    StringComparison.OrdinalIgnoreCase)) == 1);
        PhysicalPrerequisiteState netlistState = stale ? PhysicalPrerequisiteState.Stale :
            incomplete ? PhysicalPrerequisiteState.Unknown :
            uniqueNetlist ? PhysicalPrerequisiteState.Inspected :
            netlists.Length == 0 ? PhysicalPrerequisiteState.Absent :
            PhysicalPrerequisiteState.NotSupported;

        var rows = reports.Take(MaxVisibleCandidates)
            .Select(a => new PhysicalReportCandidate(
                a.Artifact.Id, a.Artifact.MediaType ?? "unknown",
                a.ActualSha256, a.ActualSize,
                stale ? "Stale · retained capture; do not use" :
                incomplete ? "Unknown · inventory projection truncated" :
                duplicateIds.Contains(a.Artifact.Id) ||
                    duplicateHashes.Contains(a.ActualSha256)
                    ? "NotSupported · ambiguous ID or digest" :
                !HasExactManifestIntegrity(a)
                    ? "NotSupported · missing/incorrect SHA-256 or byte length" :
                "Inspected bytes only · NoAdapter / Unqualified"))
            .ToArray();

        var prerequisiteRows = new[]
        {
            new PhysicalPrerequisite("Synthesis netlist", netlistState,
                incomplete ? "Inventory exceeds bounded scan; completeness unknown." :
                netlistState == PhysicalPrerequisiteState.Inspected
                    ? "A Yosys netlist entry has declared and observed matching SHA-256/size. Synthesis, target and RTL linkage remain unqualified."
                    : netlists.Length == 0
                        ? "No Yosys netlist artifact in the accepted manifest."
                        : "Netlist identity/integrity is insufficient or the capture is stale.",
                "Inspect the RTL stage; request exact synthesis/RTL/netlist provenance."),
            new PhysicalPrerequisite("Constraints / SDC", stale
                ? PhysicalPrerequisiteState.Stale : PhysicalPrerequisiteState.Unknown,
                "No admitted, target-bound SDC/clock/IO constraints contract in UIv2.",
                "Publish independently pinned SDC and constraint scope upstream."),
            new PhysicalPrerequisite("Libraries / corners", stale
                ? PhysicalPrerequisiteState.Stale : PhysicalPrerequisiteState.Unknown,
                "No admitted Liberty/PDK or FPGA device, mode and PVT corner identity.",
                "Publish exact library/technology pins, mode and corners upstream."),
            new PhysicalPrerequisite("Physical reports", stale
                ? PhysicalPrerequisiteState.Stale : PhysicalPrerequisiteState.NotSupported,
                reports.Length == 0
                    ? "No physical-format candidates observed; UIv2 has NoAdapter."
                    : reports.Length + " format candidate(s) inspected in manifest; NoAdapter. No target/corner/units or metric admission.",
                "Review Reports inventory; implement reviewed producer/consumer contract."),
            new PhysicalPrerequisite("Signoff evidence", stale
                ? PhysicalPrerequisiteState.Stale : PhysicalPrerequisiteState.NotSupported,
                "No separately admitted DRC/LVS/signoff scope or independent evidence. Another stage's PASS is irrelevant.",
                "Require qualified DRC/LVS scope and independent signoff authority.")
        };

        return new(true, stale, session.Project.ProjectId,
            prerequisiteRows, rows, reports.Length, incomplete,
            stale ? "Stale · physical data suppressed" :
                "NotSupported · no admitted physical report",
            "Unknown · no physical run receipt admitted",
            reports.Length == 0
                ? "Unknown · no independent physical evidence observed"
                : "Unqualified · format candidates are not independent evidence",
            "NotInspected · catalog does not establish tool readiness");
    }

    private static IReadOnlyList<PhysicalPrerequisite> Prerequisites(
        PhysicalPrerequisiteState state, string netlist, string reports) =>
    [
        new("Synthesis netlist", state, netlist, "Open an accepted publication."),
        new("Constraints / SDC", state, "No admitted constraints.", "Open an accepted publication."),
        new("Libraries / corners", state, "No admitted library/corner.", "Open an accepted publication."),
        new("Physical reports", PhysicalPrerequisiteState.NotSupported,
            reports + " UIv2 physical adapter is not connected.", "Review producer contract."),
        new("Signoff evidence", state, "No admitted signoff evidence.", "Do not infer PASS.")
    ];

    private static bool HasExactManifestIntegrity(StudioArtifactInspection a) =>
        !string.IsNullOrWhiteSpace(a.Artifact.Id) &&
        a.HasDeclaredDigest &&
        a.Artifact.ByteLength is > 0 &&
        a.ActualSize == a.Artifact.ByteLength &&
        IsSha256(a.Artifact.Sha256) && IsSha256(a.ActualSha256) &&
        string.Equals(a.Artifact.Sha256, a.ActualSha256,
            StringComparison.OrdinalIgnoreCase);

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
}
