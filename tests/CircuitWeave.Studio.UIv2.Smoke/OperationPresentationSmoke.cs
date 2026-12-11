using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.State;

// BASE owns linking OperationPresentation.cs and registering this suite. Keep
// this test file compilable before that handoff, without copying the production
// projection into the smoke assembly or claiming unregistered checks ran.
internal static class OperationPresentationSmoke
{
    internal sealed record Row(string Lane, int RunId, OperationPhase Phase,
        ToolRunStatus? Outcome, bool CanCancel, bool HandedOff);
    internal sealed record Page(int Total, int Matches, int Scanned, bool Complete,
        int Index, (int Index, string Preview)[] Rows);

    internal static int Run(
        Func<ToolOperationSnapshot, OperationState<PhysicalOperationKind>, Row[]> build,
        Func<ToolOperationSnapshot, OperationState<PhysicalOperationKind>,
            ToolOperationSnapshot, OperationState<PhysicalOperationKind>, bool> matchesGraphCancel,
        Func<IReadOnlyList<string>, string, int, CancellationToken, Page> read)
    {
        int count = 0;
        void Check(bool value, string name)
        {
            if (!value) throw new InvalidOperationException("Operation presentation: " + name);
            count++;
        }

        OperationState<ToolOperationKind> idle = new();
        ToolOperationSnapshot tools = new(idle, idle, idle, idle, idle);
        OperationState<PhysicalOperationKind> physical = new();
        Check(build(tools, physical).Length == 0, "idle does not invent an operation");
        var running = new OperationState<ToolOperationKind>(OperationPhase.Running,
            ToolOperationKind.Graphviz, "a", "", RunId: 1);
        var active = tools with { Graphviz = running, Inspection = new(OperationPhase.Starting,
            ToolOperationKind.InspectPin, "profile", "", RunId: 1) };
        var p = new OperationState<PhysicalOperationKind>(OperationPhase.Running,
            PhysicalOperationKind.Yosys, "a", "top", RunId: 1);
        Row[] rows = build(active, p);
        Check(rows.Length == 3 && rows.Select(x => x.Lane).Distinct().Count() == 3 &&
            rows.All(x => x.RunId == 1 && x.CanCancel), "lane identity distinguishes simultaneous equal run IDs");
        Check(matchesGraphCancel(active, p, active, p), "same live running state may request cancel");
        Check(!matchesGraphCancel(active, p, active with { Graphviz = running with { } }, p),
            "equal state bytes from another owner are not identity");
        Check(!matchesGraphCancel(active, p, active with { Graphviz = running with { RunId = 2 } }, p),
            "retired run cannot cancel replacement");
        var cancelling = active with { Graphviz = running with
            { Phase = OperationPhase.Cancelling, CancelReason = OperationCancelReason.User } };
        Check(!build(cancelling, p).Single(x => x.Lane == "Graphviz").CanCancel &&
            !matchesGraphCancel(active, p, cancelling, p), "cancel request is not a second cancellation action");
        var cleaning = active with { Graphviz = running with { Phase = OperationPhase.CleaningUp } };
        Check(!build(cleaning, p).Single(x => x.Lane == "Graphviz").CanCancel, "finalization cannot be cancelled by presentation");
        var quarantine = active with { Graphviz = running with
            { Phase = OperationPhase.Terminal, Outcome = ToolRunStatus.CleanupUnconfirmed } };
        Row refused = build(quarantine, p).Single(x => x.Lane == "Graphviz");
        Check(refused.Outcome == ToolRunStatus.CleanupUnconfirmed && !refused.CanCancel,
            "cleanup uncertainty stays visible and terminal");
        var viewer = tools with { GtkWave = new(OperationPhase.Terminal, ToolOperationKind.GtkWaveOpen,
            "vcd", "", Outcome: ToolRunStatus.CompletedUnqualified, RunId: 2, HandedOff: true) };
        Row handedOff = build(viewer, physical).Single();
        Check(handedOff.HandedOff && handedOff.Outcome == ToolRunStatus.CompletedUnqualified &&
            !handedOff.CanCancel, "viewer handoff is not cleanup or qualification");

        string[] diagnostics = Enumerable.Range(0, 120).Select(i => "diagnostic " + i).ToArray();
        Page first = read(diagnostics, "", 0, default);
        Check(first.Total == 120 && first.Matches == 120 && first.Rows.Length == 50 &&
            first.Rows[0].Index == 0 && first.Rows[^1].Index == 49, "bounded first page");
        Page last = read(diagnostics, "", 99, default);
        Check(last.Index == 2 && last.Rows.Length == 20 && last.Rows[0].Index == 100,
            "out-of-range page clamped");
        Page match = read(diagnostics, "DIAGNOSTIC 119", 0, default);
        Check(match.Complete && match.Matches == 1 && match.Rows.Single().Index == 119,
            "search covers beyond first page and preserves original ordinal");
        Page filteredLast = read(diagnostics, "DIAGNOSTIC 119", int.MaxValue, default);
        Check(filteredLast.Index == 0 && filteredLast.Rows.Single().Index == 119,
            "filtered page clamped to actual matches");
        Page noMatch = read(diagnostics, "absent", 1, default);
        Check(noMatch.Index == 0 && noMatch.Matches == 0 && noMatch.Rows.Length == 0,
            "empty search has canonical page zero");
        Page empty = read([], "x", 0, default);
        Check(empty.Complete && empty.Matches == 0 && empty.Rows.Length == 0, "empty inventory");
        Page longEntry = read([new string('x', 5000) + "needle"], "needle", 0, default);
        Check(!longEntry.Complete && longEntry.Matches == 0, "unsearched suffix is not reported as full search");
        Page bounded = read(Enumerable.Repeat("x", 20001).ToArray(), "x", 0, default);
        Check(!bounded.Complete && bounded.Scanned == 20000 && bounded.Rows.Length == 50,
            "row budget visible");
        Page characterBound = read(Enumerable.Repeat(new string('x', 4096), 3000).ToArray(), "x", 0, default);
        Check(!characterBound.Complete && characterBound.Scanned < 3000, "character budget visible");
        Page preview = read(["a\0b" + new string('x', 5000)], "", 0, default);
        Check(!preview.Rows.Single().Preview.Contains('\0') &&
            preview.Rows.Single().Preview.Contains("preview truncated"), "sanitized bounded preview");
        Page surrogate = read([new string('a', 349) + "\U0001F600x"], "", 0, default);
        Check(!surrogate.Rows.Single().Preview.Any(char.IsSurrogate),
            "truncation does not split a surrogate pair");
        using CancellationTokenSource stop = new();
        stop.Cancel();
        try { _ = read(diagnostics, "x", 0, stop.Token); Check(false, "cancel rejected"); }
        catch (OperationCanceledException) { Check(true, "pre-cancelled search"); }
        return count;
    }

