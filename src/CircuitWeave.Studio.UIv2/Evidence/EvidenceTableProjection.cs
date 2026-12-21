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
    string StatusBefore, string StatusAfter, string ProducerBefore, string ProducerAfter)
{
    // Diagnostic field names only; these changes never establish proof or authority.
    public IReadOnlyList<string> ChangedFields { get; init; } = [];
}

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

        // Index the complete bounded inventory, not just unique groups surviving a filter.
        // An ambiguous or malformed report must not appear absent or unchanged.
        static bool TryIndex(EvidenceMatrixSnapshot snapshot,
            out Dictionary<(string ProjectId, string ArtifactId, string Digest, string ViewKind), EvidenceMatrixRow> index)
        {
            index = new();
            if (string.IsNullOrWhiteSpace(snapshot.ProjectId)) return false;
            HashSet<(string ArtifactId, string ViewKind)> artifactViews = new HashSet<(string ArtifactId, string ViewKind)>();
            foreach (EvidenceMatrixRow row in snapshot.Rows)
            {
                if (row.Identity is not { } identity)
                {
                    // The projector emits one explicit empty-inventory placeholder.
                    // Other identity-less diagnostics may hide refused/ambiguous reports.
                    if (snapshot.Rows.Count == 1 && row.Key == "no-reports" &&
                        row.Status == EvidenceRowStatus.NotRun &&
                        row.Method == EvidenceMethod.Unknown && row.ArtifactIds == "None" &&
                        row.ArtifactState == EvidenceArtifactState.Absent &&
                        row.ReportSha256 is null && row.Bytes is null)
                        continue;
                    return false;
                }

                if (!string.Equals(identity.ProjectId, snapshot.ProjectId, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(identity.ArtifactId) ||
                    identity.ViewKind != "VerificationReport" ||
                    identity.Sha256 is not { Length: 64 } ||
                    !identity.Sha256.All(char.IsAsciiHexDigit) ||
                    (row.ReportSha256 is not null &&
                     !string.Equals(row.ReportSha256, identity.Sha256, StringComparison.OrdinalIgnoreCase)))
                    return false;

                // Even two different digests for one artifact/view in the SAME snapshot
                // are ambiguous. A changed digest across snapshots is merely unmatched.
                if (!artifactViews.Add((identity.ArtifactId, identity.ViewKind)) ||
                    !index.TryAdd((identity.ProjectId, identity.ArtifactId,
                        identity.Sha256.ToLowerInvariant(), identity.ViewKind), row))
                    return false;
            }
            return true;
        }

        if (!TryIndex(left, out Dictionary<(string ProjectId, string ArtifactId, string Digest, string ViewKind), EvidenceMatrixRow>? a) || !TryIndex(right, out Dictionary<(string ProjectId, string ArtifactId, string Digest, string ViewKind), EvidenceMatrixRow>? b))
            return new(0, 0, 0, sameProject, sameProject && left.Revision == right.Revision,
                "Comparison unavailable: at least one evidence inventory has ambiguous, invalid " +
                "or unbound report identity. Missing or identical reports cannot be established.")
                { InventoryComplete = false };

        int exact = sameProject ? a.Keys.Intersect(b.Keys).Count() : 0;
        List<EvidenceReportDelta> changes = new();
        SortedSet<string> changedFields = new SortedSet<string>(StringComparer.Ordinal);
        if (sameProject)
            foreach (((string ProjectId, string ArtifactId, string Digest, string ViewKind) key, EvidenceMatrixRow before) in a)
            {
                if (!b.TryGetValue(key, out EvidenceMatrixRow? after)) continue;
                IReadOnlyList<string> fields = MetadataChanges(before, after);
                if (fields.Count == 0) continue;
                changedFields.UnionWith(fields);
                changes.Add(new EvidenceReportDelta(key.ArtifactId, key.Digest,
                    before.Method.ToString(), after.Method.ToString(),
                    before.Scope, after.Scope, before.Status.ToString(), after.Status.ToString(),
                    before.ProducerReport, after.ProducerReport)
                    { ChangedFields = fields });
            }
        string explanation = "Only identical project/artifact/SHA/view identities are comparable. " +
            "Unmatched claims have NO established identity relation. " +
            "Metadata changes are display diffs, not hardware proof.";
        if (changedFields.Count != 0)
            explanation += " Changed metadata fields: " + string.Join(", ", changedFields) + ".";
        return new(exact, a.Count - exact, b.Count - exact, sameProject,
            sameProject && left.Revision == right.Revision, explanation)
        {
            TotalChangedRows = changes.Count,
            ChangedRows = changes.OrderBy(d => d.ArtifactId, StringComparer.Ordinal)
                .Take(32).ToArray()
        };
    }

    private static IReadOnlyList<string> MetadataChanges(EvidenceMatrixRow before, EvidenceMatrixRow after)
    {
        List<string> fields = new();
        void Add(bool changed, string name)
        {
            if (changed) fields.Add(name);
        }

        Add(before.Claim != after.Claim, nameof(EvidenceMatrixRow.Claim));
        Add(before.Scope != after.Scope, nameof(EvidenceMatrixRow.Scope));
        Add(before.Method != after.Method, nameof(EvidenceMatrixRow.Method));
        Add(before.ProducerReport != after.ProducerReport, nameof(EvidenceMatrixRow.ProducerReport));
        Add(before.IndependentEvidence != after.IndependentEvidence, nameof(EvidenceMatrixRow.IndependentEvidence));
        Add(before.Status != after.Status, nameof(EvidenceMatrixRow.Status));
        Add(before.FailReason != after.FailReason, nameof(EvidenceMatrixRow.FailReason));
        Add(before.ArtifactIds != after.ArtifactIds, nameof(EvidenceMatrixRow.ArtifactIds));
        Add(before.ArtifactState != after.ArtifactState, nameof(EvidenceMatrixRow.ArtifactState));
        Add(before.Tool != after.Tool, nameof(EvidenceMatrixRow.Tool));
        Add(before.GoldenDigest != after.GoldenDigest, nameof(EvidenceMatrixRow.GoldenDigest));
        Add(before.SourceDigest != after.SourceDigest, nameof(EvidenceMatrixRow.SourceDigest));
        Add(before.HwirDigest != after.HwirDigest, nameof(EvidenceMatrixRow.HwirDigest));
        Add(before.RtlDigest != after.RtlDigest, nameof(EvidenceMatrixRow.RtlDigest));
        Add(before.Target != after.Target, nameof(EvidenceMatrixRow.Target));
        Add(before.ToolchainDigest != after.ToolchainDigest, nameof(EvidenceMatrixRow.ToolchainDigest));
        Add(before.LockDigest != after.LockDigest, nameof(EvidenceMatrixRow.LockDigest));
        Add(before.IndependentVerifier != after.IndependentVerifier, nameof(EvidenceMatrixRow.IndependentVerifier));
        Add(before.Assumptions != after.Assumptions, nameof(EvidenceMatrixRow.Assumptions));
        Add(before.Coverage != after.Coverage, nameof(EvidenceMatrixRow.Coverage));
        Add(before.Counterexample != after.Counterexample, nameof(EvidenceMatrixRow.Counterexample));
        Add(before.MismatchLink != after.MismatchLink, nameof(EvidenceMatrixRow.MismatchLink));
        Add(before.Bytes != after.Bytes, nameof(EvidenceMatrixRow.Bytes));
        Add(!string.Equals(before.ReportSha256, after.ReportSha256, StringComparison.OrdinalIgnoreCase),
            nameof(EvidenceMatrixRow.ReportSha256));
        return fields.AsReadOnly();
    }
}
