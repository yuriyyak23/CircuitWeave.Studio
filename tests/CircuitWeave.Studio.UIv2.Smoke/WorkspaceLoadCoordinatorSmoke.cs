using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;

internal static class WorkspaceLoadCoordinatorSmoke
{
    public static async Task<int> RunAsync()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Workspace load coordinator smoke: " + name);
        }

        // TEST-ONLY DTOs and delegates, not admitted production publications.
        const string publication = "TEST-ONLY/studio.project.json";
        var session = new StudioWorkspaceSession(publication,
            new StudioProjectManifest(StudioContractVersions.Project, "p", "TEST-ONLY", []),
            new StudioGraphSnapshot(StudioContractVersions.Graph, "p", "top", "TEST-ONLY", [], []),
            [], null, null, null, null, []);
        var matrix = BindingMatrixSnapshot.Empty("p", BindingMatrixAvailability.NoArtifact, "TEST-ONLY");
        var blockedMatrix = BindingMatrixSnapshot.Empty("p", BindingMatrixAvailability.Blocked, "TEST-ONLY");
        var docs = DocumentWorkspace.Initial.NewSnapshot("p").Open(WorkbenchView.Simulation);
        var solution = StudioSolutionFile.Create(publication, ["TEST-ONLY/a.csproj"], docs);
        var request = new WorkspaceLoadRequest(publication);
        var receipt = new byte[] { 1, 2, 3 };
        string digest = new('a', 64);
        int opens = 0, producerOpens = 0, reads = 0, solutionReads = 0;
        string? actualPath = null, actualDigest = null;
        StudioWorkspaceSession? bindingSession = null;
        ReadOnlyMemory<byte> actualReceipt = default;

        Task<StudioLoadResult<StudioWorkspaceSession>> Open(string path, CancellationToken token)
        {
            opens++;
            actualPath = path;
            return Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(session, null));
        }
        Task<StudioLoadResult<StudioWorkspaceSession>> OpenProducer(string path, string sha,
            ReadOnlyMemory<byte> bytes, CancellationToken token)
        {
            producerOpens++;
            actualPath = path;
            actualDigest = sha;
            actualReceipt = bytes;
            return Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(session, null));
        }
        Task<BindingMatrixSnapshot> Read(StudioWorkspaceSession accepted, CancellationToken token)
        {
            reads++;
            bindingSession = accepted;
            return Task.FromResult(matrix);
        }
        Task<StudioSolutionFile> ReadSolution(string path, CancellationToken token)
        {
            solutionReads++;
            return Task.FromResult(solution);
        }

        var coordinator = new WorkspaceLoadCoordinator(Open, OpenProducer, Read, ReadSolution);
        Task<WorkspaceLoadResult> Prepare(WorkspaceLoadRequest value, CancellationToken token = default) =>
            coordinator.PrepareAsync(value, docs, ["TEST-ONLY/reload.csproj"], token);

        WorkspaceLoadResult normal = await Prepare(request with { OpenSources = true });
        Check(normal.Status == WorkspaceLoadStatus.Prepared && normal.Prepared is { } &&
            ReferenceEquals(normal.Prepared.Session, session) && ReferenceEquals(normal.Prepared.Bindings, matrix) &&
            opens == 1 && producerOpens == 0 && reads == 1 && actualPath == publication, "ordinary open routing");
        var staged = normal.Prepared ?? throw new InvalidOperationException("Missing prepared result.");
        var nextDocs = staged.CreateDocuments(docs);
        Check(nextDocs.Revision == docs.Revision + 1 && nextDocs.Active == WorkbenchView.Sources &&
            !nextDocs.Tabs.Contains(WorkbenchView.Simulation), "new publication resets previous tabs");
        Check(docs.Revision == 1 && docs.Active == WorkbenchView.Simulation &&
            !docs.Tabs.Contains(WorkbenchView.Sources), "preparation does not mutate prior documents");
        Check(ReferenceEquals(bindingSession, session), "bindings receive the admitted reference");

        WorkspaceLoadResult solutionResult = await Prepare(new("TEST-ONLY/project.cwsolution", WorkspaceOpenKind.Solution));
        var stagedSolution = solutionResult.Prepared ?? throw new InvalidOperationException("Missing solution result.");
        Check(solutionReads == 1 && actualPath == publication && stagedSolution.Solution == solution &&
            stagedSolution.CreateDocuments(docs).Active == WorkbenchView.Simulation, "solution routes through ordinary loader");
        WorkspaceLoadResult reload = await Prepare(new(publication, WorkspaceOpenKind.Reload, OpenHwir: true));
        var stagedReload = reload.Prepared ?? throw new InvalidOperationException("Missing reload result.");
        Check(solutionReads == 1 && stagedReload.Solution?.CSharpInputs.SequenceEqual(["TEST-ONLY/reload.csproj"]) == true &&
            stagedReload.CreateDocuments(docs).Tabs.Contains(WorkbenchView.Simulation) &&
            stagedReload.CreateDocuments(docs).Active == WorkbenchView.Hwir, "reload restores tabs and local inputs");

        int ordinaryBefore = opens;
        WorkspaceLoadResult producer = await Prepare(request with
            { ProducerRequestSha256 = digest, ProducerReceiptBytes = receipt });
        Check(producer.Status == WorkspaceLoadStatus.Prepared && producerOpens == 1 && opens == ordinaryBefore &&
            actualPath == publication && actualDigest == digest && actualReceipt.Span.SequenceEqual(receipt),
            "receipt-bound route preserves exact digest and bytes without fallback");
        int readsBefore = reads;
        Check((await Prepare(request with { ProducerRequestSha256 = digest })).Status == WorkspaceLoadStatus.Refused &&
            (await Prepare(request with { ProducerReceiptBytes = receipt })).Status == WorkspaceLoadStatus.Refused &&
            opens == ordinaryBefore && producerOpens == 1 && reads == readsBefore, "incomplete receipt pair fails before admission");
        Check((await Prepare(request with { Kind = (WorkspaceOpenKind)123 })).Status == WorkspaceLoadStatus.Refused &&
            opens == ordinaryBefore && reads == readsBefore, "unknown route refused");
        Check((await Prepare(request with { ExpectedProjectId = "other" })).Status == WorkspaceLoadStatus.Refused &&
            reads == readsBefore, "wrong sample identity refuses before binding read");

        var refused = new WorkspaceLoadCoordinator(
            (_, _) => Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(null, "TEST-ONLY refusal")),
            OpenProducer, Read);
        WorkspaceLoadResult refusal = await refused.PrepareAsync(request, docs, [], default);
        Check(refusal.Status == WorkspaceLoadStatus.Refused && refusal.Prepared is null &&
            refusal.Error == "TEST-ONLY refusal" && reads == readsBefore, "loader refusal never reads bindings");
        var producerRefused = new WorkspaceLoadCoordinator(Open,
            (_, _, _, _) => Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(null, "TEST-ONLY receipt refusal")), Read);
        ordinaryBefore = opens;
        Check((await producerRefused.PrepareAsync(request with
            { ProducerRequestSha256 = digest, ProducerReceiptBytes = receipt }, docs, [], default)).Status == WorkspaceLoadStatus.Refused &&
            opens == ordinaryBefore && reads == readsBefore, "producer refusal never falls back to ordinary open");
        var invalidSolution = new WorkspaceLoadCoordinator(Open, OpenProducer, Read,
            (_, _) => throw new InvalidDataException("TEST-ONLY solution"));
        Check((await invalidSolution.PrepareAsync(new("invalid", WorkspaceOpenKind.Solution), docs, [], default)).Status == WorkspaceLoadStatus.Refused &&
            opens == ordinaryBefore, "solution refusal never invokes loader");

        var badBinding = new WorkspaceLoadCoordinator(Open, OpenProducer,
            (_, _) => Task.FromResult(matrix with { ProjectId = "other" }));
        Check((await badBinding.PrepareAsync(request, docs, [], default)).Status == WorkspaceLoadStatus.Refused,
            "cross-project binding projection refused");
        var blockedBinding = new WorkspaceLoadCoordinator(Open, OpenProducer, (_, _) => Task.FromResult(blockedMatrix));
        Check((await blockedBinding.PrepareAsync(request, docs, [], default)).Prepared?.Bindings.Availability == BindingMatrixAvailability.Blocked,
            "blocked S02 remains a display result, not a new admission rule");
        var throwingBinding = new WorkspaceLoadCoordinator(Open, OpenProducer,
            (_, _) => throw new IOException("TEST-ONLY read failure"));
        Check((await throwingBinding.PrepareAsync(request, docs, [], default)).Status == WorkspaceLoadStatus.Refused,
            "binding exception typed as refusal");

        using var preCancelled = new CancellationTokenSource();
        preCancelled.Cancel();
        ordinaryBefore = opens;
        Check((await Prepare(request, preCancelled.Token)).Status == WorkspaceLoadStatus.Cancelled &&
            opens == ordinaryBefore, "pre-cancel avoids all I/O");
        using var duringOpen = new CancellationTokenSource();
        var pendingOpen = new WorkspaceLoadCoordinator(
            (_, _) =>
            {
                duringOpen.Cancel(); // simulate a non-cooperative completion
                return Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(session, null));
            }, OpenProducer, Read);
        Check((await pendingOpen.PrepareAsync(request, docs, [], duringOpen.Token)).Status == WorkspaceLoadStatus.Cancelled &&
            reads == readsBefore, "cancel after loader result prevents binding read");
        using var duringBindings = new CancellationTokenSource();
        var pendingBindings = new WorkspaceLoadCoordinator(Open, OpenProducer,
            (_, _) =>
            {
                duringBindings.Cancel();
                return Task.FromResult(matrix);
            });
        Check((await pendingBindings.PrepareAsync(request, docs, [], duringBindings.Token)).Status == WorkspaceLoadStatus.Cancelled,
            "cancel after binding result prevents preparation");
        var unexpectedCancellation = new WorkspaceLoadCoordinator(
            (_, _) => throw new OperationCanceledException(), OpenProducer, Read);
        Check((await unexpectedCancellation.PrepareAsync(request, docs, [], default)).Status == WorkspaceLoadStatus.Refused,
            "unowned cancellation is not reported as user cancellation");

        // A provider can return success after its token was cancelled. The
        // real async seam must refuse that result without waiting for UI state.
        using (var pendingGate = new ProjectLoadGate())
        {
            var pending = new TaskCompletionSource<StudioLoadResult<StudioWorkspaceSession>>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var delayed = new WorkspaceLoadCoordinator((_, _) => pending.Task, OpenProducer, Read);
            var first = pendingGate.Begin();
            Task<WorkspaceLoadResult> inFlight = delayed.PrepareAsync(request, docs, [], first.Token);
            Check(!inFlight.IsCompleted, "admission genuinely pending");
            var newer = pendingGate.Begin();
            pending.SetResult(new(session, null));
            WorkspaceLoadResult obsolete = await inFlight;
            Check(obsolete.Status == WorkspaceLoadStatus.Cancelled &&
                obsolete.AtDelivery(pendingGate.IsCurrent(first), first.Token).Status == WorkspaceLoadStatus.Superseded &&
                reads == readsBefore && pendingGate.IsCurrent(newer), "delayed superseded admission cannot read or publish");
        }

        using var gate = new ProjectLoadGate();
        OperationTicket ticket = gate.Begin();
        Check(normal.AtDelivery(gate.IsCurrent(ticket), ticket.Token).Status == WorkspaceLoadStatus.Prepared,
            "current result deliverable");
        Check(normal.AtDelivery(true, preCancelled.Token).Status == WorkspaceLoadStatus.Cancelled &&
            normal.AtDelivery(true, preCancelled.Token).Prepared is null, "late external cancellation removes prepared value");
        OperationTicket replacement = gate.Begin();
        Check(normal.AtDelivery(gate.IsCurrent(ticket), ticket.Token).Status == WorkspaceLoadStatus.Superseded &&
            refusal.AtDelivery(gate.IsCurrent(ticket), ticket.Token).Status == WorkspaceLoadStatus.Superseded,
            "superseded success and error are both discarded at delivery");

        AcceptedWorkspaceState previous = AcceptedWorkspaceState.Initial;
        AcceptedWorkspaceState? accepted = previous.TryAccept(previous.Identity, gate, replacement, replacement.Token,
            staged.Session, staged.Bindings, staged.CreateDocuments(previous.Documents));
        Check(accepted is not null && ReferenceEquals(accepted.Session, session) &&
            previous.Session is null, "only UI commit publishes prepared candidate");
        gate.Cancel();
        Check(accepted is not null && ReferenceEquals(accepted.Session, session) &&
            normal.AtDelivery(gate.IsCurrent(replacement), replacement.Token).Status == WorkspaceLoadStatus.Superseded,
            "late cancel cannot undo committed candidate");
        return checks;
    }
}
