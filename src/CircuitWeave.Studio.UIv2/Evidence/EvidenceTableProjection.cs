using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Evidence;

/// <summary>
/// Render-local dependency for inert evidence projections, not a publication or trust cache.
/// Equal-looking replacement sessions are distinct even at the same revision.
/// </summary>
internal readonly struct EvidenceProjectionKey(StudioWorkspaceSession? session, long revision, bool stale)
    : IEquatable<EvidenceProjectionKey>
{
    public StudioWorkspaceSession? Session { get; } = session;
    public long Revision { get; } = revision;
    public bool Stale { get; } = stale;

    public bool Equals(EvidenceProjectionKey other) =>
        ReferenceEquals(Session, other.Session) && Revision == other.Revision && Stale == other.Stale;

    public override bool Equals(object? obj) => obj is EvidenceProjectionKey other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(
        Session is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Session),
        Revision, Stale);

    public (EvidenceMatrixSnapshot Matrix, QualificationScopePreview Qualification) Build() =>
        (EvidenceMatrixProjector.Build(Session, Revision, Stale),
         QualificationScopeProjector.Build(Session, Revision, Stale));
}

/// <summary>Rendered selection identity for one local report read; not an admission grant.</summary>
internal sealed class EvidenceReadScope
{
    private readonly EvidenceProjectionKey _key;
    private readonly EvidenceInspectorSelection _selection;
    private readonly EvidenceMatrixRow _row;

    private EvidenceReadScope(EvidenceProjectionKey key, EvidenceInspectorSelection selection, EvidenceMatrixRow row)
    {
        _key = key;
        _selection = selection;
        _row = row;
    }

    internal static EvidenceReadScope? Resolve(EvidenceReadScope? previous, EvidenceProjectionKey key,
        EvidenceInspectorSelection? selection, EvidenceMatrixRow? row)
    {
        if (key.Stale || key.Session is null || selection is null || row is null ||
            !ReferenceEquals(selection.Session, key.Session) || selection.Revision != key.Revision ||
            !string.Equals(selection.Key, row.Key, StringComparison.Ordinal))
            return null;
        return previous is not null && previous._key.Equals(key) &&
            ReferenceEquals(previous._selection, selection) && ReferenceEquals(previous._row, row)
            ? previous : new EvidenceReadScope(key, selection, row);
    }

    internal static bool IsCurrent(EvidenceReadScope? captured, EvidenceReadScope? current, bool stale) =>
        captured is not null && ReferenceEquals(captured, current) && !stale;

    internal static bool CanStart(EvidenceReadScope? captured, EvidenceReadScope? current,
        object? owner, bool stale) => owner is null && IsCurrent(captured, current, stale);

    internal static bool CanComplete(EvidenceReadScope? captured, EvidenceReadScope? current,
        object? owner, object? activeOwner, bool canceled, bool stale) =>
        owner is not null && ReferenceEquals(owner, activeOwner) && !canceled &&
        IsCurrent(captured, current, stale);
}

/// <summary>Stage-local layout only. No selection, evidence or authority changes.</summary>
internal static class EvidenceWorkspaceLayout
{
    internal const double CompactWidthDip = 850;
    internal const double InspectorWidthDip = 290;

    internal static bool ResolveCompact(double widthDip, bool current) =>
        double.IsFinite(widthDip) && widthDip > 0 ? widthDip < CompactWidthDip : current;

    internal static bool ShowInlineInspector(bool compact, bool inspectorOpen) => compact && inspectorOpen;
    internal static double SideInspectorWidth(bool compact, bool inspectorOpen) =>
        !compact && inspectorOpen ? InspectorWidthDip : 0;
}

/// <summary>Bounded matrix paging; sorting/search never changes proof status or reads files.</summary>
public sealed record EvidenceTablePage(IReadOnlyList<EvidenceMatrixRow> Rows,
    int Matches, int Page, int Pages);

public sealed record EvidenceReportDelta(string ArtifactId, string Sha256,
    string MethodBefore, string MethodAfter, string ScopeBefore, string ScopeAfter,
    string StatusBefore, string StatusAfter, string ProducerBefore, string ProducerAfter);

public sealed record EvidenceSnapshotDifference(int ExactMatches, int OnlyLeft,
    int OnlyRight, bool SameProject, bool SameRevision, string Explanation)
{
    public bool InventoryComplete { get; init; } = true;
    public int TotalChangedRows { get; init; }
    public IReadOnlyList<EvidenceReportDelta> ChangedRows { get; init; } = [];
}

