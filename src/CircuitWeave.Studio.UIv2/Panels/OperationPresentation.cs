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

// A single query index over one exact admitted diagnostics list. The array
// stays private; paging never re-scans the search corpus or holds preview strings.
internal sealed class DiagnosticSearchIndex
{
    private readonly IReadOnlyList<string> _source;
    private readonly int[]? _matches;

    internal DiagnosticSearchIndex(IReadOnlyList<string> source, int total,
        int[]? matches, int scanned, bool searchComplete)
    {
        _source = source;
        _matches = matches;
        Total = total;
        Scanned = scanned;
        SearchComplete = searchComplete;
    }

    internal int Total { get; }
    internal int Matches => _matches?.Length ?? Total;
    internal int Scanned { get; }
    internal bool SearchComplete { get; }

    internal bool MatchesSource(IReadOnlyList<string> source) =>
        ReferenceEquals(_source, source) && source.Count == Total;

    internal int SourceIndex(int match) => _matches is null ? match : _matches[match];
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
        int requestedPage, CancellationToken token = default) =>
        ReadPage(diagnostics, BuildIndex(diagnostics, query, token), requestedPage, token);

    internal static DiagnosticSearchIndex BuildIndex(IReadOnlyList<string> diagnostics, string? query,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        token.ThrowIfCancellationRequested();
        string needle = BoundQuery(query).Trim();
        int total = diagnostics.Count;
        if (needle.Length == 0)
            return new(diagnostics, total, null, 0, true);

        int scanned = 0, characters = 0;
        bool complete = true;
        List<int> matches = [];
        for (int i = 0; i < total && i < SearchRowLimit; i++)
        {
            token.ThrowIfCancellationRequested();
            string value = diagnostics[i] ?? "";
            int length = Math.Min(value.Length, EntryScanLimit);
            if (length > SearchCharacterLimit - characters) { complete = false; break; }
            characters += length;
            scanned++;
            if (length != value.Length) complete = false;
            if (value.AsSpan(0, length).IndexOf(needle.AsSpan(), StringComparison.OrdinalIgnoreCase) >= 0)
                matches.Add(i);
        }
        token.ThrowIfCancellationRequested();
        return new(diagnostics, total, matches.ToArray(), scanned, complete && scanned == total);
    }

    // Only the original exact list is eligible for reuse. The owner additionally
    // binds the index to the accepted session/revision and query. No trust cache.
    internal static DiagnosticDisplayPage ReadPage(IReadOnlyList<string> diagnostics,
        DiagnosticSearchIndex index, int requestedPage, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!index.MatchesSource(diagnostics))
            throw new InvalidOperationException("Diagnostic search index belongs to a different snapshot.");
        int matches = index.Matches;
        int page = Math.Clamp(requestedPage, 0, matches == 0 ? 0 : (matches - 1) / PageSize);
        int start = page * PageSize;
        List<DiagnosticDisplayRow> rows = new(PageSize);
        for (int i = start; i < matches && rows.Count < PageSize; i++)
        {
            token.ThrowIfCancellationRequested();
            int original = index.SourceIndex(i);
            rows.Add(new(original, Preview(diagnostics[original])));
        }
        token.ThrowIfCancellationRequested();
        return new(index.Total, matches, index.Scanned, index.SearchComplete, page, rows.AsReadOnly());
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
        // A bounded preview must not split a valid UTF-16 surrogate pair.
        if (scanned < value.Length && text.Length > 0 &&
            char.IsHighSurrogate(text[text.Length - 1]) && char.IsLowSurrogate(value[scanned]))
            text.Length--;
        return scanned < value.Length ? text.ToString() + "… [preview truncated]" : text.ToString();
    }
}
