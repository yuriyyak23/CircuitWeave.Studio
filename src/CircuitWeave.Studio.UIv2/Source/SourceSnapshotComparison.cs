namespace CircuitWeave.Studio.UIv2.Source;

/// <summary>
/// Explicitly pinned in-memory snapshot of already accepted decoded text. The user must
/// select both sides; there is no name-only or current-filesystem lookup.
/// </summary>
public sealed record SourceComparisonPin(SourceDocumentIdentity Identity,
    SourceDocumentModel Document)
{
    public static SourceComparisonPin? Capture(SourceDocumentIdentity? identity,
        SourceDocumentModel? document) =>
        identity is not null && document is not null &&
        string.Equals(identity.FilePath, document.ArtifactId, StringComparison.Ordinal) &&
        string.Equals(identity.RawCapturedFileSha256, document.Sha256,
            StringComparison.OrdinalIgnoreCase)
            ? new(identity, document) : null;
}

public enum SourceDiffKind { Added, Removed, Changed }
public sealed record SourceDiffRow(SourceDiffKind Kind, int? BeforeLine, int? AfterLine,
    string Before, string After);

/// <summary>
/// Bounded UI-only greedy line diff. It is NOT semantic equivalence, a source map,
/// Roslyn admission or a byte-level diff. Omitted/partial source is labelled as such.
/// </summary>
public sealed record SourceComparisonResult(
    bool Comparable, string Reason, int Added, int Removed, int Changed,
    int ComparedBefore, int ComparedAfter, bool Partial,
    IReadOnlyList<SourceDiffRow> Rows)
{
    public const int MaxComparedLines = 12_000;
    public const int MaxDisplayedChanges = 160;

    public static SourceComparisonResult Compare(SourceComparisonPin? before,
        SourceComparisonPin? after, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (before is null || after is null)
            return Refuse("Pin a captured source in one accepted revision and select a second accepted revision.");
        SourceDocumentIdentity a = before.Identity; SourceDocumentIdentity b = after.Identity;
        if (a.Schema != SourceDocumentIdentity.CurrentSchema ||
            b.Schema != SourceDocumentIdentity.CurrentSchema ||
            a.ProjectId != b.ProjectId ||
            a.Assembly != b.Assembly || a.TypeSymbol != b.TypeSymbol ||
            a.MemberId != b.MemberId || a.FilePath != b.FilePath)
            return Refuse("Different exact project, assembly, type, overload or source location; no name-only comparison.");
        if (a.Revision == b.Revision)
            return Refuse("Two separately accepted revisions are required; re-open the publication after pinning.");
        if (a.InventoryArtifactSha256 == b.InventoryArtifactSha256 &&
            a.CapturedArtifactSha256 == b.CapturedArtifactSha256 &&
            a.RawCapturedFileSha256 == b.RawCapturedFileSha256)
            return new(true, "Identical inspected container and original-file digests across two revisions. No hardware equivalence implied.",
                0, 0, 0, 0, 0, before.Document.Truncated || after.Document.Truncated, []);

        IReadOnlyList<SourceCodeLine> left = before.Document.Lines;
        IReadOnlyList<SourceCodeLine> right = after.Document.Lines;
        int i = 0, j = 0, added = 0, removed = 0, changed = 0;
        List<SourceDiffRow> rows = new List<SourceDiffRow>();
        bool changesOmitted = false;
        static bool Same(SourceCodeLine x, SourceCodeLine y) =>
            x.Text == y.Text && x.Eol == y.Eol && x.Partial == y.Partial;
        void Add(SourceDiffKind kind, int? l, int? r, string oldText, string newText)
        {
            switch (kind)
            {
                case SourceDiffKind.Added: added++; break;
                case SourceDiffKind.Removed: removed++; break;
                default: changed++; break;
            }
            if (rows.Count < MaxDisplayedChanges)
                rows.Add(new(kind, l, r,
                    oldText.Length > 150 ? oldText[..150] + "…" : oldText,
                    newText.Length > 150 ? newText[..150] + "…" : newText));
            else changesOmitted = true;
        }

        while ((i < left.Count || j < right.Count) &&
               i + j < MaxComparedLines * 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (i >= MaxComparedLines || j >= MaxComparedLines) break;
            if (i < left.Count && j < right.Count && Same(left[i], right[j]))
            { i++; j++; continue; }
            if (i < left.Count && j + 1 < right.Count && Same(left[i], right[j + 1]))
            { Add(SourceDiffKind.Added, null, right[j].Number, "", right[j].Text); j++; continue; }
            if (j < right.Count && i + 1 < left.Count && Same(left[i + 1], right[j]))
            { Add(SourceDiffKind.Removed, left[i].Number, null, left[i].Text, ""); i++; continue; }
            if (i < left.Count && j < right.Count)
            { Add(SourceDiffKind.Changed, left[i].Number, right[j].Number, left[i].Text, right[j].Text); i++; j++; }
            else if (i < left.Count)
            { Add(SourceDiffKind.Removed, left[i].Number, null, left[i].Text, ""); i++; }
            else
            { Add(SourceDiffKind.Added, null, right[j].Number, "", right[j].Text); j++; }
        }
        bool partial = before.Document.Truncated || after.Document.Truncated ||
            i < left.Count || j < right.Count || changesOmitted ||
            left.Take(i).Any(x => x.Partial) || right.Take(j).Any(x => x.Partial);
        return new(true,
            partial ? "Partial bounded decoded-text comparison; source content or change rows are omitted."
                : "UI-only line comparison of two separately accepted captures; no semantic or byte equivalence claim.",
            added, removed, changed, i, j, partial, rows.AsReadOnly());
    }

    private static SourceComparisonResult Refuse(string reason) =>
        new(false, "Blocked: " + reason, 0, 0, 0, 0, 0, false, []);
}
