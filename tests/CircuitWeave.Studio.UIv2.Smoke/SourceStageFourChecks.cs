using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Source;

internal static class SourceStageFourChecks
{
    /// <summary>
    /// S01-IV TEST ONLY: synthetic source container and UI-state transitions.
    /// This is neither a producer capture nor compiler/EDA verification.
    /// </summary>
    public static int Run()
    {
        int checks = 0;
        void Check(bool pass, string name)
        {
            checks++;
            if (!pass) throw new InvalidOperationException("S01-IV smoke failed: " + name);
        }

        const string inventorySha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string captureSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        const string fileSha = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
        const string file = "Capture/Symbol.cs";
        const string memberA = "M:Example.Symbol.Sum(System.Int32)";
        const string memberB = "M:Example.Symbol.Sum(System.Int64)";

        var symbol = new StudioSourceInventorySymbol("Example.Symbol", "Fixture.Assembly", "Class", 2,
            [new StudioSourceInventoryDeclaration(file, 1, 1, 2)],
            [
                new StudioSourceInventoryMember(memberA, "Method", 1,
                    [new StudioSourceInventoryMemberLocation(file, 2, 3)]),
                new StudioSourceInventoryMember(memberB, "Method", 1,
                    [new StudioSourceInventoryMemberLocation(file, 3, 3)])
            ]);
        var inventory = new StudioSourceInventory("TEST-ONLY", "TEST-ONLY", inventorySha,
            [symbol], CapturedSourceFiles: [new StudioCapturedSourceFile(file, fileSha, 100)]);
        var invArtifact = new StudioArtifactReference(
            "inventory", StudioArtifactKind.SourceInventory, "fixture-inventory.json", inventorySha, 90);
        var capArtifact = new StudioArtifactReference(
            "captured", StudioArtifactKind.CapturedSources, "fixture-captured.json", captureSha, 200);
        var project = new StudioProjectManifest(StudioContractVersions.Project,
            "fixture-project", "TEST ONLY", [invArtifact, capArtifact]);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture-project",
            "root", "TEST ONLY", [], [], Trust: StudioDocumentTrust.StructuralOnly);
        var session = new StudioWorkspaceSession("TEST-ONLY/studio.project.json",
            project, graph,
            [
                new StudioArtifactInspection(invArtifact, "TEST-ONLY/fixture-inventory.json",
                    inventorySha, true, 90),
                new StudioArtifactInspection(capArtifact, "TEST-ONLY/fixture-captured.json",
                    captureSha, true, 200)
            ], null, null, null, null, [],
            SourceInventory: inventory,
            CapturedSourceTexts: new Dictionary<string, string> { [file] = "class Symbol {}" });
        SourceWorkspaceIndex index = SourceWorkspaceIndex.Create(
            session.SourceInventory, session.CapturedSourceTexts);
        SourceOutlineEntry a = index.FindExact("Fixture.Assembly", "Example.Symbol", memberA).Single();
        SourceOutlineEntry b = index.FindExact("Fixture.Assembly", "Example.Symbol", memberB).Single();
        Check(index.FindUniqueByKey(a.Key) == a &&
            index.FindUniqueByKey("missing-id") is null,
            "O(1) source-key lookup accepts unique exact member only");
        var duplicated = inventory with { Symbols = [symbol, symbol] };
        var duplicateIndex = SourceWorkspaceIndex.Create(
            duplicated, session.CapturedSourceTexts);
        Check(duplicateIndex.FindUniqueByKey(a.Key) is null,
            "duplicate exact source key is never resolved to first matching row");
        SourceDocumentIdentity? ida = SourceDocumentIdentity.Capture(session, 8, a);
        SourceDocumentIdentity? idb = SourceDocumentIdentity.Capture(session, 8, b);
        Check(ida is not null && idb is not null && ida.MemberId != idb.MemberId,
            "exact accepted overloaded source identities available");

