using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;

namespace CircuitWeave.Studio.UIv2.Comparison;

public sealed record ComparisonArtifactRow(string ArtifactId, string Kind,
    string Sha256, long Bytes, bool ExactInspected);

/// <summary>One side's artifact inventory observation, never a run-stage receipt.</summary>
public sealed record ComparisonStageObservation(string Stage, string Scope, string State,
    int? ArtifactCount, string? ArtifactId = null, string? RawSha256 = null, long? Bytes = null)
{
    public const string Execution = "NotRun / not assessed by comparison";
}

public sealed record ComparisonSideInventory(
    string ProjectId, long Revision, string GraphArtifactId, string GraphSha256,
    string GraphStatus, int Nodes, int Edges, int ArtifactCount,
    int? NotDigestBound, IReadOnlyList<ComparisonArtifactRow> Artifacts)
{
    internal IReadOnlyList<ComparisonArtifactRow> ReviewArtifacts { get; init; } = Artifacts;

    // Separate existing loader observations. No derived digest or execution lock.
    public string? RawManifestSha256 { get; init; }
    public string? SelectedRootId { get; init; }
    public string? DeclaredCanonicalHwirSha256 { get; init; }
    public long? InspectedGraphBytes { get; init; }
    public IReadOnlyList<ComparisonStageObservation> StageObservations { get; init; } = [];
    public int? ObservedNodes => InspectedGraphBytes.HasValue ? Nodes : null;
    public int? ObservedEdges => InspectedGraphBytes.HasValue ? Edges : null;
}

public sealed record ComparisonArtifactPage(
    IReadOnlyList<ComparisonArtifactRow> Rows, int Index, int PageCount);

