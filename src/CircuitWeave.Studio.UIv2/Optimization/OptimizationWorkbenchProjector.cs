using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace CircuitWeave.Studio.UIv2.Optimization;

/// <summary>One hit in a separately admitted MLIR preview. A marker is only a lexical label.</summary>
public sealed record OptimizationGlobalHit(OptimizationViewerKey Key, int Line, int Column,
    string Snippet, string LexicalGroup);

/// <summary>Local display-search result; refusal is not an empty successful search.</summary>
public sealed record OptimizationGlobalSearchResult(
    IReadOnlyList<OptimizationGlobalHit> Hits, string? Refusal);

/// <summary>Window-local text alignment, never a producer pass or a semantic node mapping.</summary>
public sealed record OptimizationDiffRow(int Number, OptimizationTextLine? Left,
    OptimizationTextLine? Right, string Kind);

public sealed record OptimizationTextComparison(
    OptimizationViewerKey LeftKey, OptimizationViewerKey RightKey,
    IReadOnlyList<OptimizationDiffRow> Rows, bool Available, string Reason);

/// <summary>
/// Pure, bounded operations over TWO independently accepted captures, never raw files.
/// There is intentionally no pass-run, equivalence or performance status here.
/// </summary>
public static class OptimizationWorkbenchProjector
{
    public const int MaxGlobalHits = 96;
    public const int MaxHitsPerArtifact = 24;
    public const int MaxCopyLines = 128;

    internal static bool ValidKey(OptimizationViewerKey? key) =>
        key is not null && !string.IsNullOrWhiteSpace(key.ProjectId) &&
        key.AcceptedRevision >= 0 && !string.IsNullOrWhiteSpace(key.ArtifactId) &&
        key.ViewKind == OptimizationViewerKey.MlirText &&
        OptimizationPreviewProjector.IsSha256(key.Sha256);

    internal static bool ComparableKeys(OptimizationViewerKey? left, OptimizationViewerKey? right) =>
        left is not null && right is not null && ValidKey(left) && ValidKey(right) &&
        left.ProjectId == right.ProjectId && left.AcceptedRevision == right.AcceptedRevision &&
        left.ArtifactId != right.ArtifactId;

    // Decoded display coordinates, never original-byte offsets.
    internal static bool ValidWindow(IReadOnlyList<OptimizationTextLine> lines, int max,
        CancellationToken cancellationToken = default)
    {
        if (lines.Count > max) return false;
        OptimizationTextLine? previous = null;
        foreach (OptimizationTextLine line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (line is null || line.Text is null || line.Number < 1 ||
                line.Number > OptimizationPreviewProjector.MaxLines ||
                line.Offset < 0 || line.Offset > OptimizationPreviewProjector.MaxCharacters ||
                line.OriginalLength < line.Text.Length ||
                line.OriginalLength > OptimizationPreviewProjector.MaxCharacters - line.Offset ||
                (!line.Partial && line.OriginalLength != line.Text.Length) ||
                line.Text.Length > OptimizationPreviewProjector.MaxLineCharacters ||
                line.Text.Contains('\r') || line.Text.Contains('\n') || line.Text.Contains('\0') ||
                (previous is not null && (line.Number != previous.Number + 1 ||
                    line.Offset <= previous.Offset + previous.OriginalLength)))
                return false;
            previous = line;
        }
        return true;
    }

    /// <summary>
    /// Distributes the capped global result budget across independently admitted
    /// document keys. Previously the first four noisy captures could exhaust all
    /// 96 results and hide every match in later captures.
    /// </summary>
    public static IReadOnlyList<OptimizationGlobalHit> SearchAll(
        IEnumerable<OptimizationPreviewDocument> documents, string? query,
        CancellationToken cancellationToken = default) =>
        SearchCatalogCore(documents, query, null, null, cancellationToken).Hits;

