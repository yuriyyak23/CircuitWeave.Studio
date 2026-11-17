using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Source;

internal static class SourceEditorS01Checks
{
    /// <summary>S01-II TEST-ONLY fixtures. These are NOT producer outputs or hardware evidence.</summary>
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("S01-II smoke failed: " + name);
        }

        const string file = "Captured/Demo/Math.cs";
        const string memberInt = "M:Demo.Math.Sum(System.Int32)";
        const string memberLong = "M:Demo.Math.Sum(System.Int64)";
        string raw = "class Math {\r\n  int Sum(int x) => x;\r\n  long Sum(long x) => x;\r\n}\r\n";
        string changed = "class Math {\r\n  int Sum(int x) => x + 1;\r\n  long Sum(long x) => x;\r\n}\r\n";
        string Hash(string text) => Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        StudioSourceInventory Inventory(string capturedText) =>
            new("TEST-ONLY", "test", new string('a', 64),
            [new StudioSourceInventorySymbol("Demo.Math", "Demo.A", "Class", 2,
                [new StudioSourceInventoryDeclaration(file, 1, 1, 2)],
                [
                    new StudioSourceInventoryMember(memberInt, "Method", 0,
                        [new StudioSourceInventoryMemberLocation(file, 2, 3)]),
                    new StudioSourceInventoryMember(memberLong, "Method", 0,
                        [new StudioSourceInventoryMemberLocation(file, 3, 3)])
                ])],
            CapturedSourceFiles: [new StudioCapturedSourceFile(file,
                Hash(capturedText), Encoding.UTF8.GetByteCount(capturedText))]);

        StudioWorkspaceSession Session(string text, string projectId = "test-project",
            string? artifactSha = null, long? artifactSize = null)
        {
            var inventory = Inventory(text);
            var inventoryArt = new StudioArtifactReference("inventory",
                StudioArtifactKind.SourceInventory, "test-only-inventory.json",
                new string('a', 64), 42);
            var captureArt = new StudioArtifactReference("capture",
                StudioArtifactKind.CapturedSources, "test-only-capture.json",
                new string('b', 64), 123);
            var artifacts = new StudioArtifactInspection[]
            {
                new(inventoryArt, "test-only-inventory.json", new string('a', 64), true, 42),
                new(captureArt, "test-only-capture.json",
                    artifactSha ?? new string('b', 64), true, artifactSize ?? 123)
            };
            var manifest = new StudioProjectManifest(StudioContractVersions.Project,
                projectId, "TEST-ONLY not hardware", [inventoryArt, captureArt]);
            var graph = new StudioGraphSnapshot(StudioContractVersions.Graph,
                projectId, "root", "TEST-ONLY", [], [],
                Trust: StudioDocumentTrust.StructuralOnly);
            return new StudioWorkspaceSession("TEST-ONLY/studio.project.json",
                manifest, graph, artifacts, null, null, null, null, [],
                SourceInventory: inventory,
                CapturedSourceTexts: new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase) { [file] = text });
        }

        var first = Session(raw);
        var index = SourceWorkspaceIndex.Create(first.SourceInventory, first.CapturedSourceTexts);
        Check(index.FindExact("Demo.A", "Demo.Math", memberLong).Count == 1,
            "exact overload by assembly type memberId");
        Check(index.FindExact("Demo.B", "Demo.Math", memberLong).Count == 0,
            "different assembly never joined");
        Check(index.VisibleTree("", new HashSet<string>(), groupFiles: true)
            .Count(x => x.Level == SourceTreeLevel.File) == 1, "optional file grouping");
        Check(index.Find("", blockingOnly: true).Count == 0,
            "no invented admission blocking reason");
        var entry = index.FindExact("Demo.A", "Demo.Math", memberInt).Single();
        var identity = SourceDocumentIdentity.Capture(first, 4, entry);
        Check(identity is not null && identity.RawCapturedFileSha256 == Hash(raw) &&
            identity.InventoryArtifactSha256 == new string('a', 64) &&
            identity.CapturedArtifactSha256 == new string('b', 64),
            "document identity retains three separate original byte digests");
        Check(identity!.IsCurrent(first, 4, entry) && !identity.IsCurrent(first, 5, entry),
            "selection bound to accepted revision");
        Check(SourceDocumentIdentity.Capture(
            first with { Artifacts = first.Artifacts.Skip(1).ToArray() }, 4, entry) is null,
            "inventory container inspection mandatory");
        Check(SourceDocumentIdentity.Capture(Session(raw,
            artifactSha: new string('c', 64)), 4, entry) is null,
            "mismatched inspected captured container SHA denied");
        Check(SourceDocumentIdentity.Capture(Session(raw, artifactSize: 124), 4, entry) is null,
            "mismatched container length denied");
        Check(SourceDocumentIdentity.Capture(first with
        {
            CapturedSourceTexts = new Dictionary<string, string>()
        }, 4, entry) is null, "missing captured source denied");

        var text = index.OpenText(entry);
        Check(text is not null && !text.Truncated && text.Lines.Count == 5,
            "published captured text and CRLF line boundaries");
        Check(text!.DecodedTextSha256 == Hash(raw) &&
            text.TryCopyDisplayed(1, 2, out var copied, out _) &&
            copied == "class Math {\r\n  int Sum(int x) => x;\r\n",
            "copy decoded line content and its EOL, never line numbers");
        Check(text.Search("Sum").Count == 2 &&
            text.Navigate("Sum", 1, 0, backward: false)?.Line == 2 &&
            text.Navigate("Sum", 3, 3, backward: true)?.Line == 2,
            "search all hits, next and previous exact decoded lines");
        Check(text.TryLine("3", out var line) && line == 3 &&
            !text.TryLine("1000000", out _), "goto within bounded captured lines");
        Check(SourceDocumentModel.Create(file, Hash(raw), "Привет 😀\n").Lines[0].Text
            == "Привет 😀", "unicode survives decoded display");
        Check(SourceDocumentModel.Create(file, Hash(raw), "\uFEFFclass Math{}")
            .Lines[0].Text.StartsWith('\uFEFF'),
            "BOM removal belongs to loader, never silently to projection");
        var huge = SourceDocumentModel.Create(file, Hash(raw), new string('x', 5_000),
            maxChars: 5_000);
        Check(huge.Truncated && huge.Lines[0].Partial &&
            huge.Lines[0].Text.Length == SourceDocumentModel.MaxLineCharacters &&
            !huge.TryCopyDisplayed(1, 2, out _, out _),
            "huge-line partial range cannot be copied as complete source");
        Check(SourceDocumentModel.Create(file, Hash(raw), new string('x', 500),
            maxChars: 128).Truncated, "global character truncation disclosed");
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            bool cancelled = false;
            try { _ = text.Search("Sum", cts.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancelled search aborts without stale results");
        }

        var pinA = SourceComparisonPin.Capture(identity, text);
        var second = Session(changed);
        var secondIndex = SourceWorkspaceIndex.Create(second.SourceInventory,
            second.CapturedSourceTexts);
        var secondEntry = secondIndex.FindExact("Demo.A", "Demo.Math", memberInt).Single();
        var secondIdentity = SourceDocumentIdentity.Capture(second, 5, secondEntry);
        var pinB = SourceComparisonPin.Capture(secondIdentity,
            secondIndex.OpenText(secondEntry));
        var difference = SourceComparisonResult.Compare(pinA, pinB);
        Check(difference.Comparable && difference.Changed == 1 &&
            difference.Rows.Single().BeforeLine == 2,
            "two separately accepted revisions compare exact overload without execution");
        Check(!SourceComparisonResult.Compare(pinA,
            pinB! with { Identity = secondIdentity! with { MemberId = memberLong } }).Comparable,
            "different overload rejected");
        Check(!SourceComparisonResult.Compare(pinA,
            pinB! with { Identity = secondIdentity! with { ProjectId = "other" } }).Comparable,
            "different project rejected");
        Check(!SourceComparisonResult.Compare(pinA,
            pinB! with { Identity = secondIdentity! with { Revision = 4 } }).Comparable,
            "same revision cannot masquerade as two snapshots");
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            bool cancelled = false;
            try { _ = SourceComparisonResult.Compare(pinA, pinB, cts.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "comparison cancellation before output");
        }

        var duplicate = first.SourceInventory! with
        {
            Symbols = [first.SourceInventory.Symbols[0],
                first.SourceInventory.Symbols[0]]
        };
        var duplicateIndex = SourceWorkspaceIndex.Create(duplicate, first.CapturedSourceTexts);
        Check(duplicateIndex.AmbiguousEntryCount > 0 &&
            duplicateIndex.OpenText(duplicateIndex.FindExact(
                "Demo.A", "Demo.Math", memberInt)[0]) is null,
            "duplicate published member key quarantined");
        var ambiguousFiles = first.SourceInventory with
        {
            CapturedSourceFiles = [first.SourceInventory.CapturedSourceFiles![0],
                first.SourceInventory.CapturedSourceFiles[0]]
        };
        Check(SourceWorkspaceIndex.Create(ambiguousFiles, first.CapturedSourceTexts)
            .Entries.Any(e => e.TextState == SourceTextState.Unsupported),
            "duplicate captured file identities unsupported");

        Check(!SourceComparisonResult.Compare(null, pinB).Comparable,
            "no pinned baseline is blocked");
        Check(SourceHwirJump.BlockReason(first, null, 4, false)
            .Contains("Select a source"), "no candidate HWIR mapping promoted");
        return checks;
    }
}
