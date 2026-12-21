using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Rtl;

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

public sealed record PhysicalRtlExperimentInput(string ArtifactId, string Sha256, long Size,
    string? ProducerRootId = null, string? ProducerTop = null);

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

/// <summary>Component-local dependency for passive accepted metadata only.</summary>
internal readonly struct PhysicalProjectionKey(StudioWorkspaceSession? session, long revision, bool stale)
    : IEquatable<PhysicalProjectionKey>
{
    public bool Equals(PhysicalProjectionKey other) =>
        ReferenceEquals(Session, other.Session) && Revision == other.Revision && Stale == other.Stale;
    public override bool Equals(object? obj) => obj is PhysicalProjectionKey other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(
        Session is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Session), Revision, Stale);
    private StudioWorkspaceSession? Session { get; } = session;
    private long Revision { get; } = revision;
    private bool Stale { get; } = stale;
    internal PhysicalWorkspaceData BuildSummary() => PhysicalWorkspaceProjection.Build(Session, Stale);
    internal PhysicalWorkspaceProjection.CandidateInventory BuildInventory() =>
        PhysicalWorkspaceProjection.BuildCandidateInventory(Session, Stale);
}

public static class PhysicalWorkspaceProjection
{
    public const int MaxInspectedArtifacts = 4096;
    public const int MaxVisibleCandidates = 32;

    // Mirror existing loader preview-slot ceilings, not new wire limits.
    public const int MaxPhysicalReportPreviews = 8;
    public const int MaxYosysNetlistPreviews = 4;
    private const int MaxPhysicalReportPreviewBytes = 256 * 1024;

    private static bool WithinInventoryBudget(StudioWorkspaceSession session) =>
        session.Artifacts.Count <= MaxInspectedArtifacts &&
        session.Project.Artifacts.Count <= MaxInspectedArtifacts;

    // A Core publication without an explicit selected root is not a legacy
    // single-RTL experiment. Do not lose its design subject at this boundary.
    private static bool HasCoreHlsSubject(StudioWorkspaceSession session) =>
        session.SelectedCSharpHlsRootId is not null ||
        session.CSharpHlsDesignIndex is not null ||
        session.CSharpHlsProducerReceipt is not null;

    // A user draft or lexical handoff is a legacy hint, not a way to
    // change the selected Core subject. Empty current legacy drafts are kept.
    internal static string ResolveExperimentTop(PhysicalRtlExperimentInput? input,
        string? currentDraft, string? currentHint) =>
        input is null ? "" : input.ProducerTop ?? currentDraft ?? currentHint ?? "";

