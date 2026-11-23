using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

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
        var artifact = new ArtifactDocumentIdentity("fixture", docs.Revision, "report", new string('a', 64));
        var mixed = docs with
        {
            Artifacts = ArtifactTabState.Empty with { Tabs = [new(artifact)], Active = artifact }
        };
        Check(mixed.TabAt(mixed.SelectedTabIndex).Artifact == artifact &&
            mixed.TabAt(-1) is (null, null) && mixed.TabAt(mixed.Tabs.Count + 1) is (null, null),
            "mixed strip resolves the exact artifact and ignores invalid indices");
        var stage = mixed.TabAt(1).Stage;
        var activated = stage is { } view ? mixed.Activate(view) : mixed;
        Check(activated.ActiveArtifact is null && activated.SelectedTabIndex == 1 &&
            activated.TabAt(activated.SelectedTabIndex).Stage == WorkbenchView.Sources,
            "selecting a stage from an artifact restores the corresponding model-driven body");
        Check(docs.Mru.SequenceEqual([WorkbenchView.Rtl, WorkbenchView.Hwir,
            WorkbenchView.Sources, WorkbenchView.Overview]), "MRU initial order");
        Check(docs.Open(WorkbenchView.Hwir).Tabs.Count == 4, "reopening stage reuses tab");
        docs = docs.Activate(WorkbenchView.Hwir);
        DocumentWorkspace splitSeed = docs.Activate(WorkbenchView.Overview);
        DocumentWorkspace stageSplit = splitSeed.ToggleStageSplit();
        Check(stageSplit.StageSecondary == WorkbenchView.Sources &&
            stageSplit.Active == WorkbenchView.Overview,
            "stage split captures a distinct open secondary document");
        Check(stageSplit.Activate(WorkbenchView.Sources).StageSecondary is null,
            "activating the secondary stage removes duplicate split content");
        DocumentWorkspace closedSplitStage = stageSplit.Close(WorkbenchView.Sources);
        Check(closedSplitStage.StageSecondary is null &&
            closedSplitStage.Open(WorkbenchView.Sources).StageSecondary is null,
            "closing a split stage and reopening it does not resurrect a stale split");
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

        const string shaA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string shaB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var declaredA = new StudioArtifactReference("a", StudioArtifactKind.SystemVerilog,
            "a.sv", shaA, 10);
        var declaredB = new StudioArtifactReference("b", StudioArtifactKind.SystemVerilog,
            "b.sv", shaB, 11);
        var session = new StudioWorkspaceSession("TEST-ONLY/project.json",
            new StudioProjectManifest(StudioContractVersions.Project, "mixed", "TEST-ONLY",
                [declaredA, declaredB]),
            new StudioGraphSnapshot(StudioContractVersions.Graph, "mixed", "top", "TEST-ONLY", [], []),
            [new(declaredA, "TEST-ONLY/a.sv", shaA, true, 10),
             new(declaredB, "TEST-ONLY/b.sv", shaB, true, 11)],
            null, null, null, null, []);
        DocumentWorkspace mixedDocs = DocumentWorkspace.Initial.NewSnapshot("mixed");
        ArtifactDocumentIdentity keyA = ArtifactDocumentIdentity.Capture(session,
            mixedDocs.Revision, session.Artifacts[0])!;
        ArtifactDocumentIdentity keyB = ArtifactDocumentIdentity.Capture(session,
            mixedDocs.Revision, session.Artifacts[1])!;
        mixedDocs = mixedDocs.OpenArtifact(session, keyA).OpenArtifact(session, keyB)
            .Open(WorkbenchView.Sources);
        DocumentWorkspace exactSplit = mixedDocs.ToggleArtifactSplit();
        Check(exactSplit.Artifacts.Secondary is { } secondArtifact &&
            secondArtifact != exactSplit.Artifacts.Active,
            "artifact split captures a distinct admitted exact identity");
        DocumentWorkspace nextRevision = exactSplit with { StageSecondary = WorkbenchView.Hwir };
        nextRevision = nextRevision.NewSnapshot("mixed");
        Check(nextRevision.Artifacts.Tabs.Count == 0 && nextRevision.Artifacts.Active is null &&
            nextRevision.Artifacts.Secondary is null && nextRevision.Artifacts.SelectedLines.Count == 0 &&
            nextRevision.StageSecondary is null && nextRevision.DocumentMru.Count == 1,
            "new accepted revision clears artifact identities, selection, and both split modes");
        Check(!keyA.IsAdmitted(session, nextRevision.Revision) &&
            !keyB.IsAdmitted(session, nextRevision.Revision),
            "previous revision exact artifacts cannot be reused after snapshot replacement");
        DocumentWorkspace forwardToArtifact = mixedDocs.CycleDocumentRecent(session);
        Check(forwardToArtifact.ActiveArtifact == keyB &&
            forwardToArtifact.Artifacts.Active == keyB,
            "Ctrl+Tab from stage selects the exact most-recent admitted artifact");
        DocumentWorkspace forwardToStage = forwardToArtifact.CycleDocumentRecent(session);
        Check(forwardToStage.Active == WorkbenchView.Sources &&
            forwardToStage.ActiveArtifact is null,
            "next Ctrl+Tab returns to stage instead of cycling artifact-only MRU");
        var closeBackground = mixedDocs.Open(WorkbenchView.Rtl).ActivateArtifact(session, keyA)
            .ActivateArtifact(session, keyB).Close(WorkbenchView.Sources);
        Check(closeBackground.ActiveArtifact == keyB &&
            closeBackground.CycleDocumentRecent(session).ActiveArtifact == keyA,
            "closing a background stage preserves the active artifact and combined recency");

        DocumentWorkspace reverseSeed = mixedDocs with
        {
            Artifacts = mixedDocs.Artifacts with { Active = keyB },
            DocumentMru = [DocumentTabMruEntry.ForArtifact(keyB),
                DocumentTabMruEntry.ForArtifact(keyA),
                DocumentTabMruEntry.ForStage(new StageTabKey("mixed", mixedDocs.Revision,
                    WorkbenchView.Sources))]
        };
        DocumentWorkspace reverseToStage = reverseSeed.CycleDocumentRecent(session, reverse: true);
        Check(reverseToStage.Active == WorkbenchView.Sources &&
            reverseToStage.ActiveArtifact is null,
            "Shift+Ctrl+Tab from artifact traverses to the least-recent open stage");
        DocumentWorkspace staleFallback = mixedDocs.CycleDocumentRecent(
            session with { Artifacts = [] });
        Check(staleFallback.Active == WorkbenchView.Overview &&
            staleFallback.ActiveArtifact is null,
            "stale artifacts are skipped in favor of an admitted open stage");

        DocumentWorkspace pinnedActive = mixedDocs.PinArtifact(keyB)
            .ActivateArtifact(session, keyB);
        DocumentWorkspace pinnedClose = pinnedActive.CloseArtifact(keyB);
        Check(pinnedClose.Equals(pinnedActive) &&
            pinnedClose.CycleDocumentRecent(session).Active == WorkbenchView.Sources,
            "closing a pinned artifact is a no-op and preserves combined MRU");

        DocumentWorkspace closedActiveArtifact = mixedDocs.ActivateArtifact(session, keyB)
            .CloseArtifact(keyB);
        Check(closedActiveArtifact.ActiveArtifact == keyA &&
            closedActiveArtifact.CycleDocumentRecent(session).Active == WorkbenchView.Sources,
            "closing the active artifact selects its next artifact then the stage in recency order");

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
            WorkspaceShortcut.ExactDefinition && WorkspaceShortcutIndex.Resolve("F", true, false, false) ==
            WorkspaceShortcut.None, "F12 dispatches exact definition; Find remains local");
        Check(WorkspaceShortcutIndex.Resolve("Tab", true, false, true) ==
            WorkspaceShortcut.None && WorkspaceShortcutIndex.Resolve("O", true, true, false) ==
            WorkspaceShortcut.None, "unsupported modifier combinations ignored");
        Check(WorkspaceShortcutIndex.Resolve("P", true, false, false) ==
            WorkspaceShortcut.QuickOpen &&
            WorkspaceShortcutIndex.Resolve("P", true, true, false) ==
            WorkspaceShortcut.CommandPalette,
            "merged native quick open and command palette retained");
        return count;
    }
}
