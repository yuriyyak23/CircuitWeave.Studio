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
    // A report key is presentation custody, not an independent evidence grant.
    // Weak binding avoids keeping a previous full workspace alive in Compare.
    internal WeakReference<StudioWorkspaceSession>? SessionPin { get; init; }

    internal bool IsBoundTo(StudioWorkspaceSession? session) =>
        session is not null && SessionPin is not null &&
        SessionPin.TryGetTarget(out StudioWorkspaceSession? accepted) && ReferenceEquals(accepted, session);

    internal bool SameSelection(EvidenceRowIdentity other, StudioWorkspaceSession? session) =>
        IsBoundTo(session) && other.IsBoundTo(session) &&
        ProjectId == other.ProjectId && Revision == other.Revision &&
        ArtifactId == other.ArtifactId && ViewKind == other.ViewKind &&
        string.Equals(Sha256, other.Sha256, StringComparison.OrdinalIgnoreCase);

    public bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale)
    {
        if (stale || session is null || !IsBoundTo(session) || Revision != revision ||
            !string.Equals(ProjectId, session.Project.ProjectId, StringComparison.Ordinal) ||
            ViewKind != "VerificationReport" ||
            !EvidenceMatrixProjector.WithinInventoryBudget(session)) return false;
        EvidenceMatrixProjector.Inventory inventory = EvidenceMatrixProjector.ForProjection(session);
        StudioArtifactInspection? match = inventory.Unique(ArtifactId);
        return match is not null && EvidenceMatrixProjector.CanInspectReport(inventory, match, Sha256);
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
    public bool InventoryRefused { get; init; }
    internal WeakReference<StudioWorkspaceSession>? SessionPin { get; init; }

    internal bool IsBoundTo(StudioWorkspaceSession? session) =>
        session is not null && SessionPin is not null &&
        SessionPin.TryGetTarget(out StudioWorkspaceSession? accepted) && ReferenceEquals(accepted, session);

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
    // UI inventory ceiling, aligned with the S04 projection; not a wire limit.
    public const int MaxInventoryItems = 12_000;

    internal static bool WithinInventoryBudget(StudioWorkspaceSession session) =>
        session.Project.Artifacts.Count <= MaxInventoryItems &&
        session.Artifacts.Count <= MaxInventoryItems &&
        (session.FormalRunCandidates?.Count ?? 0) <= MaxInventoryItems;

    // Share only the projection index for an immutable admitted session.
    // Reopen creates a new key. No artifact handles or authority are cached.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StudioWorkspaceSession, Inventory>
        ProjectionIndexes = new();

    internal static Inventory ForProjection(StudioWorkspaceSession session)
    {
        if (!WithinInventoryBudget(session)) throw new InvalidDataException("Projection inventory limit exceeded.");
        // Ad-hoc sessions may expose mutable lists. Only loader-owned
        // inventories are immutable for the lifetime of the projection.
        if (!StudioWorkspaceLoader.MatchesAdmission(session)) return new Inventory(session);
        return ProjectionIndexes.GetValue(session, static current => new Inventory(current));
    }

    // Index ALL bounded identities before selecting the display prefix. A
    // duplicate beyond MaxRows must still invalidate the visible report.
    internal sealed class Inventory(StudioWorkspaceSession session)
    {
        private readonly ILookup<string, StudioArtifactInspection> _inspections =
            session.Artifacts.ToLookup(x => x.Artifact.Id, StringComparer.Ordinal);
        private readonly ILookup<string, StudioArtifactReference> _manifest =
            session.Project.Artifacts.ToLookup(x => x.Id, StringComparer.Ordinal);
        public ILookup<string, StudioFormalRunCandidate> ByReceipt { get; } =
            (session.FormalRunCandidates ?? []).ToLookup(x => x.ArtifactId, StringComparer.Ordinal);
        public ILookup<string, StudioFormalRunCandidate> ByReport { get; } =
            (session.FormalRunCandidates ?? []).ToLookup(x => x.ReportArtifactId, StringComparer.Ordinal);

        public StudioArtifactInspection? Unique(string id)
        {
            IEnumerable<StudioArtifactInspection> matches = _inspections[id];
            return matches.Count() == 1 ? matches.First() : null;
        }

        public bool IsManifestMember(StudioArtifactInspection item)
        {
            IEnumerable<StudioArtifactReference> matches = _manifest[item.Artifact.Id];
            return matches.Count() == 1 && matches.First() == item.Artifact;
        }
    }

    public static bool IsPinned(StudioArtifactInspection item) =>
        item.HasDeclaredDigest && IsSha(item.Artifact.Sha256) && IsSha(item.ActualSha256) &&
        item.ActualSize > 0 && item.Artifact.ByteLength == item.ActualSize &&
        string.Equals(item.Artifact.Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase);

    /// <summary>Ensures a selected inspection still belongs to one exact manifest entry.</summary>
    public static bool IsManifestMember(StudioWorkspaceSession session, StudioArtifactInspection item) =>
        session.Project.Artifacts.Count(a =>
            string.Equals(a.Id, item.Artifact.Id, StringComparison.Ordinal)) == 1 &&
        session.Project.Artifacts.Count(a => a == item.Artifact) == 1;

    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    // Physical report namespaces belong to S08, even when a format/version is
    // unsupported or differently cased. Never route them to the S07 text parser.
    internal static bool IsVerificationReport(StudioArtifactReference artifact) =>
        artifact.Kind == StudioArtifactKind.VerificationReport &&
        !PhysicalWorkspaceProjection.IsKnownPhysicalCandidate(artifact) &&
        !(artifact.MediaType?.StartsWith("opensta/", StringComparison.OrdinalIgnoreCase) ?? false) &&
        !(artifact.MediaType?.StartsWith("openroad/", StringComparison.OrdinalIgnoreCase) ?? false) &&
        !(artifact.MediaType?.StartsWith("nextpnr/", StringComparison.OrdinalIgnoreCase) ?? false);

    private static bool ExactReport(Inventory inventory, StudioArtifactInspection report,
        string digest) =>
        IsVerificationReport(report.Artifact) &&
        inventory.Unique(report.Artifact.Id) == report &&
        inventory.IsManifestMember(report) && IsPinned(report) &&
        string.Equals(report.ActualSha256, digest, StringComparison.OrdinalIgnoreCase);

    // One consistency rule for the matrix, identity resolution and direct read.
    // These are already-loaded candidate metadata checks, NOT receipt admission.
    private static string? CandidateBlockReason(Inventory inventory,
        StudioFormalRunCandidate candidate)
    {
        if (inventory.ByReceipt[candidate.ArtifactId].Count() != 1 ||
            inventory.ByReport[candidate.ReportArtifactId].Count() != 1)
            return "Blocked: duplicate candidate or report identity.";
        StudioArtifactInspection? receipt = inventory.Unique(candidate.ArtifactId);
        if (receipt?.Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
            !inventory.IsManifestMember(receipt) || !IsPinned(receipt) ||
            !string.Equals(receipt.ActualSha256, candidate.ReceiptSha256, StringComparison.OrdinalIgnoreCase))
            return "Blocked: candidate receipt is missing, ambiguous or has mismatched identity, SHA-256 or size.";
        StudioArtifactInspection? report = inventory.Unique(candidate.ReportArtifactId);
        if (report is null || !ExactReport(inventory, report, candidate.ReportSha256))
            return "Blocked: formal report is missing, ambiguous or has mismatched identity, SHA-256 or size.";
        return null;
    }

    internal static bool CanInspectReport(StudioWorkspaceSession session,
        StudioArtifactInspection report, string digest)
    {
        if (!WithinInventoryBudget(session)) return false;
        return CanInspectReport(ForProjection(session), report, digest);
    }

    internal static bool CanInspectReport(Inventory inventory, StudioArtifactInspection report, string digest)
    {
        if (!ExactReport(inventory, report, digest)) return false;
        StudioFormalRunCandidate[] associated = inventory.ByReport[report.Artifact.Id].Take(2).ToArray();
        // Opaque raw reports can be inspected without a claim. A declared but
        // inconsistent candidate must not fall back to raw report inspection.
        return associated.Length == 0 || (associated.Length == 1 &&
            CandidateBlockReason(inventory, associated[0]) is null);
    }

    public static EvidenceMatrixSnapshot Build(StudioWorkspaceSession? session,
        long revision, bool stale)
    {
        if (session is null)
            return new([new EvidenceMatrixRow("no-project", null, "No project",
                "Unknown", EvidenceMethod.Unknown, "NotRun", "NotRun",
                EvidenceRowStatus.NotRun, "Open a validated studio.project.json.", "None")],
                1, false, "", revision, stale);

        WeakReference<StudioWorkspaceSession> sessionPin = new WeakReference<StudioWorkspaceSession>(session);
        if (!WithinInventoryBudget(session))
            return new([new EvidenceMatrixRow("inventory-refused", null,
                "Evidence inventory refused", "Unknown", EvidenceMethod.Unknown,
                "NotRun", "NotRun", EvidenceRowStatus.Blocked,
                "Blocked: manifest, inspection or candidate inventory exceeds the " +
                MaxInventoryItems + " item UI budget; no report identity admitted.", "Unknown")],
                0, true, session.Project.ProjectId, revision, stale)
                { SessionPin = sessionPin, InventoryRefused = true };

        Inventory inventory = ForProjection(session);
        List<EvidenceMatrixRow> rows = new List<EvidenceMatrixRow>(MaxRows);
        IReadOnlyList<StudioFormalRunCandidate> candidates = session.FormalRunCandidates ?? [];
        IGrouping<string, StudioArtifactInspection>[] rawGroups = session.Artifacts.Where(x => IsVerificationReport(x.Artifact))
            .GroupBy(x => x.Artifact.Id, StringComparer.Ordinal)
            .Where(group => !inventory.ByReport.Contains(group.Key)).ToArray();
        int total = candidates.Count + rawGroups.Length;
        string projectId = session.Project.ProjectId;
        // BuildState describes the workspace. The formal candidate summary does
        // not bind those fields to this report or to the selected C# root.
        // Leave per-report pins unknown until a scoped receipt supplies them.

        foreach ((StudioFormalRunCandidate candidate, int index) entry in candidates.Select((candidate, index) => (candidate, index))
                     .OrderBy(x => x.candidate.ArtifactId, StringComparer.Ordinal).Take(MaxRows))
        {
            StudioFormalRunCandidate candidate = entry.candidate;
            StudioArtifactInspection? report = inventory.Unique(candidate.ReportArtifactId);
            string? blocked = CandidateBlockReason(inventory, candidate);
            bool admitted = blocked is null;
            EvidenceArtifactState artifactState = stale ? EvidenceArtifactState.Stale :
                admitted ? EvidenceArtifactState.Inspected : EvidenceArtifactState.Unsupported;
            string reason = blocked ??
                "Unqualified: producer-reported formal outcome lacks independently admitted verifier, " +
                "Golden/RTL relation, target/clock/mode, assumptions and complete proof coverage.";
            if (stale) reason = "Stale: previous accepted publication retained; refresh the project before inspecting.";
            EvidenceRowIdentity? identity = admitted ? new(projectId, revision,
                report!.Artifact.Id, report.ActualSha256, "VerificationReport")
                { SessionPin = sessionPin } : null;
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
                Counterexample = candidate.WitnessCount > 0 ?
                    candidate.WitnessCount + " producer witness reference(s); no admitted sample mapping" :
                    "No witness relation in the accepted summary",
                Bytes = report?.ActualSize, ReportSha256 = report?.ActualSha256
            });
        }

        foreach (IGrouping<string, StudioArtifactInspection>? group in rawGroups.OrderBy(x => x.Key, StringComparer.Ordinal)
                     .Take(MaxRows - rows.Count))
        {
            // Keep one diagnostic row per ambiguous raw ID, never pick a
            // duplicate as the selectable identity.
            StudioArtifactInspection report = group.First();
            bool pinned = group.Count() == 1 && ExactReport(inventory, report, report.ActualSha256);
            bool selectable = pinned;
            rows.Add(new EvidenceMatrixRow("report:" + report.Artifact.Id,
                selectable ? new(projectId, revision, report.Artifact.Id,
                    report.ActualSha256, "VerificationReport") { SessionPin = sessionPin } : null,
                "Raw verification report",
                "Unknown (no independently admitted claim/scope)", EvidenceMethod.Unknown,
                "Inspected report bytes only", "No independent verifier contract",
                selectable ? EvidenceRowStatus.Unqualified : EvidenceRowStatus.Blocked,
                !pinned ? "Blocked: ambiguous identity or missing/mismatched manifest SHA-256/byte length." :
                "Unqualified: report content is opaque; claim, assumptions and independent verifier Unknown.",
                report.Artifact.Id)
            {
                ArtifactState = stale ? EvidenceArtifactState.Stale :
                    selectable ? EvidenceArtifactState.Inspected : EvidenceArtifactState.Unsupported,
                Bytes = pinned ? report.ActualSize : null, ReportSha256 = pinned ? report.ActualSha256 : null
            });
        }

        if (rows.Count == 0)
            rows.Add(new EvidenceMatrixRow("no-reports", null, "No verification evidence",
                "Unknown", EvidenceMethod.Unknown, "NotRun", "NotRun",
                EvidenceRowStatus.NotRun,
                "No verification report or formal candidate is published in this snapshot.",
                "None"));
        return new(rows.ToArray(), Math.Max(1, total), total > MaxRows,
            projectId, revision, stale) { SessionPin = sessionPin };
    }
}

