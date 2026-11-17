namespace CircuitWeave.Studio.UIv2.Evidence;

/// <summary>Bounded matrix paging; sorting/search never changes proof status or reads files.</summary>
public sealed record EvidenceTablePage(IReadOnlyList<EvidenceMatrixRow> Rows,
    int Matches, int Page, int Pages);

public sealed record EvidenceSnapshotDifference(int ExactMatches, int OnlyLeft,
    int OnlyRight, bool SameProject, bool SameRevision, string Explanation);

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
        var a = left.Rows.Where(r => r.Identity is not null)
            .Select(r => (r.Identity!.ProjectId, r.Identity.ArtifactId,
                Digest: r.Identity.Sha256.ToLowerInvariant(), r.Identity.ViewKind))
            .ToHashSet();
        var b = right.Rows.Where(r => r.Identity is not null)
            .Select(r => (r.Identity!.ProjectId, r.Identity.ArtifactId,
                Digest: r.Identity.Sha256.ToLowerInvariant(), r.Identity.ViewKind))
            .ToHashSet();
        int exact = sameProject ? a.Intersect(b).Count() : 0;
        return new(exact, a.Count - exact, b.Count - exact, sameProject,
            sameProject && left.Revision == right.Revision,
            "Only identical project/artifact/SHA/view identities are comparable. " +
            "Unmatched or same-named property claims have NO proved relation. " +
            "Neither side's producer PASS is an independent verdict.");
    }
}
