using System.Text;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Panels;

// These are presentation keys for existing lanes, not a scheduler or run registry.
internal enum OperationDisplayLane { Graphviz, GtkWave, Verible, Iverilog, Inspection, Physical }

internal sealed record OperationDisplayRow(OperationDisplayLane Lane, int RunId,
    string Kind, string? Subject, string? Top, OperationPhase Phase,
    ToolRunStatus? Outcome, OperationCancelReason CancelReason, bool HandedOff,
    bool CanRequestCancel, object StateIdentity);

internal sealed record OperationsView(IReadOnlyList<OperationDisplayRow> Rows);

internal static class OperationPresentation
{
    internal static OperationsView Build(ToolOperationSnapshot tools, OperationState<PhysicalOperationKind> physical)
    {
        List<OperationDisplayRow> rows = [];
        Add(OperationDisplayLane.Graphviz, tools.Graphviz);
        Add(OperationDisplayLane.GtkWave, tools.GtkWave);
        Add(OperationDisplayLane.Verible, tools.Verible);
        Add(OperationDisplayLane.Iverilog, tools.Iverilog);
        Add(OperationDisplayLane.Inspection, tools.Inspection);
        Add(OperationDisplayLane.Physical, physical);
        return new(rows.AsReadOnly());

        void Add<T>(OperationDisplayLane lane, OperationState<T> state) where T : struct, Enum
        {
            if (state.Phase == OperationPhase.Idle && state.Outcome is null) return;
            rows.Add(new(lane, state.RunId, state.Kind?.ToString() ?? "Unknown",
                state.ArtifactId, state.Top, state.Phase, state.Outcome, state.CancelReason,
                state.HandedOff, state.RunId > 0 && state.Kind is not null &&
                    state.CanCancel && state.Phase is OperationPhase.Starting or OperationPhase.Running,
                state));
        }
    }

    // The owner must use its *live* snapshots on the UI thread, not the
    // rendered view. Equal run IDs in distinct lanes/owners are not identity.
    // This is a presentation guard, not a replacement for owner admission.
    internal static bool MatchesCancelable(OperationDisplayRow rendered,
        ToolOperationSnapshot liveTools, OperationState<PhysicalOperationKind> livePhysical) =>
        rendered.CanRequestCancel && Build(liveTools, livePhysical).Rows.Any(current =>
            current.Lane == rendered.Lane && current.RunId == rendered.RunId &&
            current.CanRequestCancel && ReferenceEquals(current.StateIdentity, rendered.StateIdentity));
}

internal sealed record DiagnosticDisplayRow(int Index, string Preview);
internal sealed record DiagnosticDisplayPage(int Total, int Matches, int Scanned,
    bool SearchComplete, int PageIndex, IReadOnlyList<DiagnosticDisplayRow> Rows)
{
    internal int PageCount => Matches == 0 ? 0 : 1 + (Matches - 1) / DiagnosticPresentation.PageSize;
    internal bool HasPrevious => PageIndex > 0;
    internal bool HasNext => PageIndex + 1 < PageCount;
}

// Only admitted in-memory diagnostic strings are read. No file reads, parsing,
// severity guesses, source mapping, or execution authority.
internal static class DiagnosticPresentation
{
    internal const int PageSize = 50;
    internal const int QueryLimit = 128;
    internal const int SearchRowLimit = 20_000;
    internal const int EntryScanLimit = 4_096;
    internal const int SearchCharacterLimit = 8_000_000;
    internal const int PreviewLimit = 350;

    internal static string BoundQuery(string? query) =>
        query is null ? "" : query[..Math.Min(query.Length, QueryLimit)];

    internal static DiagnosticDisplayPage Read(IReadOnlyList<string> diagnostics, string? query,
        int requestedPage, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        token.ThrowIfCancellationRequested();
        string needle = BoundQuery(query).Trim();
        int total = diagnostics.Count;
        int page = Math.Clamp(requestedPage, 0, total == 0 ? 0 : (total - 1) / PageSize);
        int start = page * PageSize;
        List<DiagnosticDisplayRow> rows = new(PageSize);
        if (needle.Length == 0)
        {
            for (int i = start; i < total && rows.Count < PageSize; i++)
            {
                token.ThrowIfCancellationRequested();
                rows.Add(new(i, Preview(diagnostics[i])));
            }
            return new(total, total, 0, true, page, rows.AsReadOnly());
        }

        int scanned = 0, characters = 0, matches = 0;
        bool complete = true;
        for (int i = 0; i < total && i < SearchRowLimit; i++)
        {
            token.ThrowIfCancellationRequested();
            string value = diagnostics[i] ?? "";
            int length = Math.Min(value.Length, EntryScanLimit);
            if (length > SearchCharacterLimit - characters) { complete = false; break; }
            characters += length;
            scanned++;
            if (length != value.Length) complete = false;
            if (value.AsSpan(0, length).IndexOf(needle.AsSpan(), StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            if (matches >= start && rows.Count < PageSize)
                rows.Add(new(i, Preview(value)));
            matches++;
        }
        token.ThrowIfCancellationRequested();
        return new(total, matches, scanned, complete && scanned == total, page, rows.AsReadOnly());
    }

    // Do not allocate a normalized copy of an arbitrarily large diagnostic.
    // Keep the existing control-character policy and make truncation explicit.
    internal static string Preview(string? value, int limit = PreviewLimit)
    {
        if (value is null) return "Unavailable";
        if (limit < 16 || limit > EntryScanLimit) throw new ArgumentOutOfRangeException(nameof(limit));
        StringBuilder text = new(limit);
        int scanned = 0;
        while (scanned < value.Length && scanned < EntryScanLimit && text.Length < limit)
        {
            char c = value[scanned++];
            if (!char.IsControl(c) || c is '\n' or '\t') text.Append(c);
        }
        return scanned < value.Length ? text.ToString() + "… [preview truncated]" : text.ToString();
    }
}