    public static OptimizationGlobalSearchResult SearchCatalog(
        IEnumerable<OptimizationPreviewDocument> documents, string? query,
        string projectId, long acceptedRevision, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(projectId) || acceptedRevision < 0)
            return new([], "Global search refused: invalid accepted publication identity.");
        return SearchCatalogCore(documents, query, projectId, acceptedRevision, cancellationToken);
    }

    private static OptimizationGlobalSearchResult SearchCatalogCore(
        IEnumerable<OptimizationPreviewDocument> documents, string? query,
        string? projectId, long? acceptedRevision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();
        OptimizationGlobalSearchResult Refuse(string reason)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new([], "Global search refused: " + reason);
        }

        if (string.IsNullOrWhiteSpace(query)) return new([], null);
        if (query.Length > OptimizationPreviewProjector.MaxSearchLength)
            return Refuse("query exceeds display-search budget.");

        // Preflight the entire bounded catalog before producing even the first hit.
        // Never pick a scope or a duplicate artifact by enumeration order.
        List<OptimizationPreviewDocument> decoded = [];
        HashSet<string> ids = new(StringComparer.Ordinal);
        int catalogCount = 0;
        foreach (OptimizationPreviewDocument? doc in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++catalogCount > OptimizationPreviewProjector.MaxArtifacts)
                return Refuse("catalog exceeds artifact budget.");
            if (doc is null || !ValidKey(doc.Key))
                return Refuse("invalid MLIR document identity.");

            projectId ??= doc.Key.ProjectId;
            acceptedRevision ??= doc.Key.AcceptedRevision;
            if (doc.Key.ProjectId != projectId || doc.Key.AcceptedRevision != acceptedRevision)
                return Refuse("mixed or stale accepted project/revision.");
            if (!ids.Add(doc.Key.ArtifactId))
                return Refuse("ambiguous MLIR artifact ID.");
            if (!doc.HasText) continue;

            if (decoded.Count == OptimizationPreviewProjector.MaxDecodedPreviews)
                return Refuse("catalog exceeds decoded-preview budget.");
            if (doc.InspectedSize < 0 || doc.InspectedSize > OptimizationPreviewProjector.MaxCharacters ||
                doc.Lines.Count == 0 ||
                !ValidWindow(doc.Lines, OptimizationPreviewProjector.MaxLines, cancellationToken) ||
                doc.Lines[0].Number != 1 || doc.Lines[0].Offset != 0 ||
                doc.Markers.Count > OptimizationPreviewProjector.MaxMarkers)
                return Refuse("malformed or oversized decoded preview.");

            int previousMarker = 0;
            foreach (OptimizationLexicalMarker marker in doc.Markers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (marker is null || marker.Line <= previousMarker || marker.Line > doc.Lines.Count ||
                    string.IsNullOrWhiteSpace(marker.Label) || marker.Label.Length > 101 ||
                    marker.Label.Contains('\r') || marker.Label.Contains('\n') ||
                    marker.Label.Contains('\0'))
                    return Refuse("malformed lexical marker coordinates.");
                previousMarker = marker.Line;
            }
            decoded.Add(doc);
        }
        cancellationToken.ThrowIfCancellationRequested();

        List<IReadOnlyList<OptimizationGlobalHit>> buckets = [];
        foreach (OptimizationPreviewDocument doc in decoded)
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<OptimizationGlobalHit> localHits = [];
            int markerIndex = 0;
            string group = "No lexical module marker";
            foreach (OptimizationTextLine line in doc.Lines)
            {
                cancellationToken.ThrowIfCancellationRequested();
                while (markerIndex < doc.Markers.Count &&
                       doc.Markers[markerIndex].Line <= line.Number)
                    group = doc.Markers[markerIndex++].Label;
                int from = 0;
                while (from < line.Text.Length && localHits.Count < MaxHitsPerArtifact)
                {
                    int index = line.Text.IndexOf(query, from, StringComparison.OrdinalIgnoreCase);
                    if (index < 0) break;
                    int begin = Math.Max(0, index - 18);
                    localHits.Add(new(doc.Key, line.Number, index + 1,
                        line.Text.Substring(begin, Math.Min(80, line.Text.Length - begin)), group));
                    from = index + Math.Max(1, query.Length);
                }
                if (localHits.Count >= MaxHitsPerArtifact) break;
            }
            if (localHits.Count > 0) buckets.Add(localHits);
        }

        // Round-robin produces stable, fair sample coverage without claiming
        // an exhaustive index of unseen lines or uninspected artifacts.
        List<OptimizationGlobalHit> result = [];
        for (int depth = 0; depth < MaxHitsPerArtifact && result.Count < MaxGlobalHits; depth++)
            foreach (IReadOnlyList<OptimizationGlobalHit> bucket in buckets)
            {
                if (depth < bucket.Count) result.Add(bucket[depth]);
                cancellationToken.ThrowIfCancellationRequested();
                if (result.Count == MaxGlobalHits) return new(result.AsReadOnly(), null);
            }
        cancellationToken.ThrowIfCancellationRequested();
        return new(result.AsReadOnly(), null);
    }

    public static OptimizationTextComparison ComparePage(
        OptimizationPreviewDocument left, OptimizationPreviewDocument right,
        int leftPage, int rightPage, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        cancellationToken.ThrowIfCancellationRequested();
        const string cannot = "Unavailable: both sides must be distinct, inspected, same accepted project/revision MLIR captures.";
        if (!left.HasText || !right.HasText || !ComparableKeys(left.Key, right.Key))
            return new(left.Key, right.Key, [], false, cannot);

        // Dynamic programming is limited to one displayed page per side (42x42),
        // so comparing million-byte previews does not allocate an unbounded diff.
        IReadOnlyList<OptimizationTextLine> a = OptimizationPreviewProjector.Page(left, leftPage);
        IReadOnlyList<OptimizationTextLine> b = OptimizationPreviewProjector.Page(right, rightPage);
        cancellationToken.ThrowIfCancellationRequested();
        if (a.Count == 0 || b.Count == 0 ||
            !ValidWindow(a, OptimizationPreviewProjector.PageLines) ||
            !ValidWindow(b, OptimizationPreviewProjector.PageLines))
            return new(left.Key, right.Key, [], false, "Unavailable: malformed decoded display window.");
        int[,] lcs = new int[a.Count + 1, b.Count + 1];
        for (int i = a.Count - 1; i >= 0; i--)
            for (int j = b.Count - 1; j >= 0; j--)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lcs[i, j] = string.Equals(a[i].Text, b[j].Text, StringComparison.Ordinal) &&
                    !a[i].Partial && !b[j].Partial
                    ? 1 + lcs[i + 1, j + 1]
                    : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }

        List<OptimizationDiffRow> rows = new List<OptimizationDiffRow>(a.Count + b.Count);
        int x = 0, y = 0;
        while (x < a.Count || y < b.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (x < a.Count && y < b.Count &&
                !a[x].Partial && !b[y].Partial &&
                string.Equals(a[x].Text, b[y].Text, StringComparison.Ordinal))
            {
                rows.Add(new(rows.Count + 1, a[x++], b[y++], "Unchanged text"));
            }
            else if (x < a.Count && (y == b.Count || lcs[x + 1, y] >= lcs[x, y + 1]))
            {
                rows.Add(new(rows.Count + 1, a[x++], null, "Left only / unpaired"));
            }
            else
            {
                rows.Add(new(rows.Count + 1, null, b[y++], "Right only / unpaired"));
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new(left.Key, right.Key, rows.AsReadOnly(), true,
            "Independent lexical text diff of displayed page windows; no pass relation, semantic equivalence, node correspondence or PPA claim.");
    }

    /// <summary>
    /// Returns a labeled rendering of displayed decoded prefixes, not original bytes.
    /// Multiline copies refuse any shortened or capture-cut line.
    /// </summary>
    public static bool TryCopyRange(OptimizationPreviewDocument doc,
        int first, int last, out string result)
    {
        result = "";
        if (!doc.HasText || first < 1 || last < first ||
            last > doc.Lines.Count || last - first + 1 > MaxCopyLines ||
            !ValidKey(doc.Key))
            return false;
        OptimizationTextLine[] lines = doc.Lines.Skip(first - 1).Take(last - first + 1).ToArray();
        if (!ValidWindow(lines, MaxCopyLines) || lines[0].Number != first ||
            (lines.Length > 1 && lines.Any(l => l.Partial)))
            return false;
        StringBuilder builder = new StringBuilder();
        builder.AppendLine("// UI-DERIVED READ-ONLY MLIR DISPLAY; NOT original bytes or verification");
        builder.AppendLine("// Project: " +
            OptimizationNavigationProjection.SafeIdentity(doc.Key.ProjectId) +
            " | revision: " + doc.Key.AcceptedRevision);
        builder.AppendLine("// Artifact: " +
            OptimizationNavigationProjection.SafeIdentity(doc.Key.ArtifactId) +
            " | inspected SHA-256: " + doc.Key.Sha256);
        builder.AppendLine("// Status: inspected artifact / execution NotRun / evidence Unqualified");
        builder.AppendLine("// Lines: " + first + "-" + last +
            (lines.Any(l => l.Partial) ? " / PARTIAL PREFIX ONLY" : ""));
        foreach (OptimizationTextLine? line in lines)
            builder.AppendLine("L" + line.Number + " @" + line.Offset + ": " +
                line.Text + (line.Partial ? " [PARTIAL]" : ""));
        result = builder.ToString();
        return true;
    }
}

