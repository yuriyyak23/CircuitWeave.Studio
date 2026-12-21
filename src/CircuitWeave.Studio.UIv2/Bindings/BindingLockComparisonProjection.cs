using CircuitWeave.Studio.BindingsExplorer;

namespace CircuitWeave.Studio.UIv2.Bindings;

/// <summary>Difference of two independently inspected, immutable authoring locks. Never IP qualification.</summary>
public enum BindingLockChange { Added, Removed, Changed }

public sealed record BindingLockDifference(
    string BindingId, BindingLockChange Change, string Fields,
    BindingLockDetails? Before, BindingLockDetails? After)
{
    // These are exact IDs within each separately admitted manifest, NOT cross-stage source maps.
    public BindingMatrixRow? AuthoredManifestA { get; init; }
    public BindingMatrixRow? AuthoredManifestB { get; init; }
}

public sealed record BindingLockComparisonSnapshot(
    string ProjectId, string ManifestA, string ManifestShaA, string LockA, string LockShaA,
    string ManifestB, string ManifestShaB, string LockB, string LockShaB,
    string Availability, string Detail, IReadOnlyList<string> ScopeDifferences,
    IReadOnlyList<BindingLockDifference> Changes)
{
    public int Added => Changes.Count(x => x.Change == BindingLockChange.Added);
    public int Removed => Changes.Count(x => x.Change == BindingLockChange.Removed);
    public int Changed => Changes.Count(x => x.Change == BindingLockChange.Changed);
    public bool HasIncompatibleAssumptions => ScopeDifferences.Count != 0;

    public static BindingLockComparisonSnapshot Refused(string projectId, string detail) =>
        new(projectId, "", "", "", "", "", "", "", "", "Blocked", detail, [], []);
}

/// <summary>
/// Exact ordinal IDs only, with bounded work and no inferred owner/source/HWIR mapping.
/// Caller must obtain BOTH sides via the existing accepted-session reader.
/// </summary>
public static class BindingLockComparisonProjection
{
    public const int MaxDiffRows = 8192;
    public const int PageSize = 35;