        var state = SourceEditorUiState.Initial("fixture-project", 8);
        var opened = state.OpenDocument(ida!, a);
        Check(opened.Documents.Count == 1 &&
            opened.ActiveDocumentKey == SourceOpenDocument.KeyFor(ida!) &&
            opened.SelectedKey == a.Key, "first source opens one typed file tab");
        Check(opened.Documents[0].IsCurrent(session, 8, index),
            "tab revalidates accepted captured source identity");
        Check(!opened.Documents[0].IsCurrent(session, 9, index) &&
            !opened.Documents[0].IsCurrent(session with { SourceInventory = null }, 8, index),
            "tab rejects new revision and missing admitted source inventory");
        Check(opened.OpenDocument(ida! with { Assembly = "Wrong.Assembly" }, a)
            .Documents.Count == 1 &&
            opened.OpenDocument(ida! with { Assembly = "Wrong.Assembly" }, a)
                .ActiveDocumentKey == opened.ActiveDocumentKey,
            "forged assembly-to-member identity cannot open a new tab");
        Check(opened.OpenDocument(ida!, a with { FileSha256 = inventorySha })
            .Notice.Contains("refused", StringComparison.OrdinalIgnoreCase),
            "mismatched producer raw-file digest is refused by pure tab state");
        Check(opened.OpenDocument(ida!, a with { MemberId = memberB })
            .Notice.Contains("refused", StringComparison.OrdinalIgnoreCase),
            "same display file with different full member ID is not a silent join");
        var sameFile = opened.OpenDocument(idb!, b);
        Check(sameFile.Documents.Count == 1 && sameFile.SelectedKey == b.Key &&
            sameFile.Documents[0].Identity.MemberId == memberB,
            "same file, different exact overload reanchors one document, not duplicate tab");
        Check(SourceOpenDocument.KeyFor(ida!) == SourceOpenDocument.KeyFor(idb!),
            "file tab key excludes member display name and includes captured identity");
        Check(SourceOpenDocument.KeyFor(ida! with { Assembly = "Other.Assembly" }) !=
            SourceOpenDocument.KeyFor(ida!) &&
            SourceOpenDocument.KeyFor(ida! with { RawCapturedFileSha256 = inventorySha }) !=
            SourceOpenDocument.KeyFor(ida!) &&
            SourceOpenDocument.KeyFor(ida! with { Revision = 9 }) !=
            SourceOpenDocument.KeyFor(ida!),
            "assembly, raw bytes and revision are all tab-key domains");

        var preserved = sameFile.ForQuery("needle").GoTo(37, 4).RememberActiveDocument();
        var fileTwo = ida! with
        {
            FilePath = "Capture/Other.cs", RawCapturedFileSha256 = inventorySha,
            EntryKey = "other-entry"
        };
        SourceOutlineEntry entryTwo = a with
        {
            Key = "other-entry", File = fileTwo.FilePath, Line = 12,
            FileSha256 = fileTwo.RawCapturedFileSha256
        };
        var two = preserved.OpenDocument(fileTwo, entryTwo);
        Check(two.Documents.Count == 2 && two.CodeQuery == "" && two.ActiveLine == 12,
            "new captured file has independent source search and line");
        var back = two.ActivateDocument(SourceOpenDocument.KeyFor(ida!));
        Check(back.CodeQuery == "needle" && back.ActiveLine == 37 && back.ActiveColumn == 4 &&
            back.SelectedKey == b.Key, "restores previous file-local exact member and cursor");
        Check(back.CycleDocument(false).SelectedKey == entryTwo.Key &&
            back.CycleDocument(false).CycleDocument(true).SelectedKey == b.Key,
            "Ctrl+PageDown and Ctrl+PageUp file tab cycle has reversible order");

