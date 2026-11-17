using CircuitWeave.Studio.UIv2.Navigation;

internal static class DocumentNavigationSmoke
{
    // UI-only synthetic tests: no published hardware, proof or external tools.
    public static int Run()
    {
        int count = 0;
        void Check(bool condition, string caseName)
        {
            count++;
            if (!condition) throw new InvalidOperationException("UXV2-DOCS smoke: " + caseName);
        }

        DocumentWorkspace docs = DocumentWorkspace.Initial;
        Check(docs.Active == WorkbenchView.Overview && docs.Tabs.Count == 1 &&
            docs.Mru.SequenceEqual([WorkbenchView.Overview]) &&
            docs.KeyFor(WorkbenchView.Overview)!.IsCurrent(null, 0),
            "Overview is permanent and initial tab key is unscoped");
        Check(docs.Cycle().Equals(docs) && docs.Close(WorkbenchView.Overview).Equals(docs),
            "single Overview tab cannot be closed or cycled");
        Check(docs.Open((WorkbenchView)999).Equals(docs), "unknown stage rejected");
        Check(docs.KeyFor(WorkbenchView.Rtl) is null, "closed stage has no tab key");

        docs = docs.Open(WorkbenchView.Sources).Open(WorkbenchView.Hwir).Open(WorkbenchView.Rtl);
        Check(docs.Tabs.Count == 4 && docs.Active == WorkbenchView.Rtl,
            "open three unique stage tabs");
        Check(docs.Mru.SequenceEqual([WorkbenchView.Rtl, WorkbenchView.Hwir,
            WorkbenchView.Sources, WorkbenchView.Overview]), "MRU initial order");
        Check(docs.Open(WorkbenchView.Hwir).Tabs.Count == 4, "reopening stage reuses tab");
        docs = docs.Activate(WorkbenchView.Hwir);
        Check(docs.Active == WorkbenchView.Hwir && docs.PreviousDocument().Active ==
            WorkbenchView.Rtl, "most recent other tab");
        Check(docs.Cycle().Active == WorkbenchView.Rtl &&
            docs.Cycle(reverse: true).Active == WorkbenchView.Sources,
            "forward/back native tab order");
        Check(docs.Activate(WorkbenchView.Overview).Cycle(reverse: true).Active ==
            WorkbenchView.Rtl, "reverse cycle wraps");
        Check(docs.Back().Active == WorkbenchView.Rtl &&
            docs.Back().Forward().Active == WorkbenchView.Hwir,
            "back/forward history and current tabs");
        Check(docs.Back().Activate(WorkbenchView.Sources).ForwardHistory.Count == 0,
            "new manual navigation clears forward chain");

        docs = docs.Activate(WorkbenchView.Sources).Activate(WorkbenchView.Hwir)
            .Activate(WorkbenchView.Sources);
        docs = docs.Close(WorkbenchView.Sources);
        Check(docs.Active == WorkbenchView.Hwir && docs.Tabs.Count == 3,
            "closing active selects MRU, not last opened tab");
        Check(docs.Mru.All(docs.Tabs.Contains) &&
            docs.BackHistory.All(docs.Tabs.Contains) &&
            docs.ForwardHistory.All(docs.Tabs.Contains),
            "closing tab evicts all navigation histories");
        Check(docs.Activate(WorkbenchView.Sources).Equals(docs),
            "closed stage cannot be activated by stale callback");

        for (int i = 0; i < 100; i++)
            docs = docs.Activate(i % 2 == 0 ? WorkbenchView.Rtl : WorkbenchView.Hwir);
        Check(docs.BackHistory.Count <= DocumentWorkspace.MaxHistory &&
            docs.Mru.Count <= docs.Tabs.Count, "histories bounded after repeated transitions");
        var previouslyOpenKey = docs.KeyFor(WorkbenchView.Rtl)!;
        var oldRevision = docs.Revision;
        docs = docs.NewSnapshot("accepted-project");
        Check(docs.ProjectId == "accepted-project" &&
            docs.Revision == oldRevision + 1 &&
            docs.Tabs.SequenceEqual([WorkbenchView.Overview]) &&
            docs.Mru.SequenceEqual([WorkbenchView.Overview]) &&
            docs.BackHistory.Count == 0 && docs.ForwardHistory.Count == 0,
            "new accepted publication clears tabs and history");
        Check(!previouslyOpenKey.IsCurrent(docs.ProjectId, docs.Revision) &&
            docs.KeyFor(WorkbenchView.Rtl) is null,
            "previous revision tab cannot become current");
        Check(docs.KeyFor(WorkbenchView.Overview)!.IsCurrent("accepted-project", 1) &&
            !docs.KeyFor(WorkbenchView.Overview)!.IsCurrent("other-project", 1),
            "tab identity includes exact project ID and revision");

        Check(DocumentShortcutResolver.Resolve("O", true, false, false) ==
            DocumentShortcut.OpenPublication, "Ctrl+O");
        Check(DocumentShortcutResolver.Resolve("W", true, false, false) ==
            DocumentShortcut.CloseActive, "Ctrl+W");
        Check(DocumentShortcutResolver.Resolve("Tab", true, false, false) ==
            DocumentShortcut.NextTab, "Ctrl+Tab");
        Check(DocumentShortcutResolver.Resolve("Tab", true, true, false) ==
            DocumentShortcut.PreviousTab, "Ctrl+Shift+Tab");
        Check(DocumentShortcutResolver.Resolve("Left", false, false, true) ==
            DocumentShortcut.Back && DocumentShortcutResolver.Resolve("Right", false, false, true) ==
            DocumentShortcut.Forward, "Alt+Left/Right");
        Check(DocumentShortcutResolver.Resolve("F12", false, false, false) ==
            DocumentShortcut.None && DocumentShortcutResolver.Resolve("F", true, false, false) ==
            DocumentShortcut.None, "unsupported F12 and Find cannot imply mapping");
        Check(DocumentShortcutResolver.Resolve("Tab", true, false, true) ==
            DocumentShortcut.None && DocumentShortcutResolver.Resolve("O", true, true, false) ==
            DocumentShortcut.None, "unsupported modifier combinations ignored");
        return count;
    }
}
