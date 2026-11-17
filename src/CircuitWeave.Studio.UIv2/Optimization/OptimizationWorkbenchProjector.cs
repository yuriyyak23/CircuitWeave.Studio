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

    public static IReadOnlyList<OptimizationGlobalHit> SearchAll(
        IEnumerable<OptimizationPreviewDocument> documents, string? query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if (string.IsNullOrWhiteSpace(query) ||
            query.Length > OptimizationPreviewProjector.MaxSearchLength) return [];
        List<OptimizationGlobalHit> hits = new List<OptimizationGlobalHit>();
        foreach (OptimizationPreviewDocument? doc in documents.Take(OptimizationPreviewProjector.MaxArtifacts))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!doc.HasText || !OptimizationPreviewProjector.IsSha256(doc.Key.Sha256))
                continue;
            int local = 0, markerIndex = 0;
            string group = "No lexical module marker";
            foreach (OptimizationTextLine line in doc.Lines)
            {
                if (local >= MaxHitsPerArtifact) break;
                if ((line.Number & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
                while (markerIndex < doc.Markers.Count &&
                       doc.Markers[markerIndex].Line <= line.Number)
                    group = doc.Markers[markerIndex++].Label;
                int from = 0;
                while (from < line.Text.Length)
                {
                    int index = line.Text.IndexOf(query, from, StringComparison.OrdinalIgnoreCase);
                    if (index < 0) break;
                    int begin = Math.Max(0, index - 18);
                    hits.Add(new(doc.Key, line.Number, index + 1,
                        line.Text.Substring(begin, Math.Min(80, line.Text.Length - begin)), group));
                    local++;
                    if (hits.Count >= MaxGlobalHits) return hits.AsReadOnly();
                    if (local >= MaxHitsPerArtifact) break;
                    from = index + Math.Max(1, query.Length);
                }
            }
        }
        return hits.AsReadOnly();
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
        if (lines.Length > 1 && lines.Any(l => l.Partial)) return false;
        StringBuilder builder = new StringBuilder();
        builder.AppendLine("// UI-DERIVED READ-ONLY MLIR DISPLAY; NOT original bytes or verification");
        builder.AppendLine("// Project: " + doc.Key.ProjectId + " | revision: " + doc.Key.AcceptedRevision);
        builder.AppendLine("// Artifact: " + doc.Key.ArtifactId + " | inspected SHA-256: " + doc.Key.Sha256);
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
