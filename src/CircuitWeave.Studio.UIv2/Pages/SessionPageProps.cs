using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.Export.GraphLayouts;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.WaveformViewers;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record SessionPageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision = 0, string? SelectedHwirNode = null,
    ToolProfileSnapshot? ToolProfile = null, bool ToolsLoading = false,
    Func<StudioWorkspaceSession, long, string, string, CancellationToken, Task<ViewerOpenResult>>? PrepareGtkWave = null,
    Func<StudioWorkspaceSession, long, ViewerLaunchPreview, CancellationToken, Task<ViewerOpenResult>>? OpenGtkWave = null, Action? OpenProducer = null);
internal sealed record HwirPageProps(StudioWorkspaceSession? Session, bool Stale,
    string? SelectedId, Action<string> SelectNode, long Revision,
    UiLanguage Language = UiLanguage.English, bool GraphvizReady = false,
    Func<StudioGraphSnapshot, CancellationToken, Task<GraphvizLayoutResult>>? RunGraphviz = null,
    Func<string, Task<string?>>? SaveGraphvizSvg = null);
internal sealed record SourcePageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision, Action OpenPublication, Action<SourceWorkspaceSelection?> ShowSourceDetails,
    SourceComparisonPin? Pinned, Action<SourceComparisonPin?> Pin,
    SourceEditorUiState EditorState, Action<SourceEditorUiState> SaveEditorState,
    Action? OpenProducer, Action<StudioCSharpHlsRoot>? OpenHwirEndpoint, Action<StudioCSharpHlsRoot>? OpenRtlEndpoint,
    UiLanguage Language = UiLanguage.English);
internal sealed record BindingsPageProps(StudioWorkspaceSession? Session,
    BindingMatrixSnapshot? Matrix, bool Stale, long Revision,
    BindingRowSelection? Selected, Action<BindingRowSelection> Select,
    Action<WorkbenchView> Navigate,
    Action<string, string?> SelectArtifacts, bool ArtifactChoiceBusy,
    Action CancelArtifactChoice, Action ChangeArtifactChoice, Action? OpenProducer,
    UiLanguage Language = UiLanguage.English);
internal sealed record RtlPageProps(StudioWorkspaceSession? Session, bool Stale, long Revision,
    ToolProfileSnapshot? ToolProfile = null, bool ToolsLoading = false,
    Func<StudioWorkspaceSession, long, RtlDocumentIdentity, CancellationToken,
        Task<VeribleLintResult>>? RunVeribleLint = null,
    Func<StudioWorkspaceSession, long, RtlDocumentIdentity, CancellationToken,
        Task<VeribleFormatResult>>? RunVeribleFormat = null,
    Func<StudioWorkspaceSession, long, RtlDocumentIdentity, CancellationToken,
        Task<IverilogSyntaxCheckResult>>? RunIverilogCompileCheck = null,
    Action<RtlPhysicalHandoff>? PreparePhysical = null);

internal sealed record ToolCenterPageProps(ToolProfileSnapshot Profile,
    bool Loading, bool Inspecting, Action BrowseProfile, Action Refresh,
    Action<string> Inspect, Action CancelInspection, Action OpenSetup,
    Action<string> InspectNextpnrVersion, Action? InspectAll = null,
    string? PassiveBatchStatus = null);
