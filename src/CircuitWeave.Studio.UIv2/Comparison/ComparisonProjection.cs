using System.Text;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;

namespace CircuitWeave.Studio.UIv2.Comparison;

public sealed record ComparisonArtifactRow(string ArtifactId, string Kind,
    string Sha256, long Bytes, bool ExactInspected);

public sealed record ComparisonSideInventory(
    string ProjectId, long Revision, string GraphArtifactId, string GraphSha256,
    string GraphStatus, int Nodes, int Edges, int ArtifactCount,
    int NotDigestBound, IReadOnlyList<ComparisonArtifactRow> Artifacts)
{
    internal IReadOnlyList<ComparisonArtifactRow> ReviewArtifacts { get; init; } = Artifacts;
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
    public int NodeCountDelta => Secondary.Nodes - Primary.Nodes;
    public int EdgeCountDelta => Secondary.Edges - Primary.Edges;
    public int ArtifactCountDelta => Secondary.ArtifactCount - Primary.ArtifactCount;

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
            .AppendLine("| Scope | Primary | Secondary | Delta (secondary - primary) |")
            .AppendLine("| --- | ---: | ---: | ---: |")
            .AppendLine($"| Nodes | {Primary.Nodes} | {Secondary.Nodes} | {NodeCountDelta:+#;-#;0} |")
            .AppendLine($"| Edges | {Primary.Edges} | {Secondary.Edges} | {EdgeCountDelta:+#;-#;0} |")
            .AppendLine($"| Artifacts | {Primary.ArtifactCount} | {Secondary.ArtifactCount} | {ArtifactCountDelta:+#;-#;0} |");
        void Side(string title, ComparisonSideInventory s)
        {
            b.AppendLine().AppendLine("## " + title)
                .AppendLine("Project ID: " + Safe(s.ProjectId))
                .AppendLine("UI accepted revision: " + s.Revision)
                .AppendLine("Graph admission: " + Safe(s.GraphStatus))
                .AppendLine("Graph artifact ID: " + Safe(s.GraphArtifactId))
                .AppendLine("Inspected graph SHA-256: " + Safe(s.GraphSha256))
                .AppendLine("Artifacts without exact declared digest+size: " + s.NotDigestBound);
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
        return new(left, right, scope.SameExactGraphBytes, overBudget);
    }

    private static bool TooLarge(StudioWorkspaceSession s) =>
        (long)s.Graph.Nodes.Count + s.Graph.Edges.Count + s.Artifacts.Count > MaxItemsPerSide;

    private static bool Sha(string? sha) => sha is { Length: 64 } &&
        sha.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F' or >= 'a' and <= 'f');

    private static bool Exact(StudioArtifactInspection a) =>
        a.HasDeclaredDigest && Sha(a.Artifact.Sha256) && Sha(a.ActualSha256) &&
        string.Equals(a.Artifact.Sha256, a.ActualSha256, StringComparison.OrdinalIgnoreCase) &&
        a.ActualSize >= 0 && a.Artifact.ByteLength == a.ActualSize;

    private static ComparisonSideInventory Inspect(SnapshotSide side, bool overBudget,
        CancellationToken token)
    {
        StudioWorkspaceSession s = side.Session;
        token.ThrowIfCancellationRequested();
        var (capture, reason) = HwirGraphCapture.Inspect(s, side.AcceptedRevision);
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
            ReviewArtifacts = rows.AsReadOnly()
        };
    }
}
