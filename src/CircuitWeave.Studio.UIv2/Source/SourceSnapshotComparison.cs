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
        Matches(identity, document) ? new(identity!, document!) : null;

    // This checks consistency of UI pins only; it cannot re-admit source bytes.
    internal static bool Matches(SourceDocumentIdentity? identity, SourceDocumentModel? document) =>
        identity is not null && document is not null &&
        identity.Schema == SourceDocumentIdentity.CurrentSchema &&
        identity.Revision >= 0 && identity.RawByteLength is >= 0 and <= 2 * 1024 * 1024 &&
        !string.IsNullOrWhiteSpace(identity.ProjectId) &&
        !string.IsNullOrWhiteSpace(identity.InventoryArtifactId) &&
        !string.IsNullOrWhiteSpace(identity.CapturedArtifactId) &&
        !string.IsNullOrWhiteSpace(identity.Assembly) &&
        !string.IsNullOrWhiteSpace(identity.TypeSymbol) &&
        !string.IsNullOrWhiteSpace(identity.FilePath) &&
        !string.IsNullOrWhiteSpace(identity.EntryKey) &&
        IsSha(identity.InventoryArtifactSha256) && IsSha(identity.CapturedArtifactSha256) &&
        IsSha(identity.RawCapturedFileSha256) && IsSha(document.Sha256) &&
        string.Equals(identity.FilePath, document.ArtifactId, StringComparison.Ordinal) &&
        string.Equals(identity.RawCapturedFileSha256, document.Sha256,
            StringComparison.OrdinalIgnoreCase);

    internal static bool IsSha(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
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
        if (!SourceComparisonPin.Matches(before.Identity, before.Document) ||
            !SourceComparisonPin.Matches(after.Identity, after.Document))
            return Refuse("Malformed or mismatched source identity/document pin.");
        SourceDocumentIdentity a = before.Identity; SourceDocumentIdentity b = after.Identity;
        if (a.Schema != SourceDocumentIdentity.CurrentSchema ||
            b.Schema != SourceDocumentIdentity.CurrentSchema ||
            a.ProjectId != b.ProjectId ||
            a.Assembly != b.Assembly || a.TypeSymbol != b.TypeSymbol ||
            a.MemberId != b.MemberId || a.FilePath != b.FilePath)
            return Refuse("Different exact project, assembly, type, overload or source location; no name-only comparison.");
        if (a.Revision == b.Revision)
            return Refuse("Two separately accepted revisions are required; re-open the publication after pinning.");
        bool sameRaw = string.Equals(a.RawCapturedFileSha256, b.RawCapturedFileSha256,
            StringComparison.OrdinalIgnoreCase);
        if (sameRaw && (a.RawByteLength != b.RawByteLength ||
            !string.Equals(before.Document.DecodedTextSha256, after.Document.DecodedTextSha256,
                StringComparison.Ordinal)))
            return Refuse("Equal raw source pins contradict byte length or decoded display digest.");
        cancellationToken.ThrowIfCancellationRequested();
        if (sameRaw && a.InventoryArtifactId == b.InventoryArtifactId &&
            a.CapturedArtifactId == b.CapturedArtifactId &&
            string.Equals(a.InventoryArtifactSha256, b.InventoryArtifactSha256, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.CapturedArtifactSha256, b.CapturedArtifactSha256, StringComparison.OrdinalIgnoreCase))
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
            if (i < left.Count && j + 1 < Math.Min(right.Count, MaxComparedLines) && Same(left[i], right[j + 1]))
            { Add(SourceDiffKind.Added, null, right[j].Number, "", right[j].Text); j++; continue; }
            if (j < right.Count && i + 1 < Math.Min(left.Count, MaxComparedLines) && Same(left[i + 1], right[j]))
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
        cancellationToken.ThrowIfCancellationRequested();
        return new(true,
            partial ? "Partial bounded decoded-text comparison; source content or change rows are omitted."
                : "UI-only line comparison of two separately accepted captures; no semantic or byte equivalence claim.",
            added, removed, changed, i, j, partial, rows.AsReadOnly());
    }

    private static SourceComparisonResult Refuse(string reason) =>
        new(false, "Blocked: " + reason, 0, 0, 0, 0, 0, false, []);
}
