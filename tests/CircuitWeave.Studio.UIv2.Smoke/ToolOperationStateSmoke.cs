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
                () => current, () => observations.Add(owner.Snapshot), action => { queued.Enqueue(action); return true; }, token, handoff);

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

        using (var cancellationOwner = new ToolOperationCoordinator())
        {
            var graphReturn = new TaskCompletionSource<Observation>();
            var inspectionReturn = new TaskCompletionSource<Observation>();
            CancellationToken graphToken = default;
            CancellationToken inspectionToken = default;
            Task<ToolOperationDelivery<Observation>> graphRun = cancellationOwner.RunAsync(
                ToolOperationKind.Graphviz, "graph", token => { graphToken = token; return graphReturn.Task; },
                value => value.Status, () => true, () => { }, action => { action(); return true; });
            Task<ToolOperationDelivery<Observation>> inspectionRun = cancellationOwner.RunAsync(
                ToolOperationKind.InspectPin, "pin", token => { inspectionToken = token; return inspectionReturn.Task; },
                value => value.Status, () => true, () => { }, action => { action(); return true; });
            bool graphDeferredInsideCallback = false;
            bool inspectionDeferredInsideCallback = false;
            using var graphThrow = graphToken.Register(() =>
                throw new InvalidOperationException("TEST-ONLY graph cancellation callback failure"));
            using var inspectionThrow = inspectionToken.Register(() =>
                throw new InvalidOperationException("TEST-ONLY inspection cancellation callback failure"));
            using var graphCompletesOnCancel = graphToken.Register(() =>
            {
                graphReturn.SetResult(new(ToolRunStatus.CompletedUnqualified));
                graphDeferredInsideCallback = !graphRun.IsCompleted;
            });
            using var inspectionCompletesOnCancel = inspectionToken.Register(() =>
            {
                inspectionReturn.SetResult(new(ToolRunStatus.CompletedUnqualified));
                inspectionDeferredInsideCallback = !inspectionRun.IsCompleted;
            });
            bool cancelAllThrew = false;
            try { cancellationOwner.CancelAll(OperationCancelReason.Shutdown); }
            catch { cancelAllThrew = true; }
            Check(!cancelAllThrew && graphToken.IsCancellationRequested && inspectionToken.IsCancellationRequested &&
                graphDeferredInsideCallback && inspectionDeferredInsideCallback,
                "one lane callback failure does not stop cancellation of other owners or finalize inside callbacks");
            ToolOperationDelivery<Observation> graphOutcome = await graphRun;
            ToolOperationDelivery<Observation> inspectionOutcome = await inspectionRun;
            Check(graphOutcome.Outcome == ToolRunStatus.CleanupUnconfirmed &&
                graphOutcome.Error is AggregateException && inspectionOutcome.Outcome == ToolRunStatus.CleanupUnconfirmed &&
                inspectionOutcome.Error is AggregateException && !cancellationOwner.CanStart(ToolOperationKind.Graphviz) &&
                !cancellationOwner.CanStart(ToolOperationKind.InspectPin),
                "all failed cancellation callbacks are reported and both returned lanes remain quarantined");
        }
        using var fresh = new ToolOperationCoordinator();
        // Exercise both the native TryEnqueue=false contract and a thrown
        // dispatcher fault, with and without a previously cancelled lane.
        foreach (bool throwDispatch in new[] { false, true })
        foreach (bool cancelContextFirst in new[] { false, true })
        foreach (ToolRunStatus providerStatus in new[] { ToolRunStatus.CompletedUnqualified, ToolRunStatus.CleanupUnconfirmed })
        using (var dispatchOwner = new ToolOperationCoordinator())
        using (var rejectedDispatch = new CancellationTokenSource())
        {
            var providerReturn = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
            int changedCalls = 0;
            int launchedAfter = 0;
            bool dispatchAttempted = false;
            Task<ToolOperationDelivery<Observation>> run = dispatchOwner.RunAsync(
                ToolOperationKind.Graphviz, "dispatch-rejection", _ =>
                {
                    launchedAfter++;
                    return providerReturn.Task;
                }, value => value.Status, () => true, () => changedCalls++, action =>
                {
                    dispatchAttempted = true;
                    if (throwDispatch)
                        throw new InvalidOperationException("TEST-ONLY dispatcher enqueue rejection");
                    return false;
                }, rejectedDispatch.Token);
            if (cancelContextFirst)
                dispatchOwner.CancelPublication();
            int changedBeforeCancel = changedCalls;
            bool cancelThrew = false;
            try { rejectedDispatch.Cancel(); }
            catch { cancelThrew = true; }
            Check(!cancelThrew && dispatchAttempted && changedCalls == changedBeforeCancel &&
                !run.IsCompleted && !dispatchOwner.CanStart(ToolOperationKind.Graphviz),
                "rejected cancellation dispatch is not run inline and does not release the active lane");

            providerReturn.SetResult(new(providerStatus));
            ToolOperationDelivery<Observation> rejected = await run;
            Check(rejected.Outcome == ToolRunStatus.CleanupUnconfirmed && rejected.Result is null &&
                !rejected.HandedOff && rejected.Error is AggregateException &&
                dispatchOwner.Snapshot.Graphviz.Outcome == ToolRunStatus.CleanupUnconfirmed &&
                !dispatchOwner.CanStart(ToolOperationKind.Graphviz),
                $"dispatcher rejection suppresses payload and quarantines lane (throw={throwDispatch}, context={cancelContextFirst}, provider={providerStatus})");
            var retry = await dispatchOwner.RunAsync(ToolOperationKind.Graphviz, "dispatch-retry",
                _ =>
                {
                    launchedAfter++;
                    return Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified));
                }, value => value.Status, () => true, () => { }, action => { action(); return true; });
            Check(retry.Outcome == ToolRunStatus.Blocked && launchedAfter == 1,
                "quarantined dispatch-failure lane refuses a provider rerun");
        }
        // A genuine provider diagnostic without a dispatcher fault remains
        // deliverable in its current context; a real viewer custody transfer
        // remains observable even when dispatch uncertainty quarantines the lane.
        using (var diagnosticOwner = new ToolOperationCoordinator())
        {
            var diagnostic = new Observation(ToolRunStatus.CleanupUnconfirmed);
            var delivery = await diagnosticOwner.RunAsync(ToolOperationKind.Graphviz, "provider-diagnostic",
                _ => Task.FromResult(diagnostic), value => value.Status, () => true,
                () => { }, action => { action(); return true; });
            Check(delivery.Outcome == ToolRunStatus.CleanupUnconfirmed &&
                ReferenceEquals(delivery.Result, diagnostic) && delivery.Current &&
                !diagnosticOwner.CanStart(ToolOperationKind.Graphviz),
                "current genuine provider cleanup diagnostic retained without dispatch failure");
        }
        using (var viewerOwner = new ToolOperationCoordinator())
        using (var viewerRejected = new CancellationTokenSource())
        {
            var returned = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
            var custody = new Observation(ToolRunStatus.CompletedUnqualified, true);
            var run = viewerOwner.RunAsync(ToolOperationKind.GtkWaveOpen, "viewer-dispatch-rejected",
                _ => returned.Task, value => value.Status, () => true, () => { },
                _ => false, viewerRejected.Token, value => value.HandedOff);
            viewerRejected.Cancel();
            returned.SetResult(custody);
            var delivery = await run;
            Check(delivery.Outcome == ToolRunStatus.CleanupUnconfirmed && delivery.HandedOff &&
                ReferenceEquals(delivery.Result, custody) && delivery.Error is AggregateException &&
                viewerOwner.Snapshot.HasUnconfirmedCleanup && !viewerOwner.CanStart(ToolOperationKind.GtkWaveOpen),
                "actual viewer custody survives rejected dispatch without a cleanup or rerun claim");
        }
        using (var racingOwner = new ToolOperationCoordinator())
        using (var racingCancellation = new CancellationTokenSource())
        using (var releaseDispatch = new ManualResetEventSlim())
        {
            var dispatchEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var providerReturn = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
            var cleanupEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int changedCalls = 0;
            void Changed()
            {
                Interlocked.Increment(ref changedCalls);
                if (racingOwner.Snapshot.Graphviz.Phase == OperationPhase.CleaningUp)
                    cleanupEntered.TrySetResult();
            }
            Task<ToolOperationDelivery<Observation>> run = racingOwner.RunAsync(
                ToolOperationKind.Graphviz, "dispatch-rejection-race", _ => providerReturn.Task,
                value => value.Status, () => true, Changed, _ =>
                {
                    dispatchEntered.TrySetResult();
                    if (!releaseDispatch.Wait(TimeSpan.FromSeconds(10)))
                        throw new TimeoutException("Test did not release the rejected dispatcher.");
                    throw new InvalidOperationException("TEST-ONLY delayed dispatcher enqueue rejection");
                }, racingCancellation.Token);
            bool stayedOwnedWhileCallbackRan = false;
            Task cancellationTask = Task.Run(racingCancellation.Cancel);
            try
            {
                await dispatchEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                int changedBeforeProviderReturn = Volatile.Read(ref changedCalls);
                providerReturn.SetResult(new(ToolRunStatus.CompletedUnqualified));
                _ = await Task.WhenAny(run, cleanupEntered.Task, Task.Delay(TimeSpan.FromMilliseconds(100)));
                stayedOwnedWhileCallbackRan = !run.IsCompleted && !cleanupEntered.Task.IsCompleted &&
                    Volatile.Read(ref changedCalls) == changedBeforeProviderReturn && racingOwner.Snapshot.Graphviz.IsActive;
            }
            finally { releaseDispatch.Set(); }
            await cancellationTask;
            ToolOperationDelivery<Observation> raced = await run;
            Check(stayedOwnedWhileCallbackRan && raced.Outcome == ToolRunStatus.CleanupUnconfirmed &&
                raced.Error is AggregateException && !racingOwner.CanStart(ToolOperationKind.Graphviz),
                "provider return cannot outrun an in-flight rejected dispatch callback");
        }
        using (var inlineOwner = new ToolOperationCoordinator())
        using (var inlineCancellation = new CancellationTokenSource())
        {
            // Deliberately allow the provider Task's continuation to run inline
            // from its linked-token callback while dispatch invokes the action
            // synchronously on the external cancellation callback stack.
            var providerReturn = new TaskCompletionSource<Observation>();
            CancellationTokenRegistration providerCancellation = default;
            bool providerCompletedInline = false;
            bool dispatchReturned = false;
            Task<ToolOperationDelivery<Observation>> run = inlineOwner.RunAsync(
                ToolOperationKind.Graphviz, "inline-dispatch-cancellation", token =>
                {
                    providerCancellation = token.Register(() =>
                    {
                        providerCompletedInline = true;
                        providerReturn.SetResult(new(ToolRunStatus.CompletedUnqualified));
                    });
                    return providerReturn.Task;
                }, value => value.Status, () => true, () => { }, action =>
                {
                    action();
                    dispatchReturned = true;
                    return true;
                }, inlineCancellation.Token);
            Task cancellationTask = Task.Run(inlineCancellation.Cancel);
            Task completed = await Task.WhenAny(cancellationTask, Task.Delay(TimeSpan.FromSeconds(5)));
            bool cancellationUnwound = completed == cancellationTask;
            if (cancellationUnwound) await cancellationTask;
            ToolOperationDelivery<Observation>? delivery = cancellationUnwound ? await run : null;
            providerCancellation.Dispose();
            Check(cancellationUnwound && providerCompletedInline && dispatchReturned &&
                delivery is { Outcome: ToolRunStatus.Cancelled, Result: null } &&
                inlineOwner.CanStart(ToolOperationKind.Graphviz),
                "synchronous provider completion inside dispatch unwinds without self-deadlock or premature delivery");
        }
        // A terminal observer can synchronously start a replacement. The old
        // delivery must not read the new lane's nullable outcome or payload.
        foreach (bool replacementCompletesInline in new[] { false, true })
        using (var reentrantOwner = new ToolOperationCoordinator())
        {
            var replacementReturn = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
            var firstValue = new Observation(ToolRunStatus.CompletedUnqualified);
            var replacementValue = new Observation(ToolRunStatus.Blocked);
            Task<ToolOperationDelivery<Observation>>? replacement = null;
            void Changed()
            {
                if (reentrantOwner.Snapshot.Graphviz is not { Phase: OperationPhase.Terminal, RunId: 1 }) return;
                replacement = reentrantOwner.RunAsync(ToolOperationKind.Graphviz, "replacement",
                    _ => replacementCompletesInline ? Task.FromResult(replacementValue) : replacementReturn.Task,
                    value => value.Status, () => true, () => { }, action => { action(); return true; });
            }
            var first = await reentrantOwner.RunAsync(ToolOperationKind.Graphviz, "first",
                _ => Task.FromResult(firstValue), value => value.Status, () => true,
                Changed, action => { action(); return true; });
            Check(replacement is not null && first.Outcome == ToolRunStatus.CompletedUnqualified &&
                first.Result is null && !first.Current && first.Error is null &&
                reentrantOwner.Snapshot.Graphviz.RunId == 2,
                "reentrant terminal observer cannot expose old payload or replace old outcome");
            replacementReturn.TrySetResult(replacementValue);
            var secondDelivery = await replacement!;
            Check(secondDelivery.Current && ReferenceEquals(secondDelivery.Result, replacementValue) &&
                secondDelivery.Outcome == ToolRunStatus.Blocked, "replacement retains its own terminal delivery");
        }

        // Presentation failure is reported separately from actual provider
        // cleanup uncertainty; neither notification may erase quarantine.
        foreach (OperationPhase throwAt in new[] { OperationPhase.CleaningUp, OperationPhase.Terminal })
        using (var throwingOwner = new ToolOperationCoordinator())
        {
            var failure = new InvalidOperationException("TEST-ONLY terminal presentation fault");
            var delivery = await throwingOwner.RunAsync(ToolOperationKind.Graphviz, "cleanup",
                _ => Task.FromResult(new Observation(ToolRunStatus.CleanupUnconfirmed)),
                value => value.Status, () => true, () =>
                {
                    if (throwingOwner.Snapshot.Graphviz.Phase == throwAt) throw failure;
                }, action => { action(); return true; });
            Check(delivery.Outcome == ToolRunStatus.CleanupUnconfirmed && delivery.Result is null &&
                !delivery.Current && ReferenceEquals(delivery.Error, failure) &&
                throwingOwner.Snapshot.HasUnconfirmedCleanup && !throwingOwner.CanStart(ToolOperationKind.Graphviz),
                "throwing presentation cannot erase cleanup uncertainty or leak payload");
            await throwingOwner.StopAsync();
        }

        using (var closingOwner = new ToolOperationCoordinator())
        {
            Task? closeDrain = null;
            var delivery = await closingOwner.RunAsync(ToolOperationKind.Graphviz, "closing",
                _ => Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified)),
                value => value.Status, () => true, () =>
                {
                    if (closingOwner.Snapshot.Graphviz.Phase == OperationPhase.Terminal)
                        closeDrain = closingOwner.StopAsync();
                }, action => { action(); return true; });
            Check(closeDrain is not null && closeDrain.IsCompletedSuccessfully &&
                delivery.Outcome == ToolRunStatus.CompletedUnqualified && !delivery.Current && delivery.Result is null,
                "terminal observer shutdown suppresses delivery without rewriting committed outcome");
        }

        using (var custodyOwner = new ToolOperationCoordinator())
        {
            var custody = new Observation(ToolRunStatus.CompletedUnqualified, true);
            var failure = new InvalidOperationException("TEST-ONLY viewer presentation fault");
            var delivery = await custodyOwner.RunAsync(ToolOperationKind.GtkWaveOpen, "custody",
                _ => Task.FromResult(custody), value => value.Status, () => true, () =>
                {
                    if (custodyOwner.Snapshot.GtkWave.Phase == OperationPhase.Terminal) throw failure;
                }, action => { action(); return true; }, handedOff: value => value.HandedOff);
            Check(delivery.HandedOff && ReferenceEquals(delivery.Result, custody) && !delivery.Current &&
                delivery.Outcome == ToolRunStatus.CompletedUnqualified && ReferenceEquals(delivery.Error, failure),
                "actual viewer custody remains visible despite terminal presentation failure");
        }

        using var preCancelled = new CancellationTokenSource();
        preCancelled.Cancel();
        int calls = 0;
        var pre = await fresh.RunAsync(ToolOperationKind.Graphviz, "test",
            _ => { calls++; return Task.FromResult(new Observation(ToolRunStatus.CompletedUnqualified)); },
            x => x.Status, () => true, () => { }, action => { action(); return true; }, preCancelled.Token);
        Check(pre.Outcome == ToolRunStatus.Cancelled && calls == 0, "pre-cancel avoids provider invocation");
        var late = new TaskCompletionSource<Observation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pendingDispose = fresh.RunAsync(ToolOperationKind.Graphviz, "test", _ => late.Task,
            x => x.Status, () => true, () => { }, action => { action(); return true; });
        fresh.Dispose();
        late.SetResult(new(ToolRunStatus.CompletedUnqualified));
        var disposed = await pendingDispose;
        Check(!disposed.Current && disposed.Result is null && !fresh.CanStart(ToolOperationKind.Graphviz),
            "unmount fallback invalidates delivery and new starts");
        return count;
    }
}
