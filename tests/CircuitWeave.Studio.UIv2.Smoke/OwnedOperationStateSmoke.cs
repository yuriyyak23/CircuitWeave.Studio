using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Import;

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
