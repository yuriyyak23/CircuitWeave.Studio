using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.UIv2.Services;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Xaml.Controls;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record OverviewProps(StudioWorkspaceSession? Session,
    Action<WorkbenchView> Navigate, Action OpenPublication, bool Stale, long Revision,
    Action ImportTemplate, Action<StudioArtifactInspection> OpenArtifact,
    Action OpenSetup, string? RepositorySamplePath, Action<string> OpenSample,
    bool ManifestWatchEnabled, string ManifestWatchNotice, Action ToggleManifestWatch,
    UiLanguage Language = UiLanguage.English, bool IsSelected = true,
    Action<string>? SelectCSharpHlsRoot = null,
    Action<StudioCSharpHlsRoot>? OpenCSharpHlsSource = null,
    Action<StudioCSharpHlsRoot>? OpenCSharpHlsHwirEndpoint = null,
    Action<StudioCSharpHlsRoot>? OpenCSharpHlsRtlEndpoint = null,
    Action? ImportCSharp = null, IReadOnlyList<string>? RecentPublications = null,
    Action<string>? OpenRecentPublication = null, ToolProfileSnapshot? ToolProfile = null,
    bool ToolsLoading = false,
    Action<StudioCompiledDesignKey, string>? SelectScheduledHwirNode = null,
    IReadOnlyList<StudioSavedScheduledVariant>? SavedScheduledVariants = null,
    string? SavedScheduledVariantsStatus = null,
    Action? DiscoverScheduledVariants = null,
    Action<StudioSavedScheduledVariant>? OpenScheduledVariant = null);

/// <summary>Four independent status axes; only accepted, read-only inputs are surfaced.</summary>
internal sealed class ProjectOverviewPage : Component<OverviewProps>
{
    private static string ScheduleMetrics(StudioCompiledDesign design, StudioCompiledDesign? current)
    {
        IReadOnlyList<StudioStructuralMetric> changes = current is null || current.Key == design.Key
            ? [] : StudioCompiledDesign.CompareStructural(current, design);
        string values = $"Structural · latency {design.LatencyCycles?.ToString() ?? "—"} cycles · II {design.InitiationIntervalCycles?.ToString() ?? "—"}";
        return changes.Count == 0 ? values : values + " · " +
            string.Join(" · ", changes.Select(metric => $"{metric.Name} Δ {metric.Delta:+0;-0;0}"));
    }

    private string? _lastFocusedIdentity;
    private long _focusRequestGeneration;
    private long _userInputGeneration;