/// <summary>
/// Stage-local document tabs are keyed by project/revision/artifact/digest/view.
/// Names and lexical module labels cannot restore stale selections.
/// </summary>
public sealed record OptimizationDocumentTabs(
    IReadOnlyList<OptimizationViewerKey> Open,
    OptimizationViewerKey? Active,
    OptimizationViewerKey? Comparison)
{
    public const int MaxOpen = 8;
    public static OptimizationDocumentTabs Empty { get; } = new([], null, null);

    /// <summary>Resolve one exact key in a bounded accepted catalog. A duplicate
    /// artifact ID is ambiguous even if its digest or preview state differs.</summary>
    public static OptimizationPreviewDocument? Resolve(OptimizationViewerKey? key,
        IReadOnlyList<OptimizationPreviewDocument> documents, string? projectId, long revision)
    {
        if (key is null || !OptimizationWorkbenchProjector.ValidKey(key) ||
            key.ProjectId != projectId || key.AcceptedRevision != revision ||
            documents.Count > OptimizationPreviewProjector.MaxArtifacts)
            return null;
        OptimizationPreviewDocument? match = null;
        foreach (OptimizationPreviewDocument doc in documents)
        {
            if (doc?.Key is not { } candidate ||
                candidate.ProjectId != projectId || candidate.AcceptedRevision != revision)
                return null;
            if (candidate.ArtifactId != key.ArtifactId) continue;
            if (match is not null || candidate != key) return null;
            match = doc;
        }
        return match;
    }

    private static OptimizationPreviewDocument? Resolve(OptimizationViewerKey? key,
        IReadOnlyList<OptimizationPreviewDocument> documents) =>
        key is null ? null : Resolve(key, documents, key.ProjectId, key.AcceptedRevision);

    private static bool Comparable(OptimizationViewerKey left, OptimizationViewerKey right,
        IReadOnlyList<OptimizationPreviewDocument> documents) =>
        OptimizationWorkbenchProjector.ComparableKeys(left, right) &&
        Resolve(left, documents) is { HasText: true } &&
        Resolve(right, documents) is { HasText: true };

    /// <summary>Drop stale/ambiguous tabs and peers. Never silently choose another
    /// active document during catalog replacement; explicit Close is different.</summary>
    public OptimizationDocumentTabs Reconcile(IReadOnlyList<OptimizationPreviewDocument> documents,
        string? projectId, long revision)
    {
        if (Open.Count > MaxOpen || documents.Count > OptimizationPreviewProjector.MaxArtifacts)
            return Empty;
        OptimizationViewerKey[] open = Open.Where(k => Resolve(k, documents, projectId, revision) is not null)
            .Distinct().ToArray();
        OptimizationViewerKey? active = Active is { } a && open.Contains(a) ? a : null;
        OptimizationViewerKey? peer = active is not null && Comparison is { } c &&
            Comparable(active, c, documents) ? c : null;
        return new(open, active, peer);
    }

    public OptimizationDocumentTabs Select(OptimizationViewerKey key,
        IReadOnlyList<OptimizationPreviewDocument> documents)
    {
        if (Resolve(key, documents) is null) return this;
        OptimizationDocumentTabs reconciled = Reconcile(documents, key.ProjectId, key.AcceptedRevision);
        List<OptimizationViewerKey> open = reconciled.Open.ToList();
        if (!open.Contains(key))
        {
            if (open.Count >= MaxOpen) open.RemoveAt(0);
            open.Add(key);
        }
        return new(open.AsReadOnly(), key,
            reconciled.Comparison is { } peer && Comparable(key, peer, documents) ? peer : null);
    }

    public OptimizationDocumentTabs PinComparison(OptimizationViewerKey key,
        IReadOnlyList<OptimizationPreviewDocument> documents) =>
        Active is { } active && Open.Count <= MaxOpen && Open.Contains(active) &&
        Comparable(active, key, documents)
            ? Reconcile(documents, active.ProjectId, active.AcceptedRevision) with { Comparison = key }
            : this;

    public OptimizationDocumentTabs SwapComparison(
        IReadOnlyList<OptimizationPreviewDocument> documents)
    {
        if (Active is not { } left || Comparison is not { } right ||
            Open.Count > MaxOpen || !Open.Contains(left) || !Comparable(left, right, documents))
            return this;

        return Select(right, documents).PinComparison(left, documents);
    }

    public OptimizationDocumentTabs Close(OptimizationViewerKey key,
        IReadOnlyList<OptimizationPreviewDocument> documents)
    {
        OptimizationDocumentTabs reconciled = Reconcile(documents, key.ProjectId, key.AcceptedRevision);
        OptimizationViewerKey[] open = reconciled.Open.Where(k => k != key).ToArray();
        OptimizationViewerKey? active = reconciled.Active == key ? open.LastOrDefault() : reconciled.Active;
        OptimizationViewerKey? peer = active is not null && reconciled.Comparison is { } c &&
            c != key && Comparable(active, c, documents) ? c : null;
        return new(open, active, peer);
    }
}

