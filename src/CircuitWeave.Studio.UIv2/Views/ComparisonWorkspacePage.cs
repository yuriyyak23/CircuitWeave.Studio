using CircuitWeave.Studio.UIv2.Comparison;
using CircuitWeave.Studio.UIv2.Safety;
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
        ComparisonInventory? inventory = Props.Inventory;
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
                        TextBlock("Inspected graph SHA-256: " + UiSafetyPolicy.Preview(s.GraphSha256, 80))
                            .FontFamily("Consolas").FontSize(12),
                        TextBlock("Nodes: " + s.Nodes + " · Edges: " + s.Edges +
                                  " · Artifacts: " + s.ArtifactCount),
                        TextBlock("Not digest+size bound: " + s.NotDigestBound),
                        TextBlock("Independent artifact inventory · first " + s.Artifacts.Count +
                                  " entries (paths omitted)").Bold(),
                        ScrollView(VStack(4,
                            ForEach(s.Artifacts, (a, i) =>
                                VStack(2,
                                    TextBlock(UiSafetyPolicy.Preview(a.Kind + " · " + a.ArtifactId, 160)),
                                    TextBlock((a.ExactInspected ? "Digest-bound" : "UNQUALIFIED") +
                                        " · " + a.Bytes + " bytes · " + a.Sha256)
                                        .FontFamily("Consolas").FontSize(11))
                                .WithKey(i.ToString()))
                        )).Height(165))
            ).Padding(10)).Background(Theme.CardBackground);

        return ScrollView(VStack(10,
            TextBlock("Independent publication comparison").Bold().FontSize(24),
            TextBlock("UNQUALIFIED · UI REVIEW ONLY · NOT PROOF/SIGNOFF. No name-based graph, edge, source or artifact pairing."),
            HStack(8,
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
                    .IsEnabled(Props.Pair.Primary is not null)),
            TextBlock(UiSafetyPolicy.Preview(Props.Status, 360)),
            Props.Busy ? TextBlock("Validating secondary through a separate loader ticket; old pins retained.") : Empty(),
            Props.Pair.Primary is not null && !Props.PrimaryCurrent
                ? TextBlock("HISTORICAL PRIMARY PIN · not the current accepted root publication. Explicit re-pin to replace.")
                : Empty(),
            HStack(10,
                Side("PRIMARY · independently loaded", Props.Pair.Primary, inventory?.Primary),
                Side("SECONDARY · independently loaded", Props.Pair.Secondary, inventory?.Secondary)),
            inventory is null
                ? TextBlock("Pin primary, then explicitly choose a second studio.project.json. No guessed snapshot relation.")
                : VStack(6,
                    TextBlock("UI-derived count deltas (secondary − primary): nodes " +
                        inventory.NodeCountDelta + " · edges " + inventory.EdgeCountDelta +
                        " · artifacts " + inventory.ArtifactCountDelta).Bold(),
                    TextBlock(inventory.SameExactGraphBytes
                        ? "Exact admitted graph bytes coincide. This is NOT object equivalence or verified evidence."
                        : "UNRELATED / UNMAPPED graph identities. Same node/module names never authorize pairing."),
                    inventory.OverBudget ? TextBlock("OverBudget · only aggregate counts displayed.") : Empty(),
                    TextBlock("No Added/Removed/Changed pair claims without unique admitted cross-snapshot source-map identity."),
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
            TextBlock("Review notes/bookmarks, paired navigation and collision-safe file export remain separate gated work.")
                .FontSize(12)
        ).Padding(12));
    }
}
