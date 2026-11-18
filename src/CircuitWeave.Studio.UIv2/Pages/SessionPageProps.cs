using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.UIv2.Settings;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record SessionPageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision = 0);
internal sealed record HwirPageProps(StudioWorkspaceSession? Session, bool Stale,
    string? SelectedId, Action<string> SelectNode, long Revision);
internal sealed record SourcePageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision, Action OpenPublication, Action<SourceWorkspaceSelection?> ShowSourceDetails,
    SourceComparisonPin? Pinned, Action<SourceComparisonPin?> Pin,
    SourceEditorUiState EditorState, Action<SourceEditorUiState> SaveEditorState);
internal sealed record BindingsPageProps(StudioWorkspaceSession? Session,
    BindingMatrixSnapshot? Matrix, bool Stale, long Revision,
    BindingRowSelection? Selected, Action<BindingRowSelection> Select,
    Action<WorkbenchView> Navigate,
    Action<string, string?> SelectArtifacts, bool ArtifactChoiceBusy,
    Action CancelArtifactChoice, Action ChangeArtifactChoice);
internal sealed record RtlPageProps(StudioWorkspaceSession? Session, bool Stale, long Revision);

internal sealed record ToolCenterPageProps(ToolProfileSnapshot Profile,
    bool Loading, bool Inspecting, Action BrowseProfile, Action Refresh,
    Action<string> Inspect, Action CancelInspection,
    PassiveSetupInspection Setup, Action InspectSetup, Action OpenSetup);