/// <summary>
/// Pure, exact-snapshot UI navigation for bounded MLIR captures. Page numbers and
/// textual changes are local display coordinates, never producer pass identities.
/// </summary>
public static class OptimizationNavigationProjection
{
    public const int ArtifactRowsPerPage = 12;
    public const int SearchRowsPerPage = 10;
    public const int MarkerRowsPerPage = 12;
    public const int MaxNavigationPageSize = 24;

    public static int PageCount(int count, int pageSize)
    {
        if (count < 0 || pageSize < 1 || pageSize > MaxNavigationPageSize)
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        return Math.Max(1, 1 + (count - 1) / pageSize);
    }

    public static int ClampPage(int requested, int count, int pageSize) =>
        Math.Clamp(requested, 0, PageCount(count, pageSize) - 1);

    public static IReadOnlyList<T> Page<T>(
        IReadOnlyList<T> items, int requested, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(items);
        int page = ClampPage(requested, items.Count, pageSize);
        int first = checked(page * pageSize);
        List<T> rows = new List<T>(Math.Min(pageSize, Math.Max(0, items.Count - first)));
        for (int i = first; i < Math.Min(items.Count, first + pageSize); i++)
            rows.Add(items[i]);
        return rows.AsReadOnly();
    }

    public static int ArtifactPage(
        IReadOnlyList<OptimizationPreviewDocument> docs, OptimizationViewerKey key)
    {
        ArgumentNullException.ThrowIfNull(docs);
        for (int i = 0; i < docs.Count; i++)
            if (docs[i].Key == key)
                return i / ArtifactRowsPerPage;
        return 0;
    }