/// <summary>Diagnostic selection scoped to one accepted publication instance and revision.</summary>
public sealed record EvidenceInspectorSelection(StudioWorkspaceSession Session, long Revision, string Key)
{
    public EvidenceMatrixRow? Resolve(EvidenceMatrixSnapshot snapshot,
        StudioWorkspaceSession? currentSession, long currentRevision, bool stale)
    {
        if (stale || snapshot.Stale || !ReferenceEquals(Session, currentSession) ||
            !snapshot.IsBoundTo(currentSession) ||
            Revision != currentRevision || Revision != snapshot.Revision ||
            !string.Equals(Session.Project.ProjectId, snapshot.ProjectId, StringComparison.Ordinal))
            return null;

        EvidenceMatrixRow[] matches = snapshot.Rows.Where(row =>
            string.Equals(row.Key, Key, StringComparison.Ordinal)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    public string? PrepareDiagnosticCopy(EvidenceMatrixSnapshot snapshot,
        StudioWorkspaceSession? currentSession, long currentRevision, bool stale)
    {
        if (Resolve(snapshot, currentSession, currentRevision, stale) is not { } row)
            return null;

        string revision = snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"Evidence diagnostic summary\nProject: {SingleLine(snapshot.ProjectId, 96)}\n" +
            $"Revision: {revision}\nStatus: {row.Status}\n" +
            $"Artifacts: {SingleLine(row.ArtifactIds, 128)}\nReason: {SingleLine(row.FailReason, 420)}";
    }

    private static string SingleLine(string value, int limit)
    {
        string text = new(value.Take(limit).Select(c =>
            char.IsControl(c) || char.IsWhiteSpace(c) ||
            char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format ? ' ' : c).ToArray());
        return value.Length <= limit ? text : text + "…";
    }
}

public static class EvidenceTableProjection
{
    public const int PageSize = 14;
    public const int MaxQuery = 128;

    public static EvidenceTablePage Select(EvidenceMatrixSnapshot snapshot,
        EvidenceMethod? method, EvidenceRowStatus? status, string? query,
        string sort, int requestedPage)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string needle = (query ?? "").Trim();
        if (needle.Length > MaxQuery) needle = needle[..MaxQuery];
        IEnumerable<EvidenceMatrixRow> rows = snapshot.Rows.Where(r =>
            (!method.HasValue || r.Method == method.Value) &&
            (!status.HasValue || r.Status == status.Value) &&
            (needle.Length == 0 ||
             new[] { r.Claim, r.Scope, r.Method.ToString(), r.ProducerReport,
                 r.IndependentEvidence, r.Status.ToString(), r.FailReason, r.ArtifactIds }
             .Any(s => s.Contains(needle, StringComparison.OrdinalIgnoreCase))));
        rows = sort switch
        {
            "Scope" => rows.OrderBy(r => r.Scope, StringComparer.Ordinal),
            "Method" => rows.OrderBy(r => r.Method).ThenBy(r => r.Claim, StringComparer.Ordinal),
            "Status" => rows.OrderBy(r => r.Status).ThenBy(r => r.Claim, StringComparer.Ordinal),
            "Reason" => rows.OrderBy(r => r.FailReason, StringComparer.Ordinal),
            _ => rows.OrderBy(r => r.Claim, StringComparer.Ordinal)
        };
        EvidenceMatrixRow[] ordered = rows.ToArray();
        int pages = Math.Max(1, (ordered.Length + PageSize - 1) / PageSize);
        int page = Math.Clamp(requestedPage, 0, pages - 1);
        return new(ordered.Skip(page * PageSize).Take(PageSize).ToArray(),
            ordered.Length, page, pages);
    }

    /// <summary>
    /// Comparison is restricted to identical project + artifact ID + content SHA.
    /// A same-named property in a different report is NOT joined or called equivalent.
    /// </summary>
    public static EvidenceSnapshotDifference Compare(
        EvidenceMatrixSnapshot left, EvidenceMatrixSnapshot right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        bool sameProject = string.Equals(left.ProjectId, right.ProjectId, StringComparison.Ordinal);
        if (left.Truncated || right.Truncated || left.InventoryRefused || right.InventoryRefused ||
            left.Rows.Count != left.TotalRows || right.Rows.Count != right.TotalRows ||
            left.Rows.Count > EvidenceMatrixProjector.MaxRows || right.Rows.Count > EvidenceMatrixProjector.MaxRows)
            return new(0, 0, 0, sameProject, sameProject && left.Revision == right.Revision,
                "Comparison unavailable: at least one evidence inventory is incomplete. " +
                "Visible rows cannot establish missing or identical reports.")
                { InventoryComplete = false };

        // Duplicated row identities are ambiguous and never joined.
        static (string ProjectId, string ArtifactId, string Digest, string ViewKind) Key(
            EvidenceMatrixRow row) =>
            (row.Identity!.ProjectId, row.Identity.ArtifactId,
                row.Identity.Sha256.ToLowerInvariant(), row.Identity.ViewKind);
        Dictionary<(string ProjectId, string ArtifactId, string Digest, string ViewKind), EvidenceMatrixRow> a = left.Rows.Where(r => r.Identity is not null)
            .GroupBy(Key).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.First());
        Dictionary<(string ProjectId, string ArtifactId, string Digest, string ViewKind), EvidenceMatrixRow> b = right.Rows.Where(r => r.Identity is not null)
            .GroupBy(Key).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.First());
        int exact = sameProject ? a.Keys.Intersect(b.Keys).Count() : 0;
        List<EvidenceReportDelta> changes = new List<EvidenceReportDelta>();
        if (sameProject)
            foreach (((string ProjectId, string ArtifactId, string Digest, string ViewKind) key, EvidenceMatrixRow? before) in a)
            {
                if (!b.TryGetValue(key, out EvidenceMatrixRow? after)) continue;
                if (before.Method == after.Method && before.Scope == after.Scope &&
                    before.Status == after.Status &&
                    before.ProducerReport == after.ProducerReport) continue;
                changes.Add(new EvidenceReportDelta(key.ArtifactId, key.Digest,
                    before.Method.ToString(), after.Method.ToString(),
                    before.Scope, after.Scope, before.Status.ToString(),
                    after.Status.ToString(), before.ProducerReport, after.ProducerReport));
            }
        return new(exact, a.Count - exact, b.Count - exact, sameProject,
            sameProject && left.Revision == right.Revision,
            "Only identical project/artifact/SHA/view identities are comparable. " +
            "Unmatched or duplicated claims have NO established identity relation. " +
            "Statement/scope/status changes are display diffs, not hardware proof.")
        {
            TotalChangedRows = changes.Count,
            ChangedRows = changes.OrderBy(d => d.ArtifactId, StringComparer.Ordinal)
                .Take(32).ToArray()
        };
    }
}