        var fileThree = ida! with { FilePath = "Capture/Third.cs", EntryKey = "third" };
        var fileFour = ida! with { FilePath = "Capture/Fourth.cs", EntryKey = "fourth" };
        var full = two.OpenDocument(fileThree, a with
            { Key = "third", File = fileThree.FilePath })
            .OpenDocument(fileFour, a with
            { Key = "fourth", File = fileFour.FilePath });
        Check(full.Documents.Count == SourceOpenDocument.MaximumOpenDocuments,
            "four-file cap");
        var fileFive = ida! with { FilePath = "Capture/Fifth.cs", EntryKey = "fifth" };
        var refused = full.OpenDocument(fileFive, a with
            { Key = "fifth", File = fileFive.FilePath });
        Check(refused.Documents.Count == 4 &&
            refused.ActiveDocumentKey == full.ActiveDocumentKey &&
            refused.Notice.Contains("Close a file", StringComparison.Ordinal),
            "fifth file is refused without silent document eviction");
        var closedInactive = full.CloseDocument(SourceOpenDocument.KeyFor(fileTwo));
        Check(closedInactive.Documents.Count == 3 &&
            closedInactive.ActiveDocumentKey == full.ActiveDocumentKey,
            "closing background tab preserves current file");
        var openedFifth = closedInactive.OpenDocument(fileFive, a with
            { Key = "fifth", File = fileFive.FilePath });
        Check(openedFifth.Documents.Count == 4 &&
            openedFifth.SelectedKey == "fifth", "closed slot can accept next file");
        var closeActive = openedFifth.CloseDocument(openedFifth.ActiveDocumentKey!);
        Check(closeActive.Documents.Count == 3 && closeActive.SelectedKey != "fifth",
            "closing active tab restores another open document");
        var cleared = closeActive;
        foreach (var doc in closeActive.Documents.ToArray())
            cleared = cleared.CloseDocument(doc.Key);
        Check(cleared.Documents.Count == 0 && cleared.ActiveDocumentKey is null &&
            cleared.SelectedKey is null && cleared.CodeQuery == "",
            "closing all tabs clears selected context, leaves metadata preview available");
        Check(two.OpenDocument(ida! with { Revision = 9 }, a).Documents.Count == 2 &&
            two.OpenDocument(ida! with { Revision = 9 }, a).ActiveDocumentKey ==
                two.ActiveDocumentKey,
            "stale revision cannot create a file tab");
        Check(two.NewAcceptedRevision("fixture-project", 9).Documents.Count == 0,
            "accepted new revision drops every source tab");
        Check(two.NewAcceptedRevision("other-project", 9).ActiveDocumentKey is null,
            "cross-project change cannot inherit source tabs");
        const string secondFile = "Capture/Symbol.Partial.cs";
        var secondDeclaration = new StudioSourceInventoryDeclaration(secondFile, 2, 1, 2);
        var partial = symbol with { Declarations = [symbol.Declarations[0], secondDeclaration] };
        var partialSession = session with
        {
            SourceInventory = inventory with
            {
                Symbols = [partial],
                CapturedSourceFiles = [inventory.CapturedSourceFiles![0], new(secondFile, inventorySha, 100)]
            },
            CapturedSourceTexts = new Dictionary<string, string>
            {
                [file] = "partial class Symbol {}",
                [secondFile] = "\npartial class Symbol {}"
            }
        };
        var partialIndex = SourceWorkspaceIndex.ForAcceptedSession(partialSession);
        var leaves = partialIndex.VisibleTree(null, new HashSet<string>())
            .Where(row => row.Level == SourceTreeLevel.Declaration).ToArray();
        var selectedLeaf = leaves.Single(row => row.Entry?.File == secondFile).Entry!;
        var partialIdentity = SourceDocumentIdentity.Capture(partialSession, 8, selectedLeaf);
        Check(leaves.Length == 2 && leaves.Select(row => row.Key).Distinct().Count() == 2 &&
            partialIdentity?.FilePath == secondFile && partialIdentity.RawCapturedFileSha256 == inventorySha &&
            !partialIdentity.IsCurrent(partialSession, 9, selectedLeaf) &&
            SourceDocumentIdentity.Capture(partialSession, 8,
                selectedLeaf with { FileSha256 = fileSha }) is null,
            "partial declaration leaf opens its exact captured path and SHA in the active revision");
        var duplicatePart = partialSession with
        {
            SourceInventory = partialSession.SourceInventory! with
            {
                Symbols = [partial with { Declarations = [..partial.Declarations, secondDeclaration] }]
            }
        };
        var duplicatePartIndex = SourceWorkspaceIndex.ForAcceptedSession(duplicatePart);
        Check(duplicatePartIndex.VisibleTree(secondFile, new HashSet<string>())
                .Count(row => row.Level == SourceTreeLevel.Declaration) == 1 &&
            duplicatePartIndex.FindUniqueByKey(selectedLeaf.Key) is null &&
            SourceDocumentIdentity.Capture(duplicatePart, 8, selectedLeaf) is null,
            "duplicate published declaration coordinate appears once and cannot open a document");
        return checks;
    }
}