// Q scope preview only. Logical evidence categories, not a wire schema or
// verifier. StudioWorkspaceSession admits no independent Q receipt today.
public enum QualificationApplicability { Required, OwnerApprovedNotApplicable, Unknown }
public sealed record QualificationObligation(string Id, string Subject,
    QualificationApplicability Applicability, string EvidenceState, string RequiredMethod);

public sealed record QualificationScopePreview(
    string Project, long Revision, bool Stale, string ManifestDigest,
    string ProducerDisposition, string ProducerRequestDigest, string ProducerSnapshotDigest,
    string Profile, string Root, string CanonicalHwirDigest, string RtlDigest,
    string Mapping, string Target, IReadOnlyList<QualificationObligation> Obligations)
{
    public string RootState { get; init; } = "NotEstablished";
    public string HwirState { get; init; } = "NotEstablished";
    public string RtlState { get; init; } = "NotEstablished";
    public string HwirArtifactDigest { get; init; } = "NotEstablished";
    public string ProducerBinding { get; init; } = "NotEstablished";
    public string Gate => "Blocked";
    public string IndependentDecision => "NotEstablished";
    public string Authority => "Missing";
    public string EffectiveMode => "NotEstablished";
    public string Run => "NotEstablished";
    public string Variant => "NotEstablished";
    public string ExecutionModel => "NotEstablished";
    public bool CanLaunch => false;
}

