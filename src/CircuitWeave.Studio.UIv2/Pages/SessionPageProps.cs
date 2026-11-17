using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record SessionPageProps(StudioWorkspaceSession? Session, bool Stale);
internal sealed record HwirPageProps(StudioWorkspaceSession? Session, bool Stale,
    string? SelectedId, Action<string> SelectNode);
internal sealed record BindingsPageProps(StudioWorkspaceSession? Session,
    BindingMatrixSnapshot? Matrix, bool Stale, long Revision,
    BindingRowSelection? Selected, Action<BindingRowSelection> Select,
    Action<WorkbenchView> Navigate);
