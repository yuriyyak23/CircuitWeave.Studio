using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.State;

internal static class ToolOperationStateSmoke
{
    private sealed record Observation(ToolRunStatus Status, bool HandedOff = false);
    public static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool value, string name)
        {
            count++;
            if (!value) throw new InvalidOperationException("Tool lifecycle smoke: " + name);
        }
        using var owner = new ToolOperationCoordinator();
        var queued = new Queue<Action>();
        var graph = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lint = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var inspection = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool current = true;
        int launched = 0;
        List<ToolOperationSnapshot> observations = [];
        Task<ToolOperationDelivery<Observation>> Run(ToolOperationKind kind,
            Func<CancellationToken, Task<Observation>> run, CancellationToken token = default,
            Func<Observation, bool>? handoff = null) =>
            owner.RunAsync(kind, "subject", ct => { launched++; return run(ct); }, x => x.Status,
                () => current, () => observations.Add(owner.Snapshot), queued.Enqueue, token, handoff);

        ToolOperationSnapshot initial = owner.Snapshot;
        using var cancel = new CancellationTokenSource();
        var a = Run(ToolOperationKind.Graphviz, _ => graph.Task, cancel.Token);
        var b = Run(ToolOperationKind.VeribleLint, _ => lint.Task);
        var c = Run(ToolOperationKind.InspectPin, _ => inspection.Task);
        Check(!owner.MatchesRenderedRun(ToolOperationKind.Graphviz, initial), "old render cannot issue duplicate or post-terminal start");
        Check(launched == 3 && owner.Snapshot.Graphviz.IsActive && owner.Snapshot.Verible.IsActive &&
            owner.Snapshot.Inspection.IsActive, "independent lanes");
        Check(observations.Any(x => x.Graphviz.Phase == OperationPhase.Starting) &&
            observations.Any(x => x.Graphviz.Phase == OperationPhase.Running), "starting and running observed");
        var duplicate = await Run(ToolOperationKind.VeribleFormat, _ => Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified)));
        Check(duplicate.Outcome == ToolRunStatus.Blocked && launched == 3, "lint and format share lane");
        duplicate = await Run(ToolOperationKind.Iverilog, _ => Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified)));
        Check(duplicate.Outcome == ToolRunStatus.Blocked && launched == 3, "RTL diagnostic concurrency preserved across views");
        duplicate = await Run(ToolOperationKind.InspectVersion, _ => Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified)));
        Check(duplicate.Outcome == ToolRunStatus.Blocked && launched == 3, "inspection and version share lane");
        cancel.Cancel();
        Check(!owner.CanStart(ToolOperationKind.Graphviz) && !a.IsCompleted, "cancel before dispatcher does not release");
        Check(queued.Count == 1, "external cancellation posted once");
        graph.SetResult(new(ToolRunStatus.CompletedUnqualified));
        var cancelled = await a;
        Check(cancelled.Outcome == ToolRunStatus.Cancelled && cancelled.Result is null, "late cancelled result discarded");
        Check(owner.CanStart(ToolOperationKind.Graphviz) && owner.MatchesRenderedRun(ToolOperationKind.Graphviz, owner.Snapshot) &&
            !owner.MatchesRenderedRun(ToolOperationKind.Graphviz, initial), "terminal permits only a new render's explicit rerun");
        var second = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var again = Run(ToolOperationKind.Graphviz, _ => second.Task);
        queued.Dequeue()();
        Check(owner.Snapshot.Graphviz.Phase == OperationPhase.Running, "old queued cancellation cannot cancel replacement");
        owner.CancelPublication();
        Check(owner.Snapshot.Graphviz.Phase == OperationPhase.Cancelling && owner.Snapshot.Verible.Phase == OperationPhase.Cancelling &&
            owner.Snapshot.Inspection.Phase == OperationPhase.Running, "publication cancellation excludes inspection");
        // Console smoke has no UI synchronization context: release one
        // asynchronous continuation at a time to model the single UI owner.
        second.SetResult(new(ToolRunStatus.CompletedUnqualified));
        Check(!(await again).Current, "obsolete completion not current");
        lint.SetException(new ToolCleanupUnconfirmedException("test-only failure"));
        var failed = await b;
        Check(failed.Outcome == ToolRunStatus.CleanupUnconfirmed && !owner.CanStart(ToolOperationKind.VeribleFormat),
            "cleanup refusal survives cancellation and quarantines shared lane");
        Check(owner.CanStart(ToolOperationKind.Graphviz) && !owner.CanStart(ToolOperationKind.Iverilog),
            "pending inspection prevents new RTL action but not Graphviz");
        inspection.SetResult(new(ToolRunStatus.CompletedUnqualified));
        Check((await c).Current, "independent inspection completion remains current");
        Check(owner.CanStart(ToolOperationKind.Iverilog) && !owner.CanStart(ToolOperationKind.VeribleLint),
            "quarantine limited to affected lane after inspection returns");

        using var viewerCancel = new CancellationTokenSource();
        var viewer = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var open = Run(ToolOperationKind.GtkWaveOpen, _ => viewer.Task, viewerCancel.Token, x => x.HandedOff);
        duplicate = await Run(ToolOperationKind.GtkWavePreview, _ => Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified)));
        Check(duplicate.Outcome == ToolRunStatus.Blocked, "viewer preview and open share lane");
        viewerCancel.Cancel();
        viewer.SetResult(new(ToolRunStatus.CompletedUnqualified, true));
        var handoff = await open;
        Check(handoff.HandedOff && handoff.Result?.HandedOff == true && handoff.Outcome == ToolRunStatus.CompletedUnqualified,
            "actual viewer transfer not erased by late cancellation");
        Check(owner.Snapshot.GtkWave.HandedOff && owner.CanStart(ToolOperationKind.GtkWaveOpen), "handoff terminal is not viewer exit claim");
        current = false;
        duplicate = await Run(ToolOperationKind.Iverilog, _ => Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified)));
        Check(duplicate.Outcome == ToolRunStatus.Blocked, "stale command not launched");
        current = true;
        var pending = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var compile = Run(ToolOperationKind.Iverilog, _ => pending.Task);
        Task drain = owner.StopAsync();
        Check(!drain.IsCompleted && owner.Snapshot.Iverilog.Phase == OperationPhase.Cancelling, "shutdown waits for pending operation");
        Check(!owner.CanStart(ToolOperationKind.Graphviz) && !owner.CanStart(ToolOperationKind.Iverilog), "shutdown blocks all new requests");
        pending.SetResult(new(ToolRunStatus.CompletedUnqualified));
        var stopped = await compile;
        await drain;
        Check(stopped.Outcome == ToolRunStatus.Cancelled && !stopped.Current && drain.IsCompletedSuccessfully, "drain waits for terminal return");
        Check(owner.Snapshot.HasUnconfirmedCleanup, "cleanup uncertainty survives shutdown");
        using var fresh = new ToolOperationCoordinator();
        using var preCancelled = new CancellationTokenSource();
        preCancelled.Cancel();
        int calls = 0;
        var pre = await fresh.RunAsync(ToolOperationKind.Graphviz, "test",
            _ => { calls++; return Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified)); },
            x => x.Status, () => true, () => { }, action => action(), preCancelled.Token);
        Check(pre.Outcome == ToolRunStatus.Cancelled && calls == 0, "pre-cancel avoids provider invocation");
        var late = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pendingDispose = fresh.RunAsync(ToolOperationKind.Graphviz, "test", _ => late.Task,
            x => x.Status, () => true, () => { }, action => action());
        fresh.Dispose();
        late.SetResult(new(ToolRunStatus.CompletedUnqualified));
        var disposed = await pendingDispose;
        Check(!disposed.Current && disposed.Result is null && !fresh.CanStart(ToolOperationKind.Graphviz),
            "unmount fallback invalidates delivery and new starts");
        return count;
    }
}
