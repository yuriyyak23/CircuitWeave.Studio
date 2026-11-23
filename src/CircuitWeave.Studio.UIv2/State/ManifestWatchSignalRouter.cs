namespace CircuitWeave.Studio.UIv2.State;

public sealed record ManifestWatchContext(
    bool Enabled, ManifestWatchIdentity? Identity, long Generation,
    object? Session, string? ProjectId, long Revision, string? ManifestPath);

/// <summary>Routes watcher callbacks to the UI thread and rechecks accepted identity at delivery time.</summary>
public static class ManifestWatchSignalRouter
{
    public static void Dispatch(Action<Action> enqueue, Func<ManifestWatchContext> readCurrent,
        Action<ManifestWatchSignalOutcome, bool> apply, ManifestWatchIdentity identity,
        long generation, bool fault)
    {
        ArgumentNullException.ThrowIfNull(enqueue);
        ArgumentNullException.ThrowIfNull(readCurrent);
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(identity);

        enqueue(() =>
        {
            ManifestWatchContext current = readCurrent();
            ManifestWatchSignalOutcome outcome = ManifestWatchPolicy.EvaluateSignal(
                current.Enabled, current.Identity, current.Generation, generation,
                current.Session, current.ProjectId, current.Revision, current.ManifestPath);
            if (!outcome.IsCurrent || !outcome.RetainAcceptedSnapshot || outcome.RequestReload ||
                !ReferenceEquals(current.Identity, identity)) return;
            apply(outcome, fault);
        });
    }
}
