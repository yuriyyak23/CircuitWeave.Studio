using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record OverviewProps(StudioWorkspaceSession? Session,
    Action<WorkbenchView> Navigate, Action OpenPublication);

internal sealed class ProjectOverviewPage : Component<OverviewProps>
{
    public override Element Render()
    {
        Element Tile(StageDefinition stage)
        {
            StageAvailability availability = StageAvailabilityProjector.For(stage.Id, Props.Session);
            string state = availability.State switch
            {
                StageDataState.AvailableUnqualified => "Data present · unqualified",
                StageDataState.NoProject => "No project",
                _ => "No published artifact"
            };

            return Button(VStack(7,
                TextBlock($"{(int)stage.Id:00} · {stage.Title}").Bold().FontSize(17),
                TextBlock(stage.Subtitle).FontSize(12).Opacity(0.75),
                TextBlock(state).FontSize(12),
                TextBlock(string.Join(" · ", stage.Tools.Take(2)))
                    .FontSize(11).Opacity(0.65)
            ).Padding(8), () => Props.Navigate(stage.View))
                .Width(UiTokens.TileWidth).Height(UiTokens.TileHeight)
                .AutomationName("Open " + stage.Title + " workspace");
        }

        return ScrollView(VStack(18,
            TextBlock("Project Overview").Bold().FontSize(28),
            TextBlock(Props.Session is null
                ? "No publication loaded. Select studio.project.json to inspect real compiler artifacts."
                : UiSafetyPolicy.Preview(Props.Session.Project.Title, 180) +
                  " · immutable read-only publication · NOT VERIFIED"),
            Props.Session is null
                ? Button("Open publication…", Props.OpenPublication)
                : TextBlock("Select an engineering stage. A tile indicates data presence, never hardware proof."),
            HStack(12, StageCatalog.All.Take(4).Select(Tile).ToArray()),
            HStack(12, StageCatalog.All.Skip(4).Take(4).Select(Tile).ToArray()),
            TextBlock("All stage tools are descriptive. Opening any page cannot compile, execute EDA or upgrade evidence.")
                .FontSize(12).Opacity(0.7)
        ).Padding(22));
    }
}