public static class QualificationScopeProjector
{
    // Core roadmap, hls-semantic-architecture/06 and unified-refactoring/08.
    // V0/V1 are baseline obligations in every mode; applicability of the
    // remaining categories requires the owner-approved exact Q scope.
    private static IReadOnlyList<QualificationObligation> Obligations() =>
        Array.AsReadOnly(new QualificationObligation[]
        {
            new("V0", "Exact inputs, root, intent and tools", QualificationApplicability.Required,
                "Missing", "Exact capture and provenance/admission receipt"),
            new("V1", "IR invariants and profile legality", QualificationApplicability.Required,
                "Missing", "Structural and semantic validators"),
            new("V2", "Independent Golden vs behavior/schedule/structure", QualificationApplicability.Unknown,
                "Missing", "Independent reference and differential traces"),
            new("V3", "Structural HWIR vs emitted RTL", QualificationApplicability.Unknown,
                "Missing", "Native simulation or independent proof translation"),
            new("V4", "Temporal/cycle/transaction relation", QualificationApplicability.Unknown,
                "Missing", "Transition and trace checks; clock/reset/stall/retire"),
            new("V5", "Formal proof under a specified domain", QualificationApplicability.Unknown,
                "Missing", "Proof with assumptions, depth, coverage and non-vacuity"),
            new("V6", "RTL vs synthesized netlist", QualificationApplicability.Unknown,
                "Missing", "Scoped netlist equivalence or target validation"),
            new("V7", "Physical constraints and acceptance", QualificationApplicability.Unknown,
                "Missing", "Measured flow, STA and applicable technology checks")
        });

