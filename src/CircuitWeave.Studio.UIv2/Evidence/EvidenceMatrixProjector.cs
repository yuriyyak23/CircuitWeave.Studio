using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Physical;

namespace CircuitWeave.Studio.UIv2.Evidence;

/// <summary>Display-only projection. In particular, a producer PASS is not independent evidence.</summary>
public enum EvidenceMethod { Unknown, GoldenVsRtl, Formal, Coverage, Equivalence }
public enum EvidenceRowStatus { NotRun, Blocked, Failed, Unqualified, Qualified, Unknown }
public enum EvidenceArtifactState { Absent, Inspected, Unsupported, Stale }

/// <summary>Row selection is pinned to the accepted publication, not a property name.</summary>
public sealed record EvidenceRowIdentity(
    string ProjectId, long Revision, string ArtifactId, string Sha256, string ViewKind)
{
    public bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale)
    {
        if (stale || session is null || Revision != revision ||
            !string.Equals(ProjectId, session.Project.ProjectId, StringComparison.Ordinal) ||
            ViewKind != "VerificationReport") return false;
        StudioArtifactInspection[] matches = session.Artifacts.Where(a =>
            string.Equals(a.Artifact.Id, ArtifactId, StringComparison.Ordinal)).Take(2).ToArray();
        return matches.Length == 1 && EvidenceMatrixProjector.IsManifestMember(session, matches[0]) &&
            EvidenceMatrixProjector.IsPinned(matches[0]) &&
            string.Equals(matches[0].ActualSha256, Sha256, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record EvidenceMatrixRow(
    string Key, EvidenceRowIdentity? Identity, string Claim, string Scope,
    EvidenceMethod Method, string ProducerReport, string IndependentEvidence,
    EvidenceRowStatus Status, string FailReason, string ArtifactIds)
{
    public EvidenceArtifactState ArtifactState { get; init; } = EvidenceArtifactState.Absent;
    public string Tool { get; init; } = "Unknown";
    public string GoldenDigest { get; init; } = "Unknown";
    public string SourceDigest { get; init; } = "Unknown";
    public string HwirDigest { get; init; } = "Unknown";
    public string RtlDigest { get; init; } = "Unknown";
    public string Target { get; init; } = "Unknown";
    public string ToolchainDigest { get; init; } = "Unknown";
    public string LockDigest { get; init; } = "Unknown";
    public string IndependentVerifier { get; init; } = "Unknown";
    public string Assumptions { get; init; } = "Unknown";
    public string Coverage { get; init; } = "Unknown";
    public string Counterexample { get; init; } = "Unknown";
    public string MismatchLink { get; init; } = "Unmapped: no exact, independently admitted trace/sample relation.";
    public long? Bytes { get; init; }
    public string? ReportSha256 { get; init; }
    // There is no independently admitted claim/trace mapping in StudioWorkspaceSession today.
    public bool CanNavigateToMismatch => false;
    public bool IsIndependentlyQualified => false;
}

public sealed record EvidenceMatrixSnapshot(
    IReadOnlyList<EvidenceMatrixRow> Rows, int TotalRows, bool Truncated,
    string ProjectId, long Revision, bool Stale)
{
    public IReadOnlyList<EvidenceMatrixRow> Filter(EvidenceMethod? method, EvidenceRowStatus? status) =>
        Rows.Where(row => (!method.HasValue || row.Method == method.Value) &&
                          (!status.HasValue || row.Status == status.Value)).ToArray();
}

/// <summary>
/// Maps already-admitted StudioWorkspaceSession metadata to a bounded, inert matrix.
/// Never reads a file, parses a report, launches a tool or synthesizes a proof verdict.
/// </summary>
public static class EvidenceMatrixProjector
{
    public const int MaxRows = 128;

    public static bool IsPinned(StudioArtifactInspection item) =>
        item.HasDeclaredDigest && IsSha(item.Artifact.Sha256) && IsSha(item.ActualSha256) &&
        item.ActualSize > 0 && item.Artifact.ByteLength == item.ActualSize &&
        string.Equals(item.Artifact.Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase);

    /// <summary>Ensures a selected inspection still belongs to one exact manifest entry.</summary>
    public static bool IsManifestMember(StudioWorkspaceSession session, StudioArtifactInspection item) =>
        session.Project.Artifacts.Count(a =>
            string.Equals(a.Id, item.Artifact.Id, StringComparison.Ordinal) &&
            a == item.Artifact) == 1;

    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static string KnownDigest(string? digest) =>
        IsSha(digest) ? digest! + " (producer metadata; not attested)" : "Unknown";

    private static StudioArtifactInspection? Unique(StudioWorkspaceSession session, string id)
    {
        StudioArtifactInspection[] hits = session.Artifacts.Where(x => x.Artifact.Id == id).Take(2).ToArray();
        return hits.Length == 1 ? hits[0] : null;
    }

    public static EvidenceMatrixSnapshot Build(StudioWorkspaceSession? session,
        long revision, bool stale)
    {
        if (session is null)
            return new([new EvidenceMatrixRow("no-project", null, "No project",
                "Unknown", EvidenceMethod.Unknown, "NotRun", "NotRun",
                EvidenceRowStatus.NotRun, "Open a validated studio.project.json.", "None")],
                1, false, "", revision, stale);

        List<EvidenceMatrixRow> rows = new List<EvidenceMatrixRow>();
        StudioArtifactInspection[] reported = session.Artifacts.Where(x =>
            x.Artifact.Kind == StudioArtifactKind.VerificationReport &&
            !PhysicalWorkspaceProjection.IsKnownPhysicalCandidate(x.Artifact)).ToArray();
        StudioFormalRunCandidate[] candidates = session.FormalRunCandidates?.ToArray() ?? [];
        HashSet<string> referenced = new HashSet<string>(candidates.Select(x => x.ReportArtifactId),
            StringComparer.Ordinal);
        string projectId = session.Project.ProjectId;
        string source = KnownDigest(session.BuildState?.SourceDigest);
        string hwir = KnownDigest(session.BuildState?.HwirDigest);
        string lockDigest = KnownDigest(session.BuildState?.BindingsLockDigest);
        string toolchain = KnownDigest(session.BuildState?.ToolchainDigest);
        string target = session.BuildState is null ? "Unknown" :
            session.BuildState.TargetName + " / " + session.BuildState.TargetFamily +
            " (producer metadata; target digest, clock and mode Unknown)";

        foreach ((StudioFormalRunCandidate candidate, int index) entry in candidates.Select((candidate, index) => (candidate, index))
                     .OrderBy(x => x.candidate.ArtifactId, StringComparer.Ordinal))
        {
            StudioFormalRunCandidate candidate = entry.candidate;
            bool uniqueCandidate = candidates.Count(x =>
                string.Equals(x.ArtifactId, candidate.ArtifactId, StringComparison.Ordinal)) == 1 &&
                candidates.Count(x =>
                    string.Equals(x.ReportArtifactId, candidate.ReportArtifactId, StringComparison.Ordinal)) == 1;
            StudioArtifactInspection? receipt = Unique(session, candidate.ArtifactId);
            StudioArtifactInspection? report = Unique(session, candidate.ReportArtifactId);
            bool goodReceipt = receipt?.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance &&
                IsManifestMember(session, receipt) && IsPinned(receipt) && string.Equals(receipt.ActualSha256, candidate.ReceiptSha256,
                    StringComparison.OrdinalIgnoreCase);
            bool goodReport = report?.Artifact.Kind == StudioArtifactKind.VerificationReport &&
                !PhysicalWorkspaceProjection.IsKnownPhysicalCandidate(report.Artifact) &&
                IsManifestMember(session, report) && IsPinned(report) && string.Equals(report.ActualSha256, candidate.ReportSha256,
                    StringComparison.OrdinalIgnoreCase);
            bool admitted = uniqueCandidate && goodReceipt && goodReport;
            EvidenceArtifactState artifactState = stale ? EvidenceArtifactState.Stale :
                admitted ? EvidenceArtifactState.Inspected : EvidenceArtifactState.Unsupported;
            string reason = !uniqueCandidate ?
                "Blocked: duplicate candidate or report identity." :
                !goodReceipt ?
                    "Blocked: candidate receipt is missing, ambiguous or has mismatched identity, SHA-256 or size." :
                !goodReport ?
                    "Blocked: formal report is missing, ambiguous or has mismatched identity, SHA-256 or size." :
                "Unqualified: producer-reported formal outcome lacks independently admitted verifier, " +
                "Golden/RTL relation, target/clock/mode, assumptions and complete proof coverage.";
            if (stale) reason = "Stale: previous accepted publication retained; refresh the project before inspecting.";
            EvidenceRowIdentity? identity = admitted ? new(projectId, revision,
                report!.Artifact.Id, report.ActualSha256, "VerificationReport") : null;
            rows.Add(new EvidenceMatrixRow("formal:" + candidate.ArtifactId + ":" + entry.index, identity,
                "Property IDs: Unknown (not exposed by candidate summary)",
                candidate.ProofScopeId + " (producer-declared, not independently bound)",
                EvidenceMethod.Formal, candidate.ClaimedStatus + " · " + candidate.ToolId,
                "No independent verifier contract",
                admitted ? EvidenceRowStatus.Unqualified : EvidenceRowStatus.Blocked,
                reason, candidate.ArtifactId + " | " + candidate.ReportArtifactId)
            {
                ArtifactState = artifactState,
                Tool = candidate.ToolId + " / " + candidate.ToolVersion + " (producer assertion)",
                SourceDigest = source, HwirDigest = hwir, Target = target,
                ToolchainDigest = toolchain, LockDigest = lockDigest,
                Counterexample = candidate.WitnessCount > 0 ?
                    candidate.WitnessCount + " producer witness reference(s); no admitted sample mapping" :
                    "No witness relation in the accepted summary",
                Bytes = report?.ActualSize, ReportSha256 = report?.ActualSha256
            });
        }

        foreach (StudioArtifactInspection? report in reported.OrderBy(x => x.Artifact.Id, StringComparer.Ordinal))
        {
            if (referenced.Contains(report.Artifact.Id)) continue;
            bool pinned = IsManifestMember(session, report) && IsPinned(report);
            bool selectable = pinned;
            rows.Add(new EvidenceMatrixRow("report:" + report.Artifact.Id,
                selectable ? new(projectId, revision, report.Artifact.Id,
                    report.ActualSha256, "VerificationReport") : null,
                "Raw verification report",
                "Unknown (no independently admitted claim/scope)", EvidenceMethod.Unknown,
                "Inspected report bytes only", "No independent verifier contract",
                selectable ? EvidenceRowStatus.Unqualified : EvidenceRowStatus.Blocked,
                !pinned ? "Blocked: missing or mismatched declared SHA-256/byte length." :
                "Unqualified: report content is opaque; claim, assumptions and independent verifier Unknown.",
                report.Artifact.Id)
            {
                ArtifactState = stale ? EvidenceArtifactState.Stale :
                    selectable ? EvidenceArtifactState.Inspected : EvidenceArtifactState.Unsupported,
                Bytes = report.ActualSize, ReportSha256 = report.ActualSha256,
                SourceDigest = source, HwirDigest = hwir, Target = target,
                ToolchainDigest = toolchain, LockDigest = lockDigest
            });
        }

        if (rows.Count == 0)
            rows.Add(new EvidenceMatrixRow("no-reports", null, "No verification evidence",
                "Unknown", EvidenceMethod.Unknown, "NotRun", "NotRun",
                EvidenceRowStatus.NotRun,
                "No verification report or formal candidate is published in this snapshot.",
                "None"));
        int total = rows.Count;
        return new(rows.Take(MaxRows).ToArray(), total, total > MaxRows,
            projectId, revision, stale);
    }
}
