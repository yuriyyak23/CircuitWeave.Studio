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
        Check(!ManifestWatchPolicy.IsCurrentNotification(true, identity, 4, 3,
                acceptedSession, "project-a", 7, manifest),
            "queued callback from an earlier watch generation is ignored");
        Check(!ManifestWatchPolicy.IsCurrentNotification(true, identity, 3, 3,
                replacementSession, "project-a", 7, manifest),
            "notification from a replaced accepted session is ignored");
        Check(!ManifestWatchPolicy.IsCurrentNotification(true, identity, 3, 3,
                acceptedSession, "project-a", 8, manifest),
            "notification from an earlier accepted revision is ignored");
        Check(!ManifestWatchPolicy.IsCurrentNotification(true, identity, 3, 3,
                acceptedSession, "project-a", 7, replacementManifest),
            "notification from another manifest path is ignored");
        return checks;
    }
}