    public static PhysicalRtlExperimentInput? FindRtlExperimentInput(
        StudioWorkspaceSession? session, bool stale)
    {
        if (session is null || stale || !WithinInventoryBudget(session))
            return null;

        if (HasCoreHlsSubject(session))
        {
            // Core subjects must resolve an explicit root; even a unique RTL
            // artifact or published default cannot substitute for selection.
            if (session.SelectedCSharpHlsRootId is not { } selectedRootId ||
                string.IsNullOrWhiteSpace(selectedRootId) ||
                (session.RtlPreviews?.Count ?? 0) > MaxInspectedArtifacts)
                return null;
            StudioCSharpHlsRoot[] roots = session.CSharpHlsDesignIndex?.Roots
                .Where(item => item.RootId == selectedRootId).Take(2).ToArray() ?? [];
            if (roots.Length != 1) return null;
            StudioCSharpHlsRoot root = roots[0];
            if (root.Status != "CandidateHwirPublished" ||
                root.RtlStatus != "CandidateOnly" || root.RtlArtifactId is not { Length: > 0 } rtlId ||
                root.RtlSha256 is not { Length: 64 } rtlSha || !IsSha256(rtlSha) ||
                root.ModuleName is not { Length: > 0 } top || !IsExperimentTop(top))
                return null;

            StudioArtifactInspection[] exact = session.Artifacts.Where(item =>
                item.Artifact.Kind == StudioArtifactKind.SystemVerilog && item.Artifact.Id == rtlId).Take(2).ToArray();
            if (exact.Length != 1 || !HasExactManifestMembership(session, exact[0]) ||
                !string.Equals(exact[0].ActualSha256, rtlSha, StringComparison.OrdinalIgnoreCase))
                return null;

            // Reuse the S05 decoded-preview identity checks. In particular,
            // count every preview with this ID BEFORE comparing its pins.
            // No re-open of files or independently inferred RTL identity.
            IReadOnlyList<RtlArtifactDocument> documents = RtlWorkspaceProjection.From(session, 1);
            if (documents.Count != 1 || !documents[0].CanDisplay ||
                documents[0].Identity.ArtifactId != rtlId ||
                !string.Equals(documents[0].Identity.Sha256, rtlSha, StringComparison.OrdinalIgnoreCase))
                return null;
            RtlIndexedTextProjection indexed;
            try
            {
                indexed = RtlIndexedTextProjection.Build(documents[0]);
            }
            catch (InvalidDataException) { return null; }
            // The lexical marker list is bounded separately from line coverage.
            // At its ceiling, another same-name marker may have been omitted.
            // This is a conservative candidate check, not an HDL parser.
            if (indexed.Partial || indexed.Markers.Count >= RtlIndexedTextProjection.MaxTextMarkers ||
                indexed.Markers.Count(marker => RtlPhysicalHandoff.SimpleModuleHint(marker.Preview) == top) != 1)
                return null;

            return new(rtlId, exact[0].ActualSha256, exact[0].ActualSize, root.RootId, top);
        }

        StudioArtifactInspection[] candidates = session.Artifacts
            .Where(x => x.Artifact.Kind == StudioArtifactKind.SystemVerilog)
            .Take(2).ToArray();
        if (candidates.Length != 1 || candidates[0].ActualSize is < 1 or > 1024 * 1024 ||
            !HasExactManifestMembership(session, candidates[0]) ||
            session.Project.Artifacts.Count(x => x.Kind == StudioArtifactKind.SystemVerilog) != 1)
            return null;

        StudioArtifactInspection input = candidates[0];
        return new(input.Artifact.Id, input.ActualSha256, input.ActualSize);
    }

    public static bool IsExperimentTop(string value) =>
        value.Length is > 0 and <= 128 &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    // Existing EXT13 report formats are *candidate hints*, not an UIv2 admission schema.
    // Never parse the files or infer target/corner/SDC/lib from a media-type label.
    public static bool IsKnownPhysicalCandidate(StudioArtifactReference artifact) =>
        artifact.Kind == StudioArtifactKind.VerificationReport &&
        artifact.MediaType is ("opensta/wns-tns-text/v1" or
            "openroad/placement-text/v1" or "nextpnr/fpga-text/v1");

    public static StudioPhysicalReportPreview? FindCapturedPreview(
        StudioWorkspaceSession? session, PhysicalReportCandidate? candidate, bool stale)
    {
        if (session is null || candidate is null || stale || !WithinInventoryBudget(session) ||
            session.PhysicalReportPreviews is not { Count: <= MaxPhysicalReportPreviews } captured)
            return null;

        // Resolve by ID across roles before comparing any scalar pins.
        StudioArtifactInspection[] matches = session.Artifacts.Where(x =>
            x.Artifact.Id == candidate.ArtifactId).Take(2).ToArray();
        if (matches.Length != 1 || !IsKnownPhysicalCandidate(matches[0].Artifact) ||
            !HasExactManifestMembership(session, matches[0]))
            return null;

        StudioArtifactInspection item = matches[0];
        // Reconstruct the exact passive row instead of trusting an "Inspected"
        // string or a matching subset of fields supplied by the caller.
        if (candidate != Candidate(item, false, false, false, true) ||
            session.Artifacts.Where(x => IsKnownPhysicalCandidate(x.Artifact) &&
                string.Equals(x.ActualSha256, item.ActualSha256,
                    StringComparison.OrdinalIgnoreCase)).Take(2).Count() != 1)
            return null;

        // Conflicting records with the same ID cannot disappear behind pin filters.
        StudioPhysicalReportPreview[] previews = captured.Where(x =>
            x.ArtifactId == item.Artifact.Id).Take(2).ToArray();
        if (previews.Length != 1 || previews[0].Size != item.ActualSize ||
            !string.Equals(previews[0].Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase))
            return null;
        StudioPhysicalReportPreview preview = previews[0];
        if (preview.Text is { } text &&
            (preview.UnavailableReason is not null || preview.Size > MaxPhysicalReportPreviewBytes ||
             text.Length > MaxPhysicalReportPreviewBytes))
            return null;
        return preview;
    }

