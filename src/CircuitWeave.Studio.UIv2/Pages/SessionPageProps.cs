using CircuitWeave.Studio.Integration;
namespace CircuitWeave.Studio.UIv2.Pages;

// Only the S04 viewer currently consumes Revision. Kept optional to avoid
// breaking other stage page constructors until the shared document-key phase.
internal sealed record SessionPageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision = 0);
internal sealed record HwirPageProps(StudioWorkspaceSession? Session, bool Stale,
    string? SelectedId, Action<string> SelectNode);
