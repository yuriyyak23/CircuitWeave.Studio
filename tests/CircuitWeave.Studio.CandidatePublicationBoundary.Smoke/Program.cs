using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;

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

        bool exactRun = args.Length == 2 && args[0] == "--exact-run";
        if (args.Length != 0 && !exactRun)
            throw new ArgumentException("Usage: CandidatePublicationBoundary.Smoke [--exact-run <run-dir>]");

        const string freshRunId = "20261209T023054043Z-67ec44d672404f529b1bc6d17a716125";
        const string freshRequestSha = "fe3eccdde24ab8015202c493d1a8cb79e7175c8e4a94c15298d34cd8c96223ed";
        var expected = exactRun
            ? new PrototypeCandidateHandoffExpectationV2(
                freshRequestSha,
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
            handoffBytes = await File.ReadAllBytesAsync(Path.Combine(runDirectory, "candidate-handoff.json"));
            using var manifest = System.Text.Json.JsonDocument.Parse(manifestBytes);
            using var roslyn = System.Text.Json.JsonDocument.Parse(roslynBytes);
            var manifestRoot = manifest.RootElement;
            var roslynRoot = roslyn.RootElement;
            static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
            Check(manifestRoot.GetProperty("runId").GetString() == freshRunId &&
                Sha256(requestBytes) == freshRequestSha,
                "exact-run selector and retained Roslyn request bytes match the externally pinned fresh run");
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
