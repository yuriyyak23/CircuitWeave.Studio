using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;

namespace CircuitWeave.Studio.UIv2.Services;

internal enum WorkspaceOpenKind { Publication, Solution, Reload }

/// <summary>UI open intent, not a producer request or evidence identity.</summary>
internal sealed record WorkspaceLoadRequest(
    string Candidate, WorkspaceOpenKind Kind = WorkspaceOpenKind.Publication,
    string? ExpectedProjectId = null, bool OpenSources = false, bool OpenHwir = false,
    string? ProducerRequestSha256 = null, byte[]? ProducerReceiptBytes = null);

internal enum WorkspaceLoadStatus { Prepared, Refused, Cancelled, Superseded }

/// <summary>Prepared is not committed; only the UI owns acceptance.</summary>
internal sealed record WorkspaceLoadResult
{
    private WorkspaceLoadResult(WorkspaceLoadStatus status, PreparedWorkspaceLoad? prepared, string? error)
    {
        Status = status;
        Prepared = prepared;
        Error = error;
    }

    public WorkspaceLoadStatus Status { get; }
    public PreparedWorkspaceLoad? Prepared { get; }
    public string? Error { get; }

    internal static WorkspaceLoadResult Ready(PreparedWorkspaceLoad prepared) =>
        new(WorkspaceLoadStatus.Prepared, prepared, null);
    internal static WorkspaceLoadResult Refused(string error) =>
        new(WorkspaceLoadStatus.Refused, null, error);
    internal static WorkspaceLoadResult Cancelled() =>
        new(WorkspaceLoadStatus.Cancelled, null, null);

    // Caller reads exact ticket/accepted identity on the owning UI thread.
    // Supersession wins over cancellation; obsolete completions cannot update UI.
    public WorkspaceLoadResult AtDelivery(bool ownsOperation, CancellationToken token) =>
        !ownsOperation ? new(WorkspaceLoadStatus.Superseded, null, null) :
        token.IsCancellationRequested ? Cancelled() : this;
}

internal sealed record PreparedWorkspaceLoad(
    StudioWorkspaceSession Session, BindingMatrixSnapshot Bindings,
    StudioSolutionFile? Solution, bool OpenSources, bool OpenHwir)
{
    // Revision is chosen at commit from the latest accepted document model,
    // not from a render captured before asynchronous admission.
    public DocumentWorkspace CreateDocuments(DocumentWorkspace current)
    {
        DocumentWorkspace next = current.NewSnapshot(Session.Project.ProjectId);
        if (Solution is not null) next = Solution.RestoreTabs(next);
        if (OpenSources) next = next.Open(WorkbenchView.Sources);
        if (OpenHwir) next = next.Open(WorkbenchView.Hwir);
        return next;
    }
}

/// <summary>Stateless preparation over the existing admission and read-only binding paths.
/// No Reactor, operation gate, accepted-state write, producer invocation or alternate loader.
/// Delegate seams permit orchestration tests without filesystem/WinUI or fabricated admission.
/// </summary>
internal sealed class WorkspaceLoadCoordinator(
    Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> openPublication,
    Func<string, string, ReadOnlyMemory<byte>, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> openProducerPublication,
    Func<StudioWorkspaceSession, CancellationToken, Task<BindingMatrixSnapshot>> readBindings,
    Func<string, CancellationToken, Task<StudioSolutionFile>>? readSolution = null)
{
    public async Task<WorkspaceLoadResult> PrepareAsync(WorkspaceLoadRequest request,
        DocumentWorkspace reloadDocuments, IEnumerable<string> reloadInputs, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (!Enum.IsDefined(request.Kind))
                return WorkspaceLoadResult.Refused("Unsupported workspace open route.");
            if ((request.ProducerReceiptBytes is null) != (request.ProducerRequestSha256 is null))
                return WorkspaceLoadResult.Refused("Core C# HLS request digest and receipt must be supplied together.");

            StudioSolutionFile? solution = request.Kind switch
            {
                WorkspaceOpenKind.Solution => await (readSolution is null
                    ? Task.Run(() => StudioSolutionFile.Read(request.Candidate), token)
                    : readSolution(request.Candidate, token)).ConfigureAwait(false),
                WorkspaceOpenKind.Reload => StudioSolutionFile.Create(request.Candidate, reloadInputs, reloadDocuments),
                _ => null
            };

            token.ThrowIfCancellationRequested();
            string publication = solution?.Publication ?? request.Candidate;
            StudioLoadResult<StudioWorkspaceSession> response =
                request.ProducerReceiptBytes is { } receipt && request.ProducerRequestSha256 is { } digest
                    ? await openProducerPublication(publication, digest, receipt, token).ConfigureAwait(false)
                    : await openPublication(publication, token).ConfigureAwait(false);

            token.ThrowIfCancellationRequested();
            if (!response.Success || response.Value is null)
                return WorkspaceLoadResult.Refused(response.Error ?? "Publication not accepted");
            StudioWorkspaceSession session = response.Value;
            if (request.ExpectedProjectId is not null &&
                !string.Equals(session.Project.ProjectId, request.ExpectedProjectId, StringComparison.Ordinal))
                return WorkspaceLoadResult.Refused("Repository sample identity changed · accepted snapshot retained.");

            BindingMatrixSnapshot bindings = await readBindings(session, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!string.Equals(bindings.ProjectId, session.Project.ProjectId, StringComparison.Ordinal))
                return WorkspaceLoadResult.Refused("Binding projection belongs to a different project.");

            return WorkspaceLoadResult.Ready(new(session, bindings, solution, request.OpenSources, request.OpenHwir));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return WorkspaceLoadResult.Cancelled();
        }
        catch (Exception ex)
        {
            return WorkspaceLoadResult.Refused(ex.GetType().Name + " · " + ex.Message);
        }
    }
}
