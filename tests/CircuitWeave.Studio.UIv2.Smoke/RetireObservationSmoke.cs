using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.UIv2.Waveforms;

internal static class RetireObservationSmoke
{
    internal static void Run(Action<bool, string> check)
    {
        StudioGraphSnapshot graph = new("test-graph/v1", "test-snapshot", "cpu",
            "TEST ONLY", [new StudioGraphNode("cpu", "cpu", StudioGraphNodeKind.Module)], []);
        StudioRetireEvent missingTime = new(1, null, 0, "0x10", "0x13", "",
            "", "", "");
        StudioRetireEvent rtlClock = new(1, 1000, 0, "0x10", "0x13", "dispatch",
            "", "", "");
        StudioRetireTraceDocument golden = new(StudioCandidateRetireTraceReader.Schema,
            "golden", "candidateUnqualified", null, [missingTime]);
        StudioRetireTraceDocument rtl = new(StudioCandidateRetireTraceReader.Schema,
            "rtl", "candidateUnqualified", null, [rtlClock]);
        RetireObservationSnapshot accepted =
            RetireObservationProjection.Capture(graph, [golden, rtl]);

        check(accepted.Events.Count == 2 &&
            accepted.Events[0].Cycle is null &&
            RetireObservationProjection.Query(accepted,
                new RetireQuery(TraceOrdinal: 0)).Rows.Single().Cycle is null,
            "S06 missing retire cycle remains Unknown, never zero");

        RetireQueryPage denied = RetireObservationProjection.Query(accepted,
            new RetireQuery(Timeline: true));
        RetireQueryPage isolated = RetireObservationProjection.Query(accepted,
            new RetireQuery(TraceOrdinal: 1, Timeline: true));
        check(denied.Rows.Count == 0 && denied.Blocked is not null &&
            isolated.Matches == 1 && isolated.Rows.Single().SourceKind == "rtl" &&
            isolated.Rows.Single().Cycle == 1000,
            "S06 unrelated golden and RTL clock domains never align by cycle");

        var longerGolden = golden with
        {
            Events = Enumerable.Range(1, 41).Select(i => missingTime with { Sequence = i }).ToArray()
        };
        RetireObservationSnapshot sortable = RetireObservationProjection.Capture(graph, [longerGolden, rtl]);
        var descending = new RetireQuery(TraceOrdinal: 0, IncompleteOnly: true, NewestSequenceFirst: true);
        var first = RetireObservationProjection.Query(sortable, descending);
        var second = RetireObservationProjection.Query(sortable, descending with { Page = 1 });
        check(first.Rows.Count == 40 && first.HasMore && first.Rows[0].Sequence == 41 &&
            first.Rows[^1].Sequence == 2 && second.Rows.Single().Sequence == 1 &&
            second.Rows.Single().Cycle is null && !second.HasMore &&
            RetireObservationProjection.Query(sortable, descending with { TraceOrdinal = null }).Blocked is not null,
            "S06 reverse sequence pages stay local to one trace and preserve incomplete events");

        var exact = RetireObservationProjection.Query(sortable,
            new RetireQuery(TraceOrdinal: 0, ExactSequence: 1));
        check(exact.Matches == 1 && exact.Rows.Single() is { TraceOrdinal: 0, Sequence: 1, Cycle: null },
            "exact sequence skips different sequences and the same value in another document");

        check(RetireObservationProjection.Query(sortable, new RetireQuery(ExactSequence: 1)).Blocked is not null &&
              RetireObservationProjection.Query(sortable,
                  new RetireQuery(TraceOrdinal: 0, Timeline: true, ExactSequence: 1)).Blocked is not null &&
              RetireObservationProjection.Query(sortable,
                  new RetireQuery(TraceOrdinal: 0, ExactSequence: -1)).Blocked is not null,
            "exact sequence refuses aggregate, timeline and negative queries");

        using CancellationTokenSource stop = new();
        stop.Cancel();
        bool cancelled = false;
        try
        {
            _ = RetireObservationProjection.Query(accepted,
                new RetireQuery(), stop.Token);
        }
        catch (OperationCanceledException) { cancelled = true; }
        StudioWorkspaceSession workspace = new("/test-only/studio.project.json",
            new StudioProjectManifest("test-only/v1", "p", "TEST ONLY", []),
            graph, [], null, null, null, null, []);
        StudioWorkspaceSession other = workspace with { ProjectPath = "/test-only/other.json" };
        check(cancelled &&
            RetireObservationProjection.CanCommit(
                new(workspace, 5), new(workspace, 5), cancelled: false, stale: false) &&
            !RetireObservationProjection.CanCommit(
                new(workspace, 5), new(workspace, 5), cancelled: true, stale: false) &&
            !RetireObservationProjection.CanCommit(
                new(workspace, 5), new(workspace, 5), cancelled: false, stale: true) &&
            !RetireObservationProjection.CanCommit(
                new(workspace, 5), new(workspace, 6), cancelled: false, stale: false) &&
            !RetireObservationProjection.CanCommit(
                new(workspace, 5), new(other, 5), cancelled: false, stale: false),
            "S06 cancelled/stale retire callback cannot replace a newer snapshot");
        var captureKey = new RetireViewKey(workspace, 5, false);
        check(captureKey.Equals(new RetireViewKey(workspace, 5, false)) &&
              !captureKey.Equals(new RetireViewKey(workspace with { }, 5, false)) &&
              !captureKey.Equals(new RetireViewKey(workspace, 6, false)) &&
              !captureKey.Equals(new RetireViewKey(workspace, 5, true)),
            "S06 retire capture memo uses exact session reference, revision and freshness");
        var queryKey = new RetireViewKey(accepted, 5, false, new RetireQuery());
        check(queryKey.Equals(new RetireViewKey(accepted, 5, false, new RetireQuery())) &&
              !queryKey.Equals(new RetireViewKey(accepted with { }, 5, false, new RetireQuery())) &&
              !queryKey.Equals(new RetireViewKey(accepted, 5, false, new RetireQuery(Page: 1))) &&
              !queryKey.Equals(new RetireViewKey(accepted, 5, true, new RetireQuery())),
            "S06 retire query invalidates exact snapshot, page and validity");
        check(RetireObservationProjection.DocumentsForSource(accepted, "rtl").Single().Ordinal == 1 &&
              RetireObservationProjection.DocumentsForSource(accepted, "golden").Single().Ordinal == 0 &&
              RetireObservationProjection.DocumentsForSource(null, "rtl").Count == 0,
            "S06 source-specific selector preserves original trace-local ordinal");
        check(RetireObservationProjection.TryContext("1023", out var contextId) && contextId == 1023 &&
              RetireObservationProjection.TryContext("", out var absentContext) && absentContext is null &&
              !RetireObservationProjection.TryContext("1024", out _) &&
              !RetireObservationProjection.TryContext("+1", out _) &&
              !RetireObservationProjection.TryContext("00000", out _),
            "S06 context input is bounded invariant decimal, no implicit sign");
        var lease = new RetireWorkLease();
        var token = lease.Token;
        lease.Cancel();
        lease.Dispose();
        lease.Cancel();
        lease.Dispose();
        check(token.IsCancellationRequested, "S06 canceled worker token stays readable after terminal disposal");
        var finished = new RetireWorkLease();
        var finishedToken = finished.Token;
        finished.Dispose();
        finished.Cancel();
        check(!finishedToken.IsCancellationRequested,
            "S06 cleanup after terminal disposal never accesses disposed CTS");
        // Existing WaveformSmoke.Run already asserts cancelled VCD viewport reads,
        // mutated VCD SHA rejection, and cancelled signal browsing.
    }
}