    public static BindingLockComparisonSnapshot Compare(
        BindingMatrixSnapshot a, BindingsInspection reportA,
        BindingMatrixSnapshot b, BindingsInspection reportB,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(reportA);
        ArgumentNullException.ThrowIfNull(reportB);
        cancellationToken.ThrowIfCancellationRequested();

        BindingLockComparisonSnapshot Block(string reason) =>
            BindingLockComparisonSnapshot.Refused(a.ProjectId, reason);

        if (a.Availability != BindingMatrixAvailability.Inspected ||
            b.Availability != BindingMatrixAvailability.Inspected ||
            string.IsNullOrWhiteSpace(a.ProjectId) ||
            !string.Equals(a.ProjectId, b.ProjectId, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(a.ManifestArtifactId) ||
            string.IsNullOrWhiteSpace(b.ManifestArtifactId) ||
            !IsSha(a.ManifestSha256) || !IsSha(b.ManifestSha256) ||
            string.IsNullOrWhiteSpace(a.LockArtifactId) ||
            string.IsNullOrWhiteSpace(b.LockArtifactId) ||
            !IsSha(a.LockSha256) || !IsSha(b.LockSha256))
            return Block("S02_COMPARE_SCOPE: two accepted, digest-pinned manifest/lock sides in one project are required.");

        if (string.Equals(a.LockArtifactId, b.LockArtifactId, StringComparison.Ordinal))
            return Block("S02_COMPARE_SAME_LOCK: select two distinct accepted lock artifact IDs.");

        // Cross-check both typed reports against the exact loader-observed byte identities.
        // A synthetic or mismatched caller cannot reuse an unrelated parsed lock DTO.
        if (!reportA.ManifestArtifactHashChecked || !reportA.LockArtifactHashChecked ||
            !reportB.ManifestArtifactHashChecked || !reportB.LockArtifactHashChecked ||
            !string.Equals(reportA.ManifestContentSha256, a.ManifestSha256,
                StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(reportB.ManifestContentSha256, b.ManifestSha256,
                StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(reportA.LockContentSha256, a.LockSha256,
                StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(reportB.LockContentSha256, b.LockSha256,
                StringComparison.OrdinalIgnoreCase))
            return Block("S02_COMPARE_BYTES: typed lock report is not bound to accepted SHA-256 bytes.");

        BindingsLockDocument? left = reportA.LockDocument;
        BindingsLockDocument? right = reportB.LockDocument;
        if (left is null || right is null)
            return Block("S02_COMPARE_STALE: missing typed authoring lock.");

        if (left.Bindings.Count > MaxDiffRows || right.Bindings.Count > MaxDiffRows ||
            a.Rows.Count > BindingMatrixProjection.MaxRows || b.Rows.Count > BindingMatrixProjection.MaxRows ||
            reportA.Bindings.Count > BindingMatrixProjection.MaxRows ||
            reportB.Bindings.Count > BindingMatrixProjection.MaxRows)
            return Block("S02_COMPARE_BUDGET: lock or manifest exceeds bounded comparison budget.");

        if (!ScopeMatches(left, reportA) || !ScopeMatches(right, reportB) ||
            reportA.ManifestDigest is null || reportB.ManifestDigest is null ||
            !string.Equals(left.ManifestDigest, reportA.ManifestDigest, StringComparison.Ordinal) ||
            !string.Equals(right.ManifestDigest, reportB.ManifestDigest, StringComparison.Ordinal) ||
            !string.Equals(left.ToolchainDigest, reportA.ToolchainDigest, StringComparison.Ordinal) ||
            !string.Equals(right.ToolchainDigest, reportB.ToolchainDigest, StringComparison.Ordinal) ||
            reportA.Bindings.Any(x => x.LockMatch == BindingLockMatch.Stale) ||
            reportB.Bindings.Any(x => x.LockMatch == BindingLockMatch.Stale))
            return Block("S02_COMPARE_STALE: a lock does not match its own manifest/toolchain or binding pins.");

        cancellationToken.ThrowIfCancellationRequested();
        if (!TryOrdinalEntries(left, cancellationToken, out Dictionary<string, BindingLockDetails>? leftEntries) ||
            !TryOrdinalEntries(right, cancellationToken, out Dictionary<string, BindingLockDetails>? rightEntries))
            return Block("S02_COMPARE_BYTES: malformed authoring lock entry pins.");

        // Equal observed raw digests cannot describe contradictory typed facts.
        // This is a local consistency check, not a byte re-read or execution lock.
        if (string.Equals(a.ManifestSha256, b.ManifestSha256, StringComparison.OrdinalIgnoreCase) &&
            (left.ManifestDigest != right.ManifestDigest || left.ToolchainDigest != right.ToolchainDigest))
            return Block("S02_COMPARE_BYTES: equal raw manifest pins contradict canonical manifest/toolchain facts.");

        if (string.Equals(a.LockSha256, b.LockSha256, StringComparison.OrdinalIgnoreCase) &&
            !SameLockFacts(left, leftEntries, right, rightEntries, cancellationToken))
            return Block("S02_COMPARE_BYTES: equal raw lock pins contradict typed lock facts.");

        // Local exact-ID context only: no join by source symbol, provider label, filename or HWIR name.
        // Fail closed for forged/mixed row inventories, including duplicate IDs or mismatched digests.
        if (!TryExactIndex(a, reportA, cancellationToken, out Dictionary<string, BindingMatrixRow>? indexA) ||
            !TryExactIndex(b, reportB, cancellationToken, out Dictionary<string, BindingMatrixRow>? indexB))
            return Block("S02_COMPARE_MANIFEST_IDS: accepted manifest row identities are missing, duplicated or stale.");

        List<string> scopes = new List<string>();
        if (!string.Equals(left.ManifestDigest, right.ManifestDigest, StringComparison.Ordinal))
            scopes.Add("Manifest canonical digest differs; authoring scope changed.");
        if (!string.Equals(left.ToolchainDigest, right.ToolchainDigest, StringComparison.Ordinal))
            scopes.Add("Toolchain digest differs; runtime compatibility is unestablished.");
        if (!string.Equals(left.TargetDigest, right.TargetDigest, StringComparison.Ordinal))
            scopes.Add("Target digest differs; target compatibility is unestablished.");
        if (!string.Equals(left.SourceClosureDigest, right.SourceClosureDigest, StringComparison.Ordinal))
            scopes.Add("Source closure digest differs; exact source mapping is unestablished.");

        List<BindingLockDifference> changes = new List<BindingLockDifference>();
        void Add(string id, BindingLockChange change, string fields,
            BindingLockDetails? before, BindingLockDetails? after) =>
            changes.Add(new BindingLockDifference(id, change, fields, before, after)
            {
                AuthoredManifestA = indexA.GetValueOrDefault(id),
                AuthoredManifestB = indexB.GetValueOrDefault(id)
            });

        IOrderedEnumerable<string> allIds = leftEntries.Keys.Concat(rightEntries.Keys)
            .Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal);
        foreach (string id in allIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!leftEntries.TryGetValue(id, out BindingLockDetails? before))
                Add(id, BindingLockChange.Added, "Lock B only", null, rightEntries[id]);
            else if (!rightEntries.TryGetValue(id, out BindingLockDetails? after))
                Add(id, BindingLockChange.Removed, "Lock A only", before, null);
            else
            {
                List<string> fields = new List<string>(4);
                if (!string.Equals(before.SourceSymbolDigest, after.SourceSymbolDigest, StringComparison.Ordinal))
                    fields.Add("Source pin");
                if (!string.Equals(before.SemanticContractDigest, after.SemanticContractDigest, StringComparison.Ordinal))
                    fields.Add("Semantic contract");
                if (!string.Equals(before.ImplementationDigest, after.ImplementationDigest, StringComparison.Ordinal))
                    fields.Add("Implementation");
                if (!string.Equals(before.DeclaredStatus, after.DeclaredStatus, StringComparison.Ordinal))
                    fields.Add("Authored status");
                if (fields.Count != 0)
                    Add(id, BindingLockChange.Changed, string.Join(", ", fields), before, after);
            }
            if (changes.Count > MaxDiffRows)
                return Block("S02_COMPARE_BUDGET: combined changes exceed bounded comparison budget.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(a.ProjectId, a.ManifestArtifactId, a.ManifestSha256,
            a.LockArtifactId!, a.LockSha256!, b.ManifestArtifactId, b.ManifestSha256,
            b.LockArtifactId!, b.LockSha256!, "Inspected",
            "Read-only authoring lock diff · NOT resolver output · UNQUALIFIED",
            scopes.AsReadOnly(), changes.AsReadOnly());
    }

    public static IReadOnlyList<BindingLockDifference> Page(
        BindingLockComparisonSnapshot comparison, string? query, string? change, int page)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        string term = (query ?? "").Trim();
        if (term.Length > 128) term = term[..128];
        return comparison.Changes.Where(x =>
            (term.Length == 0 || x.BindingId.Contains(term, StringComparison.OrdinalIgnoreCase)) &&
            (change is null or "All" || string.Equals(x.Change.ToString(), change, StringComparison.Ordinal)))
            .Skip((int)Math.Min((long)Math.Max(0, page) * PageSize, int.MaxValue))
            .Take(PageSize).ToArray();
    }

    public static int Count(BindingLockComparisonSnapshot comparison, string? query, string? change)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        string term = (query ?? "").Trim();
        if (term.Length > 128) term = term[..128];
        return comparison.Changes.Count(x =>
            (term.Length == 0 || x.BindingId.Contains(term, StringComparison.OrdinalIgnoreCase)) &&
            (change is null or "All" || string.Equals(x.Change.ToString(), change, StringComparison.Ordinal)));
    }

    private static bool TryExactIndex(
        BindingMatrixSnapshot side, BindingsInspection report, CancellationToken token,
        out Dictionary<string, BindingMatrixRow> index)
    {
        index = new Dictionary<string, BindingMatrixRow>(StringComparer.Ordinal);
        if (side.Rows.Count > BindingMatrixProjection.MaxRows ||
            side.Rows.Count != report.Bindings.Count)
            return false;

        Dictionary<string, BindingInspectorEntry> accepted = new Dictionary<string, BindingInspectorEntry>(StringComparer.Ordinal);
        foreach (BindingInspectorEntry entry in report.Bindings)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(entry.BindingId) || !accepted.TryAdd(entry.BindingId, entry))
                return false;
        }
        foreach (BindingMatrixRow row in side.Rows)
        {
            token.ThrowIfCancellationRequested();
            if (!accepted.TryGetValue(row.BindingId, out BindingInspectorEntry? entry) ||
                !Equals(row.Entry, entry) ||
                !string.Equals(row.ManifestArtifactId, side.ManifestArtifactId, StringComparison.Ordinal) ||
                !string.Equals(row.ManifestSha256, side.ManifestSha256, StringComparison.OrdinalIgnoreCase) ||
                !index.TryAdd(row.BindingId, row))
                return false;
        }
        return index.Count == report.Bindings.Count;
    }

    // Scope values are authored display facts, not verified execution scope.
    private static bool ScopeMatches(BindingsLockDocument document, BindingsInspection report) =>
        report.Availability != BindingsInspectionAvailability.Empty &&
        IsSha(document.ManifestDigest) && IsSha(document.ToolchainDigest) &&
        IsSha(document.TargetDigest) && IsSha(document.SourceClosureDigest) &&
        string.Equals(document.TargetDigest, report.TargetDigest, StringComparison.Ordinal) &&
        string.Equals(document.SourceClosureDigest, report.SourceClosureDigest, StringComparison.Ordinal);

    private static bool TryOrdinalEntries(BindingsLockDocument document, CancellationToken token,
        out Dictionary<string, BindingLockDetails> entries)
    {
        // IReadOnlyDictionary does not promise its key comparer is ordinal.
        // Index the enumerated exact IDs, never look them up through caller semantics.
        entries = new Dictionary<string, BindingLockDetails>(StringComparer.Ordinal);
        foreach ((string? id, BindingLockDetails? value) in document.Bindings)
        {
            token.ThrowIfCancellationRequested();
            if (entries.Count >= MaxDiffRows || string.IsNullOrWhiteSpace(id) || value is null ||
                !IsSha(value.SourceSymbolDigest) || !IsSha(value.SemanticContractDigest) ||
                !IsSha(value.ImplementationDigest) || string.IsNullOrWhiteSpace(value.DeclaredStatus) ||
                !entries.TryAdd(id, value))
                return false;
        }
        return entries.Count == document.Bindings.Count;
    }

    private static bool SameLockFacts(BindingsLockDocument left,
        IReadOnlyDictionary<string, BindingLockDetails> leftEntries,
        BindingsLockDocument right, IReadOnlyDictionary<string, BindingLockDetails> rightEntries,
        CancellationToken token)
    {
        if (left.ManifestDigest != right.ManifestDigest ||
            left.ToolchainDigest != right.ToolchainDigest ||
            left.TargetDigest != right.TargetDigest ||
            left.SourceClosureDigest != right.SourceClosureDigest ||
            leftEntries.Count != rightEntries.Count)
            return false;
        foreach ((string? id, BindingLockDetails? value) in leftEntries)
        {
            token.ThrowIfCancellationRequested();
            if (!rightEntries.TryGetValue(id, out BindingLockDetails? other) || value != other)
                return false;
        }
        token.ThrowIfCancellationRequested();
        return true;
    }

    private static bool IsSha(string? sha) => sha is { Length: 64 } &&
        sha.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
