using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace CircuitWeave.Studio.UIv2.Optimization;

/// <summary>One hit in a separately admitted MLIR preview. A marker is only a lexical label.</summary>
public sealed record OptimizationGlobalHit(OptimizationViewerKey Key, int Line, int Column,
    string Snippet, string LexicalGroup);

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

    /// <summary>
    /// Distributes the capped global result budget across independently admitted
    /// document keys. Previously the first four noisy captures could exhaust all
    /// 96 results and hide every match in later captures.
    /// </summary>
    public static IReadOnlyList<OptimizationGlobalHit> SearchAll(
        IEnumerable<OptimizationPreviewDocument> documents, string? query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(query) ||
            query.Length > OptimizationPreviewProjector.MaxSearchLength) return [];

        List<IReadOnlyList<OptimizationGlobalHit>> buckets = [];
        HashSet<OptimizationViewerKey> unique = [];
        OptimizationViewerKey? acceptedScope = null;
        foreach (OptimizationPreviewDocument? doc in documents.Take(OptimizationPreviewProjector.MaxArtifacts))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (doc is null || !doc.HasText ||
                !OptimizationPreviewProjector.IsSha256(doc.Key.Sha256) ||
                doc.Key.ViewKind != OptimizationViewerKey.MlirText ||
                string.IsNullOrWhiteSpace(doc.Key.ProjectId) ||
                doc.Key.AcceptedRevision < 0 ||
                !unique.Add(doc.Key)) continue;
            if (acceptedScope is not null &&
                (acceptedScope.ProjectId != doc.Key.ProjectId ||
                 acceptedScope.AcceptedRevision != doc.Key.AcceptedRevision))
                continue;
            acceptedScope ??= doc.Key;

            List<OptimizationGlobalHit> localHits = [];
            int markerIndex = 0;
            string group = "No lexical module marker";
            foreach (OptimizationTextLine line in doc.Lines)
            {
                if ((line.Number & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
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
                if (result.Count == MaxGlobalHits) return result.AsReadOnly();
            }
        return result.AsReadOnly();
    }

    public static OptimizationTextComparison ComparePage(
        OptimizationPreviewDocument left, OptimizationPreviewDocument right,
        int leftPage, int rightPage, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        const string cannot = "Unavailable: both sides must be distinct, inspected, same accepted project/revision MLIR captures.";
        if (!left.HasText || !right.HasText || left.Key == right.Key ||
            !string.Equals(left.Key.ProjectId, right.Key.ProjectId, StringComparison.Ordinal) ||
            left.Key.AcceptedRevision != right.Key.AcceptedRevision ||
            !string.Equals(left.Key.ViewKind, OptimizationViewerKey.MlirText, StringComparison.Ordinal) ||
            !string.Equals(right.Key.ViewKind, OptimizationViewerKey.MlirText, StringComparison.Ordinal) ||
            !OptimizationPreviewProjector.IsSha256(left.Key.Sha256) ||
            !OptimizationPreviewProjector.IsSha256(right.Key.Sha256))
            return new(left.Key, right.Key, [], false, cannot);

        // Dynamic programming is limited to one displayed page per side (42x42),
        // so comparing million-byte previews does not allocate an unbounded diff.
        IReadOnlyList<OptimizationTextLine> a = OptimizationPreviewProjector.Page(left, leftPage);
        IReadOnlyList<OptimizationTextLine> b = OptimizationPreviewProjector.Page(right, rightPage);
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
            !OptimizationPreviewProjector.IsSha256(doc.Key.Sha256))
            return false;
        OptimizationTextLine[] lines = doc.Lines.Skip(first - 1).Take(last - first + 1).ToArray();
        if (lines.Length > 1 && lines.Any(l => l.Partial) ||
            lines.Any(l => l.Text.Length > OptimizationPreviewProjector.MaxLineCharacters ||
                (l.Text.Contains('\r') || l.Text.Contains('\n')) ||
                l.Offset < 0 || l.OriginalLength < l.Text.Length))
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

    private static bool Admitted(OptimizationViewerKey key,
        IReadOnlyList<OptimizationPreviewDocument> documents) =>
        documents.Count(d => d.Key == key) == 1;

    public OptimizationDocumentTabs Select(OptimizationViewerKey key,
        IReadOnlyList<OptimizationPreviewDocument> documents)
    {
        if (!Admitted(key, documents)) return this;
        List<OptimizationViewerKey> open = Open.Where(k => Admitted(k, documents)).Distinct().ToList();
        if (!open.Contains(key))
        {
            if (open.Count == MaxOpen) open.RemoveAt(0);
            open.Add(key);
        }
        return new(open.AsReadOnly(), key, Comparison != key &&
            Comparison is { } peer && Admitted(peer, documents) ? peer : null);
    }

    public OptimizationDocumentTabs PinComparison(OptimizationViewerKey key,
        IReadOnlyList<OptimizationPreviewDocument> documents) =>
        Active is { } active && active != key && Admitted(active, documents) &&
        Admitted(key, documents) &&
        documents.Any(d => d.Key == active && d.HasText) &&
        documents.Any(d => d.Key == key && d.HasText)
            ? this with { Comparison = key } : this;

    public OptimizationDocumentTabs SwapComparison(
        IReadOnlyList<OptimizationPreviewDocument> documents)
    {
        if (Active is not { } left || Comparison is not { } right ||
            left.ProjectId != right.ProjectId ||
            left.AcceptedRevision != right.AcceptedRevision ||
            !OptimizationPreviewProjector.IsSha256(left.Sha256) ||
            !OptimizationPreviewProjector.IsSha256(right.Sha256) ||
            left.ViewKind != OptimizationViewerKey.MlirText ||
            right.ViewKind != OptimizationViewerKey.MlirText ||
            !Admitted(left, documents) || !Admitted(right, documents) ||
            !documents.Any(d => d.Key == left && d.HasText) ||
            !documents.Any(d => d.Key == right && d.HasText) || left == right)
            return this;

        return Select(right, documents).PinComparison(left, documents);
    }

    public OptimizationDocumentTabs Close(OptimizationViewerKey key,
        IReadOnlyList<OptimizationPreviewDocument> documents)
    {
        OptimizationViewerKey[] open = Open.Where(k => k != key && Admitted(k, documents)).ToArray();
        OptimizationViewerKey? active = Active == key ? open.LastOrDefault() : Active;
        OptimizationViewerKey? comparison = Comparison == key || Comparison == active ||
            Comparison is { } peer && !Admitted(peer, documents) ? null : Comparison;
        return new(open, active, comparison);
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
        if (!diff.Available || diff.LeftKey == diff.RightKey ||
            diff.LeftKey.ProjectId != diff.RightKey.ProjectId ||
            diff.LeftKey.AcceptedRevision != diff.RightKey.AcceptedRevision ||
            !OptimizationPreviewProjector.IsSha256(diff.LeftKey.Sha256) ||
            !OptimizationPreviewProjector.IsSha256(diff.RightKey.Sha256) ||
            diff.LeftKey.ViewKind != OptimizationViewerKey.MlirText ||
            diff.RightKey.ViewKind != OptimizationViewerKey.MlirText ||
            diff.Rows.Count == 0 ||
            diff.Rows.Count > 2 * OptimizationPreviewProjector.PageLines)
            return false;

        // Refuse malformed/oversize display rows even when this helper is
        // called without the normal bounded ComparePage producer.
        for (int i = 0; i < diff.Rows.Count; i++)
        {
            OptimizationDiffRow row = diff.Rows[i];
            if (row.Number != i + 1 ||
                row.Kind is not ("Unchanged text" or "Left only / unpaired" or
                    "Right only / unpaired") ||
                row.Left is { } left && (left.Offset < 0 ||
                    left.Text.Length > OptimizationPreviewProjector.MaxLineCharacters ||
                    left.Text.Contains('\r') || left.Text.Contains('\n')) ||
                row.Right is { } right && (right.Offset < 0 ||
                    right.Text.Length > OptimizationPreviewProjector.MaxLineCharacters ||
                    right.Text.Contains('\r') || right.Text.Contains('\n')))
                return false;
        }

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
