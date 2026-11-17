using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record OverviewProps(StudioWorkspaceSession? Session,
    Action<WorkbenchView> Navigate, Action OpenPublication,
    bool Stale = false, long Revision = 0);

/// <summary>
/// Read-only overview of accepted publication content. Artifact, execution,
/// evidence and tool capability are independent, never a pipeline PASS badge.
/// </summary>
internal sealed class ProjectOverviewPage : Component<OverviewProps>
{
    public override Element Render()
    {
        IReadOnlyList<OverviewStageCapability> stages =
            StageOverviewProjection.Capture(Props.Session, Props.Revision, Props.Stale);
        int available = stages.Count(s => s.Artifact == OverviewArtifactFacet.Present);

        Element Tile(StageDefinition stage)
        {
            OverviewStageCapability capability = stages.Single(s => s.Stage == stage.Id);
            return Button(VStack(5,
                TextBlock($"{(int)stage.Id:00} · {stage.Title}").Bold().FontSize(16),
                TextBlock(stage.Subtitle).FontSize(11).Opacity(0.75),
                TextBlock("Artifact · " + capability.ArtifactLabel).Bold().FontSize(11),
                TextBlock("Execution · " + capability.ExecutionLabel).FontSize(11),
                TextBlock("Evidence · " + capability.EvidenceLabel).FontSize(11),
                TextBlock("Tool · " + capability.ToolLabel).FontSize(11),
                TextBlock(capability.Stale
                    ? "STALE · prior accepted snapshot" : capability.NextAction)
                    .FontSize(11).Opacity(0.75)
            ).Padding(7), () => Props.Navigate(stage.View))
                .Width(UiTokens.TileWidth).Height(UiTokens.TileHeight)
                .AutomationName("Open " + stage.Title + " workspace; artifact " +
                    capability.ArtifactLabel + "; execution " + capability.ExecutionLabel +
                    "; evidence " + capability.EvidenceLabel +
                    "; tool " + capability.ToolLabel);
        }

        Element summary;
        if (Props.Session is null)
        {
            summary = Border(VStack(8,
                TextBlock("1 · Open a published project").Bold().FontSize(17),
                TextBlock("Select a studio.project.json created by CircuitWeave. " +
                    "The existing Studio loader validates the manifest and the published artifact bytes."),
                Button("Open publication…", Props.OpenPublication)
                    .AutomationName("Choose a validated studio.project.json"),
                TextBlock("2 · Recent publications").Bold(),
                TextBlock("No persistent recent list is configured. Reopening through the picker " +
                    "always validates SHA-256 and byte lengths again.").FontSize(12),
                TextBlock("3 · Demonstration").Bold(),
                TextBlock("No bundled demonstration publication is available in this build. " +
                    "Synthetic smoke fixtures are not hardware results.").FontSize(12),
                Button("Inspect Physical prerequisites", () => Props.Navigate(WorkbenchView.Physical))
                    .AutomationName("Inspect physical report prerequisites without loading a project")
            ).Padding(12)).Background(Theme.LayerFill);
        }
        else
        {
            string title = UiSafetyPolicy.Preview(Props.Session.Project.Title, 130);
            summary = Border(VStack(7,
                TextBlock(title).Bold().FontSize(17),
                TextBlock(Props.Stale
                    ? $"Previous accepted snapshot · revision {Props.Revision} · STALE after refused or cancelled refresh"
                    : $"Accepted read-only snapshot · revision {Props.Revision}"),
                TextBlock($"{available} of 8 workspaces have displayable published content; " +
                    "this is NOT pipeline progress or proof. Execution and tool capability are " +
                    "unknown until separately inspected.").FontSize(12),
                Props.Stale
                    ? Button("Open another publication…", Props.OpenPublication)
                        .AutomationName("Replace stale workspace with a validated publication")
                    : Empty()
            ).Padding(12)).Background(Theme.LayerFill);
        }

        return ScrollView(VStack(13,
            TextBlock("Project Overview").Bold().FontSize(27),
            summary,
            TextBlock("Engineering workspaces · four independent status axes").Bold()
                .FontSize(15),
            HStack(12, StageCatalog.All.Take(4).Select(Tile).ToArray()),
            HStack(12, StageCatalog.All.Skip(4).Take(4).Select(Tile).ToArray()),
            TextBlock("Published bytes are not execution receipts, independent evidence, " +
                "or approved tools. Select a stage to inspect data and exact prerequisites.")
                .FontSize(12).Opacity(0.75)
        ).Padding(18));
    }
}
