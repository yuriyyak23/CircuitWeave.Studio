namespace CircuitWeave.Studio.UIv2.State;

public sealed record ManifestWatchSignalOutcome(
    bool IsCurrent, bool MarkStale, bool StopMonitoring,
    bool RetainAcceptedSnapshot, bool RequestReload);

/// <summary>Only a live opt-in watch for the current accepted revision may report staleness.</summary>
public static class ManifestWatchPolicy
{
    public static bool IsCurrentNotification(bool enabled, ManifestWatchIdentity? watched,
        long currentGeneration, long signalGeneration, object? currentSession,
        string? currentProjectId, long currentRevision, string? currentManifestPath) =>
        enabled && watched is not null && currentGeneration == signalGeneration &&
        watched.Matches(currentSession, currentProjectId, currentRevision, currentManifestPath);

    public static ManifestWatchSignalOutcome EvaluateSignal(bool enabled,
        ManifestWatchIdentity? watched, long currentGeneration, long signalGeneration,
        object? currentSession, string? currentProjectId, long currentRevision,
        string? currentManifestPath)
    {
        bool current = IsCurrentNotification(enabled, watched, currentGeneration,
            signalGeneration, currentSession, currentProjectId, currentRevision,
            currentManifestPath);
        return current
            ? new(true, true, true, true, false)
            : new(false, false, false, true, false);
    }
}
