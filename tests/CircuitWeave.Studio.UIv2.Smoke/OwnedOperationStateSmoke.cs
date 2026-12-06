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

        var reentrant = new OwnedOperationGroup();
        using var synchronous = reentrant.TryEnter("sync")!;
        using var onStop = synchronous.Token.Register(synchronous.Dispose);
        await reentrant.StopAsync();
        Check(reentrant.WhenIdle.IsCompleted && reentrant.IsStopping, "synchronous cancellation completion safe");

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
