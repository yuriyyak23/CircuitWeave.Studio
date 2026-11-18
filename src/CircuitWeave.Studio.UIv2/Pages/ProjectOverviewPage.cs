using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record OverviewProps(StudioWorkspaceSession? Session,
    Action<WorkbenchView> Navigate, Action OpenPublication, bool Stale, long Revision,
    Action ImportTemplate, Action<StudioArtifactInspection> OpenArtifact,
    Action OpenSetup);

/// <summary>Four independent status axes; only accepted, read-only inputs are surfaced.</summary>
internal sealed class ProjectOverviewPage : Component<OverviewProps>
{
    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        IReadOnlyList<StageOverviewRow> rows = StageOverviewProjector.Build(
            session, Props.Stale, revision);

        Element Row(StageOverviewRow item) => Border(VStack(4,
            HStack(8,
                VStack(3,
                    TextBlock($"{(int)item.Stage.Id:00} · {item.Stage.Title}")
                        .Bold().FontSize(14),
                    TextBlock(item.Stage.Subtitle).FontSize(11).Opacity(0.7)
                ).Width(168),
                TextBlock(item.ArtifactSummary).Width(124).FontSize(12)
                    .AutomationName("Artifact: " + item.ArtifactSummary),
                TextBlock(item.Execution.ToString()).Width(94).FontSize(12)
                    .AutomationName("Execution: " + item.Execution),
                TextBlock(item.Evidence.ToString()).Width(105).FontSize(12)
                    .AutomationName("Evidence: " + item.Evidence),
                TextBlock(item.Tool == OverviewToolState.NotInspected
                    ? "Not inspected" : item.Tool.ToString()).Width(106).FontSize(12)
                    .AutomationName("Tool: " + item.Tool),
                Button("Open", () => Props.Navigate(item.Stage.View))
                    .Width(75).AutomationName("Open " + item.Stage.Title + " workspace")
            ),
            TextBlock(item.NextAction).FontSize(11).Opacity(0.72)
        ).Padding(7)).Background(Theme.CardBackground)
            .WithKey(item.Stage.Id.ToString());

        return ScrollView(VStack(10,
            TextBlock("Project Overview").Bold().FontSize(24),
            Button("Import C# Template… (local new file)", Props.ImportTemplate)
                .AutomationName("Explicitly open local C sharp authoring template wizard"),
            Props.Session is null
                ? Border(VStack(7,
                    TextBlock("Start with a published Studio project").Bold().FontSize(17),
                    TextBlock("Open studio.project.json using the native picker. " +
                        "The existing loader revalidates publication bytes; no build or EDA starts."),
                    Button("Open published studio.project.json", Props.OpenPublication)
                        .AutomationName("Open validated Studio project manifest"),
                    Button("Settings & Setup · Recent publications", Props.OpenSetup)
                        .AutomationName("Open accessible setup wizard and recent publications"),
                    TextBlock("Recent entries are untrusted local hints; reopening uses the validated loader. " +
                        "A bundled demonstration is not available yet.")
                        .FontSize(11).Opacity(0.7)
                ).Padding(12)).Background(Theme.CardBackground)
                : VStack(5,
                    TextBlock(UiSafetyPolicy.Preview(Props.Session.Project.Title, 140))
                        .Bold().FontSize(15),
                    TextBlock("Accepted read-only snapshot · status axes do not imply compilation, equivalence or signoff.")
                        .FontSize(11).Opacity(0.7),
                    Props.Stale
                        ? Border(VStack(4,
                            TextBlock("STALE · previous accepted capture retained").Bold(),
                            TextBlock("Open the publication again to revalidate bytes. " +
                                "Old selections and evidence cannot become current by navigation."),
                            Button("Re-open publication…", Props.OpenPublication)
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty()
                ),
            VStack(5,
                TextBlock("Guided tasks").Bold().FontSize(14),
                ForEach(rows.Where(item => item.Guide is not null), item =>
                {
                    OverviewGuidedTask task = item.Guide!;
                    return VStack(3,
                        Button(task.Title, () =>
                        {
                            if (task.CanOpen && ReferenceEquals(session, Props.Session) &&
                                revision == Props.Revision && !Props.Stale)
                                Props.Navigate(item.Stage.View);
                        }).IsEnabled(task.CanOpen)
                          .AutomationName(task.Title),
                        TextBlock(task.Detail).FontSize(12)
                    ).WithKey(item.Stage.Id.ToString());
                })
            ),
            TextBlock("Pipeline workspaces · inspect the published data, not a computed completion score")
                .Bold().FontSize(14),
            HStack(8,
                TextBlock("WORKSPACE").Width(168).FontSize(11),
                TextBlock("ARTIFACT").Width(124).FontSize(11),
                TextBlock("EXECUTION").Width(94).FontSize(11),
                TextBlock("EVIDENCE").Width(105).FontSize(11),
                TextBlock("TOOL").Width(106).FontSize(11),
                TextBlock("VIEW").Width(75).FontSize(11)
            ).Opacity(0.7).Padding(7),
            ForEach(rows, Row),
            Props.Session is null ? Empty() : VStack(7,
                TextBlock("Exact admitted artifacts · separate document tabs").Bold().FontSize(14),
                TextBlock("Open only exact SHA/byte-length admissions; a stage tab is not an artifact tab.")
                    .FontSize(11),
                ForEach(Props.Session.Artifacts.Take(16).Where(x =>
                    ArtifactDocumentIdentity.Capture(Props.Session, Props.Revision, x) is not null),
                    item => Button(item.Artifact.Kind + " · " + item.Artifact.Id,
                        () => Props.OpenArtifact(item))
                        .AutomationName("Open exact inspected artifact " + item.Artifact.Id)
                        .WithKey(item.Artifact.Id)),
                Props.Session.Artifacts.Count > 16
                    ? TextBlock("Only the first 16 inspected artifacts are shown in this bounded picker.")
                        .FontSize(11) : Empty()
            ),
            TextBlock("Presence means inspected data only. Execution needs scoped producer observations; " +
                "evidence needs independent authority; tool readiness needs an approved profile.")
                .FontSize(11).Opacity(0.7).Padding(4)
        ).Padding(14));
    }
}