/// <summary>
/// Bounded inventory comparison, never node/edge alignment or semantic/PPA evidence.
/// No file IO, parsing, path export, or OS clipboard access in this projection.
/// </summary>
public sealed record ComparisonInventory(
    ComparisonSideInventory Primary, ComparisonSideInventory Secondary,
    bool SameExactGraphBytes, bool OverBudget)
{
    // Arithmetic inventory counts are not same-domain measurements.
    public int NodeCountDelta => Secondary.Nodes - Primary.Nodes;
    public int EdgeCountDelta => Secondary.Edges - Primary.Edges;
    public int ArtifactCountDelta => Secondary.ArtifactCount - Primary.ArtifactCount;

    public string RootScope => Primary.SelectedRootId is null || Secondary.SelectedRootId is null
        ? "NotEstablished: explicit accepted root missing on at least one side."
        : !string.Equals(Primary.ProjectId, Secondary.ProjectId, StringComparison.Ordinal) ||
          !string.Equals(Primary.SelectedRootId, Secondary.SelectedRootId, StringComparison.Ordinal)
            ? "Incomparable: selected project/root differs."
            : "Same selected project/root ID only; execution and measurement scope NotEstablished.";

    public const string MeasurementScope =
        "Unknown: no approved comparable measurement domain, units, method or measured/estimated provenance; no numeric ranking or delta.";

    public ComparisonInventory Swap() =>
        new(Secondary, Primary, SameExactGraphBytes, OverBudget);

    public ComparisonArtifactPage UnmappedPage(bool secondary, int page)
    {
        IReadOnlyList<ComparisonArtifactRow> rows = (secondary ? Secondary : Primary).ReviewArtifacts;
        int pageCount = (rows.Count + ComparisonProjection.MaxArtifactRowsPerSide - 1) /
            ComparisonProjection.MaxArtifactRowsPerSide;
        if (OverBudget || pageCount == 0)
            return new([], 0, 0);
        int index = Math.Clamp(page, 0, pageCount - 1);
        return new(rows.Skip(index * ComparisonProjection.MaxArtifactRowsPerSide)
            .Take(ComparisonProjection.MaxArtifactRowsPerSide).ToArray(), index, pageCount);
    }

    /// <summary>Redacted clipboard preview only; no filesystem writer exists.</summary>
    public string PreviewMarkdown(bool historicalPrimary = false)
    {
        static string Safe(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "Unavailable";
            return new string(value.Take(128).Select(c =>
                char.IsControl(c) || c is '|' or '<' or '>' || c == (char)96 ? ' ' : c).ToArray());
        }

        StringBuilder b = new();
        b.AppendLine("# Independent snapshot inventory")
            .AppendLine()
            .AppendLine("UNQUALIFIED · UI REVIEW ONLY · NOT PROOF/SIGNOFF")
            .AppendLine("Independent loader admissions; no structural/semantic equivalence, cross-probe or PPA causality.")
            .AppendLine("Engineering lock/replay: NotEstablished / NotRun; no baseline or replay run identity, approved digest domain or measurement provenance.")
            .AppendLine("Privacy preview: manifest/absolute paths, source text, notes and tool logs OMITTED.")
            .AppendLine(historicalPrimary
                ? "Primary: HISTORICAL PIN · no longer the current accepted project."
                : "Primary: pinned accepted UI session.")
            .AppendLine(SameExactGraphBytes
                ? "Graph: identical inspected bytes only; graph objects NOT PAIRED."
                : "Graph: UNRELATED / UNMAPPED · graph objects NOT PAIRED.")
            .AppendLine(OverBudget ? "Inventory: over budget; only count summaries shown." :
                "Inventory: bounded independent artifact rows, no inferred added/removed/changed rows.")
            .AppendLine()
            .AppendLine("Root scope: " + RootScope)
            .AppendLine(MeasurementScope)
            .AppendLine("Structural observations are independent UI counts of exact inspected graph bytes, not measured PPA.")
            .AppendLine("| Observation | Primary | Secondary |")
            .AppendLine("| --- | ---: | ---: |")
            .AppendLine($"| Nodes | {Count(Primary.ObservedNodes)} | {Count(Secondary.ObservedNodes)} |")
            .AppendLine($"| Edges | {Count(Primary.ObservedEdges)} | {Count(Secondary.ObservedEdges)} |")
            .AppendLine($"| Loader artifact rows | {Primary.ArtifactCount} | {Secondary.ArtifactCount} |");
        static string Count(int? value) => value?.ToString() ?? "Unknown";
        void Side(string title, ComparisonSideInventory s)
        {
            b.AppendLine().AppendLine("## " + title)
                .AppendLine("Project ID: " + Safe(s.ProjectId))
                .AppendLine("UI accepted revision: " + s.Revision)
                .AppendLine("Graph admission: " + Safe(s.GraphStatus))
                .AppendLine("Graph artifact ID: " + Safe(s.GraphArtifactId))
                .AppendLine("Raw loader manifest SHA-256: " + Safe(s.RawManifestSha256))
                .AppendLine("Inspected graph file SHA-256: " + Safe(s.GraphSha256))
                .AppendLine("Producer-declared canonical HWIR SHA-256 (separate domain): " + Safe(s.DeclaredCanonicalHwirSha256))
                .AppendLine("Artifacts without exact declared digest+size: " + Count(s.NotDigestBound));
            if (s.StageObservations.Count != 0)
            {
                b.AppendLine("Stage artifact observations only; execution NotRun / not assessed by comparison.")
                    .AppendLine("| Stage | Scope | State | Exact artifact count | Single artifact ID | Raw SHA-256 | Bytes |")
                    .AppendLine("| --- | --- | --- | ---: | --- | --- | ---: |");
                foreach (ComparisonStageObservation row in s.StageObservations)
                    b.AppendLine("| " + Safe(row.Stage) + " | " + Safe(row.Scope) + " | " +
                        Safe(row.State) + " | " + Count(row.ArtifactCount) + " | " +
                        Safe(row.ArtifactId) + " | " + Safe(row.RawSha256) + " | " +
                        (row.Bytes?.ToString() ?? "Unknown") + " |");
            }
            if (s.Artifacts.Count == 0) return;
            b.AppendLine("| Kind | Artifact ID | Inspected SHA-256 | Bytes | Digest-bound |")
                .AppendLine("| --- | --- | --- | ---: | --- |");
            foreach (ComparisonArtifactRow a in s.Artifacts)
                b.AppendLine("| " + Safe(a.Kind) + " | " + Safe(a.ArtifactId) + " | " +
                    Safe(a.Sha256) + " | " + a.Bytes + " | " + (a.ExactInspected ? "Yes" : "No") + " |");
        }
        Side("Primary", Primary);
        Side("Secondary", Secondary);
        return b.ToString();
    }
}

