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
            (session.SelectedCSharpHlsRootId is not null && !CSharpHlsRootSelection.IsSelectedView(session)) ||
            !string.Equals(session.Project.ProjectId, bindings.ProjectId, StringComparison.Ordinal) ||
            !string.Equals(session.Project.ProjectId, documents.ProjectId, StringComparison.Ordinal))
            return null;

        if (rootSelection)
        {
            // Integration root selection preserves the admitted manifest and publication path.
            if (Session is null || IsStale || !ReferenceEquals(Session.Project, session.Project) ||
                !ReferenceEquals(Session.Artifacts, session.Artifacts) ||
                !ReferenceEquals(Session.DesignCatalog, session.DesignCatalog) ||
                !ReferenceEquals(Session.CSharpHlsDesignIndex, session.CSharpHlsDesignIndex) ||
                !ReferenceEquals(Session.CSharpHlsProducerReceipt, session.CSharpHlsProducerReceipt) ||
                !ReferenceEquals(Session.ScheduledCandidate, session.ScheduledCandidate) ||
                Session.ProjectManifestSha256 != session.ProjectManifestSha256 ||
                session.SelectedCSharpHlsRootId is null ||
                !string.Equals(Session.ProjectPath, session.ProjectPath, StringComparison.Ordinal) ||
                documents.Revision != Documents.Revision ||
                !ReferenceEquals(Session.SourceMap, session.SourceMap) ||
                !ReferenceEquals(Session.SourceDependencies, session.SourceDependencies) ||
                !ReferenceEquals(Session.SourceInventory, session.SourceInventory) ||
                !ReferenceEquals(Session.CapturedSourceTexts, session.CapturedSourceTexts))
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

    // Freshness never rolls back to a captured render's value. Only a new
    // successful admission can clear stale; a watcher carries exact identity.
    public AcceptedWorkspaceState? TryMarkStale(AcceptedWorkspaceIdentity<StudioWorkspaceSession> expected)
    {
        if (!Identity.Matches(expected.Session, expected.Revision) || Session is null)
            return null;
        return IsStale ? this : new(Session, Bindings, Documents, true);
    }

    // A failed/cancelled candidate is not an accepted-state transition. A
    // refused ordinary revalidation of the current path makes freshness
    // unavailable, without asserting that bytes were actually mutated.
    public AcceptedWorkspaceState? TryRetainAfterUnprepared(
        AcceptedWorkspaceIdentity<StudioWorkspaceSession> expected, ProjectLoadGate gate,
        OperationTicket ticket, WorkspaceLoadResult outcome)
    {
        if (!Identity.Matches(expected.Session, expected.Revision) || !gate.Owns(ticket) ||
            outcome.Status is not (WorkspaceLoadStatus.Refused or WorkspaceLoadStatus.Cancelled) ||
            (!gate.IsCurrent(ticket) && outcome.Status != WorkspaceLoadStatus.Cancelled))
            return null;
        bool revalidationRefused = outcome.Status == WorkspaceLoadStatus.Refused &&
            Path is { } current && outcome.RevalidationPath is { } attempted && SamePath(current, attempted);
        bool observedChange = Session is { } accepted && outcome.ObservedPublication is { } observed &&
            SamePath(accepted.ProjectPath, observed.ProjectPath) && PublicationBytesDiffer(accepted, observed);
        return revalidationRefused || observedChange ? TryMarkStale(expected) : this;
    }

    private static bool PublicationBytesDiffer(StudioWorkspaceSession accepted, StudioWorkspaceSession observed)
    {
        if (accepted.ProjectManifestSha256 is { Length: 64 } prior &&
            observed.ProjectManifestSha256 is { Length: 64 } next &&
            !string.Equals(prior, next, StringComparison.OrdinalIgnoreCase))
            return true;
        // An admitted unpinned legacy manifest may stay unchanged while an
        // artifact changes. Compare observed actual identities, not filenames
        // or UI labels alone. No claim is made for absent observations.
        if (accepted.Artifacts.Count != observed.Artifacts.Count) return true;
        return !accepted.Artifacts.Select(a => (a.Artifact.Id, a.Artifact.Kind,
                a.Artifact.RelativePath, Sha: a.ActualSha256.ToUpperInvariant(), a.ActualSize))
            .ToHashSet().SetEquals(observed.Artifacts.Select(a => (a.Artifact.Id, a.Artifact.Kind,
                a.Artifact.RelativePath, Sha: a.ActualSha256.ToUpperInvariant(), a.ActualSize)));
    }

    private static bool SamePath(string left, string right)
    {
        try
        {
            return string.Equals(System.IO.Path.GetFullPath(left), System.IO.Path.GetFullPath(right),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private static DocumentWorkspace Normalize(DocumentWorkspace documents) =>
        documents.StageSecondary is { } secondary &&
        (!documents.Tabs.Contains(secondary) || documents.Active == secondary)
            ? documents with { StageSecondary = null } : documents;
}