    private static bool Sha(string? value) => value is { Length: 64 } &&
        value.All(char.IsAsciiHexDigit);
    private static bool SameSha(string? a, string? b) => Sha(a) && Sha(b) &&
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool ExactArtifact(StudioWorkspaceSession session, string? id,
        string? digest, StudioArtifactKind kind)
    {
        if (string.IsNullOrWhiteSpace(id) || !Sha(digest)) return false;
        StudioArtifactInspection[] matches = session.Artifacts.Where(x => x.Artifact.Id == id).Take(2).ToArray();
        return matches.Length == 1 && matches[0].Artifact.Kind == kind &&
            session.Project.Artifacts.Count(x => x.Id == id) == 1 &&
            EvidenceMatrixProjector.IsManifestMember(session, matches[0]) &&
            EvidenceMatrixProjector.IsPinned(matches[0]) && SameSha(matches[0].ActualSha256, digest);
    }

    public static QualificationScopePreview Build(StudioWorkspaceSession? session, long revision, bool stale)
    {
        const string unknown = "NotEstablished";
        StudioCSharpHlsProducerReceipt? receipt = session?.CSharpHlsProducerReceipt;
        StudioCSharpHlsDesignIndex? index = session?.CSharpHlsDesignIndex;
        // Never conflate producer receipt metadata with the selected root.
        bool receiptBound = !stale && receipt is not null && index is not null &&
            SameSha(receipt.ManifestSha256, session?.ProjectManifestSha256) &&
            SameSha(receipt.SnapshotSha256, index.SnapshotSha256) &&
            receipt.DefaultRootId == index.DefaultRootId && Sha(receipt.RequestSha256);
        // The published default is only an index hint, not an accepted workspace variant.
        string? rootId = session?.SelectedCSharpHlsRootId;
        StudioCSharpHlsRoot[]? matches = rootId is null ? Array.Empty<StudioCSharpHlsRoot>() :
            index?.Roots.Where(r => string.Equals(r.RootId, rootId,
            StringComparison.Ordinal)).Take(2).ToArray();
        StudioCSharpHlsRoot? root = matches is { Length: 1 } && !string.IsNullOrWhiteSpace(rootId) ? matches[0] : null;
        bool hwir = !stale && session is not null && root?.Status == "CandidateHwirPublished" &&
            Sha(root.CanonicalHwirSha256) &&
            ExactArtifact(session, root.HwirArtifactId, root.HwirSha256, StudioArtifactKind.HardwareIr);
        bool rtl = hwir && root?.RtlStatus == "CandidateOnly" &&
            ExactArtifact(session!, root.RtlArtifactId, root.RtlSha256, StudioArtifactKind.SystemVerilog);
        string rootState = stale ? "Stale" : root is null ? (matches is { Length: > 1 } ? "Ambiguous" : "Missing") :
            root.Status is "CandidateHwirPublished" or "Refused" or "NeedsContract" ? root.Status : unknown;
        string hwirState = stale ? "Stale" : hwir ? "InspectedCandidate" :
            root?.Status is "Refused" or "NeedsContract" ? root.Status :
            root?.Status == "CandidateHwirPublished" ? "MismatchedOrMissing" : unknown;
        string rtlState = stale ? "Stale" : rtl ? "InspectedCandidate" :
            root?.RtlStatus is "NotRun" or "Refused" ? root.RtlStatus :
            root?.RtlStatus == "CandidateOnly" ? "MismatchedOrMissing" : unknown;

        return new(session?.Project.ProjectId ?? unknown, revision, stale,
            Sha(session?.ProjectManifestSha256) ? session!.ProjectManifestSha256! : unknown,
            receiptBound ? "CandidateOnly" : unknown,
            receiptBound ? receipt!.RequestSha256 : unknown, receiptBound ? receipt!.SnapshotSha256 : unknown,
            receiptBound ? receipt!.ProfileId : unknown,
            root is null ? unknown : root.RootId + " (selected)",
            hwir ? root!.CanonicalHwirSha256! : unknown, rtl ? root!.RtlSha256! : unknown,
            rtl && root!.RtlMapping is ("Unmapped" or "ExactLocationCandidate")
                ? root.RtlMapping + " (producer metadata; no independent relation)" : "Unmapped",
            session?.BuildState is { } build
                ? build.TargetName + " / " + build.TargetFamily + " (producer metadata; exact target not established)"
                : unknown,
            Obligations())
        {
            RootState = rootState, HwirState = hwirState, RtlState = rtlState,
            HwirArtifactDigest = hwir ? root!.HwirSha256! : unknown,
            ProducerBinding = receipt is null ? "Missing" :
                receiptBound ? "MatchingPublicationMetadataOnly" : "MismatchedOrMissing"
        };
    }
}