/// <summary>
/// UI-only eligibility for the existing independent inventory review. There is deliberately
/// no input representing a trusted E lock: the approved execution contract is not established.
/// Neither an identical graph nor a complete inventory is an execution/replay grant.
/// </summary>
public sealed record EngineeringReviewAvailability
{
    private EngineeringReviewAvailability(string inventoryScope) => InventoryScope = inventoryScope;

    public string InventoryScope { get; }
    public const string LockStatus = "NotEstablished";
    public const string ExecutionStatus = "NotRun";
    public const string Unknown = "Unknown";
    public bool CanReplay => false;
    public bool CanCompareReplay => false;
    public bool CanRankVariants => false;

    public static EngineeringReviewAvailability Inspect(
        ComparisonInventory? inventory, bool primaryCurrent, bool busy)
    {
        if (busy) return new("Pending secondary admission; retained inventory is historical review only.");
        if (inventory is null) return new("Two independently admitted publications required.");
        if (!primaryCurrent) return new("Historical primary pin; not the active accepted publication.");
        if (inventory.OverBudget) return new("OverBudget: aggregate inventory only.");
        if (!string.Equals(inventory.Primary.ProjectId, inventory.Secondary.ProjectId,
                StringComparison.Ordinal))
            return new("Different project IDs; independent inventory only.");
        return new("Independent inventory only; matching project IDs do not establish replay scope.");
    }
}

public static class ComparisonProjection
{
    public const int MaxItemsPerSide = 12_000;
    public const int MaxArtifactRowsPerSide = 24;

    public static ComparisonInventory Build(ComparisonScope scope, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        token.ThrowIfCancellationRequested();
        bool overBudget = TooLarge(scope.Left.Session) || TooLarge(scope.Right.Session);
        ComparisonSideInventory left = Inspect(scope.Left, overBudget, token);
        ComparisonSideInventory right = Inspect(scope.Right, overBudget, token);
        token.ThrowIfCancellationRequested();
        // Compare only like raw file digests, using the exact observations already
        // inspected above. Do not re-scan an over-budget session or compare canonical digests.
        bool sameRawGraph = left.InspectedGraphBytes.HasValue &&
            left.InspectedGraphBytes == right.InspectedGraphBytes &&
            string.Equals(left.ProjectId, right.ProjectId, StringComparison.Ordinal) &&
            string.Equals(left.GraphArtifactId, right.GraphArtifactId, StringComparison.Ordinal) &&
            string.Equals(left.GraphSha256, right.GraphSha256, StringComparison.OrdinalIgnoreCase);
        return new(left, right, sameRawGraph, overBudget);
    }

    private static bool TooLarge(StudioWorkspaceSession s) =>
        (long)s.Graph.Nodes.Count + s.Graph.Edges.Count + s.Artifacts.Count > MaxItemsPerSide ||
        s.Project.Artifacts.Count > MaxItemsPerSide ||
        (s.CSharpHlsDesignIndex?.Roots.Count ?? 0) > MaxItemsPerSide;

    private static bool Sha(string? sha) => sha is { Length: 64 } &&
        sha.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F' or >= 'a' and <= 'f');

    private static bool Exact(StudioArtifactInspection a) =>
        a.HasDeclaredDigest && Sha(a.Artifact.Sha256) && Sha(a.ActualSha256) &&
        string.Equals(a.Artifact.Sha256, a.ActualSha256, StringComparison.OrdinalIgnoreCase) &&
        a.ActualSize >= 0 && a.Artifact.ByteLength == a.ActualSize;