    public static StudioYosysNetlistPreview? FindUniqueYosysNetlistPreview(
        StudioWorkspaceSession? session, bool stale)
    {
        if (session is null || stale || !WithinInventoryBudget(session) ||
            session.YosysNetlistPreviews is not { Count: <= MaxYosysNetlistPreviews } captured)
            return null;
        StudioArtifactInspection[] netlists = session.Artifacts
            .Where(x => x.Artifact.Kind == StudioArtifactKind.YosysNetlist)
            .Take(2).ToArray();
        if (netlists.Length != 1 ||
            !string.Equals(netlists[0].Artifact.MediaType, "application/json", StringComparison.Ordinal) ||
            !HasExactManifestMembership(session, netlists[0])) return null;
        StudioArtifactInspection netlist = netlists[0];
        StudioYosysNetlistPreview[] previews = captured.Where(x =>
            x.ArtifactId == netlist.Artifact.Id).Take(2).ToArray();
        return previews.Length == 1 && previews[0].Size == netlist.ActualSize &&
            string.Equals(previews[0].Sha256, netlist.ActualSha256, StringComparison.OrdinalIgnoreCase)
                ? previews[0] : null;
    }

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
        bool incomplete = !WithinInventoryBudget(session);
        StudioArtifactInspection[] netlists = inspected.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.YosysNetlist).ToArray();
        StudioArtifactInspection[] rtlCandidates = inspected.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.SystemVerilog).ToArray();
        StudioArtifactInspection[] reports = inspected.Where(a => IsKnownPhysicalCandidate(a.Artifact)).ToArray();
        StudioYosysNetlistPreview? structuralPreview = FindUniqueYosysNetlistPreview(session, stale);

        HashSet<string> duplicateIds = reports.GroupBy(a => a.Artifact.Id, StringComparer.Ordinal)
            .Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> duplicateHashes = reports.Where(a => IsSha256(a.ActualSha256))
            .GroupBy(a => a.ActualSha256, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Without a producer-published target/run reference, multiple netlists
        // cannot be disambiguated by their individually valid bytes or names.
        bool uniqueNetlist = !incomplete && netlists.Length == 1 && HasExactManifestMembership(session, netlists[0]);
        bool uniqueRtlCandidate = !incomplete && rtlCandidates.Length == 1 &&
            HasExactManifestMembership(session, rtlCandidates[0]);
        PhysicalPrerequisiteState netlistState = stale ? PhysicalPrerequisiteState.Stale :
            incomplete ? PhysicalPrerequisiteState.Unknown :
            uniqueNetlist ? PhysicalPrerequisiteState.Inspected :
            netlists.Length == 0 ? PhysicalPrerequisiteState.Absent :
            PhysicalPrerequisiteState.NotSupported;
        bool supportedNetlistJson = netlists.Length == 1 &&
            string.Equals(netlists[0].Artifact.MediaType, "application/json", StringComparison.Ordinal);
        bool structurallyInspected = supportedNetlistJson && uniqueNetlist &&
            structuralPreview is { HasSummary: true };
        PhysicalRtlExperimentInput? selectedRtlInput = FindRtlExperimentInput(session, stale);
        bool hasCoreHlsSubject = HasCoreHlsSubject(session);
        bool selectedCSharpHlsRoot = selectedRtlInput?.ProducerRootId is not null;
        // A Core subject requires its selected root even when the publication
        // contains just one otherwise valid RTL artifact.
        bool exactRtlCandidate = hasCoreHlsSubject ? selectedCSharpHlsRoot : uniqueRtlCandidate;
        PhysicalPrerequisiteState structureState = stale ? PhysicalPrerequisiteState.Stale :
            incomplete ? PhysicalPrerequisiteState.Unknown :
            netlists.Length == 0 ? PhysicalPrerequisiteState.Absent :
            structurallyInspected ? PhysicalPrerequisiteState.Inspected :
            PhysicalPrerequisiteState.NotSupported;

        PhysicalReportCandidate[] rows = reports.Take(MaxVisibleCandidates)
            .Select(a => Candidate(a, stale, incomplete,
                duplicateIds.Contains(a.Artifact.Id) ||
                duplicateHashes.Contains(a.ActualSha256),
                !incomplete && HasExactManifestMembership(session, a)))
            .ToArray();

        PhysicalPrerequisite[] prerequisiteRows = new[]
        {
            new PhysicalPrerequisite("Published RTL candidate", stale
                    ? PhysicalPrerequisiteState.Stale
                    : incomplete ? PhysicalPrerequisiteState.Unknown
                    : rtlCandidates.Length == 0 ? PhysicalPrerequisiteState.Absent
                    : exactRtlCandidate ? PhysicalPrerequisiteState.Inspected
                    : PhysicalPrerequisiteState.NotSupported,
                incomplete ? "Inventory exceeds bounded scan; RTL candidate completeness is unknown." :
                rtlCandidates.Length == 0 ? "No SystemVerilog artifact in the accepted manifest." :
                selectedCSharpHlsRoot ? "Selected Core HLS root " + selectedRtlInput!.ProducerRootId + " binds exact RTL artifact " +
                    selectedRtlInput.ArtifactId + " and module " + selectedRtlInput.ProducerTop + "; candidate only, RTL mapping Unmapped, and no target-bound constraints/library." :
                hasCoreHlsSubject ? "Core HLS subject has no explicit, unique, matching root/RTL/top candidate; no publication-wide fallback." :
                rtlCandidates.Length > 1 ? "Multiple SystemVerilog artifacts are present; no exact design top/run binding selects one." :
                uniqueRtlCandidate ? "One SystemVerilog artifact has exact manifest ID/SHA/length integrity; it remains a candidate, with no admitted top or Source/HWIR lineage." :
                "The SystemVerilog artifact is not one exact, internally consistent manifest member.",
                selectedCSharpHlsRoot
                    ? "Keep Stage 8 physical actions blocked until this same publication binds target, constraints and library."
                    : hasCoreHlsSubject
                        ? "Resolve the explicit selected root's exact RTL/top binding before physical inspection or experiment."
                        : "Inspect the RTL candidate; require producer-published Source/HWIR/RTL endpoints and exact top/run binding."),
            new PhysicalPrerequisite("Synthesis netlist", netlistState,
                incomplete ? "Inventory exceeds bounded scan; completeness unknown." :
                netlistState == PhysicalPrerequisiteState.Inspected
                    ? "A Yosys netlist entry has declared and observed matching SHA-256/size. Synthesis, target and RTL linkage remain unqualified."
                    : netlists.Length == 0
                        ? "No Yosys netlist artifact in the accepted manifest."
                    : netlists.Length > 1
                        ? "Multiple netlist artifacts are present without an exact target/run binding."
                        : "Netlist identity/integrity is insufficient or the capture is stale.",
                "Inspect the RTL stage; request exact synthesis/RTL/netlist provenance."),
            new PhysicalPrerequisite("Netlist structure", structureState,
                incomplete ? "Inventory exceeds bounded scan; structural completeness is unknown." :
                netlists.Length == 0 ? "No Yosys netlist artifact in the accepted manifest." :
                netlists.Length > 1 ? "Multiple netlists have no exact target/run binding for structural preview." :
                !supportedNetlistJson ? "Netlist artifact is not declared as application/json." :
                !uniqueNetlist ? "Netlist integrity is insufficient for structural preview." :
                structuralPreview is { HasSummary: true }
                    ? "Bounded Yosys JSON structure is available; counts remain Unqualified and do not establish target or run lineage."
                    : structuralPreview?.UnavailableReason ?? "No unique bounded Yosys JSON structure preview is available.",
                "Inspect the bounded Yosys JSON preview; request producer-published target/run lineage."),
            new PhysicalPrerequisite("Constraints / SDC", stale
                ? PhysicalPrerequisiteState.Stale : PhysicalPrerequisiteState.Unknown,
                "No admitted, target-bound SDC/clock/IO constraints contract in UIv2.",
                "Publish independently pinned SDC and constraint scope upstream."),
            new PhysicalPrerequisite("Libraries / corners", stale
                ? PhysicalPrerequisiteState.Stale : PhysicalPrerequisiteState.Unknown,
                "No admitted Liberty/PDK or FPGA device, mode and PVT corner identity.",
                "Publish exact library/technology pins, mode and corners upstream."),
            new PhysicalPrerequisite("Physical reports", stale
                ? PhysicalPrerequisiteState.Stale
                : incomplete ? PhysicalPrerequisiteState.Unknown : PhysicalPrerequisiteState.NotSupported,
                incomplete
                    ? "Inventory exceeds bounded scan; physical report candidates may exist beyond the inspected prefix."
                    : reports.Length == 0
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
        if ((query ?? "").Trim().Length > 128)
            return new([], 0, 0, !WithinInventoryBudget(session), true);
        return BuildCandidateInventory(session, stale).Search(query, page);
    }

    /// <summary>Bounded passive inventory; search and paging do not repeat manifest joins.</summary>
    internal sealed class CandidateInventory(
        bool hasProject, bool incomplete,
        IReadOnlyList<(PhysicalReportCandidate Row, string? MediaType)> rows)
    {
        internal PhysicalCandidatePage Search(string? query, int page)
        {
            if (!hasProject) return new([], 0, 0, false, false);
            string filter = (query ?? "").Trim();
            if (filter.Length > 128) return new([], 0, 0, incomplete, true);
            (PhysicalReportCandidate Row, string? MediaType)[] matching = rows.Where(x => filter.Length == 0 ||
                x.Row.ArtifactId.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                (x.MediaType?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false)).ToArray();
            int last = Math.Max(0, (matching.Length - 1) / MaxVisibleCandidates);
            int current = Math.Clamp(page, 0, last);
            return new(matching.Skip(current * MaxVisibleCandidates).Take(MaxVisibleCandidates)
                .Select(x => x.Row).ToArray(), matching.Length, current, incomplete, false);
        }
    }

    internal static CandidateInventory BuildCandidateInventory(StudioWorkspaceSession? session, bool stale)
    {
        if (session is null) return new(false, false, []);
        bool incomplete = !WithinInventoryBudget(session);
        StudioArtifactInspection[] inspected = session.Artifacts.Take(MaxInspectedArtifacts).ToArray();
        StudioArtifactInspection[] physical = inspected.Where(x => IsKnownPhysicalCandidate(x.Artifact)).ToArray();
        HashSet<string> repeatedIds = physical.GroupBy(x => x.Artifact.Id, StringComparer.Ordinal)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        HashSet<string> repeatedHashes = physical.Where(x => IsSha256(x.ActualSha256))
            .GroupBy(x => x.ActualSha256, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Membership is global, including nonphysical artifacts; never infer it
        // from the visible page. Do not enumerate an over-budget manifest.
        ILookup<string, StudioArtifactInspection>? inspections = incomplete ? null : inspected.ToLookup(x => x.Artifact.Id, StringComparer.Ordinal);
        ILookup<string, StudioArtifactReference>? manifest = incomplete ? null : session.Project.Artifacts.ToLookup(x => x.Id, StringComparer.Ordinal);
        bool ExactMember(StudioArtifactInspection inspection) =>
            inspections is not null && manifest is not null && HasExactManifestIntegrity(inspection) &&
            inspections[inspection.Artifact.Id].Count() == 1 &&
            manifest[inspection.Artifact.Id].Count() == 1 &&
            manifest[inspection.Artifact.Id].Single() == inspection.Artifact;

        (PhysicalReportCandidate, string? MediaType)[] rows = physical.OrderBy(x => x.Artifact.Id, StringComparer.Ordinal)
            .Select(x => (Candidate(x, stale, incomplete,
                repeatedIds.Contains(x.Artifact.Id) || repeatedHashes.Contains(x.ActualSha256),
                ExactMember(x)), x.Artifact.MediaType)).ToArray();
        return new(true, incomplete, rows);
    }

    private static PhysicalReportCandidate Candidate(StudioArtifactInspection x,
        bool stale, bool incomplete, bool ambiguous, bool exactManifestMember) =>
        new(x.Artifact.Id, x.Artifact.MediaType ?? "unknown",
            x.ActualSha256, x.ActualSize,
            stale ? "Stale · retained capture; do not use" :
            incomplete ? "Unknown · inventory projection truncated" :
            ambiguous ? "NotSupported · ambiguous ID or digest" :
            !exactManifestMember
                ? "NotSupported · not an exact unique accepted-manifest member" :
            "Inspected bytes only · NoAdapter / Unqualified",
            x.Artifact.RelativePath, x.Artifact.Sha256, x.Artifact.ByteLength);

    private static IReadOnlyList<PhysicalPrerequisite> Prerequisites(
        PhysicalPrerequisiteState state, string netlist, string reports) =>
    new PhysicalPrerequisite[]
    {
        new("Published RTL candidate", state,
            "No accepted publication is available to inspect for SystemVerilog candidates.",
            "Open an accepted publication."),
        new("Synthesis netlist", state, netlist, "Open an accepted publication."),
        new("Netlist structure", state, netlist, "Open an accepted publication."),
        new("Constraints / SDC", state, "No admitted constraints.", "Open an accepted publication."),
        new("Libraries / corners", state, "No admitted library/corner.", "Open an accepted publication."),
        new("Physical reports", PhysicalPrerequisiteState.NotSupported,
            reports + " UIv2 physical adapter is not connected.", "Review producer contract."),
        new("Signoff evidence", state, "No admitted signoff evidence.", "Do not infer PASS.")
    };

    private static bool HasExactManifestIntegrity(StudioArtifactInspection a) =>
        !string.IsNullOrWhiteSpace(a.Artifact.Id) &&
        a.HasDeclaredDigest &&
        a.Artifact.ByteLength is > 0 &&
        a.ActualSize == a.Artifact.ByteLength &&
        IsSha256(a.Artifact.Sha256) && IsSha256(a.ActualSha256) &&
        string.Equals(a.Artifact.Sha256, a.ActualSha256,
            StringComparison.OrdinalIgnoreCase);

    private static bool HasExactManifestMembership(StudioWorkspaceSession session,
        StudioArtifactInspection inspection) =>
        WithinInventoryBudget(session) && HasExactManifestIntegrity(inspection) &&
        session.Artifacts.Count(x => string.Equals(x.Artifact.Id, inspection.Artifact.Id,
            StringComparison.Ordinal)) == 1 &&
        session.Project.Artifacts.Count(x => string.Equals(x.Id, inspection.Artifact.Id,
            StringComparison.Ordinal)) == 1 &&
        session.Project.Artifacts.Any(x => x == inspection.Artifact);

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
}