    // BASE can link this adapter to BuildIndex/ReadPage in its serialized
    // registration PR. The read-count assertions prove no full rescan on paging.
    internal static int RunIndex(
        Func<IReadOnlyList<string>, string, CancellationToken,
            Func<IReadOnlyList<string>, int, CancellationToken, Page>> create)
    {
        int count = 0;
        void Check(bool value, string name)
        {
            if (!value) throw new InvalidOperationException("Diagnostic index: " + name);
            count++;
        }

        var rows = new CountingDiagnostics(Enumerable.Range(0, 120)
            .Select(i => "same diagnostic " + i).ToArray());
        var page = create(rows, "SAME", default);
        Check(rows.Reads == 120, "query scans corpus once");
        Page first = page(rows, 0, default);
        Check(first.Matches == 120 && first.Scanned == 120 && first.Rows.Length == 50 &&
            rows.Reads == 170, "first page reads only its entries");
        Page next = page(rows, 1, default);
        Check(next.Rows[0].Index == 50 && rows.Reads == 220, "next page does not rescan");
        Page last = page(rows, int.MaxValue, default);
        Check(last.Index == 2 && last.Rows.Length == 20 && rows.Reads == 240,
            "clamped last page without rescan");
        var replacement = new CountingDiagnostics(Enumerable.Range(0, 120)
            .Select(i => "same diagnostic " + i).ToArray());
        bool replacementRefused = false;
        try { _ = page(replacement, 0, default); }
        catch (InvalidOperationException) { replacementRefused = true; }
        Check(replacementRefused && replacement.Reads == 0, "different list refused before reads");
        using CancellationTokenSource stop = new();
        stop.Cancel();
        try { _ = page(rows, 0, stop.Token); Check(false, "cancel refused"); }
        catch (OperationCanceledException) { Check(rows.Reads == 240, "cancelled page performs no reads"); }

        var unfiltered = create(rows, "", default);
        Check(rows.Reads == 240, "unfiltered index requires no corpus scan");
        Check(unfiltered(rows, 1, default).Rows[0].Index == 50 && rows.Reads == 290,
            "unfiltered page direct access");
        return count;
    }

    private sealed class CountingDiagnostics(string[] values) : IReadOnlyList<string>
    {
        internal int Reads { get; private set; }
        public int Count => values.Length;
        public string this[int index]
        {
            get { Reads++; return values[index]; }
        }
        public IEnumerator<string> GetEnumerator() =>
            ((IEnumerable<string>)values).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

}
