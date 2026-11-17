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
    string Inspection, string RelativePath = "", string? DeclaredSha256 = null,
    long? DeclaredBytes = null)
{
    // Selection keys are digest-bound; these rows are NOT physical report admission.
    public string Key => ArtifactId + "|" + Format + "|" + ObservedSha256;
}

public sealed record PhysicalCandidatePage(
    IReadOnlyList<PhysicalReportCandidate> Rows, int TotalMatches, int Page,
    bool Incomplete, bool QueryTooLong);

/// <summary>Selection cannot survive a session instance/revision/epoch change.</summary>
public sealed record PhysicalCandidateSelection(
    StudioWorkspaceSession Session, long Revision, string Key)
{
    public bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale,
        PhysicalReportCandidate? candidate) =>
        !stale && ReferenceEquals(Session, session) && Revision == revision &&
        candidate is not null && Key == candidate.Key;
}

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
        StudioArtifactInspection[] inspected = session.Artifacts.Take(MaxInspectedArtifacts).ToArray();
        bool incomplete = session.Artifacts.Count > MaxInspectedArtifacts;
        StudioArtifactInspection[] netlists = inspected.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.YosysNetlist).ToArray();
        StudioArtifactInspection[] reports = inspected.Where(a => IsKnownPhysicalCandidate(a.Artifact)).ToArray();

        HashSet<string> duplicateIds = reports.GroupBy(a => a.Artifact.Id, StringComparer.Ordinal)
            .Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> duplicateHashes = reports.Where(a => IsSha256(a.ActualSha256))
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

        PhysicalReportCandidate[] rows = reports.Take(MaxVisibleCandidates)
            .Select(a => Candidate(a, stale, incomplete,
                duplicateIds.Contains(a.Artifact.Id) ||
                duplicateHashes.Contains(a.ActualSha256)))
            .ToArray();

        PhysicalPrerequisite[] prerequisiteRows = new[]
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
                "Unsupported · no admitted physical report",
            "Unknown · no physical run receipt admitted",
            reports.Length == 0
                ? "Unknown · no independent physical evidence observed"
                : "Unqualified · format candidates are not independent evidence",
            "NotInspected · catalog does not establish tool readiness");
    }

    /// <summary>
    /// Bounded, filterable manifest page. Search includes all first 4096 inspected
    /// artifacts, not just the first 32 displayed by the overview. No file I/O.
    /// </summary>
    public static PhysicalCandidatePage SearchCandidates(
        StudioWorkspaceSession? session, bool stale, string? query, int page)
    {
        if (session is null) return new([], 0, 0, false, false);
        string filter = (query ?? "").Trim();
        if (filter.Length > 128)
            return new([], 0, 0, session.Artifacts.Count > MaxInspectedArtifacts, true);
        StudioArtifactInspection[] physical = session.Artifacts.Take(MaxInspectedArtifacts)
            .Where(x => IsKnownPhysicalCandidate(x.Artifact)).ToArray();
        bool incomplete = session.Artifacts.Count > MaxInspectedArtifacts;
        HashSet<string> repeatedIds = physical.GroupBy(x => x.Artifact.Id, StringComparer.Ordinal)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        HashSet<string> repeatedHashes = physical.Where(x => IsSha256(x.ActualSha256))
            .GroupBy(x => x.ActualSha256, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        StudioArtifactInspection[] matching = physical.Where(x => filter.Length == 0 ||
            x.Artifact.Id.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            (x.Artifact.MediaType?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(x => x.Artifact.Id, StringComparer.Ordinal).ToArray();
        int last = Math.Max(0, (matching.Length - 1) / MaxVisibleCandidates);
        int current = Math.Clamp(page, 0, last);
        PhysicalReportCandidate[] rows = matching.Skip(current * MaxVisibleCandidates)
            .Take(MaxVisibleCandidates)
            .Select(x => Candidate(x, stale, incomplete,
                repeatedIds.Contains(x.Artifact.Id) ||
                repeatedHashes.Contains(x.ActualSha256)))
            .ToArray();
        return new(rows, matching.Length, current, incomplete, false);
    }

    private static PhysicalReportCandidate Candidate(StudioArtifactInspection x,
        bool stale, bool incomplete, bool ambiguous) =>
        new(x.Artifact.Id, x.Artifact.MediaType ?? "unknown",
            x.ActualSha256, x.ActualSize,
            stale ? "Stale · retained capture; do not use" :
            incomplete ? "Unknown · inventory projection truncated" :
            ambiguous ? "NotSupported · ambiguous ID or digest" :
            !HasExactManifestIntegrity(x)
                ? "NotSupported · missing/incorrect SHA-256 or byte length" :
            "Inspected bytes only · NoAdapter / Unqualified",
            x.Artifact.RelativePath, x.Artifact.Sha256, x.Artifact.ByteLength);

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
