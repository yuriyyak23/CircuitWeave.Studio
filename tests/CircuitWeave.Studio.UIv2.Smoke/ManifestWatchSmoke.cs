using CircuitWeave.Studio.UIv2.State;

internal static class ManifestWatchSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool value, string message)
        {
            checks++;
            if (!value) throw new InvalidOperationException("Manifest watch smoke: " + message);
        }

        object acceptedSession = new();
        object replacementSession = new();
        string manifest = Path.Combine(Path.GetTempPath(), "accepted", "studio.project.json");
        string replacementManifest = Path.Combine(Path.GetTempPath(), "replacement", "studio.project.json");
        var identity = new ManifestWatchIdentity(acceptedSession, "project-a", 7, manifest);

        Check(!ManifestWatchPolicy.IsCurrentNotification(false, identity, 3, 3,
                acceptedSession, "project-a", 7, manifest),
            "watch notifications are ignored while opt-in is disabled");
        Check(ManifestWatchPolicy.IsCurrentNotification(true, identity, 3, 3,
                acceptedSession, "project-a", 7, manifest),
            "enabled notification is accepted for the exact session, revision and manifest");
        ManifestWatchSignalOutcome currentFault = ManifestWatchPolicy.EvaluateSignal(true,
            identity, 3, 3, acceptedSession, "project-a", 7, manifest);
        Check(currentFault.IsCurrent && currentFault.MarkStale && currentFault.StopMonitoring &&
            currentFault.RetainAcceptedSnapshot && !currentFault.RequestReload,
            "current watcher fault marks the accepted snapshot stale, stops monitoring, and never reloads it");
        var dispatchQueue = new Queue<Action>();
        bool watchEnabled = true;
        bool acceptedIsStale = false;
        int reloadRequests = 0;
        object lastGoodSession = acceptedSession;
        ManifestWatchContext currentContext = new(true, identity, 3, acceptedSession,
            "project-a", 7, manifest);
        ManifestWatchSignalRouter.Dispatch(dispatchQueue.Enqueue, () => currentContext,
            (outcome, fault) =>
            {
                if (outcome.StopMonitoring) watchEnabled = false;
                if (outcome.MarkStale) acceptedIsStale = true;
                if (outcome.RequestReload) reloadRequests++;
                Check(fault, "fault route preserves fault classification through dispatcher");
            }, identity, 3, fault: true);
        Check(dispatchQueue.Count == 1 && watchEnabled && !acceptedIsStale && reloadRequests == 0,
            "watcher callback is queued before UI state is changed");
        dispatchQueue.Dequeue()();
        Check(!watchEnabled && acceptedIsStale && ReferenceEquals(lastGoodSession, acceptedSession) &&
            reloadRequests == 0,
            "dispatched current fault disables the watch, retains last-good and does not reload");

        bool replacementWatchEnabled = true;
        bool replacementStale = false;
        currentContext = new(true, identity, 4, replacementSession, "project-a", 8, manifest);
        ManifestWatchSignalRouter.Dispatch(dispatchQueue.Enqueue, () => currentContext,
            (outcome, _) =>
            {
                if (outcome.StopMonitoring) replacementWatchEnabled = false;
                if (outcome.MarkStale) replacementStale = true;
            }, identity, 3, fault: true);
        dispatchQueue.Dequeue()();
        Check(replacementWatchEnabled && !replacementStale &&
            ReferenceEquals(lastGoodSession, acceptedSession),
            "queued old fault is rechecked at dispatch and cannot stale or stop a replacement");
        Check(!ManifestWatchPolicy.IsCurrentNotification(true, identity, 4, 3,
                acceptedSession, "project-a", 7, manifest),
            "queued callback from an earlier watch generation is ignored");
        ManifestWatchSignalOutcome obsoleteFault = ManifestWatchPolicy.EvaluateSignal(true,
            identity, 4, 3, acceptedSession, "project-a", 7, manifest);
        Check(!obsoleteFault.IsCurrent && !obsoleteFault.MarkStale &&
            !obsoleteFault.StopMonitoring && obsoleteFault.RetainAcceptedSnapshot &&
            !obsoleteFault.RequestReload,
            "obsolete watcher fault cannot change accepted state or request reload");
        Check(!ManifestWatchPolicy.IsCurrentNotification(true, identity, 3, 3,
                replacementSession, "project-a", 7, manifest),
            "notification from a replaced accepted session is ignored");
        ManifestWatchSignalOutcome replacedSessionFault = ManifestWatchPolicy.EvaluateSignal(true,
            identity, 3, 3, replacementSession, "project-a", 7, manifest);
        Check(!replacedSessionFault.IsCurrent && !replacedSessionFault.MarkStale &&
            !replacedSessionFault.StopMonitoring && replacedSessionFault.RetainAcceptedSnapshot &&
            !replacedSessionFault.RequestReload,
            "fault from a replaced session leaves the replacement and its watcher untouched");
        Check(!ManifestWatchPolicy.IsCurrentNotification(true, identity, 3, 3,
                acceptedSession, "project-a", 8, manifest),
            "notification from an earlier accepted revision is ignored");
        Check(!ManifestWatchPolicy.IsCurrentNotification(true, identity, 3, 3,
                acceptedSession, "project-a", 7, replacementManifest),
            "notification from another manifest path is ignored");
        ManifestWatchSignalOutcome wrongPathFault = ManifestWatchPolicy.EvaluateSignal(true,
            identity, 3, 3, acceptedSession, "project-a", 7, replacementManifest);
        Check(!wrongPathFault.IsCurrent && !wrongPathFault.MarkStale &&
            !wrongPathFault.StopMonitoring && wrongPathFault.RetainAcceptedSnapshot &&
            !wrongPathFault.RequestReload,
            "fault from another manifest path is ignored without replacing the accepted snapshot");
        return checks;
    }
}
