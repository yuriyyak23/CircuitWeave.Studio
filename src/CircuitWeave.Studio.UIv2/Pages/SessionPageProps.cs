using CircuitWeave.Studio.Integration;
namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record SessionPageProps(StudioWorkspaceSession? Session, bool Stale, long Revision = 0);
internal sealed record HwirPageProps(StudioWorkspaceSession? Session, bool Stale,
    string? SelectedId, Action<string> SelectNode);

