using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Pages;

/// <summary>Exact local request scope; not artifact admission or a new document store.</summary>
internal sealed class ArtifactDocumentViewRequest(
    StudioWorkspaceSession session, long revision, ArtifactDocumentIdentity identity)
{
    internal StudioWorkspaceSession Session { get; } = session;
    internal long Revision { get; } = revision;
    internal ArtifactDocumentIdentity Identity { get; } = identity;

    internal bool IsCurrent(StudioWorkspaceSession? current, long currentRevision,
        ArtifactDocumentIdentity currentIdentity, bool stale) =>
        !stale && ReferenceEquals(Session, current) &&
        Revision == currentRevision && Identity == currentIdentity;
}
