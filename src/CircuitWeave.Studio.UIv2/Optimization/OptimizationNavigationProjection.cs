using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CircuitWeave.Studio.UIv2.Optimization;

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
        var rows = new List<T>(Math.Min(pageSize, Math.Max(0, items.Count - first)));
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
                    left.Text.Length > OptimizationPreviewProjector.MaxLineCharacters) ||
                row.Right is { } right && (right.Offset < 0 ||
                    right.Text.Length > OptimizationPreviewProjector.MaxLineCharacters))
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

    private static string SafeIdentity(string value)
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
