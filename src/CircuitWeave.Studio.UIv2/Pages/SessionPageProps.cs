using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Source;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record SessionPageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision = 0);
internal sealed record HwirPageProps(StudioWorkspaceSession? Session, bool Stale,
    string? SelectedId, Action<string> SelectNode);
internal sealed record SourcePageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision, Action OpenPublication, Action<SourceWorkspaceSelection?> ShowSourceDetails);
internal sealed record RtlPageProps(StudioWorkspaceSession? Session, bool Stale, long Revision);
