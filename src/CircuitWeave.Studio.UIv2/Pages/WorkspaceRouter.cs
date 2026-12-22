using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Export.GraphLayouts;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Comparison;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Traceability;
using CircuitWeave.Studio.UIv2.Views;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.Services;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;

namespace CircuitWeave.Studio.UIv2.Pages;

internal static class WorkspaceRouter
{
    internal static Element Render(WorkbenchView view, bool isSelected,
        StudioWorkspaceSession? session,
        Action<WorkbenchView> navigate, Action browse, string? selectedNode,
        Action<string> selectNode, bool stale, long revision,
        Action<SourceWorkspaceSelection?> showSourceDetails,
        BindingMatrixSnapshot? bindings, BindingRowSelection? selectedBinding,
        Action<BindingRowSelection> selectBinding,
        SourceComparisonPin? pinnedSource, Action<SourceComparisonPin?> pinSource,
        SourceEditorUiState sourceEditor, Action<SourceEditorUiState> saveSourceEditor,
        Action<string, string?> selectBindingArtifacts, bool bindingChoiceBusy,
        Action cancelBindingArtifacts, Action changeBindingArtifacts,
        Action openImportTemplate, ImportTemplateUiState importTemplateState,
        Action browseImportSource, Action browseImportDestination,
        Action createImportTemplate, Action cancelImportTemplate,
        Action<ImportTemplateUiState> saveImportTemplate,
        ToolProfileSnapshot toolProfile, bool toolsLoading, bool toolInspecting,
        Action browseToolProfile, Action refreshTools, Action<string> inspectTool,
        Action cancelToolInspection, Action<string> inspectNextpnrVersion,
        Action<string, string, YosysWslAnalysisMode>? runPhysicalYosys, bool physicalYosysRunning,
        YosysWslStructuralResult? physicalYosysResult, Action cancelPhysicalYosys,
        Action<string, string>? runPhysicalNextpnr, bool physicalNextpnrRunning,
        NextpnrWslPhysicalResult? physicalNextpnrResult, Action cancelPhysicalNextpnr,
        Action<string, string>? runPhysicalOpenRoad, bool physicalOpenRoadRunning,
        OpenRoadWslPhysicalResult? physicalOpenRoadResult, Action cancelPhysicalOpenRoad,
        Action<string, string>? runPhysicalPower, bool physicalPowerRunning,
        OpenRoadWslPhysicalResult? physicalPowerResult, Action cancelPhysicalPower,
        Action<string, string>? runPhysicalOpenSta, bool physicalOpenStaRunning,
        OpenStaWslTimingResult? physicalOpenStaResult, Action cancelPhysicalOpenSta,
        ExactSourceTarget? definitionTarget,
        TraceabilitySnapshot? traceBaseline, Action<TraceabilitySnapshot?> pinTraceBaseline,
        Action<StudioArtifactInspection> openArtifact, ComparisonPageProps compareProps,
        string? repositorySamplePath, Action<string> openSample,
        bool manifestWatchEnabled, string manifestWatchNotice, Action toggleManifestWatch,
        SettingsSetupProps settings, Action openSetup, UiLanguage language = UiLanguage.English,
        bool graphvizReady = false,
        Func<StudioGraphSnapshot, CancellationToken, Task<GraphvizLayoutResult>>? runGraphviz = null,
        Func<string, Task<string?>>? saveGraphvizSvg = null,
        Func<StudioWorkspaceSession, long, string, string, CancellationToken, Task<CircuitWeave.Studio.WaveformViewers.ViewerOpenResult>>? prepareGtkWave = null,
        Func<StudioWorkspaceSession, long, CircuitWeave.Studio.WaveformViewers.ViewerLaunchPreview, CancellationToken, Task<CircuitWeave.Studio.WaveformViewers.ViewerOpenResult>>? openGtkWave = null,
        Func<StudioWorkspaceSession, long, RtlDocumentIdentity, CancellationToken, Task<VeribleLintResult>>? runVeribleLint = null,
        Func<StudioWorkspaceSession, long, RtlDocumentIdentity, CancellationToken, Task<VeribleFormatResult>>? runVeribleFormat = null,
        Func<StudioWorkspaceSession, long, RtlDocumentIdentity, CancellationToken, Task<IverilogSyntaxCheckResult>>? runIverilogCompileCheck = null,
        RtlPhysicalHandoff? physicalHint = null, Action<RtlPhysicalHandoff>? preparePhysical = null,
        Action<string>? selectCSharpHlsRoot = null,
        Action<StudioCSharpHlsRoot>? openCSharpHlsSource = null,
        Action<StudioCSharpHlsRoot>? openCSharpHlsHwirEndpoint = null,
        Action<StudioCSharpHlsRoot>? openCSharpHlsRtlEndpoint = null,
        OperationState<PhysicalOperationKind>? physicalOperation = null,
        Action? importCSharp = null, IReadOnlyList<string>? recentPublications = null,
        Action<string>? openRecentPublication = null, Action? inspectAllTools = null,
        string? passiveBatchStatus = null,
        Action<StudioCompiledDesignKey, string>? selectScheduledHwirNode = null,
        IReadOnlyList<StudioSavedScheduledVariant>? savedScheduledVariants = null,
        string? savedScheduledVariantsStatus = null, Action? discoverScheduledVariants = null,
        Action<StudioSavedScheduledVariant>? openScheduledVariant = null,
        IReadOnlyList<StudioSavedRamVariant>? openedRamVariants = null, string? ramDiscoveryStatus = null,
        Action<bool>? discoverRamVariants = null, Action<StudioSavedRamVariant>? openRamVariant = null,
        Action<StudioSavedRamVariant>? resumeRamVariant = null,
        Action<StudioRamTargetSubject>? inspectRamTarget = null,
        Action? stopSavedRamSearch = null,
        CSharpHlsBuildCoordinator.PolicyAttempt? policyAttempt = null, object? backendHistoryStamp = null) => view switch
    {
        WorkbenchView.Overview => Microsoft.UI.Reactor.Factories.Component<
            ProjectOverviewPage, OverviewProps>(new(session, navigate, browse, stale, revision,
                openImportTemplate, openArtifact, openSetup, repositorySamplePath, openSample,
                manifestWatchEnabled, manifestWatchNotice, toggleManifestWatch, language,
                IsSelected: isSelected, SelectCSharpHlsRoot: selectCSharpHlsRoot,
                OpenCSharpHlsSource: openCSharpHlsSource,
                OpenCSharpHlsHwirEndpoint: openCSharpHlsHwirEndpoint,
                OpenCSharpHlsRtlEndpoint: openCSharpHlsRtlEndpoint,
                SelectScheduledHwirNode: selectScheduledHwirNode,
                ImportCSharp: importCSharp, RecentPublications: recentPublications,
                OpenRecentPublication: openRecentPublication, ToolProfile: toolProfile, ToolsLoading: toolsLoading,
                SavedScheduledVariants: savedScheduledVariants, SavedScheduledVariantsStatus: savedScheduledVariantsStatus,
                DiscoverScheduledVariants: discoverScheduledVariants, OpenScheduledVariant: openScheduledVariant)),
        WorkbenchView.ImportTemplate => Microsoft.UI.Reactor.Factories.Component<
            ImportTemplatePage, ImportTemplatePageProps>(new(importTemplateState,
                browseImportSource, browseImportDestination, createImportTemplate,
                cancelImportTemplate, saveImportTemplate)),
        WorkbenchView.Sources => RamCatalogPage.Wrap(session, stale, 1, Microsoft.UI.Reactor.Factories.Component<
            SourceWorkspacePage, SourcePageProps>(new(session, stale, revision, browse, showSourceDetails, pinnedSource, pinSource,
                sourceEditor, saveSourceEditor, importCSharp, openCSharpHlsHwirEndpoint, openCSharpHlsRtlEndpoint, language))
            .WithKey("s01:" + StageIdentity(session, revision))),
        WorkbenchView.Bindings => RamCatalogPage.Wrap(session, stale, 2, Microsoft.UI.Reactor.Factories.Component<
            BindingsWorkspacePage, BindingsPageProps>(new(
                session, bindings, stale, revision, selectedBinding, selectBinding, navigate,
                selectBindingArtifacts, bindingChoiceBusy, cancelBindingArtifacts, changeBindingArtifacts,
                importCSharp, language))
            .WithKey("bindings:" + StageIdentity(session, revision))),
        WorkbenchView.Hwir => RamCatalogPage.Wrap(session, stale, 3, Microsoft.UI.Reactor.Factories.Component<
            HwirWorkspacePage, HwirPageProps>(new(session, stale, selectedNode, selectNode, revision,
                language, graphvizReady, runGraphviz, saveGraphvizSvg))
            .WithKey("s03:" + StageIdentity(session, revision) +
                ":graphviz:" + (GraphvizActionPolicy.ProfileIdentity(toolProfile) ?? "unavailable"))),
        WorkbenchView.Optimization => RamCatalogPage.Wrap(session, stale, 4, Microsoft.UI.Reactor.Factories.Component<
            OptimizationWorkspacePage, SessionPageProps>(new(session, stale, revision, OpenProducer: importCSharp))
            .WithKey("s04:" + StageIdentity(session, revision)),
            openedRamVariants, ramDiscoveryStatus, discoverRamVariants, openRamVariant, resumeRamVariant,
            stopSavedRamSearch: stopSavedRamSearch),
        WorkbenchView.Rtl => RamCatalogPage.Wrap(session, stale, 5, Microsoft.UI.Reactor.Factories.Component<
            RtlWorkspacePage, RtlPageProps>(new(session, stale, revision,
                toolProfile, toolsLoading || toolInspecting, runVeribleLint, runVeribleFormat,
                runIverilogCompileCheck, preparePhysical))
            .WithKey("s05:" + StageIdentity(session, revision) +
                ":verible:" + (VeribleActionPolicy.ProfileIdentity(toolProfile) ?? "unavailable") +
                ":format:" + (VeribleActionPolicy.FormatProfileIdentity(toolProfile) ?? "unavailable") +
                ":iverilog:" + (IverilogActionPolicy.ProfileIdentity(toolProfile) ?? "unavailable"))),
        WorkbenchView.Simulation => RamCatalogPage.Wrap(session, stale, 6, Microsoft.UI.Reactor.Factories.Component<
            SimulationStagePage, SessionPageProps>(new(session, stale, revision, selectedNode,
                toolProfile, toolsLoading, prepareGtkWave, openGtkWave))
            .WithKey("s06:" + StageIdentity(session, revision))),
        WorkbenchView.Verification => RamCatalogPage.Wrap(session, stale, 7, Microsoft.UI.Reactor.Factories.Component<
            VerificationWorkspacePage, VerificationPageProps>(new(session, stale, revision,
                selectedNode, selectNode, definitionTarget, traceBaseline, pinTraceBaseline, policyAttempt, openArtifact,
                backendHistoryStamp))
            .WithKey("s07:" + StageIdentity(session, revision))),
        WorkbenchView.Physical => RamCatalogPage.Wrap(session, stale, 8, Microsoft.UI.Reactor.Factories.Component<
            PhysicalWorkspacePage, PhysicalPageProps>(new(session, stale, navigate, revision, Browse: browse,
                ToolProfile: toolProfile, ToolsLoading: toolsLoading,
                Language: language, InspectNextpnrVersion: inspectNextpnrVersion,
                ToolInspecting: toolInspecting, CancelToolInspection: cancelToolInspection,
                RunYosys: runPhysicalYosys, YosysRunning: physicalYosysRunning,
                YosysResult: physicalYosysResult, CancelYosys: cancelPhysicalYosys,
                RunNextpnr: runPhysicalNextpnr, NextpnrRunning: physicalNextpnrRunning,
                NextpnrResult: physicalNextpnrResult, CancelNextpnr: cancelPhysicalNextpnr,
                RunOpenRoad: runPhysicalOpenRoad, OpenRoadRunning: physicalOpenRoadRunning,
                OpenRoadResult: physicalOpenRoadResult, CancelOpenRoad: cancelPhysicalOpenRoad,
                RunPower: runPhysicalPower, PowerRunning: physicalPowerRunning,
                PowerResult: physicalPowerResult, CancelPower: cancelPhysicalPower,
                RunOpenSta: runPhysicalOpenSta, OpenStaRunning: physicalOpenStaRunning,
                OpenStaResult: physicalOpenStaResult, CancelOpenSta: cancelPhysicalOpenSta, Handoff: physicalHint, Operation: physicalOperation))
            .WithKey("s08:" + StageIdentity(session, revision)), inspectTarget: isSelected ? inspectRamTarget : null),
        WorkbenchView.Tools => Microsoft.UI.Reactor.Factories.Component<
            ToolCenterWorkspacePage, ToolCenterPageProps>(new(toolProfile, toolsLoading,
                toolInspecting, browseToolProfile, refreshTools,
                inspectTool, cancelToolInspection, openSetup, inspectNextpnrVersion,
                inspectAllTools, passiveBatchStatus)),
        WorkbenchView.Settings => Microsoft.UI.Reactor.Factories.Component<
            SettingsSetupPage, SettingsSetupProps>(settings),
        WorkbenchView.Comparison => Microsoft.UI.Reactor.Factories.Component<
            ComparisonWorkspacePage, ComparisonPageProps>(compareProps),
        WorkbenchView.Diagnostics => Microsoft.UI.Reactor.Factories.Component<
            DiagnosticsWorkspacePage, SessionPageProps>(new(session, stale, revision))
            .WithKey("diagnostics:" + StageIdentity(session, revision)),
        _ => Microsoft.UI.Reactor.Factories.TextBlock("Unknown view")
    };
    private static string StageIdentity(StudioWorkspaceSession? session, long revision) =>
        $"{revision}:{session?.ProjectManifestSha256}:{session?.Project.ProjectId}:{session?.SelectedCSharpHlsRootId}";

    internal static Element RenderArtifact(ArtifactDocumentIdentity key,
        StudioWorkspaceSession? session, bool stale, long revision,
        int? line, Action<int> selectLine) => Microsoft.UI.Reactor.Factories.Component<
            ArtifactDocumentPanel, ArtifactDocumentProps>(new(key, session, revision,
                stale, line, selectLine)).WithKey(
                    "artifact:" + key.ProjectId + ":" + key.Revision + ":" +
                    key.ArtifactId + ":" + key.Sha256 + ":" + key.ViewKind);
}

