using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Services;

internal static class OwnedOperationStateSmoke
{
    internal static async Task<int> RunAsync()
    {
        int count = 0;
        void Check(bool value, string name)
        {
            count++;
            if (!value) throw new InvalidOperationException("Owned operation smoke: " + name);
        }
        var root = new OwnedOperationGroup();
        Check(root.WhenIdle.IsCompleted && !root.IsStopping, "initial idle");
        using var import = root.TryEnter("import", exclusive: true)!;
        Check(import is not null && root.IsActive("import") && !root.WhenIdle.IsCompleted, "import owns lifetime");
        Check(root.TryEnter("import", exclusive: true) is null, "duplicate import refused before picker");
        using var first = root.TryEnter("load")!;
        using var second = root.TryEnter("load")!;
        Check(first is not null && second is not null && root.IsActive("load"), "superseded loads both tracked");
        first.Dispose();
        Check(root.IsActive("load") && !root.WhenIdle.IsCompleted, "stale return cannot release replacement");
        var child = new OwnedOperationGroup();
        using var producer = child.TryEnter("action", exclusive: true)!;
        using var registration = import.Token.Register(child.RequestStop);
        Task drain = root.StopAsync();
        Check(root.IsStopping && import.Token.IsCancellationRequested && producer.Token.IsCancellationRequested,
            "root stop propagates to child");
        Check(!drain.IsCompleted && root.TryEnter("another") is null, "root blocks starts and retains pending tasks");
        Check(child.TryEnter("action", exclusive: true) is null && !child.WhenIdle.IsCompleted, "child retains pending producer");
        second.Dispose();
        Check(!drain.IsCompleted, "root waits for dialog after loads return");
        child.ReportCleanupUnconfirmed();
        producer.Dispose();
        await child.WhenIdle;
        Check(child.CleanupUnconfirmed && !drain.IsCompleted, "child cleanup refusal retained before dialog return");
        root.ReportCleanupUnconfirmed();
        import.Dispose();
        await drain;
        Check(root.CleanupUnconfirmed && root.WhenIdle.IsCompleted && root.StopAsync().IsCompleted, "root terminal with uncertainty");
        import.Dispose();
        Check(root.TryEnter("import") is null, "duplicate dispose does not reopen admission");

        var again = new OwnedOperationGroup();
        var action = again.TryEnter("action", exclusive: true)!;
        action.Dispose();
        Check(again.WhenIdle.IsCompleted && !again.IsActive("action"), "normal completion releases");
        using var replacement = again.TryEnter("action", exclusive: true)!;
        action.Dispose();
        Check(!again.WhenIdle.IsCompleted && again.IsActive("action"), "old lease cannot release new action");
        replacement.Dispose();
        await again.StopAsync();

        var callbackFailure = new OwnedOperationGroup();
        using var held = callbackFailure.TryEnter("producer")!;
        bool remainingCallbackRan = false;
        using var failureRegistration = held.Token.Register(() =>
            throw new InvalidOperationException("TEST-ONLY owned cancellation callback failure"));
        using var remainingRegistration = held.Token.Register(() => remainingCallbackRan = true);
        Task failedDrain = callbackFailure.StopAsync();
        Check(remainingCallbackRan && callbackFailure.CancellationCallbackFailure is AggregateException &&
            callbackFailure.CancellationFailureScopes.SequenceEqual(["producer"], StringComparer.Ordinal) &&
            callbackFailure.CleanupUnconfirmed && held.Token.IsCancellationRequested && !failedDrain.IsCompleted,
            "throwing cancellation callback records owner scope while remaining callbacks and active owner are preserved");
        Task duplicateDrain = callbackFailure.StopAsync();
        Check(!failedDrain.IsCompleted && !duplicateDrain.IsCompleted,
            "duplicate stop does not claim an active producer returned");
        held.Dispose();
        await failedDrain;
        await duplicateDrain;
        Check(failedDrain.IsCompletedSuccessfully && duplicateDrain.IsCompletedSuccessfully &&
            callbackFailure.CleanupUnconfirmed && callbackFailure.IsStopping,
            "failed cancellation still drains only after actual lease return with uncertainty retained");

        var reentrant = new OwnedOperationGroup();
        using var synchronous = reentrant.TryEnter("sync")!;
        using var onStop = synchronous.Token.Register(synchronous.Dispose);
        await reentrant.StopAsync();
        Check(reentrant.WhenIdle.IsCompleted && reentrant.IsStopping, "synchronous cancellation completion safe");

        // Cancellation callbacks are synchronous and run in LIFO order.
        // The last lease may return before an earlier registration faults.
        var reentrantFailure = new OwnedOperationGroup();
        using var drainingLease = reentrantFailure.TryEnter("capture")!;
        Task originalIdle = reentrantFailure.WhenIdle;
        Task? nestedDrain = null;
        bool releaseObservedPending = false, faultObservedPending = false;
        using var laterFault = drainingLease.Token.Register(() =>
        {
            faultObservedPending = !reentrantFailure.WhenIdle.IsCompleted &&
                nestedDrain is { IsCompleted: false } && !originalIdle.IsCompleted;
            throw new InvalidOperationException("TEST-ONLY failure after final lease return");
        });
        using var releaseFirst = drainingLease.Token.Register(() =>
        {
            drainingLease.Dispose();
            nestedDrain = reentrantFailure.StopAsync();
            releaseObservedPending = !reentrantFailure.IsActive("capture") &&
                !reentrantFailure.WhenIdle.IsCompleted && !nestedDrain.IsCompleted &&
                reentrantFailure.TryEnter("new") is null;
        });
        Task outerDrain = reentrantFailure.StopAsync();
        Check(releaseObservedPending && faultObservedPending,
            "last lease return and reentrant StopAsync cannot complete drain inside callbacks");
        Check(ReferenceEquals(originalIdle, outerDrain) && ReferenceEquals(nestedDrain, outerDrain) &&
            outerDrain.IsCompletedSuccessfully && reentrantFailure.CleanupUnconfirmed &&
            reentrantFailure.CancellationCallbackFailure is AggregateException &&
            reentrantFailure.CancellationFailureScopes.SequenceEqual(["capture"], StringComparer.Ordinal),
            "drain completes after callback fault with original scope and uncertainty retained");

        // A released lease may still have a live cancellation registration.
        // Stopping a previously idle group must publish a new pending barrier.
        var idleWithRegistration = new OwnedOperationGroup();
        using var released = idleWithRegistration.TryEnter("released")!;
        Task? idleNestedDrain = null;
        bool idleCallbackPending = false;
        using var idleRegistration = released.Token.Register(() =>
        {
            idleNestedDrain = idleWithRegistration.StopAsync();
            idleCallbackPending = !idleNestedDrain.IsCompleted &&
                !idleWithRegistration.WhenIdle.IsCompleted;
            throw new InvalidOperationException("TEST-ONLY idle cancellation callback fault");
        });
        released.Dispose();
        Task priorIdle = idleWithRegistration.WhenIdle;
        Check(priorIdle.IsCompletedSuccessfully, "ordinary idle before stop remains completed");
        Task idleDrain = idleWithRegistration.StopAsync();
        Check(idleCallbackPending && !ReferenceEquals(priorIdle, idleDrain) &&
            ReferenceEquals(idleNestedDrain, idleDrain) && idleDrain.IsCompletedSuccessfully &&
            idleWithRegistration.CleanupUnconfirmed &&
            idleWithRegistration.CancellationCallbackFailure is AggregateException &&
            idleWithRegistration.CancellationFailureScopes.Count == 0,
            "idle stop waits for retained callbacks without inventing an active scope");

        // TEST-ONLY aggregate owner stops: no native window or provider execution.
        var attempted = new List<string>();
        var pendingOwner = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ownerThread = Environment.CurrentManagedThreadId;
        bool ownerAffinity = true;
        Task Record(string name, Func<Task> stop)
        {
            ownerAffinity &= Environment.CurrentManagedThreadId == ownerThread;
            attempted.Add(name);
            return stop();
        }
        ShutdownDrainResult bounded = await ShutdownDrain.RunAsync(
        [
            ("throw", () => Record("throw", () => throw new InvalidOperationException("TEST-ONLY stop failure"))),
            ("pending", () => Record("pending", () => pendingOwner.Task)),
            ("faulted", () => Record("faulted", () => Task.FromException(new IOException("TEST-ONLY fault")))),
            ("cancelled", () => Record("cancelled", () => Task.FromCanceled(new CancellationToken(true)))),
            ("last", () => Record("last", () => Task.CompletedTask))
        ], TimeSpan.Zero);
        Check(ownerAffinity && attempted.SequenceEqual(["throw", "pending", "faulted", "cancelled", "last"]),
            "RF2 all independent stops attempted on owner thread despite earlier faults");
        Check(bounded.DeadlineExpired && !bounded.AllReturned &&
            bounded.FailedScopes.SequenceEqual(["throw", "faulted", "cancelled"]) &&
            bounded.PendingScopes.SequenceEqual(["pending"]),
            "RF2 deadline retains distinct failed and pending owners");
        Check(!pendingOwner.Task.IsCompleted, "RF2 deadline does not release the pending owner");
        pendingOwner.SetException(new IOException("TEST-ONLY late provider failure"));
        Check(!bounded.AllReturned && bounded.PendingScopes.SequenceEqual(["pending"]),
            "RF2 late fault cannot convert deadline into confirmed return");
        var gateOwner = new OwnedOperationGroup();
        using var stillOwned = gateOwner.TryEnter("pending-import")!;
        ShutdownDrainResult heldDrain = await ShutdownDrain.RunAsync(
            [("root", gateOwner.StopAsync)], TimeSpan.Zero);
        Check(heldDrain.DeadlineExpired && !heldDrain.AllReturned &&
            gateOwner.IsStopping && gateOwner.TryEnter("conflict") is null && !gateOwner.WhenIdle.IsCompleted,
            "RF2 timed-out group retains custody and blocks conflicting starts");
        stillOwned.Dispose();
        await gateOwner.WhenIdle;
        Check(!heldDrain.AllReturned && gateOwner.IsStopping && gateOwner.TryEnter("retry") is null,
            "RF2 late lease return cannot reopen a stopped owner or change recorded deadline");
        ShutdownDrainResult clean = await ShutdownDrain.RunAsync(
            [("a", ShutdownDrain.Synchronous(() => attempted.Add("a"))),
             ("b", () => Task.CompletedTask)], TimeSpan.Zero);
        Check(clean.AllReturned && !clean.DeadlineExpired && clean.FailedScopes.Count == 0 &&
            clean.PendingScopes.Count == 0 && attempted.Last() == "a",
            "RF2 completed stops are distinguished from timeout");
        ShutdownDrainResult refused = await ShutdownDrain.RunAsync(
            [("failed", () => Task.FromException(new InvalidOperationException("TEST-ONLY"))),
             ("returned", () => Task.CompletedTask)], TimeSpan.Zero);
        Check(!refused.AllReturned && !refused.DeadlineExpired && refused.FailedScopes.SequenceEqual(["failed"]),
            "RF2 completed fault is not a timeout or successful drain");

        // TEST-ONLY gate shutdown: the real gate records callback failures
        // rather than throwing during ordinary supersession. Shutdown must
        // retire admission and surface both current and historical failures.
        using var priorGate = new ProjectLoadGate();
        OperationTicket priorTicket = priorGate.Begin();
        using var priorFailure = priorTicket.Token.Register(() =>
            throw new InvalidOperationException("TEST-ONLY prior gate callback"));
        priorGate.Cancel();
        var priorObservation = priorGate.LastCancellationCallbackFailure;
        OperationTicket replacementGateTicket = priorGate.Begin();
        Check(priorObservation is { Scope: "supersede" } &&
            priorObservation.Epoch == priorTicket.Epoch &&
            priorGate.IsCurrent(replacementGateTicket),
            "RF2 ordinary gate replacement preserves prior failure and remains usable");
        using var currentGate = new ProjectLoadGate();
        OperationTicket currentTicket = currentGate.Begin();
        bool callbackSawRetired = false, callbackBeginRefused = false;
        using var currentFailure = currentTicket.Token.Register(() =>
        {
            callbackSawRetired = !currentGate.Owns(currentTicket) && !currentGate.IsCurrent(currentTicket);
            try { currentGate.Begin(); }
            catch (ObjectDisposedException) { callbackBeginRefused = true; }
            throw new InvalidOperationException("TEST-ONLY current gate callback");
        });
        using var cleanGate = new ProjectLoadGate();
        OperationTicket cleanTicket = cleanGate.Begin();
        bool cleanCancellation = false;
        using var cleanRegistration = cleanTicket.Token.Register(() => cleanCancellation = true);

        ShutdownDrainResult gateShutdown = await ShutdownDrain.RunAsync(
        [
            ("prior gate", ShutdownDrain.Synchronous(priorGate.StopForShutdown)),
            ("current gate", ShutdownDrain.Synchronous(currentGate.StopForShutdown)),
            ("clean gate", ShutdownDrain.Synchronous(cleanGate.StopForShutdown))
        ], TimeSpan.Zero);
        Check(!gateShutdown.AllReturned && !gateShutdown.DeadlineExpired &&
            gateShutdown.FailedScopes.SequenceEqual(["prior gate", "current gate"]) &&
            gateShutdown.PendingScopes.Count == 0,
            "RF2 drain records historical and current gate failures but still attempts clean gate");
        Check(ReferenceEquals(priorGate.LastCancellationCallbackFailure, priorObservation) &&
            replacementGateTicket.Token.IsCancellationRequested && !priorGate.Owns(replacementGateTicket),
            "RF2 clean replacement cancellation cannot erase historical gate uncertainty");
        Check(callbackSawRetired && callbackBeginRefused &&
            currentGate.LastCancellationCallbackFailure is { Scope: "dispose" } &&
            currentGate.LastCancellationCallbackFailure.Epoch == currentTicket.Epoch,
            "RF2 stop revokes gate before throwing or reentrant callback");
        Check(cleanCancellation && cleanTicket.Token.IsCancellationRequested &&
            !cleanGate.Owns(cleanTicket) && cleanGate.LastCancellationCallbackFailure is null,
            "RF2 independent clean gate is stopped after earlier failures");
        bool lateApplied = false;
        Check(!priorGate.TryApply(replacementGateTicket, () => lateApplied = true) &&
            !currentGate.TryApply(currentTicket, () => lateApplied = true) &&
            !cleanGate.TryApply(cleanTicket, () => lateApplied = true) && !lateApplied,
            "RF2 stopped gates reject late delivery");
        bool cleanBeginRefused = false;
        try { cleanGate.Begin(); }
        catch (ObjectDisposedException) { cleanBeginRefused = true; }
        Check(cleanBeginRefused, "RF2 shutdown cannot reopen clean gate");
        ShutdownDrainResult repeatGateShutdown = await ShutdownDrain.RunAsync(
        [
            ("prior gate", ShutdownDrain.Synchronous(priorGate.StopForShutdown)),
            ("current gate", ShutdownDrain.Synchronous(currentGate.StopForShutdown)),
            ("clean gate", ShutdownDrain.Synchronous(cleanGate.StopForShutdown))
        ], TimeSpan.Zero);
        Check(!repeatGateShutdown.AllReturned &&
            repeatGateShutdown.FailedScopes.SequenceEqual(gateShutdown.FailedScopes) &&
            repeatGateShutdown.PendingScopes.Count == 0,
            "RF2 repeated shutdown never erases retained cancellation failures");
        using var emptyGate = new ProjectLoadGate();
        ShutdownDrainResult emptyGateShutdown = await ShutdownDrain.RunAsync(
            [("empty", ShutdownDrain.Synchronous(emptyGate.StopForShutdown))], TimeSpan.Zero);
        Check(emptyGateShutdown.AllReturned && emptyGate.LastCancellationCallbackFailure is null,
            "RF2 unused gate stop does not invent a failure");

        // Final dispatch is a separate outcome, not proof of window exit or
        // cleanup. None of the rejected cases may invoke Close inline.
        var closeQueue = new Queue<Action>();
        int closeCalls = 0;
        var closeFailures = new List<Exception>();
        void CloseWindow() => closeCalls++;
        bool EnqueueClose(Action callback) { closeQueue.Enqueue(callback); return true; }
        Check(ShutdownCloseDelivery.TrySchedule(EnqueueClose, CloseWindow, closeFailures.Add,
            out var queuedError) && queuedError is null && closeQueue.Count == 1 && closeCalls == 0,
            "accepted final enqueue does not imply window closed");
        closeQueue.Dequeue()();
        Check(closeCalls == 1 && closeFailures.Count == 0, "accepted callback invokes close once");

        Check(!ShutdownCloseDelivery.TrySchedule(null, CloseWindow, closeFailures.Add, out var missingError) &&
            missingError is null && closeCalls == 1, "missing dispatcher refuses without inline close");
        Check(!ShutdownCloseDelivery.TrySchedule(EnqueueClose, null, closeFailures.Add, out var targetError) &&
            targetError is null && closeQueue.Count == 0, "missing native target never queues close");
        Check(!ShutdownCloseDelivery.TrySchedule(_ => false, CloseWindow, closeFailures.Add, out var rejectedError) &&
            rejectedError is null && closeCalls == 1 && closeFailures.Count == 0,
            "rejected final enqueue preserves explicit failure without inline close");

        var dispatchFault = new InvalidOperationException("TEST-ONLY final dispatcher failure");
        Check(!ShutdownCloseDelivery.TrySchedule(_ => throw dispatchFault, CloseWindow, closeFailures.Add,
            out var thrownError) && ReferenceEquals(thrownError, dispatchFault) && closeCalls == 1,
            "throwing final enqueue preserves diagnostic and does not close inline");

        var closeFault = new InvalidOperationException("TEST-ONLY deferred close failure");
        Check(ShutdownCloseDelivery.TrySchedule(EnqueueClose, () => throw closeFault, closeFailures.Add,
            out var deferredError) && deferredError is null && closeFailures.Count == 0,
            "queued close failure is not an enqueue failure");
        closeQueue.Dequeue()();
        Check(closeFailures.Count == 1 && ReferenceEquals(closeFailures[0], closeFault),
            "deferred native close exception is delivered to its owner");
        Check(root.CleanupUnconfirmed && root.IsStopping && root.TryEnter("retry") is null &&
            !again.CleanupUnconfirmed && again.IsStopping && again.TryEnter("retry") is null,
            "close delivery cannot alter cleanup disposition or reopen operation admission");

        using var lateCancel = new CancellationTokenSource();
        bool kept = false;
        bool accepted = await CSharpHlsPublicationHandoff.OpenAndKeepAsync(_ =>
        {
            lateCancel.Cancel();
            return Task.FromResult(true);
        }, lateCancel.Token, () => kept = true);
        Check(accepted && kept, "late cancellation cannot revoke committed publication custody");
        bool refusedKept = false;
        Check(!await CSharpHlsPublicationHandoff.OpenAndKeepAsync(_ => Task.FromResult(false),
            CancellationToken.None, () => refusedKept = true) && !refusedKept,
            "refused publication not retained");
        return count;
    }
}
