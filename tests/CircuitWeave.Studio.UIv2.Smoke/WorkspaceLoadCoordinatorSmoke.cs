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
        Task<ProducerPublicationLoad> OpenProducer(string path, string sha,
            ReadOnlyMemory<byte> bytes, CancellationToken token)
        {
            producerOpens++;
            actualPath = path;
            actualDigest = sha;
            actualReceipt = bytes;
            return Task.FromResult(new ProducerPublicationLoad(new(session, null), session));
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
        var wrongIdentity = await Prepare(request with { ExpectedProjectId = "other" });
        Check(wrongIdentity.Status == WorkspaceLoadStatus.Refused && wrongIdentity.RevalidationPath is null &&
            ReferenceEquals(wrongIdentity.ObservedPublication, session) &&
            reads == readsBefore, "wrong sample identity refuses before binding read, retains only actual observation");

        var refused = new WorkspaceLoadCoordinator(
            (_, _) => Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(null, "TEST-ONLY refusal")),
            OpenProducer, Read);
        WorkspaceLoadResult refusal = await refused.PrepareAsync(request, docs, [], default);
        Check(refusal.Status == WorkspaceLoadStatus.Refused && refusal.Prepared is null &&
            refusal.Error == "TEST-ONLY refusal" && refusal.RevalidationPath == publication &&
            reads == readsBefore, "ordinary loader refusal retains actual validation target, never reads bindings");
        var producerRefused = new WorkspaceLoadCoordinator(Open,
            (_, _, _, _) => Task.FromResult(new ProducerPublicationLoad(new(null, "TEST-ONLY receipt refusal"), session)), Read);
        ordinaryBefore = opens;
        var rejectedReceipt = await producerRefused.PrepareAsync(request with
            { ProducerRequestSha256 = digest, ProducerReceiptBytes = receipt }, docs, [], default);
        Check(rejectedReceipt.Status == WorkspaceLoadStatus.Refused && rejectedReceipt.RevalidationPath is null &&
            ReferenceEquals(rejectedReceipt.ObservedPublication, session) &&
            opens == ordinaryBefore && reads == readsBefore, "producer refusal never falls back; actual observation retained");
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
        var cancelledAfterObservation = await pendingOpen.PrepareAsync(request, docs, [], duringOpen.Token);
        Check(cancelledAfterObservation.Status == WorkspaceLoadStatus.Cancelled &&
            ReferenceEquals(cancelledAfterObservation.ObservedPublication, session) &&
            reads == readsBefore, "cancel after loader result prevents binding read but retains byte observation");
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
        // Real ordinary-loader path and actual binding reader using a disposable
        // exact repository sample copy. Windows-only captured source paths in
        // this fixture are not a cross-platform source-path claim.
        if (OperatingSystem.IsWindows())
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(root.FullName, "samples", "HybridCPU", "studio.project.json")))
                root = root.Parent ?? throw new InvalidOperationException("Repository sample unavailable.");
            string sourceRoot = Path.Combine(root.FullName, "samples", "HybridCPU");
            byte[] manifest = await File.ReadAllBytesAsync(Path.Combine(sourceRoot, "studio.project.json"));
            using var manifestDocument = System.Text.Json.JsonDocument.Parse(manifest);
            string[] relatives = manifestDocument.RootElement.GetProperty("artifacts").EnumerateArray()
                .Select(x => x.GetProperty("relativePath").GetString()!).ToArray();
            var temp = Directory.CreateTempSubdirectory("cw-state01-");
            try
            {
                async Task<string> Copy(string name)
                {
                    string targetRoot = Path.Combine(temp.FullName, name);
                    Directory.CreateDirectory(targetRoot);
                    foreach (string relative in relatives)
                    {
                        string target = Path.Combine(targetRoot, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(Path.Combine(sourceRoot, relative), target);
                    }
                    string path = Path.Combine(targetRoot, "studio.project.json");
                    await File.WriteAllBytesAsync(path, manifest);
                    return path;
                }
                string aPath = await Copy("A"), bPath = await Copy("B"), cPath = await Copy("C");
                string corruptB = Path.Combine(Path.GetDirectoryName(bPath)!, "scalar_addw.sample.sv");
                await File.AppendAllTextAsync(corruptB, "// TEST-ONLY B mutation\n");
                var gateway = new ReadOnlyProjectGateway();
                var bindingReader = new AcceptedBindingsReader();
                var actual = new WorkspaceLoadCoordinator(gateway.OpenAsync,
                    gateway.OpenCSharpHlsAsync, bindingReader.ReadAsync);
                using var actualGate = new ProjectLoadGate();
                var state = AcceptedWorkspaceState.Initial;
                async Task<WorkspaceLoadResult> ActualPrepare(string path, OperationTicket operation,
                    WorkspaceOpenKind kind = WorkspaceOpenKind.Publication) =>
                    await actual.PrepareAsync(new(path, kind), state.Documents, [], operation.Token);
                AcceptedWorkspaceState Commit(WorkspaceLoadResult result, OperationTicket operation)
                {
                    Check(result.Status == WorkspaceLoadStatus.Prepared && result.Prepared is not null,
                        "real preparation success: " + result.Error);
                    var prepared = result.Prepared!;
                    var next = state.TryAccept(state.Identity, actualGate, operation, operation.Token,
                        prepared.Session, prepared.Bindings, prepared.CreateDocuments(state.Documents));
                    Check(next is not null, "real prepared commit");
                    return next!;
                }
                var openA = actualGate.Begin();
                state = Commit(await ActualPrepare(aPath, openA), openA);
                state = state.TryWithDocuments(state.Identity, state.Documents,
                    state.Documents.Open(WorkbenchView.Hwir))!;
                var prior = state;
                var openB = actualGate.Begin();
                var deniedB = await ActualPrepare(bPath, openB);
                Check(deniedB.Status == WorkspaceLoadStatus.Refused &&
                    deniedB.RevalidationPath == bPath && deniedB.Prepared is null,
                    "real corrupt B denied: " + deniedB.Error);
                Check(ReferenceEquals(state.TryRetainAfterUnprepared(state.Identity, actualGate, openB, deniedB), prior) &&
                    !state.IsStale && state.Documents.Active == WorkbenchView.Hwir &&
                    ReferenceEquals(state.Bindings, prior.Bindings),
                    "actual loader B refusal preserves exact A, active document and bindings");
                // A receipt refusal does not establish mutation. An actual
                // successful ordinary-loader observation can establish it.
                async Task<WorkspaceLoadResult> RefusedReceipt(OperationTicket operation) =>
                    await actual.PrepareAsync(new(aPath, ProducerRequestSha256: digest, ProducerReceiptBytes: receipt),
                        state.Documents, [], operation.Token);
                var sameReceipt = actualGate.Begin();
                var receiptUnchanged = await RefusedReceipt(sameReceipt);
                Check(receiptUnchanged.Status == WorkspaceLoadStatus.Refused && receiptUnchanged.Prepared is null &&
                    receiptUnchanged.RevalidationPath is null && receiptUnchanged.ObservedPublication is not null &&
                    receiptUnchanged.ObservedPublication.ProjectManifestSha256 == state.Session?.ProjectManifestSha256 &&
                    ReferenceEquals(state.TryRetainAfterUnprepared(state.Identity, actualGate, sameReceipt, receiptUnchanged), state),
                    "actual gateway receipt refusal with unchanged A preserves freshness without admitting receipt");
                await File.AppendAllTextAsync(aPath, " \n");
                var changedReceipt = actualGate.Begin();
                var receiptChanged = await RefusedReceipt(changedReceipt);
                var receiptStale = state.TryRetainAfterUnprepared(state.Identity, actualGate, changedReceipt, receiptChanged);
                Check(receiptChanged.Status == WorkspaceLoadStatus.Refused && receiptChanged.Prepared is null &&
                    receiptChanged.RevalidationPath is null && receiptChanged.ObservedPublication is not null &&
                    receiptChanged.ObservedPublication.ProjectManifestSha256 != state.Session?.ProjectManifestSha256 &&
                    receiptStale is { IsStale: true } && ReferenceEquals(receiptStale.Session, state.Session) &&
                    ReferenceEquals(receiptStale.Bindings, state.Bindings) && ReferenceEquals(receiptStale.Documents, state.Documents),
                    "actual gateway observed changed A despite receipt refusal; only freshness changes");
                // Also verify the existing projection-failure observation route.
                var changed = new WorkspaceLoadCoordinator(gateway.OpenAsync,
                    gateway.OpenCSharpHlsAsync, (_, _) => throw new IOException("TEST-ONLY binding projection refused"));
                var reloadA = actualGate.Begin();
                var projectionRefusal = await changed.PrepareAsync(new(aPath, WorkspaceOpenKind.Reload),
                    state.Documents, [], reloadA.Token);
                Check(projectionRefusal.Status == WorkspaceLoadStatus.Refused &&
                    projectionRefusal.RevalidationPath is null &&
                    projectionRefusal.ObservedPublication?.ProjectManifestSha256 != prior.Session?.ProjectManifestSha256,
                    "real loader observed changed A before injected projection refusal");
                state = state.TryRetainAfterUnprepared(state.Identity, actualGate, reloadA, projectionRefusal)!;
                Check(state.IsStale && ReferenceEquals(state.Session, prior.Session) &&
                    ReferenceEquals(state.Documents, prior.Documents) && ReferenceEquals(state.Bindings, prior.Bindings),
                    "observed changed A is stale, old accepted data retained");
                var reloadGood = actualGate.Begin();
                state = Commit(await ActualPrepare(aPath, reloadGood, WorkspaceOpenKind.Reload), reloadGood);
                Check(!state.IsStale && state.Documents.Revision == 2 &&
                    state.Documents.Tabs.Contains(WorkbenchView.Hwir), "explicit valid reload restores freshness and tabs");
                // Delay delivery of a real binding read, not the actual result.
                // No synthetic publication or binding success is substituted.
                async Task<WorkspaceLoadResult> CancelDuringBindings(string candidate, WorkspaceOpenKind kind)
                {
                    var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var delayedActual = new WorkspaceLoadCoordinator(gateway.OpenAsync, gateway.OpenCSharpHlsAsync,
                        async (sessionToRead, token) =>
                        {
                            var projection = await bindingReader.ReadAsync(sessionToRead, token);
                            entered.TrySetResult(true);
                            await release.Task.ConfigureAwait(false);
                            return projection;
                        });
                    var operation = actualGate.Begin();
                    var preparing = delayedActual.PrepareAsync(new(candidate, kind), state.Documents, [], operation.Token);
                    try
                    {
                        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                        Check(!preparing.IsCompleted, "actual admission pending at binding delivery barrier");
                        actualGate.RequestCancellation();
                        Check(actualGate.Owns(operation) && !actualGate.IsCurrent(operation),
                            "explicit cancel retains only terminal observation ownership");
                    }
                    finally { release.TrySetResult(true); }
                    var terminal = (await preparing.WaitAsync(TimeSpan.FromSeconds(30)))
                        .AtDelivery(actualGate.Owns(operation), operation.Token);
                    Check(terminal.Status == WorkspaceLoadStatus.Cancelled && terminal.Prepared is null &&
                        terminal.ObservedPublication is not null, "explicit cancel returns observed bytes without prepared replacement");
                    var next = state.TryRetainAfterUnprepared(state.Identity, actualGate, operation, terminal);
                    Check(next is not null && ReferenceEquals(next.Session, state.Session) &&
                        ReferenceEquals(next.Documents, state.Documents) && ReferenceEquals(next.Bindings, state.Bindings),
                        "explicit cancellation retains accepted custody");
                    state = next!;
                    return terminal;
                }
                var beforeUnrelatedCancel = state;
                await CancelDuringBindings(cPath, WorkspaceOpenKind.Publication);
                Check(ReferenceEquals(state, beforeUnrelatedCancel) && !state.IsStale,
                    "actual unrelated candidate explicit cancellation retains exact latest A");

                // Changed current manifest after valid admission, cancellation at
                // delivery: only stale may change; never publish the prepared result.
                await File.AppendAllTextAsync(aPath, "  \n");
                var reloadCancel = actualGate.Begin();
                var preparedCancel = await ActualPrepare(aPath, reloadCancel, WorkspaceOpenKind.Reload);
                using var cancel = new CancellationTokenSource();
                cancel.Cancel();
                var cancellation = preparedCancel.AtDelivery(actualGate.IsCurrent(reloadCancel), cancel.Token);
                var retained = state.TryRetainAfterUnprepared(state.Identity, actualGate, reloadCancel, cancellation)!;
                Check(cancellation.Status == WorkspaceLoadStatus.Cancelled && cancellation.Prepared is null &&
                    retained.IsStale && ReferenceEquals(retained.Session, state.Session),
                    "real changed current bytes observed before cancel invalidate freshness only");
                var beforeExplicitCancel = state;
                var explicitObservation = await CancelDuringBindings(aPath, WorkspaceOpenKind.Reload);
                Check(state.IsStale && ReferenceEquals(state.Session, beforeExplicitCancel.Session) &&
                    explicitObservation.ObservedPublication?.ProjectManifestSha256 != beforeExplicitCancel.Session?.ProjectManifestSha256,
                    "actual changed A before explicit Cancel Load invalidates freshness without commit");
                var cTicket = actualGate.Begin();
                state = Commit(await ActualPrepare(cPath, cTicket), cTicket);
                Check(state.Path == cPath && state.Documents.Revision == 3 && !state.IsStale &&
                    state.Session?.Project.ProjectId == prior.Session?.Project.ProjectId &&
                    !ReferenceEquals(state.Session, prior.Session),
                    "same project ID at different path commits exactly one new revision");
                Check(state.TryRetainAfterUnprepared(prior.Identity, actualGate, cTicket, deniedB) is null,
                    "former accepted state callback cannot alter C");
                actualGate.Cancel();
                Check(state.Path == cPath && !state.IsStale && state.Documents.Revision == 3,
                    "late cancellation preserves committed C");
            }
            finally { temp.Delete(recursive: true); }
        }
        return checks;
    }
}
