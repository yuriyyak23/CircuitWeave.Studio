using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;
using System.Text.Json;
using System.Text.Json.Nodes;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        int checks = 0;
        void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Candidate publication boundary: " + message);
        }
        static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

        if (args is ["--openroad-inventory"])
        {
            HostReceiptV6Smoke.RunInventory(Check);
            Console.WriteLine($"OpenROAD inventory: {checks} checks passed.");
            return 0;
        }
        HostReceiptV6Smoke.Run(Check);
        await DeliveryLauncherSmoke.Run(Check);
        RamMeasurementBindingSmoke.Run(Check);
        ReopenedStageCapabilitiesSmoke.Run(Check);
        HierarchyIdentitySmoke.Run(Check);
        HierarchyCancellationSmoke.Run(Check);
        await PendingRamSaveSmoke.Run(Check);
        CatalogLeaseSmoke.Run(Check);
        StageDeletionSmoke.Run(Check);
        await PublicationSessionSmoke.Run(Check);
        CommittedResponseSmoke.Run(Check);
        PolicyV3SyntheticSmoke.Run(Check);

        void Refuses(byte[] manifest, byte[] request, byte[] sourceInventory, byte[] result,
            byte[] handoff, StudioCSharpHlsCandidatePublicationExpectationV1 identity, string name)
        {
            bool refused = false;
            try
            {
                _ = CSharpHlsCandidatePublicationReaderV1.Read(manifest, request, sourceInventory,
                    result, handoff, identity);
            }
            catch (InvalidDataException) { refused = true; }
            Check(refused, name);
        }

        bool exactRun = args.Length == 2 && args[0] == "--exact-run";
        if (args.Length != 0 && !exactRun)
            throw new ArgumentException("Usage: CandidatePublicationBoundary.Smoke [--exact-run <evidence-index.json>]");

        var expected = new PrototypeCandidateHandoffExpectationV2(
                "6db19cd061def462749567a598cdfbc02ba36b20f5951df9512f10deaabbbade",
                "2b683885b75fed35339b020296989d57fab913a8a74824ce872dc40de54d9d21",
                "emu8080.Core/Utils.cs", "emu8080.Core.Utils", "GetLow(System.UInt16):System.Byte",
                "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6",
                "a84023dfcfd3bdc652fcd738045a17b3b1d4548c3edf62191993d04d375c41c3");
        byte[] handoffBytes;
        if (exactRun)
        {
            string evidenceIndexPath = Path.GetFullPath(args[1]);
            string indexDirectory = Path.GetDirectoryName(evidenceIndexPath)!;
            using var evidenceIndex = JsonDocument.Parse(await File.ReadAllBytesAsync(evidenceIndexPath));
            JsonElement indexRoot = evidenceIndex.RootElement;
            JsonElement latest = indexRoot.GetProperty("freshestAvailableRun");
            string runId = latest.GetProperty("runId").GetString() ?? throw new InvalidDataException("Evidence index runId is missing.");
            string coreRoot = Path.GetFullPath(Path.Combine(indexDirectory,
                indexRoot.GetProperty("coreRepositoryRelativePath").GetString() ?? throw new InvalidDataException("Core repository path is missing.")));
            string runDirectory = Path.GetFullPath(Path.Combine(coreRoot,
                latest.GetProperty("runDirectoryRelativePath").GetString() ?? throw new InvalidDataException("Run directory is missing.")));
            string relativeRunDirectory = Path.GetRelativePath(coreRoot, runDirectory);
            if (relativeRunDirectory == ".." || relativeRunDirectory.StartsWith(".." + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal) || Path.IsPathRooted(relativeRunDirectory))
                throw new InvalidDataException("Evidence index run directory escapes the pinned Core repository.");
            byte[] manifestBytes = await File.ReadAllBytesAsync(Path.Combine(runDirectory, "run-manifest.json"));
            byte[] roslynBytes = await File.ReadAllBytesAsync(Path.Combine(runDirectory, "roslyn-result.json"));
            byte[] requestBytes = await File.ReadAllBytesAsync(Path.Combine(runDirectory, "roslyn-request.json"));
            byte[] sourceInventoryBytes = await File.ReadAllBytesAsync(Path.Combine(runDirectory,
                "csc-inputs", "csc-input-capture.json"));
            handoffBytes = await File.ReadAllBytesAsync(Path.Combine(runDirectory, "candidate-handoff.json"));
            using var manifest = JsonDocument.Parse(manifestBytes);
            using var roslyn = JsonDocument.Parse(roslynBytes);
            var manifestRoot = manifest.RootElement;
            var roslynRoot = roslyn.RootElement;
            JsonElement indexedManifest = latest.GetProperty("runManifest");
            JsonElement indexedHandoff = latest.GetProperty("candidateHandoff");
            JsonElement indexedInputs = latest.GetProperty("cscInputs");
            string runManifestSha = Sha256(manifestBytes);
            string requestSha = Sha256(requestBytes);
            string handoffSha = Sha256(handoffBytes);
            string sourceInventorySha = Sha256(sourceInventoryBytes);
            string sourceInventoryRelative = indexedInputs.GetProperty("path").GetString()!;
            JsonElement binding = roslynRoot.GetProperty("prototypeBinding");
            string sourceSnapshotSha = binding.GetProperty("SourceSnapshotSha256").GetString()!;
            string sourcePath = binding.GetProperty("SourcePath").GetString()!;
            string declaringType = binding.GetProperty("DeclaringType").GetString()!;
            string methodSignature = binding.GetProperty("MethodSignature").GetString()!;
            string sourceFileSha = binding.GetProperty("SourceFileSha256").GetString()!;
            string selectedSymbolSha = binding.GetProperty("SelectedSymbolSha256").GetString()!;
            expected = new PrototypeCandidateHandoffExpectationV2(requestSha, sourceSnapshotSha,
                sourcePath, declaringType, methodSignature, sourceFileSha, selectedSymbolSha);
            Check(indexedManifest.GetProperty("path").GetString() == "run-manifest.json" &&
                indexedManifest.GetProperty("byteLength").GetInt64() == manifestBytes.Length &&
                indexedManifest.GetProperty("sha256").GetString() == runManifestSha &&
                manifestRoot.GetProperty("runId").GetString() == runId &&
                manifestRoot.GetProperty("schema").GetString() == "circuitweave.8080-captured-run/v7" &&
                requestSha == roslynRoot.GetProperty("requestSha256").GetString(),
                "latest index manifest and Roslyn request bytes are joined by observed hashes");
            Check(indexedHandoff.GetProperty("byteLength").GetInt64() == handoffBytes.Length &&
                indexedHandoff.GetProperty("sha256").GetString() == handoffSha &&
                indexedInputs.GetProperty("byteLength").GetInt64() == sourceInventoryBytes.Length &&
                indexedInputs.GetProperty("sha256").GetString() == sourceInventorySha &&
                sourceInventoryRelative == "csc-inputs/csc-input-capture.json",
                "latest evidence-index handoff and source-capture pins match actual bytes");
            StudioCSharpHlsCandidatePublicationExpectationV1 publicationPins = new(
                runId, runManifestSha, requestSha, handoffSha,
                expected.SourceSnapshotSha256, expected.SourcePath, expected.DeclaringType,
                expected.MethodSignature, expected.SourceFileSha256, expected.SelectedSymbolSha256);
            string roslynSha = Sha256(roslynBytes);
            var handoffPin = manifestRoot.GetProperty("candidateHandoff");
            var roslynPin = manifestRoot.GetProperty("roslynResult");
            var resultHandoff = roslynRoot.GetProperty("candidateHandoff");
            Check(handoffPin.GetProperty("path").GetString() == "candidate-handoff.json" &&
                handoffPin.GetProperty("sha256").GetString() == handoffSha &&
                handoffPin.GetProperty("bytes").GetInt64() == handoffBytes.Length &&
                roslynPin.GetProperty("path").GetString() == "roslyn-result.json" &&
                roslynPin.GetProperty("sha256").GetString() == roslynSha &&
                roslynRoot.GetProperty("requestSha256").GetString() == expected.RequestSha256 &&
                resultHandoff.GetProperty("path").GetString() == "candidate-handoff.json" &&
                resultHandoff.GetProperty("sha256").GetString() == handoffSha &&
                resultHandoff.GetProperty("bytes").GetInt64() == handoffBytes.Length &&
                resultHandoff.GetProperty("status").GetString() == "CandidateOnly" &&
                resultHandoff.GetProperty("canonicalHwirStatus").GetString() == "NotRun",
                "latest run manifest, Roslyn result and candidate handoff pins join");

            StudioCSharpHlsCandidatePublicationV1 candidatePublication = CSharpHlsCandidatePublicationReaderV1.Read(
                manifestBytes, requestBytes, sourceInventoryBytes, roslynBytes, handoffBytes, publicationPins);
            Check(candidatePublication.Schema == CSharpHlsCandidatePublicationReaderV1.Schema &&
                candidatePublication.Status == "CandidateOnly" && candidatePublication.RunId == runId &&
                candidatePublication.RequestSha256 == requestSha &&
                candidatePublication.SourceInventorySha256 == Sha256(sourceInventoryBytes) &&
                candidatePublication.CandidateHandoffSha256 == handoffSha &&
                candidatePublication.SourcePath == sourcePath &&
                candidatePublication.MethodSignature == methodSignature,
                "latest indexed run passes the pre-UI CandidateOnly contract reader");
            Check(candidatePublication.SourceRevision == "NotEstablished" &&
                candidatePublication.CanonicalHwirStatus == "NotRun" &&
                candidatePublication.RtlStatus == "NotRun" && candidatePublication.RtlMapping == "Unmapped" &&
                candidatePublication.GraphAdmission == "NotPerformed",
                "candidate projection explicitly admits no graph, canonical HWIR, RTL or source mapping");

            Refuses(manifestBytes, requestBytes, sourceInventoryBytes, roslynBytes, handoffBytes,
                publicationPins with { RunManifestSha256 = new string('0', 64) },
                "wrong run-manifest SHA is refused");
            Refuses(manifestBytes, requestBytes, sourceInventoryBytes, roslynBytes, handoffBytes,
                publicationPins with { RequestSha256 = new string('0', 64) },
                "wrong request SHA is refused");
            Refuses(manifestBytes, requestBytes, sourceInventoryBytes, roslynBytes, handoffBytes,
                publicationPins with { CandidateHandoffSha256 = new string('0', 64) },
                "wrong candidate-handoff SHA is refused");
            Refuses(manifestBytes, requestBytes, sourceInventoryBytes, roslynBytes, handoffBytes,
                publicationPins with { SourcePath = "Other.cs" },
                "wrong owned source path is refused");

            byte[] wrongVersion = Rewrite(manifestBytes, root => root["schema"] = "circuitweave.8080-captured-run/v8");
            Refuses(wrongVersion, requestBytes, sourceInventoryBytes, roslynBytes, handoffBytes,
                publicationPins with { RunManifestSha256 = Sha256(wrongVersion) },
                "unsupported run-manifest version is refused even when its changed bytes are pinned");
            byte[] wrongStatus = Rewrite(manifestBytes, root => root["candidateHandoff"]!["status"] = "Engineering");
            Refuses(wrongStatus, requestBytes, sourceInventoryBytes, roslynBytes, handoffBytes,
                publicationPins with { RunManifestSha256 = Sha256(wrongStatus) },
                "promoted candidate status is refused even when its changed bytes are pinned");
            byte[] wrongPath = Rewrite(roslynBytes, root => root["candidateHandoff"]!["path"] = "../candidate-handoff.json");
            byte[] pathManifest = Rewrite(manifestBytes, root => root["roslynResult"]!["sha256"] = Sha256(wrongPath));
            Refuses(pathManifest, requestBytes, sourceInventoryBytes, wrongPath, handoffBytes,
                publicationPins with { RunManifestSha256 = Sha256(pathManifest) },
                "unsafe handoff path is refused after result and manifest pins are consistently recomputed");
            byte[] wrongInventoryVersion = Rewrite(sourceInventoryBytes,
                root => root["schema"] = "circuitweave.8080-csc-input-capture/v2");
            byte[] inventoryManifest = Rewrite(manifestBytes,
                root => root["cscInputs"]!["sha256"] = Sha256(wrongInventoryVersion));
            Refuses(inventoryManifest, requestBytes, wrongInventoryVersion, roslynBytes, handoffBytes,
                publicationPins with { RunManifestSha256 = Sha256(inventoryManifest) },
                "unsupported source-inventory version is refused after manifest repinning");
        }
        else
        {
            handoffBytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory,
                "Fixtures", "core-run-20261206-candidate-handoff-v2.json"));
            Check(Convert.ToHexStringLower(SHA256.HashData(handoffBytes)) ==
                "5b31455abe3dda477c349851c33dc9fec56f6d682a59596988ebaadcb00f5033",
                "retained Core handoff bytes match the pinned vector");
        }
        PrototypeCandidateHandoffViewV2 candidate = PrototypeCandidateHandoffV2Reader.Read(handoffBytes, expected);
        Check(candidate.Status == "CandidateOnly" && candidate.CanonicalHwirStatus == "NotRun" &&
            candidate.SourceRevision == "NotEstablished" && candidate.SemanticValidation == "NotPerformedByStudio",
            "caller-pinned Core handoff remains a read-only CandidateOnly projection");

        string samplePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "HybridCPU", "studio.project.json");
        StudioLoadResult<StudioWorkspaceSession> sampleLoad = await new StudioWorkspaceLoader().OpenAsync(samplePath);
        Check(sampleLoad.Success && sampleLoad.Value is not null &&
            sampleLoad.Value.Project.ProjectId == "hybridcpu-studio-examples",
            "existing checked-in Studio sample loads as an unrelated last-good control");
        StudioWorkspaceSession acceptedSession = sampleLoad.Value!;
        BindingMatrixSnapshot acceptedBindings = BindingMatrixSnapshot.Empty(
            acceptedSession.Project.ProjectId, "NoArtifact", "Test boundary state");
        DocumentWorkspace acceptedDocuments = DocumentWorkspace.Initial
            .NewSnapshot(acceptedSession.Project.ProjectId).Open(WorkbenchView.Sources);

        using var gate = new ProjectLoadGate();
        AcceptedWorkspaceState accepted = AcceptedWorkspaceState.Initial.TryAccept(
            AcceptedWorkspaceState.Initial.Identity, gate, gate.Begin(), CancellationToken.None,
            acceptedSession, acceptedBindings, acceptedDocuments)
            ?? throw new InvalidOperationException("Could not establish the valid sample as the last-good workspace.");

        string candidateRoot = Path.Combine(Path.GetTempPath(),
            "cw-candidate-publication-boundary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(candidateRoot);
        string candidateAsManifestPath = Path.Combine(candidateRoot, "studio.project.json");
        try
        {
            // The exact handoff envelope is deliberately placed at the normal loader's
            // manifest entry point. Its bytes do not contain a studio.project manifest,
            // artifact inventory, HWIR or RTL publication.
            await File.WriteAllBytesAsync(candidateAsManifestPath, handoffBytes);
            var gateway = new ReadOnlyProjectGateway();
            int bindingReads = 0;
            var coordinator = new WorkspaceLoadCoordinator(
                gateway.OpenAsync,
                gateway.OpenCSharpHlsAsync,
                (session, _) =>
                {
                    bindingReads++;
                    return Task.FromResult(BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                        "NoArtifact", "Test boundary state"));
                });

            string? pinnedPath = null;
            string? forwardedManifestPin = null;
            int pinnedRouteCalls = 0;
            int unpinnedRouteCalls = 0;
            int pinnedBindingReads = 0;
            var packedPins = new CSharpHlsPackedRunPins(
                new string('a', 64), new string('b', 64), new string('c', 64), new string('d', 64));
            var packedCoordinator = new WorkspaceLoadCoordinator(
                (path, _) =>
                {
                    unpinnedRouteCalls++;
                    return Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(null, "unexpected unpinned route"));
                },
                gateway.OpenCSharpHlsAsync,
                (session, _) =>
                {
                    pinnedBindingReads++;
                    return Task.FromResult(BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                        "NoArtifact", "Test boundary state"));
                },
                openPinnedPublication: (path, pin, _) =>
                {
                    pinnedRouteCalls++;
                    pinnedPath = path;
                    forwardedManifestPin = pin;
                    return Task.FromResult(new StudioLoadResult<StudioWorkspaceSession>(null, "pinned refusal"));
                });
            WorkspaceLoadResult packedRefusal = await packedCoordinator.PrepareAsync(
                new WorkspaceLoadRequest(samplePath, Packed: packedPins), accepted.Documents, [], CancellationToken.None);
            Check(packedRefusal.Status == WorkspaceLoadStatus.Refused && packedRefusal.Prepared is null &&
                packedRefusal.Error == "pinned refusal",
                "packed publication refusal is returned without preparing a workspace");
            Check(pinnedRouteCalls == 1 && unpinnedRouteCalls == 0 &&
                pinnedPath == samplePath && forwardedManifestPin == packedPins.ManifestSha256 &&
                pinnedBindingReads == 0 && ReferenceEquals(accepted.Session, acceptedSession),
                "packed manifest pin reaches only the pinned loader before binding reads or acceptance");

            OperationTicket ticket = gate.Begin();
            byte[] unboundReceipt = "{}"u8.ToArray();
            WorkspaceLoadResult outcome = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(candidateAsManifestPath,
                    ProducerRequestSha256: new string('0', 64), ProducerReceiptBytes: unboundReceipt),
                accepted.Documents, [], ticket.Token);
            Check(outcome.Status == WorkspaceLoadStatus.Refused && outcome.Prepared is null,
                "real producer gateway and coordinator refuse raw candidate bytes as a project publication");
            Check(outcome.Error is not null && outcome.ObservedPublication is null && bindingReads == 0,
                "manifest refusal precedes receipt admission, observation, binding projection and preparation");

            AcceptedWorkspaceState? afterRefusal = accepted.TryRetainAfterUnprepared(
                accepted.Identity, gate, ticket, outcome);
            Check(ReferenceEquals(afterRefusal, accepted),
                "candidate refusal does not transition accepted workspace state");
            Check(ReferenceEquals(afterRefusal!.Session, acceptedSession) &&
                ReferenceEquals(afterRefusal.Documents, acceptedDocuments) &&
                ReferenceEquals(afterRefusal.Bindings, acceptedBindings) &&
                afterRefusal.Identity.Revision == accepted.Identity.Revision && !afterRefusal.IsStale,
                "last-good session, tabs/documents, bindings and revision retain exact identities after refusal");

            // The very same bytes that passed the CandidateOnly reader must not
            // acquire producer-receipt authority when attached to a valid ordinary
            // publication. Raw receipts are refused before opening the publication.
            OperationTicket wrongRoleTicket = gate.Begin();
            WorkspaceLoadResult wrongRole = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(samplePath,
                    ProducerRequestSha256: expected.RequestSha256, ProducerReceiptBytes: handoffBytes),
                accepted.Documents, [], wrongRoleTicket.Token);
            Check(wrongRole.Status == WorkspaceLoadStatus.Refused && wrongRole.Prepared is null &&
                wrongRole.Error is not null &&
                wrongRole.Error.StartsWith("Raw producer receipts cannot authorize publication.", StringComparison.Ordinal),
                "caller-pinned candidate handoff cannot be used as a producer receipt");
            Check(wrongRole.RevalidationPath is null &&
                wrongRole.ObservedPublication is null && bindingReads == 0,
                "raw receipt refusal precedes observation, binding projection and fallback");
            Check(ReferenceEquals(accepted.TryRetainAfterUnprepared(
                accepted.Identity, gate, wrongRoleTicket, wrongRole), accepted),
                "wrong-role receipt on unchanged current publication retains exact fresh last-good state");

            // Missing one half of the producer pair must not silently select the
            // ordinary route, even when the candidate path is a valid publication.
            foreach (WorkspaceLoadRequest incomplete in new[]
            {
                new WorkspaceLoadRequest(samplePath, ProducerRequestSha256: expected.RequestSha256),
                new WorkspaceLoadRequest(samplePath, ProducerReceiptBytes: handoffBytes)
            })
            {
                OperationTicket incompleteTicket = gate.Begin();
                WorkspaceLoadResult incompleteResult = await coordinator.PrepareAsync(
                    incomplete, accepted.Documents, [], incompleteTicket.Token);
                Check(incompleteResult.Status == WorkspaceLoadStatus.Refused &&
                    incompleteResult.Prepared is null && incompleteResult.ObservedPublication is null &&
                    incompleteResult.RevalidationPath is null && bindingReads == 0,
                    "incomplete producer pair refuses before publication observation or binding projection");
                Check(ReferenceEquals(accepted.TryRetainAfterUnprepared(
                    accepted.Identity, gate, incompleteTicket, incompleteResult), accepted),
                    "incomplete producer pair retains exact last-good state");
            }

            OperationTicket cancellationTicket = gate.Begin();
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            WorkspaceLoadResult cancelledOutcome = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(candidateAsManifestPath,
                    ProducerRequestSha256: new string('0', 64), ProducerReceiptBytes: unboundReceipt),
                accepted.Documents, [], cancellation.Token);
            Check(cancelledOutcome.Status == WorkspaceLoadStatus.Cancelled &&
                cancelledOutcome.Prepared is null && bindingReads == 0,
                "pre-cancelled load exits before gateway, observation and binding projection");
            AcceptedWorkspaceState? afterCancellation = accepted.TryRetainAfterUnprepared(
                accepted.Identity, gate, cancellationTicket, cancelledOutcome);
            Check(ReferenceEquals(afterCancellation, accepted) &&
                ReferenceEquals(afterCancellation.Session, acceptedSession) &&
                ReferenceEquals(afterCancellation.Documents, acceptedDocuments) &&
                ReferenceEquals(afterCancellation.Bindings, acceptedBindings) &&
                afterCancellation.Identity.Revision == accepted.Identity.Revision && !afterCancellation.IsStale,
                "cancelled candidate preserves the exact last-good session, tabs, bindings and revision");

            // Positive control: only the explicitly ordinary route can prepare the
            // same sample without producer evidence. Prepared is not committed.
            OperationTicket ordinaryTicket = gate.Begin();
            WorkspaceLoadResult ordinary = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(samplePath), accepted.Documents, [], ordinaryTicket.Token);
            Check(ordinary.Status == WorkspaceLoadStatus.Prepared &&
                ordinary.Prepared is { } prepared &&
                prepared.Session.Project.ProjectId == acceptedSession.Project.ProjectId &&
                prepared.Session.ProjectManifestSha256 == acceptedSession.ProjectManifestSha256 &&
                prepared.Session.CSharpHlsProducerReceipt is null && bindingReads == 1,
                "explicit ordinary route prepares unchanged sample without producer authority");
            var preparedWorkspace = ordinary.Prepared!;
            DocumentWorkspace nextDocuments = preparedWorkspace.CreateDocuments(accepted.Documents);
            var committed = accepted.TryAccept(accepted.Identity, gate, ordinaryTicket,
                CancellationToken.None, preparedWorkspace.Session, preparedWorkspace.Bindings, nextDocuments);
            Check(committed is not null && committed.Session?.Project.ProjectId == acceptedSession.Project.ProjectId &&
                committed.Documents.ProjectId == acceptedSession.Project.ProjectId,
                "accepted publication, binding projection and next document snapshot share one project identity");
            var foreignBindings = BindingMatrixSnapshot.Empty("different-project", "NoArtifact", "Test boundary state");
            Check(accepted.TryAccept(accepted.Identity, gate, ordinaryTicket, CancellationToken.None,
                    preparedWorkspace.Session, foreignBindings, nextDocuments) is null,
                "binding projection from a different ProjectId cannot be accepted");
            var supersededTicket = gate.Begin();
            var replacementTicket = gate.Begin();
            WorkspaceLoadResult superseded = ordinary.AtDelivery(gate.IsCurrent(supersededTicket),
                supersededTicket.Token);
            Check(superseded.Status == WorkspaceLoadStatus.Superseded && superseded.Prepared is null &&
                accepted.TryRetainAfterUnprepared(accepted.Identity, gate, supersededTicket, superseded) is null,
                "superseded one-shot load cannot prepare or change accepted state");
            Check(gate.IsCurrent(replacementTicket), "only the newest load ticket remains current");
            Check(ReferenceEquals(accepted.Session, acceptedSession) &&
                ReferenceEquals(accepted.Documents, acceptedDocuments) &&
                ReferenceEquals(accepted.Bindings, acceptedBindings),
                "ordinary preparation alone does not commit accepted workspace");
        }
        finally
        {
            if (Directory.Exists(candidateRoot)) Directory.Delete(candidateRoot, recursive: true);
        }

        string inputLabel = exactRun ? "fresh run-bound handoff" : "retained Core handoff fixture";
        Console.WriteLine($"Candidate handoff boundary: {checks} checks passed; {inputLabel} stays CandidateOnly; real Studio receipt-bound gateway refuses raw handoff bytes before observation; refusal and cancellation preserve last-good sample state. Sample is only a loader control, not GetLow equivalence evidence.");
        return 0;
    }

    static byte[] Rewrite(byte[] bytes, Action<JsonObject> update)
    {
        JsonObject root = JsonNode.Parse(bytes)?.AsObject() ?? throw new InvalidDataException("Fixture must be a JSON object.");
        update(root);
        return JsonSerializer.SerializeToUtf8Bytes(root);
    }
}
namespace CircuitWeave.Studio.UIv2.Bindings
{
    // Narrow test DTO matching only the state identity consumed by the linked
    // AcceptedWorkspaceState/WorkspaceLoadCoordinator sources.
    internal sealed record BindingMatrixSnapshot(string ProjectId)
    {
        public static BindingMatrixSnapshot Empty(string projectId, string availability, string detail) => new(projectId);
    }
}