    public static int ChangedRows(OptimizationTextComparison? diff) =>
        diff is { Available: true }
            ? diff.Rows.Count(r => r.Kind != "Unchanged text")
            : 0;

    /// <summary>
    /// Navigates only within one observed, displayed independent comparison
    /// window. Never claims a node ID, pass outcome, or alignment beyond it.
    /// </summary>
    public static OptimizationDiffRow? NextChange(
        OptimizationTextComparison? diff, int afterRow, bool forward)
    {
        if (diff is not { Available: true }) return null;
        return forward
            ? diff.Rows.FirstOrDefault(r =>
                r.Number > afterRow && r.Kind != "Unchanged text")
            : diff.Rows.LastOrDefault(r =>
                r.Number < afterRow && r.Kind != "Unchanged text");
    }

    /// <summary>
    /// Clipboard content for an explicitly selected independent text diff
    /// window. Neither side is labeled before/after or semantically equivalent.
    /// Does not export original bytes, process commands, or unbounded captures.
    /// </summary>
    public static bool TryCopyDiffWindow(
        OptimizationTextComparison diff, out string text)
    {
        text = "";
        if (!diff.Available ||
            !OptimizationWorkbenchProjector.ComparableKeys(diff.LeftKey, diff.RightKey) ||
            diff.Rows.Count == 0 ||
            diff.Rows.Count > 2 * OptimizationPreviewProjector.PageLines)
            return false;

        // A public display record is not a trusted producer. Check row shape,
        // exact lexical equality and both bounded decoded coordinate sequences.
        List<OptimizationTextLine> leftLines = [];
        List<OptimizationTextLine> rightLines = [];
        for (int i = 0; i < diff.Rows.Count; i++)
        {
            OptimizationDiffRow row = diff.Rows[i];
            if (row is null || row.Number != i + 1) return false;
            bool valid = row.Kind switch
            {
                "Unchanged text" => row.Left is { Partial: false } l &&
                    row.Right is { Partial: false } r &&
                    string.Equals(l.Text, r.Text, StringComparison.Ordinal),
                "Left only / unpaired" => row.Left is not null && row.Right is null,
                "Right only / unpaired" => row.Left is null && row.Right is not null,
                _ => false
            };
            if (!valid) return false;
            if (row.Left is { } left) leftLines.Add(left);
            if (row.Right is { } right) rightLines.Add(right);
        }
        if (!OptimizationWorkbenchProjector.ValidWindow(leftLines, OptimizationPreviewProjector.PageLines) ||
            !OptimizationWorkbenchProjector.ValidWindow(rightLines, OptimizationPreviewProjector.PageLines))
            return false;

        StringBuilder report = new StringBuilder();
        report.AppendLine("UI-DERIVED independent MLIR text comparison (displayed windows ONLY)");
        report.AppendLine("No observed pass order, before/after, node correspondence, verification or PPA.");
        report.AppendLine("Project: " + SafeIdentity(diff.LeftKey.ProjectId) +
            " | accepted revision: " + diff.LeftKey.AcceptedRevision);
        report.AppendLine("LEFT artifact: " + SafeIdentity(diff.LeftKey.ArtifactId) +
            " | inspected SHA-256: " + diff.LeftKey.Sha256);
        report.AppendLine("RIGHT artifact: " + SafeIdentity(diff.RightKey.ArtifactId) +
            " | inspected SHA-256: " + diff.RightKey.Sha256);
        report.AppendLine("Window-local unpaired text rows: " + ChangedRows(diff));
        foreach (OptimizationDiffRow row in diff.Rows)
        {
            report.AppendLine("Row " + row.Number + " · " + row.Kind);
            report.AppendLine("  LEFT  " + Display(row.Left));
            report.AppendLine("  RIGHT " + Display(row.Right));
        }
        text = report.ToString();
        return true;
    }

