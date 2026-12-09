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
            throw new ArgumentException("Usage: CandidatePublicationBoundary.Smoke [--exact-run <run-dir>]");

        const string freshRunId = "20261209T163336031Z-a4311cf255964b2daf7ecf5508ccbc13";
        const string freshRequestSha = "fe3eccdde24ab8015202c493d1a8cb79e7175c8e4a94c15298d34cd8c96223ed";
        const string freshRunManifestSha = "425c07fd84c138fdbe3655f9ae77c14f63f7af70c9cbfec3f4f0b167cb5da2cb";
        const string freshCandidateHandoffSha = "c4fe355973f8089462b278306d736ad07d1d3e87f0bf0fa5803e81e0ee4d21c5";
        var expected = exactRun
            ? new PrototypeCandidateHandoffExpectationV2(freshRequestSha,
                "66988f2a678119c513af14c995aa9c569d77fc5916e46e06c0eaba0a08400805",
                "Utils.cs", "emu8080.Core.Utils", "GetLow(System.UInt16):System.Byte",
                "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6",
                "d50388f15ecbdc575e326f600416bd6207342a2be8cbc262faefe8dea69a349a")
            : new PrototypeCandidateHandoffExpectationV2(
                "6db19cd061def462749567a598cdfbc02ba36b20f5951df9512f10deaabbbade",
                "2b683885b75fed35339b020296989d57fab913a8a74824ce872dc40de54d9d21",
                "emu8080.Core/Utils.cs", "emu8080.Core.Utils", "GetLow(System.UInt16):System.Byte",
                "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6",
                "a84023dfcfd3bdc652fcd738045a17b3b1d4548c3edf62191993d04d375c41c3");
        byte[] handoffBytes;
        if (exactRun)
        {
            string runDirectory = Path.GetFullPath(args[1]);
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
            StudioCSharpHlsCandidatePublicationExpectationV1 publicationPins = new(
                freshRunId, freshRunManifestSha, freshRequestSha, freshCandidateHandoffSha,
                expected.SourceSnapshotSha256, expected.SourcePath, expected.DeclaringType,
                expected.MethodSignature, expected.SourceFileSha256, expected.SelectedSymbolSha256);
            Check(Sha256(manifestBytes) == freshRunManifestSha &&
                manifestRoot.GetProperty("runId").GetString() == freshRunId &&
                Sha256(requestBytes) == freshRequestSha,
                "exact-run selector, manifest and Roslyn request bytes match caller-owned fresh-run pins");
            string handoffSha = Sha256(handoffBytes);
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
                candidatePublication.Status == "CandidateOnly" && candidatePublication.RunId == freshRunId &&
                candidatePublication.RequestSha256 == freshRequestSha &&
                candidatePublication.SourceInventorySha256 == Sha256(sourceInventoryBytes) &&
                candidatePublication.CandidateHandoffSha256 == freshCandidateHandoffSha &&
                candidatePublication.SourcePath == "Utils.cs" &&
                candidatePublication.MethodSignature == "GetLow(System.UInt16):System.Byte",
                "exact latest run passes the pinned pre-UI CandidateOnly contract reader");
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
