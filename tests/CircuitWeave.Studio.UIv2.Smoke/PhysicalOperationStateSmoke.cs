using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;

internal static class PhysicalOperationStateSmoke
{
    public static async Task<int> RunAsync()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Physical lifecycle smoke: " + name);
        }
        using var lane = new PhysicalOperationLane();
        using var foreign = new PhysicalOperationLane();
        Check(lane.State.Phase == OperationPhase.Idle && lane.State.CanStart && !lane.State.CanCancel, "initial idle");
        Check(!lane.TryBegin((PhysicalOperationKind)99, "a", "top", out _), "unknown kind refused");
        Check(lane.TryBegin(PhysicalOperationKind.Yosys, "a", "top", out var first), "start");
        Check(lane.State.Phase == OperationPhase.Starting && !lane.State.CanStart && lane.State.CanCancel &&
            lane.State.ArtifactId == "a" && lane.State.Top == "top" && lane.State.RunId == first.Epoch, "captured starting context");
        Check(foreign.TryBegin(PhysicalOperationKind.Yosys, "a", "top", out var other) &&
            first.Epoch == other.Epoch && !lane.TryMarkRunning(other), "foreign exact token refused");
        Check(!lane.TryComplete(first, ToolRunStatus.CompletedUnqualified), "cannot complete before finalization");
        Check(lane.TryMarkRunning(first) && lane.State.IsRunning(PhysicalOperationKind.Yosys), "running");
        Check(!lane.TryMarkRunning(first) && !lane.TryBegin(PhysicalOperationKind.OpenSta, "b", "top", out _), "duplicate and cross-kind start refused");
        Check(!lane.RequestCancel(OperationCancelReason.User, PhysicalOperationKind.OpenSta), "wrong kind cancel refused");
        Check(lane.RequestCancel(OperationCancelReason.User, PhysicalOperationKind.Yosys) && first.Token.IsCancellationRequested &&
            lane.State.Phase == OperationPhase.Cancelling && !lane.State.CanStart && !lane.State.CanCancel, "cancel retains ownership");
        Check(!lane.RequestCancel(OperationCancelReason.User) && !lane.TryBegin(PhysicalOperationKind.Power, "b", "top", out _),
            "idempotent cancel and no overlap while provider pending");
        Check(lane.RequestCancel(OperationCancelReason.ContextChanged) && lane.State.CancelReason == OperationCancelReason.ContextChanged,
            "context invalidation supersedes user cancellation reason");
        Check(!lane.TryBeginCleanup(other) && lane.TryBeginCleanup(first) && lane.State.Phase == OperationPhase.CleaningUp,
            "only exact owner enters finalization even after cancellation");
        Check(!lane.TryBegin(PhysicalOperationKind.Nextpnr, "b", "top", out _) && !lane.TryBeginCleanup(first), "finalization remains exclusive");
        Check(lane.TryComplete(first, ToolRunStatus.CompletedUnqualified) && lane.State.Outcome == ToolRunStatus.Cancelled &&
            lane.State.Phase == OperationPhase.Terminal && lane.State.CanStart, "cancelled run cannot publish success");
        Check(lane.TryBegin(PhysicalOperationKind.OpenSta, "b", "second", out var second) &&
            second.Epoch != first.Epoch && lane.State.RunId != first.Epoch, "explicit restart after terminal");
        Check(!lane.TryBeginCleanup(first) && !lane.TryComplete(first, ToolRunStatus.CleanupUnconfirmed), "stale completion cannot mutate replacement");
        Check(lane.TryMarkRunning(second) && lane.TryBeginCleanup(second) &&
            lane.TryComplete(second, ToolRunStatus.CompletedUnqualified) && lane.State.Outcome == ToolRunStatus.CompletedUnqualified,
            "normal terminal is scoped unqualified completion");
        Check(lane.TryBegin(PhysicalOperationKind.Nextpnr, "c", "third", out var third) &&
            lane.TryMarkRunning(third) && lane.TryBeginCleanup(third) &&
            lane.TryComplete(third, ToolRunStatus.TimedOut) && lane.State.Outcome == ToolRunStatus.TimedOut,
            "typed timeout preserved");
        Check(lane.TryBegin(PhysicalOperationKind.OpenRoad, "d", "fourth", out var fourth) &&
            lane.TryMarkRunning(fourth) && lane.TryBeginCleanup(fourth) &&
            lane.TryComplete(fourth, ToolRunStatus.Blocked) && lane.State.Outcome == ToolRunStatus.Blocked,
            "typed refusal preserved");
        Check(lane.TryBegin(PhysicalOperationKind.Power, "e", "fifth", out var fifth) &&
            lane.TryMarkRunning(fifth) && lane.RequestCancel(OperationCancelReason.User) &&
            lane.TryBeginCleanup(fifth) && lane.TryComplete(fifth, ToolRunStatus.CleanupUnconfirmed),
            "cleanup refusal survives cancellation");
        Check(lane.State.Outcome == ToolRunStatus.CleanupUnconfirmed && !lane.State.IsActive && !lane.State.CanStart &&
            !lane.RequestCancel(OperationCancelReason.User), "quarantine terminal visible and cannot be cancelled away");
        foreach (PhysicalOperationKind kind in Enum.GetValues<PhysicalOperationKind>())
            Check(!lane.TryBegin(kind, "f", "blocked", out _), "quarantine blocks " + kind);
        foreign.Dispose();
        Check(other.Token.IsCancellationRequested && !foreign.TryBeginCleanup(other) &&
            !foreign.TryComplete(other, ToolRunStatus.Cancelled) && !foreign.TryBegin(PhysicalOperationKind.Yosys, "a", "top", out _),
            "shutdown cancels and rejects callback/restart");
        using var delayedLane = new PhysicalOperationLane();
        Check(delayedLane.TryBegin(PhysicalOperationKind.OpenRoad, "delayed", "top", out var pending) &&
            delayedLane.TryMarkRunning(pending), "async fixture starts");
        var providerReturn = new TaskCompletionSource<ToolRunStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<ToolRunStatus> providerTask = providerReturn.Task;
        Check(delayedLane.RequestCancel(OperationCancelReason.User) && !providerTask.IsCompleted &&
            !delayedLane.TryBegin(PhysicalOperationKind.OpenSta, "next", "top", out _),
            "provider task still pending after cancel; lane remains owned");
        providerReturn.SetResult(ToolRunStatus.CleanupUnconfirmed);
        ToolRunStatus returned = await providerTask;
        Check(delayedLane.TryBeginCleanup(pending) && delayedLane.TryComplete(pending, returned) &&
            delayedLane.State.Outcome == ToolRunStatus.CleanupUnconfirmed && !delayedLane.State.CanStart,
            "non-cooperative provider return with cleanup refusal quarantines lane");
        using var stopping = new PhysicalOperationLane();
        Check(stopping.TryBegin(PhysicalOperationKind.Yosys, "close", "top", out var closing) &&
            stopping.TryMarkRunning(closing), "physical shutdown fixture");
        Task physicalDrain = stopping.StopAsync();
        Check(!physicalDrain.IsCompleted && !stopping.CanStart && closing.Token.IsCancellationRequested,
            "physical shutdown waits for active task");
        Check(stopping.TryBeginCleanup(closing) && stopping.TryComplete(closing, ToolRunStatus.Cancelled) &&
            stopping.WhenIdle.IsCompletedSuccessfully && !stopping.CanStart &&
            !stopping.TryBegin(PhysicalOperationKind.OpenSta, "next", "top", out _),
            "physical terminal releases the lane idle signal but cannot restart during shutdown");
        // StopAsync now awaits the lane idle signal in an async wrapper.
        // RunContinuationsAsynchronously deliberately does not promise that
        // this wrapper completes in the same call stack as TryComplete.
        // Await a bounded drain instead of racing its continuation.
        await physicalDrain.WaitAsync(TimeSpan.FromSeconds(5));
        Check(physicalDrain.IsCompletedSuccessfully &&
            stopping.State is { Phase: OperationPhase.Terminal, Outcome: ToolRunStatus.Cancelled,
                CancelReason: OperationCancelReason.Shutdown } &&
            !stopping.CanStart && !stopping.TryBegin(PhysicalOperationKind.OpenSta, "next", "top", out _),
            "physical shutdown drain completes with exact terminal outcome and no new starts");
        using var throwingCallbacks = new PhysicalOperationLane();
        Check(throwingCallbacks.TryBegin(PhysicalOperationKind.Yosys, "throwing", "top", out var throwingTicket) &&
            throwingCallbacks.TryMarkRunning(throwingTicket), "throwing callback lane starts");
        bool laterCallbackRan = false;
        bool reentrantFinalizationBlocked = false;
        using var throwRegistration = throwingTicket.Token.Register(() =>
        {
            if (!throwingCallbacks.RequestCancel(OperationCancelReason.Shutdown))
                throw new InvalidOperationException("TEST-ONLY reentrant escalation refused");
            reentrantFinalizationBlocked = !throwingCallbacks.TryBeginCleanup(throwingTicket);
            throw new InvalidOperationException("TEST-ONLY cancellation callback failure");
        });
        using var laterRegistration = throwingTicket.Token.Register(() => laterCallbackRan = true);
        Check(throwingCallbacks.RequestCancel(OperationCancelReason.User) && laterCallbackRan &&
            throwingCallbacks.State.CancelReason == OperationCancelReason.Shutdown &&
            throwingCallbacks.CancellationCallbackFailure is { RunId: var runId,
                Scope: "Yosys:throwing:top", Error: AggregateException } && runId == throwingTicket.Epoch &&
            reentrantFinalizationBlocked && throwingCallbacks.State.Phase == OperationPhase.Cancelling &&
            !throwingCallbacks.CanStart && throwingCallbacks.CancellationCallbacksComplete.IsCompleted,
            "throwing reentrant callback records lane/run scope, escalates reason and retains ownership");
        Check(throwingCallbacks.TryBeginCleanup(throwingTicket) &&
            throwingCallbacks.TryComplete(throwingTicket, ToolRunStatus.CompletedUnqualified) &&
            throwingCallbacks.State.Outcome == ToolRunStatus.CleanupUnconfirmed && !throwingCallbacks.CanStart,
            "callback failure terminally quarantines lane after provider return");
        // TEST-ONLY owner/dispatcher delegates. No native UI or tool execution.
        // A dedicated worker cannot be inlined by a task scheduler on the owner.
        T OnWorker<T>(Func<T> action)
        {
            var completed = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker = new Thread(() =>
            {
                try { completed.TrySetResult(action()); }
                catch (Exception ex) { completed.TrySetException(ex); }
            });
            worker.Start();
            worker.Join();
            return completed.Task.GetAwaiter().GetResult();
        }
        using var rejectedLane = new PhysicalOperationLane();
        Check(rejectedLane.TryBegin(PhysicalOperationKind.Yosys, "reject", "top", out var rejectedTicket) &&
            rejectedLane.TryMarkRunning(rejectedTicket), "RF2 rejected delivery starts");
        var rejected = rejectedLane.TryCreateTerminalDelivery(rejectedTicket)!;
        Check(rejected is not null && rejectedLane.TryCreateTerminalDelivery(rejectedTicket) is null &&
            rejectedLane.TryCreateTerminalDelivery(other) is null,
            "RF2 exactly one receipt for exact token and epoch");
        bool rejectedCallback = false;
        // Hold the test owner thread while a worker completes the receipt;
        // no real dispatcher or synchronization context is needed.
        var rejectedOutcome = OnWorker(() => rejected.DispatchAsync(
            _ => false, () => { rejectedCallback = true; return true; }, TimeSpan.Zero)
            .GetAwaiter().GetResult());
        Check(rejectedOutcome == PhysicalTerminalDeliveryOutcome.DispatcherRejected &&
            !rejectedCallback && rejectedLane.State.Phase == OperationPhase.Running &&
            !rejectedLane.WhenIdle.IsCompleted && rejectedLane.HasTerminalDeliveryFailure,
            "RF2 rejected worker delivery records failure without changing UI lane");
        Check(!OnWorker(rejectedLane.ReconcileTerminalDelivery) &&
            rejectedLane.State.IsActive, "RF2 worker cannot reconcile lane state");
        Check(rejectedLane.ReconcileTerminalDelivery() && !rejectedLane.ReconcileTerminalDelivery() &&
            rejectedLane.State.Outcome == ToolRunStatus.CleanupUnconfirmed &&
            rejectedLane.WhenIdle.IsCompleted && !rejectedLane.CanStart,
            "RF2 exact owner reconciles once into terminal quarantine");
        Check(!rejectedLane.TryBegin(PhysicalOperationKind.OpenSta, "next", "top", out _),
            "RF2 failed delivery cannot reopen physical lane");

        using var queueLane = new PhysicalOperationLane();
        Check(queueLane.TryBegin(PhysicalOperationKind.Yosys, "queue", "top", out var queueTicket),
            "RF2 queue timeout starts");
        var queued = queueLane.TryCreateTerminalDelivery(queueTicket)!;
        Action? lateCallback = null;
        int lateCalls = 0;
        var queuedOutcome = await queued.DispatchAsync(callback => { lateCallback = callback; return true; },
            () => { lateCalls++; return true; }, TimeSpan.Zero);
        lateCallback!();
        lateCallback!();
        Check(queuedOutcome == PhysicalTerminalDeliveryOutcome.QueueDeadlineExpired && lateCalls == 0 &&
            queueLane.State.IsActive && !queueLane.CanStart,
            "RF2 expired queue revokes even duplicate late callbacks without releasing lane");
        Check(queueLane.ReconcileTerminalDelivery() && queueLane.State.Outcome == ToolRunStatus.CleanupUnconfirmed,
            "RF2 queue expiry reconciles on owner");

        using var successLane = new PhysicalOperationLane();
        Check(successLane.TryBegin(PhysicalOperationKind.Yosys, "success", "top", out var successTicket),
            "RF2 successful delivery starts");
        var successful = successLane.TryCreateTerminalDelivery(successTicket)!;
        Action? duplicateCallback = null;
        int successfulCalls = 0;
        bool reentrantBlocked = false;
        var successfulOutcome = await successful.DispatchAsync(callback =>
        {
            duplicateCallback = callback;
            callback();
            callback();
            return true;
        }, () =>
        {
            successfulCalls++;
            if (!successLane.TryBeginCleanup(successTicket) ||
                !successLane.TryComplete(successTicket, ToolRunStatus.CompletedUnqualified)) return false;
            reentrantBlocked = !successLane.CanStart &&
                !successLane.TryBegin(PhysicalOperationKind.OpenSta, "reentrant", "top", out _);
            return true;
        }, TimeSpan.Zero);
        Check(successfulOutcome == PhysicalTerminalDeliveryOutcome.Delivered && successfulCalls == 1 &&
            reentrantBlocked && successLane.CanStart && !successLane.HasTerminalDeliveryFailure,
            "RF2 successful terminal callback runs once; no replacement before receipt");
        Check(successLane.TryBegin(PhysicalOperationKind.OpenSta, "replacement", "top", out var replacementTicket),
            "RF2 replacement allowed only after successful delivery");
        duplicateCallback!();
        Check(successfulCalls == 1 && !successLane.ReconcileTerminalDelivery() &&
            successLane.State.RunId == replacementTicket.Epoch && successLane.State.IsActive,
            "RF2 late prior callback cannot mutate replacement");

        using var postCommitLane = new PhysicalOperationLane();
        Check(postCommitLane.TryBegin(PhysicalOperationKind.Yosys, "postcommit", "top", out var postCommitTicket),
            "RF2 postcommit presentation failure starts");
        var postCommit = postCommitLane.TryCreateTerminalDelivery(postCommitTicket)!;
        var postCommitOutcome = await postCommit.DispatchAsync(callback => { callback(); return true; }, () =>
        {
            if (!postCommitLane.TryBeginCleanup(postCommitTicket) ||
                !postCommitLane.TryComplete(postCommitTicket, ToolRunStatus.CompletedUnqualified)) return false;
            throw new InvalidOperationException("TEST-ONLY terminal presentation failure");
        }, TimeSpan.Zero);
        Check(postCommitOutcome == PhysicalTerminalDeliveryOutcome.CallbackFailed &&
            postCommitLane.State.Outcome == ToolRunStatus.CompletedUnqualified && !postCommitLane.CanStart,
            "RF2 postcommit failure blocks replacement before owner reconciliation");
        Check(postCommitLane.ReconcileTerminalDelivery() &&
            postCommitLane.State.Outcome == ToolRunStatus.CleanupUnconfirmed && !postCommitLane.CanStart,
            "RF2 exact completed ticket quarantined after presentation failure");

        using var wrongThreadLane = new PhysicalOperationLane();
        Check(wrongThreadLane.TryBegin(PhysicalOperationKind.Yosys, "thread", "top", out var threadTicket),
            "RF2 wrong-thread dispatcher starts");
        var wrongThread = wrongThreadLane.TryCreateTerminalDelivery(threadTicket)!;
        bool wrongThreadCallback = false;
        var wrongThreadOutcome = OnWorker(() => wrongThread.DispatchAsync(
            callback => { callback(); return true; },
            () => { wrongThreadCallback = true; return true; }, TimeSpan.Zero).GetAwaiter().GetResult());
        Check(wrongThreadOutcome == PhysicalTerminalDeliveryOutcome.WrongOwnerThread &&
            !wrongThreadCallback && wrongThreadLane.State.IsActive,
            "RF2 invalid inline worker dispatch cannot execute UI finalization");
        Check(wrongThreadLane.ReconcileTerminalDelivery() && wrongThreadLane.State.Outcome == ToolRunStatus.CleanupUnconfirmed,
            "RF2 wrong-thread receipt quarantined on owner");

        using var missingLane = new PhysicalOperationLane();
        Check(missingLane.TryBegin(PhysicalOperationKind.Yosys, "missing", "top", out var missingTicket),
            "RF2 missing dispatcher starts");
        var missing = missingLane.TryCreateTerminalDelivery(missingTicket)!;
        Check(await missing.DispatchAsync(null, () => true, TimeSpan.Zero) ==
            PhysicalTerminalDeliveryOutcome.DispatcherUnavailable, "RF2 missing dispatcher distinct");
        await missingLane.StopAsync();
        Check(missingLane.State.Outcome == ToolRunStatus.CleanupUnconfirmed && !missingLane.CanStart &&
            missingLane.WhenIdle.IsCompleted, "RF2 shutdown reconciles failed receipt without fake clean");

        using var throwLane = new PhysicalOperationLane();
        Check(throwLane.TryBegin(PhysicalOperationKind.Yosys, "throw", "top", out var throwTicket),
            "RF2 throwing dispatcher starts");
        var thrown = throwLane.TryCreateTerminalDelivery(throwTicket)!;
        Check(await thrown.DispatchAsync(_ => throw new InvalidOperationException("TEST-ONLY enqueue"),
            () => true, TimeSpan.Zero) == PhysicalTerminalDeliveryOutcome.DispatcherFailed &&
            throwLane.ReconcileTerminalDelivery(), "RF2 throwing enqueue recorded and quarantined");

        using var retiredLane = new PhysicalOperationLane();
        Check(retiredLane.TryBegin(PhysicalOperationKind.Yosys, "retired", "top", out var retiredTicket),
            "RF2 retired owner starts");
        var retired = retiredLane.TryCreateTerminalDelivery(retiredTicket)!;
        retiredLane.Dispose();
        Check(await retired.DispatchAsync(callback => { callback(); return true; },
            () => retiredLane.TryBeginCleanup(retiredTicket), TimeSpan.Zero) ==
            PhysicalTerminalDeliveryOutcome.CallbackRefused &&
            !retiredLane.ReconcileTerminalDelivery() && !retiredLane.CanStart,
            "RF2 retired owner refuses callback without resurrecting state");
        return checks;
    }
}
