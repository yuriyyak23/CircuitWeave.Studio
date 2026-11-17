using CircuitWeave.Studio.Integration;
namespace CircuitWeave.Studio.UIv2.Pages;

// Revision is UI-only and advances only after a newly accepted publication.
internal sealed record SessionPageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision = 0);
internal sealed record HwirPageProps(StudioWorkspaceSession? Session, bool Stale,
    string? SelectedId, Action<string> SelectNode);