    // All collections reaching this helper are bounded by TooLarge. Index exact
    // IDs once, so duplicate IDs (including cross-kind duplicates) cannot supply provenance.
    private static IReadOnlyList<ComparisonStageObservation> ObserveStages(
        StudioWorkspaceSession session, HwirGraphCapture? graph, CancellationToken token)
    {
        Dictionary<string, StudioArtifactReference?> declared = new Dictionary<string, StudioArtifactReference?>(StringComparer.Ordinal);
        Dictionary<string, StudioArtifactInspection?> inspected = new Dictionary<string, StudioArtifactInspection?>(StringComparer.Ordinal);
        foreach (StudioArtifactReference item in session.Project.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            if (!declared.TryAdd(item.Id, item)) declared[item.Id] = null;
        }
        foreach (StudioArtifactInspection item in session.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            if (!inspected.TryAdd(item.Artifact.Id, item)) inspected[item.Artifact.Id] = null;
        }
        StudioArtifactInspection? ExactId(string id) =>
            declared.TryGetValue(id, out StudioArtifactReference? reference) && reference is not null &&
            inspected.TryGetValue(id, out StudioArtifactInspection? item) && item is not null &&
            item.Artifact == reference && Exact(item) ? item : null;

        const string publication = "Publication-wide only";
        const string selected = "Selected root only";
        const string unknown = "NotEstablished";
        bool explicitRoot = session.SelectedCSharpHlsRootId is not null;
        ComparisonStageObservation Single(string stage, string scope, StudioArtifactInspection item) =>
            new(stage, scope, "Inspected bytes only", 1, item.Artifact.Id,
                item.ActualSha256.ToLowerInvariant(), item.ActualSize);
        ComparisonStageObservation Inventory(string stage, params StudioArtifactKind[] kinds)
        {
            // Include declarations without matching inspections as well as inspections
            // without declarations. Neither may be silently dropped from the count.
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (StudioArtifactReference item in session.Project.Artifacts)
            {
                token.ThrowIfCancellationRequested();
                if (kinds.Contains(item.Kind)) ids.Add(item.Id);
            }
            foreach (StudioArtifactInspection item in session.Artifacts)
            {
                token.ThrowIfCancellationRequested();
                if (kinds.Contains(item.Artifact.Kind)) ids.Add(item.Artifact.Id);
            }
            if (ids.Count == 0) return new(stage, publication, "NoArtifact", null);
            StudioArtifactInspection? single = null;
            foreach (string id in ids)
            {
                token.ThrowIfCancellationRequested();
                StudioArtifactInspection? item = ExactId(id);
                if (item is null || !kinds.Contains(item.Artifact.Kind))
                    return new(stage, publication, "Ambiguous or unpinned artifact", null);
                single = item;
            }
            return ids.Count == 1
                ? Single(stage, publication, single!)
                : new(stage, publication, "Inspected bytes only; multiple artifacts", ids.Count);
        }

        string graphScope = explicitRoot ? selected : publication;
        ComparisonStageObservation hwir = graph is not null && ExactId(graph.ArtifactId) is { } graphItem
            ? Single("HWIR", graphScope, graphItem)
            : new ComparisonStageObservation("HWIR", graphScope, unknown, null);

        ComparisonStageObservation rtl;
        if (!explicitRoot)
            rtl = Inventory("RTL", StudioArtifactKind.SystemVerilog);
        else
        {
            StudioCSharpHlsRoot[]? roots = session.CSharpHlsDesignIndex?.Roots.Where(r =>
                r.RootId == session.SelectedCSharpHlsRootId).Take(2).ToArray();
            StudioCSharpHlsRoot? root = roots is { Length: 1 } && graph?.SelectedRootId == session.SelectedCSharpHlsRootId
                ? roots[0] : null;
            StudioArtifactInspection? item = root?.RtlArtifactId is { } id ? ExactId(id) : null;
            rtl = root?.RtlStatus == "CandidateOnly" && item is not null &&
                item.Artifact.Kind == StudioArtifactKind.SystemVerilog && item.ActualSize > 0 &&
                string.Equals(root.RtlSha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase)
                ? Single("RTL", selected, item)
                : new("RTL", selected, root?.RtlStatus is "NotRun" or "Refused"
                    ? "Producer-declared " + root.RtlStatus + "; no selected RTL bytes"
                    : unknown, null);
        }

        ComparisonStageObservation[] stages =
        [
            Inventory("Sources", StudioArtifactKind.SourceInventory, StudioArtifactKind.CapturedSources),
            Inventory("Bindings", StudioArtifactKind.HardwareBindings),
            hwir,
            Inventory("Optimization", StudioArtifactKind.Mlir),
            rtl,
            Inventory("Simulation", StudioArtifactKind.VcdWaveform, StudioArtifactKind.FstWaveform,
                StudioArtifactKind.RetireTrace),
            Inventory("Verification", StudioArtifactKind.VerificationReport),
            new("Physical", "Target scope not established", "Not assessed", null)
        ];
        token.ThrowIfCancellationRequested();
        return Array.AsReadOnly(stages);
    }

