using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record OverviewProps(StudioWorkspaceSession? Session,
    Action<WorkbenchView> Navigate, Action OpenPublication, bool Stale, long Revision,
    Action ImportTemplate, Action<StudioArtifactInspection> OpenArtifact,
    Action OpenSetup, string? RepositorySamplePath, Action<string> OpenSample,
    bool ManifestWatchEnabled, string ManifestWatchNotice, Action ToggleManifestWatch,
    UiLanguage Language = UiLanguage.English);

/// <summary>Four independent status axes; only accepted, read-only inputs are surfaced.</summary>
internal sealed class ProjectOverviewPage : Component<OverviewProps>
{
    public override Element Render()
    {
        (double viewportWidth, Action<double> setViewportWidth) = UseState(1000d);
        bool compact = double.IsFinite(viewportWidth) && viewportWidth < 760;
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        IReadOnlyList<StageOverviewRow> rows = StageOverviewProjector.Build(
            session, Props.Stale, revision);
        string T(string text) => OverviewUiStrings.Translate(text, Props.Language);
        string StageTitle(StageOverviewRow item) => OverviewUiStrings.StageTitle(item.Stage.Id, Props.Language);

        Element Row(StageOverviewRow item)
        {
            string artifact = OverviewUiStrings.ArtifactSummary(item, Props.Language);
            string execution = OverviewUiStrings.State(item.Execution.ToString(), Props.Language);
            string evidence = OverviewUiStrings.State(item.Evidence.ToString(), Props.Language);
            string tool = T(item.Tool == OverviewToolState.NotInspected ? "Not inspected" : item.Tool.ToString());
            string actionName = OverviewUiStrings.WorkspaceAutomationName(item.Stage.Id, Props.Language);
            Element open = Button(T("Open"), () => Props.Navigate(item.Stage.View))
                .AutomationName(actionName);

            Element details = compact
                ? VStack(3,
                    TextBlock(T("ARTIFACT") + ": " + artifact).FontSize(12)
                        .AutomationName(T("Artifact") + ": " + artifact),
                    TextBlock(T("EXECUTION") + ": " + execution).FontSize(12)
                        .AutomationName(T("Execution") + ": " + execution),
                    TextBlock(T("EVIDENCE") + ": " + evidence).FontSize(12)
                        .AutomationName(T("Evidence") + ": " + evidence),
                    TextBlock(T("TOOL") + ": " + tool).FontSize(12)
                        .AutomationName(T("Tool") + ": " + tool),
                    open
                )
                : HStack(8,
                VStack(3,
                TextBlock($"{(int)item.Stage.Id:00} · {StageTitle(item)}")
                        .Bold().FontSize(14),
                    TextBlock(OverviewUiStrings.StageSubtitle(item.Stage.Id, item.Stage.Subtitle, Props.Language)).FontSize(11).Opacity(0.7)
                ).Width(168),
                TextBlock(artifact).Width(124).FontSize(12)
                    .AutomationName(T("Artifact") + ": " + artifact),
                TextBlock(execution).Width(94).FontSize(12)
                    .AutomationName(T("Execution") + ": " + execution),
                TextBlock(evidence).Width(105).FontSize(12)
                    .AutomationName(T("Evidence") + ": " + evidence),
                TextBlock(tool).Width(106).FontSize(12)
                    .AutomationName(T("Tool") + ": " + tool),
                open.Width(75)
            );

            return Border(VStack(4,
                compact
                    ? VStack(3,
                        TextBlock($"{(int)item.Stage.Id:00} · {StageTitle(item)}").Bold().FontSize(14),
                        TextBlock(OverviewUiStrings.StageSubtitle(item.Stage.Id, item.Stage.Subtitle, Props.Language)).FontSize(11).Opacity(0.7))
                    : Empty(),
                details,
                TextBlock(OverviewUiStrings.TranslateDynamic(item.NextAction, Props.Language)).FontSize(11).Opacity(0.72)
            ).Padding(7)).Background(Theme.CardBackground)
                .WithKey(item.Stage.Id.ToString());
        }

        return ScrollView(VStack(10,
            TextBlock(T("Project Overview")).Bold().FontSize(24),
            Button(T("Import C# Template… (local new file)"), Props.ImportTemplate)
                .AutomationName(T("Explicitly open local C sharp authoring template wizard")),
            Props.Session is null
                ? Border(VStack(7,
                    TextBlock(T("Start with a published Studio project")).Bold().FontSize(17),
                    TextBlock(T("Open studio.project.json using the native picker. The existing loader revalidates publication bytes; no build or EDA starts.")),
                    Button(T("Open published studio.project.json"), Props.OpenPublication)
                        .AutomationName(T("Open validated Studio project manifest")),
                    Button(T("Settings & Setup · Recent publications"), Props.OpenSetup)
                        .AutomationName(T("Open accessible setup wizard and recent publications")),
                    Props.RepositorySamplePath is { } samplePath
                        ? VStack(5,
                            Button(T("Open repository sample · StructuralOnly"), () => Props.OpenSample(samplePath))
                                .AutomationName(T("Explicitly open HybridCPU repository sample; no tools or producer are started")),
                            TextBlock(T("HybridCPU Studio examples is a repository test sample, not producer output. It is opened explicitly through the validated publication loader; no tools or producer start."))
                                .FontSize(11).Opacity(0.7))
                        : TextBlock(T("The repository sample is unavailable in this installation. Recent entries are untrusted local hints; reopening uses the validated loader."))
                            .FontSize(11).Opacity(0.7)
                ).Padding(12)).Background(Theme.CardBackground)
                : VStack(5,
                    TextBlock(UiSafetyPolicy.Preview(Props.Session.Project.Title, 140))
                        .Bold().FontSize(15),
                    TextBlock(T("Accepted read-only snapshot · status axes do not imply compilation, equivalence or signoff."))
                        .FontSize(11).Opacity(0.7),
                    Props.Session.ArtifactSetCoherence == StudioArtifactSetCoherence.Unavailable
                        ? Border(VStack(3,
                            TextBlock(T("ARTIFACT COHERENCE UNAVAILABLE · unpinned publication")).Bold(),
                            TextBlock(T("Artifact SHA-256 or byte length is missing or does not match the inspection. The files may belong to different publication generations."))
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty(),
                    VStack(3,
                        Button(T(Props.ManifestWatchEnabled ? "Stop watching publication manifest" : "Watch publication manifest"),
                            Props.ToggleManifestWatch)
                            .IsEnabled(!Props.Stale || Props.ManifestWatchEnabled)
                            .AutomationName(T(Props.ManifestWatchEnabled
                                ? "Stop watching accepted studio.project.json"
                                : "Start watching accepted studio.project.json; never reload automatically")),
                        TextBlock(OverviewUiStrings.TranslateDynamic(Props.ManifestWatchNotice, Props.Language))
                            .FontSize(11).Opacity(0.72)
                    ),
                    Props.Stale
                        ? Border(VStack(4,
                            TextBlock(T("STALE · previous accepted capture retained")).Bold(),
                            TextBlock(T("Open the publication again to revalidate bytes. Old selections and evidence cannot become current by navigation.")),
                            Button(T("Re-open publication…"), Props.OpenPublication)
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty()
                ),
            VStack(5,
                TextBlock(T("Guided tasks")).Bold().FontSize(14),
                ForEach(rows.Where(item => item.Guide is not null), item =>
                {
                    OverviewGuidedTask task = item.Guide!;
                    return VStack(3,
                        Button(OverviewUiStrings.TranslateDynamic(task.Title, Props.Language), () =>
                        {
                            if (task.CanOpen && ReferenceEquals(session, Props.Session) &&
                                revision == Props.Revision && !Props.Stale)
                                Props.Navigate(item.Stage.View);
                        }).IsEnabled(task.CanOpen)
                          .AutomationName(OverviewUiStrings.TranslateDynamic(task.Title, Props.Language)),
                        TextBlock(OverviewUiStrings.TranslateDynamic(task.Detail, Props.Language)).FontSize(12)
                    ).WithKey(item.Stage.Id.ToString());
                })
            ),
            TextBlock(T("Pipeline workspaces · inspect the published data, not a computed completion score"))
                .Bold().FontSize(14),
            compact ? Empty() : HStack(8,
                TextBlock(T("WORKSPACE")).Width(168).FontSize(11),
                TextBlock(T("ARTIFACT")).Width(124).FontSize(11),
                TextBlock(T("EXECUTION")).Width(94).FontSize(11),
                TextBlock(T("EVIDENCE")).Width(105).FontSize(11),
                TextBlock(T("TOOL")).Width(106).FontSize(11),
                TextBlock(T("VIEW")).Width(75).FontSize(11)
            ).Opacity(0.7).Padding(7),
            ForEach(rows, Row),
            Props.Session is null ? Empty() : VStack(7,
                TextBlock(T("Exact admitted artifacts · separate document tabs")).Bold().FontSize(14),
                TextBlock(T("Open only exact SHA/byte-length admissions; a stage tab is not an artifact tab."))
                    .FontSize(11),
                ForEach(Props.Session.Artifacts.Take(16).Where(x =>
                    ArtifactDocumentIdentity.Capture(Props.Session, Props.Revision, x) is not null),
                    item => Button(item.Artifact.Kind + " · " + item.Artifact.Id,
                        () => Props.OpenArtifact(item))
                        .AutomationName(T("Open exact inspected artifact") + " " + item.Artifact.Id)
                        .WithKey(item.Artifact.Id)),
                Props.Session.Artifacts.Count > 16
                    ? TextBlock(T("Only the first 16 inspected artifacts are shown in this bounded picker."))
                        .FontSize(11) : Empty()
            ),
            TextBlock(T("Presence means inspected data only. Execution needs scoped producer observations; evidence needs independent authority; tool readiness needs an approved profile."))
                .FontSize(11).Opacity(0.7).Padding(4)
        ).Padding(14)).OnSizeChanged((_, args) =>
        {
            double nextWidth = args.NewSize.Width;
            if (double.IsFinite(nextWidth) && Math.Abs(nextWidth - viewportWidth) >= 1)
                setViewportWidth(nextWidth);
        });
    }
}
