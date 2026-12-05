using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Services;

namespace CircuitWeave.Studio.UIv2.State;

/// <summary>One UI-thread commit value for data already admitted by Integration.
/// Never loads artifacts, admits publications or asserts hardware evidence.
/// </summary>
internal sealed class AcceptedWorkspaceState
{
    private AcceptedWorkspaceState(StudioWorkspaceSession? session, BindingMatrixSnapshot? bindings,
        DocumentWorkspace documents, bool stale)
    {
        Session = session;
        Bindings = bindings;
        Documents = documents;
        IsStale = stale;
    }

    public static AcceptedWorkspaceState Initial { get; } = new(null, null, DocumentWorkspace.Initial, false);
    public StudioWorkspaceSession? Session { get; }
    public BindingMatrixSnapshot? Bindings { get; }
    public DocumentWorkspace Documents { get; }
    public bool IsStale { get; }
    public string? Path => Session?.ProjectPath;
    public AcceptedWorkspaceIdentity<StudioWorkspaceSession> Identity => new(Session, Documents.Revision);

    // Caller supplies the result of the existing loader/root selection and reader.
    // Null means no commit: the caller keeps this exact previous state.
    public AcceptedWorkspaceState? TryAccept(
        AcceptedWorkspaceIdentity<StudioWorkspaceSession> expected, ProjectLoadGate gate,
        OperationTicket ticket, CancellationToken cancellation, StudioWorkspaceSession session,
        BindingMatrixSnapshot bindings, DocumentWorkspace documents, bool rootSelection = false)
    {
        if (!Identity.Matches(expected.Session, expected.Revision) ||
            !gate.IsCurrent(ticket) || cancellation.IsCancellationRequested ||
            !string.Equals(session.Project.ProjectId, bindings.ProjectId, StringComparison.Ordinal) ||
            !string.Equals(session.Project.ProjectId, documents.ProjectId, StringComparison.Ordinal))
            return null;

        if (rootSelection)
        {
            // Integration root selection preserves the admitted manifest and publication path.
            if (Session is null || IsStale || !ReferenceEquals(Session.Project, session.Project) ||
                !string.Equals(Session.ProjectPath, session.ProjectPath, StringComparison.Ordinal) ||
                documents.Revision != Documents.Revision)
                return null;
        }
        else if (Documents.Revision == long.MaxValue || documents.Revision != Documents.Revision + 1)
            return null;

        return new(session, bindings, Normalize(documents), false);
    }

    public AcceptedWorkspaceState? TryWithDocuments(
        AcceptedWorkspaceIdentity<StudioWorkspaceSession> expected,
        DocumentWorkspace previous, DocumentWorkspace next)
    {
        if (!Identity.Matches(expected.Session, expected.Revision) ||
            !ReferenceEquals(Documents, previous) ||
            next.Revision != Documents.Revision ||
            !string.Equals(next.ProjectId, Documents.ProjectId, StringComparison.Ordinal))
            return null;
        return new(Session, Bindings, Normalize(next), IsStale);
    }

    public AcceptedWorkspaceState? TryWithBindings(
        AcceptedWorkspaceIdentity<StudioWorkspaceSession> expected, BindingMatrixSnapshot? next)
    {
        if (Session is null || !Identity.Matches(expected.Session, expected.Revision) ||
            (next is not null && !string.Equals(next.ProjectId, Session.Project.ProjectId, StringComparison.Ordinal)))
            return null;
        return new(Session, next, Documents, IsStale);
    }

    public AcceptedWorkspaceState? TryWithStale(
        AcceptedWorkspaceIdentity<StudioWorkspaceSession> expected, bool stale)
    {
        if (!Identity.Matches(expected.Session, expected.Revision) || (Session is null && stale))
            return null;
        return stale == IsStale ? this : new(Session, Bindings, Documents, stale);
    }

    private static DocumentWorkspace Normalize(DocumentWorkspace documents) =>
        documents.StageSecondary is { } secondary &&
        (!documents.Tabs.Contains(secondary) || documents.Active == secondary)
            ? documents with { StageSecondary = null } : documents;
}