    internal static string SafeIdentity(string value)
    {
        const int max = 256;
        StringBuilder cleaned = new StringBuilder(Math.Min(value.Length, max));
        for (int i = 0; i < Math.Min(value.Length, max); i++)
            cleaned.Append(char.IsControl(value[i]) ? ' ' : value[i]);
        return cleaned.ToString() + (value.Length > max ? " [ID truncated]" : "");
    }

    private static string Display(OptimizationTextLine? line) =>
        line is null ? "(not paired in displayed window)" :
            "L" + line.Number + " @" + line.Offset + ": " + line.Text +
            (line.Partial ? " [PARTIAL decoded prefix]" : "");
}


/// <summary>Filter only the first inspected artifact inventory already captured by UIv2.</summary>
public enum OptimizationCatalogMode { All, Decoded, Unsupported }

public static class OptimizationCatalogProjection
{
    public const int MaxFilterLength = 128;

    public static IReadOnlyList<OptimizationPreviewDocument> Filter(
        IReadOnlyList<OptimizationPreviewDocument> documents, string? term,
        OptimizationCatalogMode mode)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if (!Enum.IsDefined(mode) || term is { Length: > MaxFilterLength })
            return [];
        string match = term?.Trim() ?? "";
        return documents.Take(OptimizationPreviewProjector.MaxArtifacts)
            .Where(doc => (mode == OptimizationCatalogMode.All ||
                (mode == OptimizationCatalogMode.Decoded && doc.HasText) ||
                (mode == OptimizationCatalogMode.Unsupported && !doc.HasText)) &&
                doc.Key.ArtifactId is { } artifactId &&
                (match.Length == 0 ||
                 artifactId.Contains(match, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }
}

/// <summary>
/// An offset in the loader-decoded UTF-16 text. It is never a byte address in
/// the original MLIR, IR node identifier or source-map correspondence.
/// </summary>
public enum OptimizationOffsetStatus
{
    Found,
    HiddenPrefix,
    Separator,
    OutsideCapture,
    Unavailable
}

public sealed record OptimizationOffsetLocation(
    OptimizationOffsetStatus Status, int Line, int Column, string Reason)
{
    public bool CanNavigate => Status == OptimizationOffsetStatus.Found;
}

public static class OptimizationTextNavigator
{
    public static OptimizationOffsetLocation Locate(
        OptimizationPreviewDocument document, int utf16Offset)
    {
        ArgumentNullException.ThrowIfNull(document);
        static OptimizationOffsetLocation Refuse(OptimizationOffsetStatus status, string reason) =>
            new(status, 0, 0, reason);
        if (!document.HasText || !OptimizationPreviewProjector.IsSha256(document.Key.Sha256) ||
            document.Key.ViewKind != OptimizationViewerKey.MlirText ||
            document.Lines.Count == 0)
            return Refuse(OptimizationOffsetStatus.Unavailable,
                "No inspected, decoded MLIR preview with a valid exact document identity.");
        if (utf16Offset < 0)
            return Refuse(OptimizationOffsetStatus.OutsideCapture,
                "Negative decoded UTF-16 offset is outside the inspected preview.");

        // Exact-offset lookup over the at-most-20,000 monotonic decoded lines.
        int low = 0, high = document.Lines.Count - 1, found = -1;
        while (low <= high)
        {
            int mid = low + (high - low) / 2;
            if (document.Lines[mid].Offset <= utf16Offset)
            {
                found = mid;
                low = mid + 1;
            }
            else high = mid - 1;
        }
        if (found < 0)
            return Refuse(OptimizationOffsetStatus.OutsideCapture,
                "Offset precedes the captured decoded text.");
        OptimizationTextLine line = document.Lines[found];
        if (line.Offset < 0 || line.OriginalLength < 0 || line.Number != found + 1 ||
            line.Text.Length > OptimizationPreviewProjector.MaxLineCharacters ||
            line.Text.Length > line.OriginalLength ||
            found > 0 && document.Lines[found - 1].Offset >= line.Offset)
            return Refuse(OptimizationOffsetStatus.Unavailable,
                "Malformed decoded line coordinates; navigation refused.");

        int relative = utf16Offset - line.Offset;
        if (relative < line.Text.Length || line.Text.Length == 0 &&
            relative == 0 && !line.Partial)
            return new(OptimizationOffsetStatus.Found, line.Number, relative + 1,
                "Exact decoded UTF-16 coordinate, not an original-byte offset.");
        if (relative < line.OriginalLength)
            return Refuse(OptimizationOffsetStatus.HiddenPrefix,
                "Offset is inside a shortened decoded line beyond the displayed 384-character prefix.");
        if (found + 1 < document.Lines.Count &&
            utf16Offset < document.Lines[found + 1].Offset)
            return Refuse(OptimizationOffsetStatus.Separator,
                "Offset points to a line separator, not visible decoded MLIR text.");
        return Refuse(OptimizationOffsetStatus.OutsideCapture,
            "Offset is beyond visible decoded MLIR characters; truncated or unavailable text is not guessed.");
    }
}
