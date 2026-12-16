using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;
using System.Security.Cryptography;
using System.Text.Json;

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
                byte[] mutableReceipt = "{}"u8.ToArray();
                var fixedGateway = new ReadOnlyProjectGateway((_, _) =>
                    Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(state.Session, null)));
                var baselineReceipt = await fixedGateway.OpenCSharpHlsAsync(aPath, digest, mutableReceipt, default);
                var racingGateway = new ReadOnlyProjectGateway((_, _) =>
                {
                    mutableReceipt[0] = (byte)'x';
                    return Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(state.Session, null));
                });
                var frozenReceipt = await racingGateway.OpenCSharpHlsAsync(aPath, digest, mutableReceipt, default);
                Check(!frozenReceipt.Result.Success && frozenReceipt.Result.Error == baselineReceipt.Result.Error &&
                    ReferenceEquals(frozenReceipt.ObservedPublication, state.Session),
                    "receipt bytes frozen before loading; refusal retains observed publication");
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

    public static async Task<int> RunFreshGetHighR3Async(string projectManifestPath,
        string loaderReceiptPath, string isolatedRootPath)
    {
        int checks = 0;
        void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Fresh GetHigh r3 last-good smoke: " + message);
            Console.WriteLine("PASS: " + message);
        }

        const string expectedProjectSha = "233c42fd734f7412676d99e14cc67ee0b1f69397a8d7c507f6eceee8b6907c65";
        const string expectedGraphSha = "7a5ca5e97d7c032f494e1fc945fca470d8439a997cb4001b49a1a87c1c9d7213";
        const string expectedCoreReceiptSha = "33de0c8c31fdd59fa295feb3f6c10192bf8dc8d5985abe242f8d39951addbec6";
        const string expectedLoaderReceiptSha = "3bb54b75a27a46b27a9b6f5e71cac3b7e6ae9bd992a7177d3cf72525d7d6e8d6";
        const string expectedProjectId = "actual8080-gethigh-20261211T025937615Z-8becdbf641654bb79180ffa9bec26827-candidateonly-graph-only";
        const string expectedRunId = "20261211T025937615Z-8becdbf641654bb79180ffa9bec26827";
        const string graphRelative = "artifacts/gethigh-candidate-hwir.json";
        const string coreReceiptRelative = "artifacts/candidate-materialization-receipt.json";

        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static string ResolveArtifact(string manifestPath, string relative)
        {
            string root = Path.GetFullPath(Path.GetDirectoryName(manifestPath)!);
            string resolved = Path.GetFullPath(Path.Combine(root, relative));
            if (!IsContained(root, resolved))
                throw new InvalidDataException("Pinned graph-only artifact escaped its project root.");
            return resolved;
        }
        static bool IsContained(string parentDirectory, string candidatePath)
        {
            string parent = Path.GetFullPath(parentDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string candidate = Path.GetFullPath(candidatePath);
            string prefix = parent + Path.DirectorySeparatorChar;
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return candidate.StartsWith(prefix, comparison);
        }
        static void RejectExistingReparseComponents(string path)
        {
            string full = Path.GetFullPath(path);
            string current = Path.GetPathRoot(full) ?? throw new InvalidDataException("Path has no root.");
            string? rootAttributesPath = current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.IsNullOrEmpty(rootAttributesPath) &&
                (File.Exists(rootAttributesPath) || Directory.Exists(rootAttributesPath)) &&
                (File.GetAttributes(rootAttributesPath) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Path contains a reparse-point root.");
            foreach (string component in full[current.Length..].Split(
                         [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, component);
                if ((File.Exists(current) || Directory.Exists(current)) &&
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Path contains a reparse-point component: " + current);
            }
        }
        static string FindStudioRoot()
        {
            DirectoryInfo? current = new(AppContext.BaseDirectory);
            while (current is not null)
            {
                if (File.Exists(Path.Combine(current.FullName, "global.json")) &&
                    Directory.Exists(Path.Combine(current.FullName, "src", "CircuitWeave.Studio.UIv2")))
                    return current.FullName;
                current = current.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate Studio repository root from the isolated smoke output.");
        }

        string projectPath = Path.GetFullPath(projectManifestPath);
        string loaderPath = Path.GetFullPath(loaderReceiptPath);
        string isolatedRoot = Path.GetFullPath(isolatedRootPath);
        if (!Path.GetFileName(projectPath).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Fresh project input must be studio.project.json.", nameof(projectManifestPath));
        if (Directory.Exists(isolatedRoot) || File.Exists(isolatedRoot))
            throw new IOException("Isolated input root already exists; choose a fresh TempEnv path.");
        string studioRoot = FindStudioRoot();
        string tempRoot = Path.Combine(studioRoot, "TempEnv");
        if (!IsContained(tempRoot, isolatedRoot))
            throw new InvalidDataException("Isolated input root must be a new descendant of the Studio TempEnv directory.");
        RejectExistingReparseComponents(projectPath);
        RejectExistingReparseComponents(Path.GetDirectoryName(projectPath)!);
        RejectExistingReparseComponents(loaderPath);
        RejectExistingReparseComponents(Path.GetDirectoryName(loaderPath)!);

        byte[] manifestBytes = await File.ReadAllBytesAsync(projectPath);
        string sourceGraphPath = ResolveArtifact(projectPath, graphRelative);
        string sourceCoreReceiptPath = ResolveArtifact(projectPath, coreReceiptRelative);
        RejectExistingReparseComponents(sourceGraphPath);
        RejectExistingReparseComponents(sourceCoreReceiptPath);
        byte[] graphBytes = await File.ReadAllBytesAsync(sourceGraphPath);
        byte[] coreReceiptBytes = await File.ReadAllBytesAsync(sourceCoreReceiptPath);
        byte[] loaderReceiptBytes = await File.ReadAllBytesAsync(loaderPath);
        Check(manifestBytes.Length == 989 && Hash(manifestBytes) == expectedProjectSha,
            "exact fresh Studio project manifest pin");
        Check(graphBytes.Length == 7599 && Hash(graphBytes) == expectedGraphSha,
            "exact CandidateOnly GetHigh graph pin");
        Check(coreReceiptBytes.Length == 2383 && Hash(coreReceiptBytes) == expectedCoreReceiptSha,
            "exact Core candidate materialization receipt pin");
        Check(loaderReceiptBytes.Length == 2547 && Hash(loaderReceiptBytes) == expectedLoaderReceiptSha,
            "exact positive ordinary-loader receipt pin");

        using (JsonDocument projectDoc = JsonDocument.Parse(manifestBytes))
        {
            JsonElement root = projectDoc.RootElement;
            Check(root.GetProperty("schemaVersion").GetString() == "cwstudio.project/v1" &&
                root.GetProperty("projectId").GetString() == expectedProjectId,
                "manifest schema and exact project identity");
            JsonElement[] artifacts = root.GetProperty("artifacts").EnumerateArray().ToArray();
            JsonElement graphArtifact = artifacts.Single(a => a.GetProperty("id").GetString() == "gethigh-candidate-hwir");
            JsonElement receiptArtifact = artifacts.Single(a => a.GetProperty("id").GetString() == "gethigh-candidate-materialization-receipt");
            Check(artifacts.Length == 2 &&
                graphArtifact.GetProperty("relativePath").GetString() == graphRelative &&
                graphArtifact.GetProperty("byteLength").GetInt32() == graphBytes.Length &&
                graphArtifact.GetProperty("sha256").GetString() == expectedGraphSha &&
                receiptArtifact.GetProperty("relativePath").GetString() == coreReceiptRelative &&
                receiptArtifact.GetProperty("byteLength").GetInt32() == coreReceiptBytes.Length &&
                receiptArtifact.GetProperty("sha256").GetString() == expectedCoreReceiptSha,
                "Studio manifest binds exactly graph and Core receipt artifacts");
        }
        using (JsonDocument coreReceiptDoc = JsonDocument.Parse(coreReceiptBytes))
        {
            JsonElement root = coreReceiptDoc.RootElement;
            Check(root.GetProperty("runId").GetString() == expectedRunId &&
                root.GetProperty("status").GetString() == "CandidateOnly" &&
                root.GetProperty("canonicalHwirStatus").GetString() == "NotRun" &&
                root.GetProperty("sourceRevision").GetString() == "NotEstablished" &&
                root.GetProperty("strictValidation").GetString() == "Refused(HWI0301)" &&
                root.GetProperty("outputBytes").GetInt32() == graphBytes.Length &&
                root.GetProperty("outputSha256").GetString() == expectedGraphSha,
                "Core receipt retains exact r3 run and CandidateOnly scope");
        }
        using (JsonDocument loaderReceiptDoc = JsonDocument.Parse(loaderReceiptBytes))
        {
            JsonElement root = loaderReceiptDoc.RootElement;
            Check(root.GetProperty("runId").GetString() == expectedRunId &&
                root.GetProperty("projectManifest").GetProperty("sha256").GetString() == expectedProjectSha &&
                root.GetProperty("inputCandidateStatus").GetString() == "CandidateOnly" &&
                root.GetProperty("canonicalHwirStatus").GetString() == "NotRun" &&
                root.GetProperty("rtlArtifactCount").GetInt32() == 0 &&
                root.GetProperty("sourceToRtl").GetString() == "Unmapped" &&
                root.GetProperty("graph").GetProperty("trust").GetString() == "StructuralOnly" &&
                root.GetProperty("targetedRefusal").GetString() == "NotRun" &&
                root.GetProperty("targetedCancellation").GetString() == "NotRun",
                "prior loader receipt is positive-only StructuralOnly evidence");
        }

        RejectExistingReparseComponents(isolatedRoot);
        Directory.CreateDirectory(isolatedRoot);
        RejectExistingReparseComponents(isolatedRoot);
        async Task<string> CopyProject(string folder)
        {
            string targetRoot = Path.Combine(isolatedRoot, folder);
            if (!IsContained(isolatedRoot, targetRoot))
                throw new InvalidDataException("Copied project root escaped isolated TempEnv input root.");
            Directory.CreateDirectory(Path.Combine(targetRoot, "artifacts"));
            await File.WriteAllBytesAsync(Path.Combine(targetRoot, "studio.project.json"), manifestBytes);
            string copiedManifest = Path.Combine(targetRoot, "studio.project.json");
            string copiedGraph = Path.GetFullPath(Path.Combine(targetRoot, graphRelative));
            string copiedReceipt = Path.GetFullPath(Path.Combine(targetRoot, coreReceiptRelative));
            if (!IsContained(targetRoot, copiedManifest) || !IsContained(targetRoot, copiedGraph) ||
                !IsContained(targetRoot, copiedReceipt))
                throw new InvalidDataException("Copied project artifact escaped its isolated project root.");
            await File.WriteAllBytesAsync(copiedGraph, graphBytes);
            await File.WriteAllBytesAsync(copiedReceipt, coreReceiptBytes);
            RejectExistingReparseComponents(copiedManifest);
            RejectExistingReparseComponents(copiedGraph);
            RejectExistingReparseComponents(copiedReceipt);
            return copiedManifest;
        }

        var gateway = new ReadOnlyProjectGateway();
        StudioLoadResult<StudioWorkspaceSession> lastGoodLoad = await gateway.OpenAsync(projectPath, CancellationToken.None);
        Check(lastGoodLoad.Success && lastGoodLoad.Value is not null &&
            lastGoodLoad.Value.Project.ProjectId == expectedProjectId &&
            string.Equals(lastGoodLoad.Value.ProjectManifestSha256, expectedProjectSha, StringComparison.OrdinalIgnoreCase) &&
            lastGoodLoad.Value.Artifacts.Count == 2 &&
            lastGoodLoad.Value.Artifacts.Any(a => a.Artifact.Id == "gethigh-candidate-hwir" &&
                string.Equals(a.ActualSha256, expectedGraphSha, StringComparison.OrdinalIgnoreCase) &&
                a.ActualSize == graphBytes.Length),
            $"actual ordinary loader admits the exact fresh GetHigh graph as the last-good workspace: success={lastGoodLoad.Success}, error={lastGoodLoad.Error}, artifacts={lastGoodLoad.Value?.Artifacts.Count}, manifestSha={lastGoodLoad.Value?.ProjectManifestSha256}");
        StudioWorkspaceSession acceptedSession = lastGoodLoad.Value!;
        BindingMatrixSnapshot acceptedBindings = BindingMatrixSnapshot.Empty(
            expectedProjectId, BindingMatrixAvailability.NoArtifact, "Pinned graph-only route has no bindings.");
        DocumentWorkspace acceptedDocuments = DocumentWorkspace.Initial
            .NewSnapshot(expectedProjectId).Open(WorkbenchView.Hwir);
        using var gate = new ProjectLoadGate();
        OperationTicket acceptTicket = gate.Begin();
        AcceptedWorkspaceState accepted = AcceptedWorkspaceState.Initial.TryAccept(
            AcceptedWorkspaceState.Initial.Identity, gate, acceptTicket, acceptTicket.Token,
            acceptedSession, acceptedBindings, acceptedDocuments)
            ?? throw new InvalidOperationException("Pinned GetHigh project could not become the last-good state.");
        Check(accepted.Identity.Revision == acceptedDocuments.Revision && !accepted.IsStale &&
            ReferenceEquals(accepted.Session, acceptedSession) && ReferenceEquals(accepted.Bindings, acceptedBindings) &&
            ReferenceEquals(accepted.Documents, acceptedDocuments),
            "last-good state captures exact admitted session, documents, bindings, and revision");

        string refusalPath = await CopyProject("refusal-copy");
        string refusalGraphPath = ResolveArtifact(refusalPath, graphRelative);
        byte[] corruptGraph = [.. graphBytes, 0x00];
        await File.WriteAllBytesAsync(refusalGraphPath, corruptGraph);
        Check(Hash(await File.ReadAllBytesAsync(refusalGraphPath)) != expectedGraphSha &&
            Hash(await File.ReadAllBytesAsync(ResolveArtifact(projectPath, graphRelative))) == expectedGraphSha,
            "corruption is isolated; original pinned graph remains unchanged");
        var coordinator = new WorkspaceLoadCoordinator(gateway.OpenAsync,
            gateway.OpenCSharpHlsAsync,
            (session, _) => Task.FromResult(BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                BindingMatrixAvailability.NoArtifact, "Graph-only project has no binding artifact.")));
        OperationTicket refusalTicket = gate.Begin();
        WorkspaceLoadResult refusal = await coordinator.PrepareAsync(new(refusalPath),
            accepted.Documents, [], refusalTicket.Token);
        Check(refusal.Status == WorkspaceLoadStatus.Refused && refusal.Prepared is null &&
            refusal.RevalidationPath == refusalPath && refusal.Error is not null,
            "ordinary loader refuses the copied fresh project after graph size/SHA mutation");
        AcceptedWorkspaceState? afterRefusal = accepted.TryRetainAfterUnprepared(
            accepted.Identity, gate, refusalTicket, refusal);
        Check(ReferenceEquals(afterRefusal, accepted) &&
            ReferenceEquals(afterRefusal.Session, acceptedSession) &&
            ReferenceEquals(afterRefusal.Documents, acceptedDocuments) &&
            ReferenceEquals(afterRefusal.Bindings, acceptedBindings) &&
            afterRefusal.Identity.Revision == accepted.Identity.Revision && !afterRefusal.IsStale,
            "fresh-project refusal retains exact last-good state and revision");

        string cancellationPath = await CopyProject("cancellation-copy");
        var enteredBindings = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseBindings = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationCoordinator = new WorkspaceLoadCoordinator(gateway.OpenAsync,
            gateway.OpenCSharpHlsAsync,
            async (session, _) =>
            {
                Check(string.Equals(session.ProjectManifestSha256, expectedProjectSha, StringComparison.OrdinalIgnoreCase) &&
                    session.Artifacts.Any(a => a.Artifact.Id == "gethigh-candidate-hwir" &&
                        string.Equals(a.ActualSha256, expectedGraphSha, StringComparison.OrdinalIgnoreCase)),
                    "cancellation candidate passed the ordinary loader before preparation");
                enteredBindings.TrySetResult(true);
                await releaseBindings.Task.WaitAsync(TimeSpan.FromSeconds(30));
                return BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                    BindingMatrixAvailability.NoArtifact, "Graph-only project has no binding artifact.");
            });
        OperationTicket cancellationTicket = gate.Begin();
        Task<WorkspaceLoadResult> pending = cancellationCoordinator.PrepareAsync(new(cancellationPath),
            accepted.Documents, [], cancellationTicket.Token);
        try
        {
            await enteredBindings.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Check(!pending.IsCompleted && gate.Owns(cancellationTicket) && gate.IsCurrent(cancellationTicket),
                "valid fresh project reaches binding barrier before commit");
            gate.RequestCancellation();
            Check(gate.Owns(cancellationTicket) && !gate.IsCurrent(cancellationTicket),
                "explicit cancellation revokes commit while retaining terminal observation ownership");
        }
        finally { releaseBindings.TrySetResult(true); }
        WorkspaceLoadResult cancellation = (await pending.WaitAsync(TimeSpan.FromSeconds(30)))
            .AtDelivery(gate.Owns(cancellationTicket), cancellationTicket.Token);
        Check(cancellation.Status == WorkspaceLoadStatus.Cancelled && cancellation.Prepared is null &&
            string.Equals(cancellation.ObservedPublication?.ProjectManifestSha256, expectedProjectSha,
                StringComparison.OrdinalIgnoreCase),
            "barrier cancellation returns observed fresh bytes without a prepared replacement");
        AcceptedWorkspaceState? afterCancellation = accepted.TryRetainAfterUnprepared(
            accepted.Identity, gate, cancellationTicket, cancellation);
        Check(ReferenceEquals(afterCancellation, accepted) &&
            ReferenceEquals(afterCancellation.Session, acceptedSession) &&
            ReferenceEquals(afterCancellation.Documents, acceptedDocuments) &&
            ReferenceEquals(afterCancellation.Bindings, acceptedBindings) &&
            afterCancellation.Identity.Revision == accepted.Identity.Revision && !afterCancellation.IsStale,
            "fresh-project cancellation retains exact last-good state and revision");
        Check(Hash(await File.ReadAllBytesAsync(projectPath)) == expectedProjectSha &&
            Hash(await File.ReadAllBytesAsync(ResolveArtifact(projectPath, graphRelative))) == expectedGraphSha &&
            Hash(await File.ReadAllBytesAsync(ResolveArtifact(projectPath, coreReceiptRelative))) == expectedCoreReceiptSha,
            "original fresh project, graph, and Core receipt remain byte-identical");
        Console.WriteLine($"PIN run={expectedRunId}; project={manifestBytes.Length}/{expectedProjectSha}; graph={graphBytes.Length}/{expectedGraphSha}; Core receipt={coreReceiptBytes.Length}/{expectedCoreReceiptSha}; loader receipt={loaderReceiptBytes.Length}/{expectedLoaderReceiptSha}");
        Console.WriteLine($"ISOLATED copies={isolatedRoot}; refusalGraph={corruptGraph.Length}/{Hash(corruptGraph)}");
        return checks;
    }
}