    private static ComparisonSideInventory Inspect(SnapshotSide side, bool overBudget,
        CancellationToken token)
    {
        StudioWorkspaceSession s = side.Session;
        token.ThrowIfCancellationRequested();
        // Over-budget sessions expose only O(1) collection counts and existing
        // manifest digest. No graph identity, integrity count or root is inferred.
        if (overBudget)
            return new(s.Project.ProjectId, side.AcceptedRevision,
                "NotAvailable", "NotAvailable", "OverBudget: graph not inspected",
                s.Graph.Nodes.Count, s.Graph.Edges.Count, s.Artifacts.Count, null, [])
            {
                RawManifestSha256 = Sha(s.ProjectManifestSha256) ? s.ProjectManifestSha256 : null
            };

        (HwirGraphCapture? capture, string? reason) = HwirGraphCapture.Inspect(s, side.AcceptedRevision);
        List<ComparisonArtifactRow> rows = [];
        int notDigestBound = 0;
        foreach (StudioArtifactInspection artifact in s.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            bool exact = Exact(artifact);
            if (!exact) notDigestBound++;
            if (!overBudget)
                rows.Add(new(artifact.Artifact.Id, artifact.Artifact.Kind.ToString(),
                    Sha(artifact.ActualSha256) ? artifact.ActualSha256.ToLowerInvariant() : "NotAvailable",
                    artifact.ActualSize, exact));
        }
        token.ThrowIfCancellationRequested();
        StudioArtifactInspection[] graphRefs = capture is null ? [] :
            s.Artifacts.Where(a => a.Artifact.Id == capture.ArtifactId)
                .Take(2).ToArray();
        bool exactGraph = capture is not null && graphRefs.Length == 1 &&
            Exact(graphRefs[0]) &&
            string.Equals(graphRefs[0].ActualSha256, capture.Sha256,
                StringComparison.OrdinalIgnoreCase) &&
            graphRefs[0].ActualSize == capture.Size;
        return new(s.Project.ProjectId, side.AcceptedRevision,
            exactGraph ? capture!.ArtifactId : "NotAvailable",
            exactGraph ? capture!.Sha256 : "NotAvailable",
            !exactGraph ? "Unqualified graph identity: " + reason :
                "Exact declared SHA+size · structural only · NOT VERIFIED",
            s.Graph.Nodes.Count, s.Graph.Edges.Count, s.Artifacts.Count,
            notDigestBound, Array.AsReadOnly(rows.Take(MaxArtifactRowsPerSide).ToArray()))
        {
            ReviewArtifacts = rows.AsReadOnly(),
            RawManifestSha256 = Sha(s.ProjectManifestSha256) ? s.ProjectManifestSha256 : null,
            SelectedRootId = exactGraph ? capture!.SelectedRootId : null,
            DeclaredCanonicalHwirSha256 = exactGraph && Sha(capture!.CanonicalHwirSha256)
                ? capture.CanonicalHwirSha256 : null,
            InspectedGraphBytes = exactGraph ? capture!.Size : null,
            StageObservations = ObserveStages(s, exactGraph ? capture : null, token)
        };
    }
}
