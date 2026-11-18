using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.State;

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
            "explicit visual-order cycle (keyboard Ctrl+Tab remains MRU)");
        Check(docs.CycleRecent().Active == WorkbenchView.Rtl,
            "native Ctrl+Tab retains master MRU semantics");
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

        Check(WorkspaceShortcutIndex.Resolve("O", true, false, false) ==
            WorkspaceShortcut.OpenPublication, "Ctrl+O");
        Check(WorkspaceShortcutIndex.Resolve("W", true, false, false) ==
            WorkspaceShortcut.CloseActive, "Ctrl+W");
        Check(WorkspaceShortcutIndex.Resolve("Tab", true, false, false) ==
            WorkspaceShortcut.NextRecent, "Ctrl+Tab");
        Check(WorkspaceShortcutIndex.Resolve("Tab", true, true, false) ==
            WorkspaceShortcut.PreviousRecent, "Ctrl+Shift+Tab");
        Check(WorkspaceShortcutIndex.Resolve("Left", false, false, true) ==
            WorkspaceShortcut.Back && WorkspaceShortcutIndex.Resolve("Right", false, false, true) ==
            WorkspaceShortcut.Forward, "Alt+Left/Right");
        Check(WorkspaceShortcutIndex.Resolve("F12", false, false, false) ==
            WorkspaceShortcut.None && WorkspaceShortcutIndex.Resolve("F", true, false, false) ==
            WorkspaceShortcut.None, "unsupported F12 and Find cannot imply mapping");
        Check(WorkspaceShortcutIndex.Resolve("Tab", true, false, true) ==
            WorkspaceShortcut.None && WorkspaceShortcutIndex.Resolve("O", true, true, false) ==
            WorkspaceShortcut.None, "unsupported modifier combinations ignored");
        Check(WorkspaceShortcutIndex.Resolve("P", true, false, false) ==
            WorkspaceShortcut.QuickOpen &&
            WorkspaceShortcutIndex.Resolve("P", true, true, false) ==
            WorkspaceShortcut.CommandPalette,
            "merged native quick open and command palette retained");
        UiLayoutState layout = new(InspectorVisible: true, OutputVisible: true);
        UiLayoutState resized = layout.ResizePane(UiLayoutPane.Explorer, 252, 10_000)
            .ResizePane(UiLayoutPane.Inspector, 292, 10_000)
            .ResizePane(UiLayoutPane.Output, 152, -10_000);
        Check(resized == new UiLayoutState(InspectorVisible: true, OutputVisible: true,
                ExplorerWidth: 480, InspectorWidth: 220, OutputHeight: 400) &&
            resized.Normalize() == resized,
            "pane drag directions and persistence bounds agree");

        UiLayoutState hidden = new();
        Check(hidden.ResizePane(UiLayoutPane.Inspector, 292, -20) == hidden &&
            hidden.ResizePane(UiLayoutPane.Explorer, 252, double.NaN) == hidden,
            "hidden panes and invalid pointer deltas preserve layout");
        return count;
    }
}
