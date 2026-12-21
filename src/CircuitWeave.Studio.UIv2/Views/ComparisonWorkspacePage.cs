using CircuitWeave.Studio.UIv2.Comparison;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Review;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record ComparisonPageProps(
    ComparisonPair Pair, ComparisonInventory? Inventory,
    bool PrimaryCurrent, bool CanPinPrimary, bool Busy, string Status, bool PreviewOpen,
    Action PinPrimary, Action BrowseSecondary, Action CancelSecondary,
    Action Swap, Action Reset, Action ShowPreview, Action CopyPreview);

/// <summary>
/// Two independently admitted captures, with no implicit paired node/edge navigation.
/// Summary is prepared outside Render; preview and clipboard are explicit UI actions.
/// </summary>
internal sealed class ComparisonWorkspacePage : Component<ComparisonPageProps>
{
    public override Element Render()
    {
        (double viewportWidth, Action<double> setViewportWidth) = UseState(1000d);
        bool compact = ComparisonLayoutProjection.IsCompact(viewportWidth);
        ComparisonInventory? inventory = Props.Inventory;
        EngineeringReviewAvailability engineering = EngineeringReviewAvailability.Inspect(inventory, Props.PrimaryCurrent, Props.Busy);
        (bool secondary, Action<bool> setSecondary) = UseState(false);
        ((ComparisonInventory? Inventory, bool Secondary, int Page) cursor,
            Action<(ComparisonInventory?, bool, int)> setCursor) =
            UseState<(ComparisonInventory?, bool, int)>((null, false, 0));
        (IReadOnlyList<ReviewBookmark> bookmarks, Action<IReadOnlyList<ReviewBookmark>> setBookmarks) =
            UseState<IReadOnlyList<ReviewBookmark>>([]);
        (ReviewBookmarkTarget? draft, Action<ReviewBookmarkTarget?> setDraft) =
            UseState<ReviewBookmarkTarget?>(null);
        (ReviewBookmark? editing, Action<ReviewBookmark?> setEditing) = UseState<ReviewBookmark?>(null);
        (string note, Action<string> setNote) = UseState("");
        (string notice, Action<string> setNotice) = UseState("");

        void ChooseBookmark(ComparisonInventory shown, SnapshotSide? side, ComparisonArtifactRow row)
        {
            if (Props.Busy || !ReferenceEquals(Props.Inventory, shown)) return;
            ReviewBookmarkTarget? target = ReviewBookmarkTarget.Capture(side, row);
            if (target is null || !target.IsPinned(Props.Pair))
            {
                setNotice("Bookmark unavailable. The artifact needs one exact inspected identity.");
                return;
            }

            setEditing(null);
            setDraft(target);
            setNote("");
            setNotice("");
        }

        void CancelBookmark()
        {
            setEditing(null);
            setDraft(null);
            setNote("");
        }

        void EditBookmark(ReviewBookmark bookmark)
        {
            if (Props.Busy || !bookmark.Target.IsPinned(Props.Pair))
                return;

            setEditing(bookmark);
            setDraft(bookmark.Target);
            setNote(bookmark.Note);
            setNotice("");
        }

        void SaveBookmark()
        {
            if (Props.Busy || draft is null || !draft.IsPinned(Props.Pair))
                return;

            if (editing is null)
            {
                if (bookmarks.Count >= ReviewBookmark.MaxBookmarks) return;
                setBookmarks([..bookmarks, new(draft, ReviewBookmark.Sanitize(note))]);
            }
            else
            {
                if (!bookmarks.Any(b => ReferenceEquals(b, editing)) ||
                    editing.EditNote(Props.Pair, note) is not { } updated)
                    return;
                setBookmarks(bookmarks.Select(b => ReferenceEquals(b, editing) ? updated : b).ToArray());
            }

            CancelBookmark();
        }

        Element Bookmarks() => VStack(6,
            TextBlock("Review bookmarks").Bold(),
            TextBlock("Session only. Notes stay in this view and are excluded from the comparison copy.").FontSize(12),
            string.IsNullOrEmpty(notice) ? Empty() : TextBlock(notice),
            draft is null ? Empty() :
                VStack(4,
                    TextBlock("Bookmark " + UiSafetyPolicy.Preview(draft.Identity.ArtifactId, 96)),
                    draft.IsPinned(Props.Pair)
                        ? TextBox(note, value => setNote(value[..Math.Min(value.Length, ReviewBookmark.MaxNoteLength)]),
                            placeholderText: "Optional note (400 characters)").AutomationName("Review bookmark note")
                        : TextBlock("The selected artifact is no longer pinned."),
                    HStack(6,
                        Button(editing is null ? "Add bookmark" : "Save note", SaveBookmark)
                            .IsEnabled(!Props.Busy && draft.IsPinned(Props.Pair) &&
                                (editing is not null || bookmarks.Count < ReviewBookmark.MaxBookmarks)),
                        Button("Cancel", CancelBookmark))),
            ForEach(bookmarks, (bookmark, index) =>
                VStack(2,
                    HStack(6,
                        TextBlock((bookmark.Target.IsPinned(Props.Pair) ? "Pinned" : "Orphaned") + " · " +
                            UiSafetyPolicy.Preview(bookmark.Target.Identity.ArtifactId, 96)),
                        Button("Edit note", () => EditBookmark(bookmark))
                            .IsEnabled(!Props.Busy && bookmark.Target.IsPinned(Props.Pair))
                            .AutomationName("Edit note for review bookmark " + (index + 1)),
                        Button("Remove", () =>
                        {
                            if (ReferenceEquals(bookmark, editing)) CancelBookmark();
                            setBookmarks(bookmarks.Where(b => !ReferenceEquals(b, bookmark)).ToArray());
                        }).AutomationName("Remove review bookmark " + (index + 1))),
                    TextBlock(UiSafetyPolicy.Preview(bookmark.Target.Identity.ProjectId, 80) +
                        " · revision " + bookmark.Target.Identity.Revision + " · SHA-256 " +
                        bookmark.Target.Identity.Sha256).FontSize(11),
                    string.IsNullOrEmpty(bookmark.Note) ? Empty() : TextBlock(bookmark.Note))
                    .WithKey(index.ToString())),
            bookmarks.Count == ReviewBookmark.MaxBookmarks
                ? TextBlock("Remove a bookmark to make space for another.") : Empty());

        Element Side(string title, SnapshotSide? pin, ComparisonSideInventory? s) =>
            Border(VStack(5,
                TextBlock(title).Bold().FontSize(16),
                s is null ? (pin is null
                    ? TextBlock("No independently admitted publication.")
                    : TextBlock("Pinned admitted project " +
                        UiSafetyPolicy.Preview(pin.ProjectId, 80) +
                        " · UI revision " + pin.AcceptedRevision +
                        " · awaiting independently validated secondary."))
                    : VStack(5,
                        TextBlock("Project: " + UiSafetyPolicy.Preview(s.ProjectId, 80)),
                        TextBlock("UI revision: " + s.Revision),
                        TextBlock("Graph: " + UiSafetyPolicy.Preview(s.GraphStatus, 160)),
                        TextBlock("HWIR artifact: " + UiSafetyPolicy.Preview(s.GraphArtifactId, 100)),
                        TextBlock("Raw loader manifest SHA-256: " +
                            UiSafetyPolicy.Preview(s.RawManifestSha256 ?? "Unknown", 80)).FontSize(12),
                        TextBlock("Selected root: " +
                            UiSafetyPolicy.Preview(s.SelectedRootId ?? "NotEstablished", 100)),
                        TextBlock("Inspected graph file SHA-256: " + UiSafetyPolicy.Preview(s.GraphSha256, 80))
                            .FontFamily("Consolas").FontSize(12),
                        TextBlock("Producer-declared canonical HWIR SHA-256 (separate domain): " +
                            UiSafetyPolicy.Preview(s.DeclaredCanonicalHwirSha256 ?? "Unknown", 80)).FontSize(12),
                        TextBlock("UI structural count · Nodes: " + (s.ObservedNodes?.ToString() ?? "Unknown") +
                            " · Edges: " + (s.ObservedEdges?.ToString() ?? "Unknown") +
                            " · Loader artifact rows: " + s.ArtifactCount),
                        TextBlock("Not digest+size bound: " + (s.NotDigestBound?.ToString() ?? "Unknown")),
                        TextBlock("Stage artifacts · independent observations · execution NotRun").Bold(),
                        s.StageObservations.Count == 0
                            ? TextBlock("Stage observations unavailable within comparison budget.")
                            : VStack(4, ForEach(s.StageObservations, (stage, index) =>
                                VStack(2,
                                    TextBlock(stage.Stage + " · " + stage.Scope).Bold(),
                                    TextBlock(stage.State + " · exact artifact count: " +
                                        (stage.ArtifactCount?.ToString() ?? "Unknown")),
                                    stage.ArtifactId is null ? Empty() :
                                        TextBlock(UiSafetyPolicy.Preview(stage.ArtifactId, 96) + " · " +
                                            stage.Bytes + " bytes · raw SHA-256 " + stage.RawSha256)
                                            .FontSize(11))
                                .WithKey(index.ToString()))))
            ).Padding(10)).Background(Theme.CardBackground);

        Element Unmapped(ComparisonInventory current)
        {
            int requestedPage = ReferenceEquals(cursor.Inventory, current) && cursor.Secondary == secondary
                ? cursor.Page : 0;
            ComparisonArtifactPage page = current.UnmappedPage(secondary, requestedPage);
            SnapshotSide? pin = secondary ? Props.Pair.Secondary : Props.Pair.Primary;
            void SelectSide(bool side)
            {
                setSecondary(side);
                setCursor((current, side, 0));
            }

            return VStack(5,
                TextBlock("Unmapped artifact inventory").Bold(),
                HStack(8,
                    Button("Primary", () => SelectSide(false)).IsEnabled(secondary)
                        .AutomationName("Show primary unmapped artifacts"),
                    Button("Secondary", () => SelectSide(true)).IsEnabled(!secondary)
                        .AutomationName("Show secondary unmapped artifacts")),
                page.PageCount == 0 ? TextBlock("No artifact rows available.") :
                    VStack(4,
                        TextBlock($"Page {page.Index + 1} of {page.PageCount}"),
                        ScrollView(VStack(4,
                            ForEach(page.Rows, (row, index) =>
                                VStack(2,
                                    TextBlock(UiSafetyPolicy.Preview(row.Kind + " · " + row.ArtifactId, 160)),
                                    TextBlock((row.ExactInspected ? "Digest-bound" : "UNQUALIFIED") +
                                        " · " + row.Bytes + " bytes · " + row.Sha256)
                                        .FontFamily("Consolas").FontSize(11),
                                    Button("Bookmark artifact", () => ChooseBookmark(current, pin, row))
                                        .IsEnabled(row.ExactInspected && !Props.Busy &&
                                            bookmarks.Count < ReviewBookmark.MaxBookmarks)
                                        .AutomationName("Bookmark " + UiSafetyPolicy.Preview(row.ArtifactId, 96)))
                                .WithKey(index.ToString())))).Height(165),
                        HStack(8,
                            Button("Previous", () => setCursor((current, secondary, page.Index - 1)))
                                .IsEnabled(page.Index > 0).AutomationName("Previous unmapped artifact page"),
                            Button("Next", () => setCursor((current, secondary, page.Index + 1)))
                                .IsEnabled(page.Index + 1 < page.PageCount)
                                .AutomationName("Next unmapped artifact page"))));
        }

        Element Commands = compact
            ? VStack(8,
                Button("Pin current as primary", Props.PinPrimary)
                    .IsEnabled(Props.CanPinPrimary)
                    .AutomationName("Pin currently accepted read-only primary publication"),
                Button("Browse and validate secondary…", Props.BrowseSecondary)
                    .IsEnabled(Props.Pair.Primary is not null && !Props.Busy)
                    .AutomationName("Choose independent secondary studio project publication"),
                Button("Cancel secondary load", Props.CancelSecondary)
                    .IsEnabled(Props.Busy),
                Button("Swap", Props.Swap)
                    .IsEnabled(!Props.Busy && inventory is not null),
                Button("Reset pins", Props.Reset)
                    .IsEnabled(Props.Pair.Primary is not null))
            : HStack(8,
                Button("Pin current as primary", Props.PinPrimary)
                    .IsEnabled(Props.CanPinPrimary)
                    .AutomationName("Pin currently accepted read-only primary publication"),
                Button("Browse and validate secondary…", Props.BrowseSecondary)
                    .IsEnabled(Props.Pair.Primary is not null && !Props.Busy)
                    .AutomationName("Choose independent secondary studio project publication"),
                Button("Cancel secondary load", Props.CancelSecondary)
                    .IsEnabled(Props.Busy),
                Button("Swap", Props.Swap)
                    .IsEnabled(!Props.Busy && inventory is not null),
                Button("Reset pins", Props.Reset)
                    .IsEnabled(Props.Pair.Primary is not null));

        Element Sides = compact
            ? VStack(10,
                Side("PRIMARY · independently loaded", Props.Pair.Primary, inventory?.Primary),
                Side("SECONDARY · independently loaded", Props.Pair.Secondary, inventory?.Secondary))
            : HStack(10,
                Side("PRIMARY · independently loaded", Props.Pair.Primary, inventory?.Primary),
                Side("SECONDARY · independently loaded", Props.Pair.Secondary, inventory?.Secondary));

        return ScrollView(VStack(10,
            TextBlock("Independent publication comparison").Bold().FontSize(24),
            TextBlock("UNQUALIFIED · UI REVIEW ONLY · NOT PROOF/SIGNOFF. No name-based graph, edge, source or artifact pairing."),
            VStack(4,
                TextBlock("Engineering · read-only eligibility").Bold(),
                TextBlock(engineering.InventoryScope),
                TextBlock("Pre-execution lock / baseline run / replay run: " + EngineeringReviewAvailability.LockStatus),
                TextBlock("Target, semantic profile, toolchain, constraints and replay digest domain: " + EngineeringReviewAvailability.LockStatus),
                TextBlock("Source and binding authoring diffs are separate inspections, not an E execution lock."),
                TextBlock("Stage replay comparison: " + EngineeringReviewAvailability.ExecutionStatus +
                    " · metric values and measurement provenance: " + EngineeringReviewAvailability.Unknown),
                TextBlock("Replay requires the approved Core/HB lock, CONTRACT validation and SHELL wiring. No fallback or qualification."),
                Button("Replay frozen Engineering lock", () => { })
                    .IsEnabled(engineering.CanReplay).AutomationName("Engineering replay unavailable: NotEstablished")),
            Commands,
            TextBlock(UiSafetyPolicy.Preview(Props.Status, 360)),
            Props.Busy ? TextBlock("Validating secondary through a separate loader ticket; old pins retained.") : Empty(),
            Props.Pair.Primary is not null && !Props.PrimaryCurrent
                ? TextBlock("HISTORICAL PRIMARY PIN · not the current accepted root publication. Explicit re-pin to replace.")
                : Empty(),
            Sides,
            inventory is null
                ? TextBlock("Pin primary, then explicitly choose a second studio.project.json. No guessed snapshot relation.")
                : VStack(6,
                    TextBlock(inventory.RootScope).Bold(),
                    TextBlock(ComparisonInventory.MeasurementScope),
                    TextBlock(inventory.SameExactGraphBytes
                        ? "Exact admitted graph bytes coincide. This is NOT object equivalence or verified evidence."
                        : "UNRELATED / UNMAPPED graph identities. Same node/module names never authorize pairing."),
                    inventory.OverBudget ? TextBlock("OverBudget · only aggregate counts displayed.") : Empty(),
                    TextBlock("Added / Removed / Changed / Ambiguous: unavailable pending admitted cross-snapshot correspondence."),
                    Unmapped(inventory),
                    HStack(8,
                        Button("Preview redacted Markdown", Props.ShowPreview)
                            .AutomationName("Review privacy and unqualified scope before copying"),
                        Button("Copy reviewed preview", Props.CopyPreview)
                            .IsEnabled(Props.PreviewOpen && !Props.Busy)
                            .AutomationName("Explicitly copy reviewed unqualified report to clipboard")),
                    Props.PreviewOpen
                        ? VStack(4,
                            TextBlock("Privacy review: project IDs and digests WILL be copied. Manifest paths, code, notes and logs are excluded."),
                            ScrollView(TextBlock(inventory.PreviewMarkdown(!Props.PrimaryCurrent))
                                .FontFamily("Consolas").FontSize(11)).Height(230))
                        : TextBlock("Clipboard disabled until preview requested. No automatic file writes; Save Picker export is not implemented.")),
            inventory is not null || bookmarks.Count > 0 || draft is not null ? Bookmarks() : Empty()
        ).Padding(12)).OnSizeChanged((_, args) =>
        {
            double nextWidth = args.NewSize.Width;
            if (double.IsFinite(nextWidth) && Math.Abs(nextWidth - viewportWidth) >= 1)
                setViewportWidth(nextWidth);
        });
    }
}