    private static bool FocusIsWithin(Microsoft.UI.Xaml.DependencyObject expected,
        Microsoft.UI.Xaml.DependencyObject? focused)
    {
        for (Microsoft.UI.Xaml.DependencyObject? current = focused; current is not null;
            current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
            if (ReferenceEquals(current, expected)) return true;
        return false;
    }

    public override Element Render()
    {
        ElementRef<Button> overviewFocusRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.Button>();
        ElementRef<ScrollViewer> overviewRootRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.ScrollViewer>();
        bool isWindowActive = UseIsActive();
        string focusIdentity = $"{Props.Session?.Project.ProjectId ?? "no-project"}:{Props.Revision}";
        UseEffect(() =>
        {
            long request = Interlocked.Increment(ref _focusRequestGeneration);
            long inputAtRequest = -1;
            bool inputObservationEstablishedAtRequest = false;
            bool inputObservationLost = false;
            Microsoft.UI.Xaml.UIElement? inputRoot = null;
            Microsoft.UI.Xaml.RoutedEventHandler? loadedHandler = null;
            Microsoft.UI.Xaml.Controls.Button? pendingTarget = null;

            void RecordInput(object sender, Microsoft.UI.Xaml.RoutedEventArgs args) =>
                Interlocked.Increment(ref _userInputGeneration);

            bool FocusIsUnclaimed(Microsoft.UI.Xaml.Controls.Button target,
                Microsoft.UI.Xaml.DependencyObject? focused)
            {
                if (focused is null || ReferenceEquals(focused, target.XamlRoot.Content)) return true;
                if (overviewRootRef.Current is not { } root || !FocusIsWithin(root, focused))
                    return true;
                // WinUI may leave focus on a generic page container (including a
                // ScrollViewer) after route activation. Only an interactive control
                // inside this Overview is a competing page-level focus owner.
                return focused is not Microsoft.UI.Xaml.Controls.Control control ||
                    !control.IsTabStop || FocusIsWithin(target, focused);
            }

            bool RequestIsCurrent() => request == Volatile.Read(ref _focusRequestGeneration);
            bool InputIsUnchanged() => OverviewFocusPolicy.InputGenerationIsUnchanged(
                inputObservationEstablishedAtRequest, inputObservationLost, inputAtRequest,
                Volatile.Read(ref _userInputGeneration));

            bool EnsureInputListeners()
            {
                XamlRoot? xamlRoot = overviewRootRef.Current?.XamlRoot ?? overviewFocusRef.Current?.XamlRoot;
                if (xamlRoot?.Content is not Microsoft.UI.Xaml.UIElement root) return false;
                if (ReferenceEquals(inputRoot, root)) return true;
                if (inputRoot is not null)
                {
                    inputObservationLost = true;
                    inputRoot.KeyDown -= RecordInput;
                    inputRoot.PointerPressed -= RecordInput;
                }
                inputRoot = root;
                inputRoot.KeyDown += RecordInput;
                inputRoot.PointerPressed += RecordInput;
                if (inputAtRequest < 0 && !inputObservationEstablishedAtRequest)
                    inputAtRequest = Volatile.Read(ref _userInputGeneration);
                return !inputObservationLost && inputAtRequest >= 0;
            }

            // Establish the input baseline before any dispatcher delay. A later
            // attachment cannot prove that no user input happened in the gap.
            inputObservationEstablishedAtRequest = EnsureInputListeners();

            void RetryTargetReadiness(int nextAttempt)
            {
                if (OverviewFocusPolicy.ShouldRetryTargetReadiness(Props.IsSelected,
                    isWindowActive, RequestIsCurrent(), InputIsUnchanged(), nextAttempt))
                    ReactorApp.UIDispatcher?.TryEnqueue(() => TryFocusOverviewAction(nextAttempt));
            }

            void TryFocusOverviewAction(int attempt)
            {
                if (!OverviewFocusPolicy.CanAttempt(Props.IsSelected, isWindowActive,
                    RequestIsCurrent(), inputUnchanged: true, focusIsUnclaimed: true,
                    attempt: attempt)) return;
                if (!EnsureInputListeners())
                {
                    RetryTargetReadiness(attempt + 1);
                    return;
                }
                if (!InputIsUnchanged()) return;
                if (overviewFocusRef.Current is not { } target)
                {
                    RetryTargetReadiness(attempt + 1);
                    return;
                }
                pendingTarget = target;
                if (!target.IsLoaded)
                {
                    if (loadedHandler is not null) pendingTarget.Loaded -= loadedHandler;
                    loadedHandler = (_, _) =>
                    {
                        target.Loaded -= loadedHandler;
                        loadedHandler = null;
                        pendingTarget = null;
                        TryFocusOverviewAction(attempt);
                    };
                    target.Loaded += loadedHandler;
                    return;
                }
                Microsoft.UI.Xaml.DependencyObject? focusedBefore =
                    Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(target.XamlRoot)
                        as Microsoft.UI.Xaml.DependencyObject;
                bool focusIsUnclaimed = FocusIsUnclaimed(target, focusedBefore);
                if (!OverviewFocusPolicy.CanAttempt(Props.IsSelected, isWindowActive,
                    RequestIsCurrent(), InputIsUnchanged(), focusIsUnclaimed, attempt)) return;

                bool focusResult = target.Focus(FocusState.Keyboard);
                Microsoft.UI.Xaml.DependencyObject? focusedAfter =
                    Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(target.XamlRoot)
                        as Microsoft.UI.Xaml.DependencyObject;
                bool focusConfirmed = FocusIsWithin(target, focusedAfter);
                if (focusConfirmed)
                {
                    _lastFocusedIdentity = focusIdentity;
                    return;
                }

                bool focusIsStillUnclaimed = FocusIsUnclaimed(target, focusedAfter);
                if (OverviewFocusPolicy.ShouldRetry(focusConfirmed, Props.IsSelected,
                    isWindowActive, RequestIsCurrent(), InputIsUnchanged(), focusIsStillUnclaimed,
                    attempt + 1))
                    ReactorApp.UIDispatcher?.TryEnqueue(() => TryFocusOverviewAction(attempt + 1));
            }

            if (!Props.IsSelected)
                _lastFocusedIdentity = null;

            if (Props.IsSelected && isWindowActive &&
                !string.Equals(_lastFocusedIdentity, focusIdentity, StringComparison.Ordinal))
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!Props.IsSelected || !isWindowActive || !RequestIsCurrent()) return;
                    ReactorApp.UIDispatcher?.TryEnqueue(() => TryFocusOverviewAction(0));
                });

            return () =>
            {
                if (RequestIsCurrent()) Interlocked.Increment(ref _focusRequestGeneration);
                if (inputRoot is not null)
                {
                    inputRoot.KeyDown -= RecordInput;
                    inputRoot.PointerPressed -= RecordInput;
                }
                if (pendingTarget is { } target && loadedHandler is not null)
                    target.Loaded -= loadedHandler;
            };
        }, "project-overview-focus", isWindowActive, focusIdentity, Props.IsSelected);
        (double viewportWidth, Action<double> setViewportWidth) = UseState(1000d);
        bool compact = double.IsFinite(viewportWidth) && viewportWidth < 760;
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        IReadOnlyList<StageOverviewRow> rows = UseMemo(() => StageOverviewProjector.Build(
            session, Props.Stale, revision), new object[] { (object?)session ?? DBNull.Value, Props.Stale, revision });
        string T(string text) => OverviewUiStrings.Translate(text, Props.Language);
        string L(string en, string ru) => UiStrings.Label(en, ru, Props.Language);
        IReadOnlyList<string> recent = OverviewRecentHints.Project(Props.RecentPublications);
        ((long Revision, Dictionary<string, int> Offsets) pages, Action<(long Revision, Dictionary<string, int> Offsets)>? setPages) = UseState((Revision: -1L, Offsets: new Dictionary<string, int>(StringComparer.Ordinal)));
        Element Page<TItem>(string key, IReadOnlyList<TItem> items, Func<TItem, Element> render, int size = 24)
        {
            int offset = pages.Revision == revision ? pages.Offsets.GetValueOrDefault(key) : 0;
            if (offset >= items.Count) offset = 0;
            int end = Math.Min(items.Count, offset + size);
            void Move(int next)
            {
                Dictionary<string, int> offsets = pages.Revision == revision
                    ? new Dictionary<string, int>(pages.Offsets, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal);
                offsets[key] = next;
                setPages((revision, offsets));
            }
            return VStack(3,
                items.Count <= size ? Empty() : HStack(6,
                    Button(L("Previous", "Назад"), () => Move(offset - size)).IsEnabled(offset > 0),
                    TextBlock($"{offset + 1}–{end} / {items.Count}").FontSize(11),
                    Button(L("Next", "Далее"), () => Move(end)).IsEnabled(end < items.Count)),
                ForEach(items.Skip(offset).Take(size), render));
        }

        Element RecentPublications() => VStack(4,
            TextBlock(UiStrings.Recent(Props.Language)).Bold(),
            TextBlock(L("Untrusted path hints · each open revalidates the publication.",
                "Непроверенные пути · при открытии публикация проверяется заново."))
                .FontSize(11).TextWrapping(TextWrapping.Wrap),
            recent.Count == 0
                ? TextBlock(L("No recent publications.", "Нет недавних публикаций.")).FontSize(12)
                : VStack(4, ForEach(recent, hint => VStack(2,
                    TextBlock(UiSafetyPolicy.Preview(hint, 180)).FontSize(12).TextWrapping(TextWrapping.Wrap),
                    Button(L("Revalidate & open", "Проверить и открыть"), () =>
                    {
                        if (OverviewRecentHints.Project(Props.RecentPublications).Contains(hint, StringComparer.Ordinal))
                            Props.OpenRecentPublication?.Invoke(hint);
                    }).IsEnabled(Props.OpenRecentPublication is not null)
                        .AutomationName(L("Revalidate recent publication ", "Проверить недавнюю публикацию ") +
                            UiSafetyPolicy.Preview(hint, 180))
                ).WithKey(hint)))
        );

        Element ToolInventory() => VStack(3,
            TextBlock(L("Tool environment · passive inventory", "Инструментальная среда · пассивная инвентаризация")).Bold(),
            TextBlock(Props.ToolsLoading ? UiStrings.Loading(Props.Language)
                : Props.ToolProfile is { } profile
                    ? profile.Readiness + " · " + profile.ReasonCode
                    : L("Not inspected", "Не проверено")).FontSize(12).TextWrapping(TextWrapping.Wrap),
            TextBlock(UiStrings.ApprovalNotRun(Props.Language)).FontSize(11),
            Button(L("Open Tool Center", "Открыть центр инструментов"), () => Props.Navigate(WorkbenchView.Tools))
                .AutomationName(L("Open passive Tool Center", "Открыть пассивный центр инструментов"))
        );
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
            Props.ImportCSharp is not null
                ? Button(L("Import C# Solution / Project (draft)…", "Импорт C# решения / проекта (черновик)…"),
                    () => Props.ImportCSharp?.Invoke())
                    .AutomationName(L("Open C# project import draft", "Открыть черновик импорта проекта C#"))
                : Empty(),
            Button(T("Import C# Template… (local new file)"), Props.ImportTemplate)
                .AutomationName(T("Explicitly open local C sharp authoring template wizard")),
            ToolInventory(),
            Props.Session is null
                ? Border(VStack(7,
                    TextBlock(T("Start with a published Studio project")).Bold().FontSize(17),
                    TextBlock(T("Open studio.project.json using the native picker. The existing loader revalidates publication bytes; no build or EDA starts.")),
                    Button(T("Open published studio.project.json"), Props.OpenPublication)
                        .AutomationName(T("Open validated Studio project manifest"))
                        .Ref(overviewFocusRef),
                    Props.RecentPublications is not null ? RecentPublications() : Empty(),
                    Button(Props.RecentPublications is null ? T("Settings & Setup · Recent publications") :
                        UiStrings.Settings(Props.Language), Props.OpenSetup)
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
                    Props.Session.SyntheticAluExperiment is { } experiment
                        ? Border(VStack(4,
                            TextBlock(T("Experiment bundle · integrity checked, SyntheticOnly")).Bold(),
                            TextBlock(T("Scope") + ": " + experiment.Scope + " · " + experiment.Qualification +
                                " · " + experiment.Admission + " · graph " + Props.Session.Graph.Trust),
                            TextBlock(T("Mode") + ": " + experiment.RequestedMode + " → " + experiment.EffectiveMode +
                                " · Actual ADC " + experiment.ActualOpsAdc + " · Source→RTL " + experiment.SourceToRtl),
                            TextBlock(T("Top") + ": " + experiment.Top + " · " + T("Run") + ": " + experiment.RunId +
                                " · request SHA-256 " + experiment.RequestSha256).FontSize(11).TextWrapping(TextWrapping.Wrap),
                            TextBlock(T("Experiment artifact pins") + $": {experiment.VerifiedArtifactCount}/{experiment.DeclaredArtifactCount} verified · " +
                                string.Join("\n", experiment.ArtifactPaths)).FontSize(11).TextWrapping(TextWrapping.Wrap),
                            TextBlock(T("Checks") + ": " + experiment.Checks).FontSize(11).TextWrapping(TextWrapping.Wrap),
                            TextBlock(T("Validator SHA-256") + ": " + experiment.ValidatorDigest).FontSize(11).TextWrapping(TextWrapping.Wrap),
                            TextBlock(T("Manifest SHA-256") + ": " + experiment.ManifestSha256).FontSize(11).TextWrapping(TextWrapping.Wrap)
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty(),
                    VStack(3,
                        Button(T(Props.ManifestWatchEnabled ? "Stop watching publication manifest" : "Watch publication manifest"),
                            Props.ToggleManifestWatch)
                            .IsEnabled(!Props.Stale || Props.ManifestWatchEnabled)
                            .AutomationName(T(Props.ManifestWatchEnabled
                                ? "Stop watching accepted studio.project.json"
                                : "Start watching accepted studio.project.json; never reload automatically"))
                            .Ref(overviewFocusRef),
                        TextBlock(OverviewUiStrings.TranslateDynamic(Props.ManifestWatchNotice, Props.Language))
                            .FontSize(11).Opacity(0.72)
                    ),
                    RunPolicyPresentation.HasCSharpHls(Props.Session)
                        ? Border(VStack(3,
                            TextBlock(RunPolicyPresentation.AcceptedPolicy(Props.Language, Props.Session)).Bold(),
                            TextBlock(RunPolicyPresentation.AcceptedExecution(Props.Language)).FontSize(12),
                            TextBlock($"Publication SHA-256 · {Props.Session.ProjectManifestSha256 ?? "EvidenceUnavailable"} · UI revision {revision}")
                                .TextWrapping(TextWrapping.Wrap).FontSize(11),
                            TextBlock(UiStrings.Label(
                                "Requested mode/profile, applied mode/profile, authority and qualification · Unknown",
                                "Запрошенные режим и профиль, применённые режим и профиль, полномочия и квалификация · неизвестны",
                                Props.Language))
                                .TextWrapping(TextWrapping.Wrap).FontSize(11),
                            Props.Session.ScheduledCandidate is { } scheduledResult
                                ? TextBlock($"Scheduled output · {scheduledResult.PublicationStatus} · {scheduledResult.EvidenceStatus}\n" +
                                    $"Request {scheduledResult.RequestSha256} · Core snapshot {scheduledResult.CoreSnapshotSha256}\n" +
                                    $"HWIR {scheduledResult.HwirSha256} · RTL {scheduledResult.RtlSha256 ?? "EvidenceUnavailable"}")
                                    .TextWrapping(TextWrapping.Wrap).FontSize(11)
                                : Empty(),
                            TextBlock(RunPolicyPresentation.ReaderOnly(Props.Language)).FontSize(11)
                        ).Padding(9)).Background(Theme.CardBackground) : Empty(),
                    Props.Session.CSharpHlsDesignIndex is { } csharpIndex
                        ? Border(VStack(5,
                            TextBlock(T("Core C# HLS roots · StructuralOnly candidates")).Bold(),
                            TextBlock(T("Snapshot SHA-256") + ": " + csharpIndex.SnapshotSha256).FontSize(11),
                            Page("roots", csharpIndex.Roots, root => Border(VStack(3,
                                TextBlock((root.ModuleName ?? root.RootId) + " · " + root.Status).Bold(),
                                TextBlock(T("HWIR") + ": " + (root.HwirArtifactId ?? "not published") + " · " + (root.HwirSha256 ?? "—")),
                                TextBlock(T("RTL") + ": " + root.RtlStatus + " · " + (root.RtlArtifactId ?? root.RtlMessage) + " · mapping " + root.RtlMapping),
                                root.ExactRtlLocation is { } exactLocation
                                    ? VStack(3,
                                        TextBlock("Source " + exactLocation.SourcePath + ":" + exactLocation.SourceLine + ":" + exactLocation.SourceColumn +
                                            " → HWIR " + exactLocation.HwirOutputNodeId +
                                            " → RTL " + exactLocation.RtlModule + "." + exactLocation.RtlSignal +
                                            " @ " + exactLocation.RtlLine + ":" + exactLocation.RtlColumn).FontSize(11),
                                        Props.OpenCSharpHlsSource is { } openSource
                                            ? Button(T("Open exact mapped source"), () => openSource(root))
                                                .IsEnabled(!Props.Stale)
                                            : Empty(),
                                        Props.OpenCSharpHlsHwirEndpoint is { } openHwirEndpoint
                                            ? Button(T("Select exact HWIR output"), () => openHwirEndpoint(root))
                                                .IsEnabled(!Props.Stale)
                                            : Empty(),
                                        Props.OpenCSharpHlsRtlEndpoint is { } openRtlEndpoint
                                            ? Button(T("Open exact RTL location"), () => openRtlEndpoint(root))
                                                .IsEnabled(!Props.Stale)
                                            : Empty())
                                    : Empty(),
                                TextBlock(root.Message + (root.RtlStatus == "Refused" ? " · " + root.RtlMessage : "")).FontSize(11).Opacity(0.75),
                                Props.SelectCSharpHlsRoot is { } selectRoot && root.Status == "CandidateHwirPublished"
                                    ? Button(T("Select root in workspace"), () => selectRoot(root.RootId))
                                        .IsEnabled(!Props.Stale)
                                    : Empty(),
                                root.HwirArtifactId is { } hwirId && session is { } accepted && !Props.Stale
                                    ? Button(T("Open this root HWIR"), () =>
                                    {
                                        StudioArtifactInspection? artifact = accepted.Artifacts.SingleOrDefault(a =>
                                            a.Artifact.Id == hwirId && a.Artifact.Kind == CircuitWeave.Studio.Contracts.StudioArtifactKind.HardwareIr);
                                        if (artifact is not null) Props.OpenArtifact(artifact);
                                    }).AutomationName(T("Open root HWIR artifact") + " " + hwirId)
                                    : Empty(),
                                root.RtlArtifactId is { } rtlId && session is { } acceptedRtl && !Props.Stale
                                    ? Button(T("Open this root RTL"), () =>
                                    {
                                        StudioArtifactInspection? artifact = acceptedRtl.Artifacts.SingleOrDefault(a =>
                                            a.Artifact.Id == rtlId && a.Artifact.Kind == CircuitWeave.Studio.Contracts.StudioArtifactKind.SystemVerilog);
                                        if (artifact is not null) Props.OpenArtifact(artifact);
                                    }).AutomationName(T("Open root RTL artifact") + " " + rtlId)
                                    : Empty()
                            ).Padding(7)).Background(Theme.CardBackground).WithKey(root.RootId))
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty(),
                    Props.Session.DesignCatalog is { DefaultDesign: { } ramKey } ramCatalog &&
                    ramCatalog.Find(ramKey) is { RamArchitecture: { } ram } ramDesign
                        ? Border(VStack(5,
                            TextBlock("RAM architecture · CandidateOnly").Bold(),
                            TextBlock($"{ramDesign.RootId} · {ram.Strategy} · {ramDesign.RamPhysicalPins?.Selection ?? ram.SharedOpcode ?? "dedicated"}"),
                            TextBlock("BIR " + ram.RamBirSha256).TextWrapping(TextWrapping.Wrap),
                            HStack(6,
                                Button("Bindings", () => Props.Navigate(WorkbenchView.Bindings)),
                                Button("HWIR", () => Props.Navigate(WorkbenchView.Hwir)),
                                Button("Allocation", () => Props.Navigate(WorkbenchView.Optimization)))
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty(),
                    Props.Session.DesignCatalog is { } catalog && catalog.Designs.Any(design => design.Lineage is not null)
                        ? Border(VStack(5,
                            TextBlock(T("Scheduled architecture")).Bold(),
                            Page("designs", catalog.Designs.Where(design => design.Lineage is not null).ToArray(), design => Border(VStack(4,
                                TextBlock((design.RootId ?? design.Key.DesignId) + " · " + design.CompilationOutcome +
                                    (design.ProfileId is null ? "" : " · " + design.ProfileId)).Bold(),
                                TextBlock(T("Architecture") + ": " + (design.Lineage?.ArchitectureId ?? "unavailable") +
                                    " · " + T("BIR") + ": " + (design.Lineage?.BirId ?? "unavailable")),
                                TextBlock(T("Schedule") + ": " + (design.ScheduleSha256 ?? "not retained") +
                                    " · " + T("latency") + ": " + (design.LatencyCycles?.ToString() ?? "—") +
                                    " · II: " + (design.InitiationIntervalCycles?.ToString() ?? "—")).FontSize(11).TextWrapping(TextWrapping.Wrap),
                                design.Hwir is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } hwir &&
                                session is { } accepted && !Props.Stale
                                    ? Button(T("Open pinned HWIR"), () =>
                                    {
                                        StudioArtifactInspection? artifact = accepted.Artifacts.SingleOrDefault(a =>
                                            a.Artifact.Id == hwir.ArtifactId &&
                                            a.Artifact.Kind == CircuitWeave.Studio.Contracts.StudioArtifactKind.HardwareIr &&
                                            string.Equals(a.ActualSha256, hwir.RawSha256, StringComparison.OrdinalIgnoreCase));
                                        if (artifact is not null) Props.OpenArtifact(artifact);
                                    })
                                    : Empty(),
                                design.Lineage is { } lineage
                                    ? VStack(3,
                                        lineage.ConditionalUnits is { Count: > 0 } units
                                            ? VStack(3,
                                                TextBlock($"Conditional units · {units.Count}").Bold().FontSize(12),
                                                Page("units/" + design.Key.DesignId, units, unit => VStack(2,
                                                    TextBlock($"{unit.SelectorValue} ? {unit.TrueValue} : {unit.FalseValue} → {unit.Opcode} · {unit.ResourceId}[{unit.Instance}]")
                                                        .FontSize(11).TextWrapping(TextWrapping.Wrap),
                                                    TextBlock($"{unit.ResultValue} → {unit.Result.OperationId} · cycle {unit.Result.StartCycle} → HWIR {unit.Result.HwirNode}")
                                                        .FontSize(11).TextWrapping(TextWrapping.Wrap),
                                                    TextBlock($"Declared {unit.DelayPicoseconds} ps · latency {unit.ResultLatencyCycles} · occupancy {unit.OccupancyCycles} · FU II {unit.IssueIntervalCycles} cycles")
                                                        .FontSize(11).TextWrapping(TextWrapping.Wrap),
                                                    ForEach(unit.Operands, operand => TextBlock(
                                                        $"Input {operand.Slot} · {operand.TrueInput} / {operand.FalseInput} → {operand.InputMux} → HWIR {operand.RoutingValue.HwirNode}")
                                                        .FontSize(11).TextWrapping(TextWrapping.Wrap).WithKey(operand.InputMux))
                                                ).WithKey(unit.ResultValue)))
                                            : Empty(),
                                        TextBlock(T("Resource assignments")).Bold().FontSize(12),
                                        lineage.ResourceAssignments.Count == 0
                                            ? TextBlock(T("No validated schedule assignments are available.")).FontSize(11)
                                            : Page("assignments/" + design.Key.DesignId, lineage.ResourceAssignments, assignment => TextBlock(
                                                assignment.OperationId + " · cycle " + assignment.StartCycle +
                                                (assignment.ResourceId is { } resource
                                                    ? " · " + resource + "[" + assignment.InstanceId + "]"
                                                    : "")).FontSize(11).WithKey(assignment.OperationId)),
                                        ForEach(lineage.ResourceCapacities.OrderBy(item => item.Key),
                                            capacity => TextBlock(T("Capacity") + " · " + capacity.Key + ": " +
                                                capacity.Value + " · " + T("issue interval") + ": " +
                                                lineage.ResourceIssueIntervals.GetValueOrDefault(capacity.Key, 0))
                                                .FontSize(11).WithKey(capacity.Key)),
                                        lineage.FixedMapping is { } mapping
                                            ? VStack(4,
                                                TextBlock(T("Physical mapping")).Bold().FontSize(12),
                                                Page("mapping/" + design.Key.DesignId, mapping.Rows, row => TextBlock(
                                                    $"{row.RootId} · {row.LogicalNodeId} → {row.PhysicalNodeId} · " +
                                                    $"{row.PhysicalResourceId} · certified {row.CertifiedResourceId}[{row.CertifiedResourceInstance}] · " +
                                                    $"{row.StartCycle} {row.TimingUnit} · " +
                                                    $"latency {row.LatencyCycles} · occupancy {row.OccupancyCycles} · II {row.IssueIntervalCycles}")
                                                    .FontSize(11).TextWrapping(TextWrapping.Wrap)
                                                    .WithKey(row.RootId + "/" + row.LogicalNodeId)))
                                            : Empty(),
                                        TextBlock(T("Scheduled values")).Bold().FontSize(12),
                                        Page("values/" + design.Key.DesignId, lineage.Values, value => VStack(3,
                                            TextBlock(value.OperationId + " · " + T("HWIR node") + " " + value.HwirNode +
                                                " · cycle " + value.StartCycle).FontSize(11).TextWrapping(TextWrapping.Wrap),
                                            value.SourcePath is { } source
                                                ? TextBlock(source + (value.SpanStart is { } offset
                                                    ? " · " + T("source offset") + " " + offset : ""))
                                                    .FontSize(11).TextWrapping(TextWrapping.Wrap)
                                                : Empty(),
                                            value.ForwardingRegisters.Count > 0
                                                ? TextBlock(T("Forwarding registers") + " · " + string.Join(", ", value.ForwardingRegisters))
                                                    .FontSize(11).TextWrapping(TextWrapping.Wrap)
                                                : Empty(),
                                            Props.SelectScheduledHwirNode is { } selectScheduledHwirNode && !Props.Stale
                                                ? Button(T("Select HWIR node"), () => selectScheduledHwirNode(design.Key, value.LogicalValueId))
                                                    .AutomationName(T("Select HWIR node") + " " + value.HwirNode)
                                                : Empty()).WithKey(value.LogicalValueId))
                                    )
                                    : TextBlock(T("No retained schedule lineage is available.")).FontSize(11)
                            ).Padding(8)).Background(Theme.CardBackground).WithKey(design.Key.DesignId), 2)
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty(),
                    Props.Session.DesignCatalog?.Designs.Any(design => design.Lineage is not null) == true
                        ? Border(VStack(5,
                            TextBlock(T("Saved architecture variants")).Bold(),
                            TextBlock(Props.SavedScheduledVariantsStatus ?? T("Find saved variants of this root to compare them."))
                                .FontSize(11).TextWrapping(TextWrapping.Wrap),
                            Props.DiscoverScheduledVariants is { } discover
                                ? Button(T("Refresh saved variants"), discover).IsEnabled(!Props.Stale)
                                : Empty(),
                            Props.SavedScheduledVariants is not { Count: > 0 } savedVariants
                                ? Empty()
                                : ForEach(savedVariants, saved => Border(VStack(4,
                                    TextBlock((saved.Design.RootId ?? saved.Design.Key.DesignId) +
                                        (saved.IsCurrent ? " · " + T("current") : " · " + T("saved")) +
                                        " · " + saved.Design.CompilationOutcome).Bold(),
                                    TextBlock(T("Architecture") + ": " + (saved.Design.Lineage?.ArchitectureId ?? "—") +
                                        " · " + T("profile") + ": " + (saved.Design.ProfileId ?? "—")).FontSize(11),
                                    TextBlock(T("Schedule") + ": " + (saved.Design.ScheduleSha256 ?? "—") +
                                        " · " + ScheduleMetrics(saved.Design,
                                            savedVariants.FirstOrDefault(item => item.IsCurrent && item.Design.RootId == saved.Design.RootId)
                                                ?.Design))
                                        .FontSize(11).TextWrapping(TextWrapping.Wrap),
                                    !saved.IsCurrent && savedVariants.FirstOrDefault(item =>
                                        item.IsCurrent && item.Design.RootId == saved.Design.RootId)?.Design is { } baseline
                                        ? TextBlock(StudioCompiledDesign.CompareVariants(baseline, saved.Design).Reason)
                                            .FontSize(11).TextWrapping(TextWrapping.Wrap)
                                        : Empty(),
                                    saved.Design.Lineage is { } variantLineage
                                        ? VStack(3, TextBlock(variantLineage.DedicatedForwarding
                                                ? T("Dedicated forwarding") : T("Streaming forwarding")).FontSize(11),
                                            ForEach(variantLineage.ResourceCapacities.OrderBy(item => item.Key), item =>
                                        {
                                            global::CircuitWeave.Studio.Integration.StudioScheduleResourceAssignment[] assigned = variantLineage.ResourceAssignments
                                                .Where(assignment => assignment.ResourceId == item.Key).ToArray();
                                            int instances = assigned.Select(assignment => assignment.InstanceId).Distinct().Count();
                                            return TextBlock(item.Key + " · " + T("assigned instances") + " " + instances +
                                                "/" + item.Value + " · " + T("assignments") + " " + assigned.Length +
                                                " · " + T("issue interval") + " " +
                                                variantLineage.ResourceIssueIntervals[item.Key])
                                                .FontSize(11).TextWrapping(TextWrapping.Wrap).WithKey(item.Key);
                                        }))
                                        : Empty(),
                                    Props.OpenScheduledVariant is { } openVariant && !saved.IsCurrent && !Props.Stale
                                        ? Button(T("Open saved variant"), () => openVariant(saved))
                                            .IsEnabled(saved.Design.Hwir?.PinStatus == StudioCatalogArtifactPinStatus.Pinned)
                                            .AutomationName(T("Open saved variant for ") +
                                                (saved.Design.RootId ?? saved.Design.Key.DesignId))
                                        : Empty()
                                ).Padding(7)).Background(Theme.CardBackground)
                                    .WithKey(saved.Design.Key.ManifestSha256 + ":" + saved.Design.Key.DesignId))
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty(),
                    Props.Session.CSharpHlsProducerReceipt is { } producerReceipt
                        ? Border(VStack(3,
                            TextBlock(T("Core producer receipt · CandidateOnly")).Bold(),
                            TextBlock($"Receipt root · {producerReceipt.DefaultRootId} · selected root · {Props.Session.SelectedCSharpHlsRootId ?? "unselected"}")
                                .TextWrapping(TextWrapping.Wrap),
                            TextBlock($"Manifest SHA-256 · {producerReceipt.ManifestSha256}\nAtomic receipt SHA-256 · {producerReceipt.AtomicReceiptSha256 ?? "unavailable"}")
                                .TextWrapping(TextWrapping.Wrap).FontSize(11),
                            TextBlock(T("Profile") + ": " + producerReceipt.ProfileId + " · " + producerReceipt.Configuration + " · " + producerReceipt.TargetFramework),
                            TextBlock(T("Snapshot SHA-256") + ": " + producerReceipt.SnapshotSha256).FontSize(11),
                            TextBlock(T("Request SHA-256") + ": " + producerReceipt.RequestSha256).FontSize(11),
                            TextBlock(T("RTL candidates") + ": " + (producerReceipt.RtlArtifactIds.Count == 0
                                ? T("none published") : string.Join(", ", producerReceipt.RtlArtifactIds)) + " · mapping " +
                                (session?.CSharpHlsDesignIndex is { } receiptIndex
                                    ? string.Join(", ", receiptIndex.Roots.Select(root => root.RootId + "=" + root.RtlMapping))
                                    : "unavailable") +
                                " · " + T("verification NotRun"))
                        ).Padding(9)).Background(Theme.CardBackground)
                        : Empty(),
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
        ).Padding(14)).Ref(overviewRootRef).OnSizeChanged((_, args) =>
        {
            double nextWidth = args.NewSize.Width;
            if (double.IsFinite(nextWidth) && Math.Abs(nextWidth - viewportWidth) >= 1)
                setViewportWidth(nextWidth);
        });
    }
}
