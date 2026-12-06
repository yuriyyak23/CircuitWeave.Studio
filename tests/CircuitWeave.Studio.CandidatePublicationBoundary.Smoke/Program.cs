using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;

internal static class Program
{
    private static async Task<int> Main()
    {
        int checks = 0;
        void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Candidate publication boundary: " + message);
        }

        byte[] handoffBytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "core-run-20261206-candidate-handoff-v2.json"));
        Check(Convert.ToHexStringLower(SHA256.HashData(handoffBytes)) ==
            "5b31455abe3dda477c349851c33dc9fec56f6d682a59596988ebaadcb00f5033",
            "retained Core handoff bytes match the pinned vector");

        var expected = new PrototypeCandidateHandoffExpectationV2(
            "6db19cd061def462749567a598cdfbc02ba36b20f5951df9512f10deaabbbade",
            "2b683885b75fed35339b020296989d57fab913a8a74824ce872dc40de54d9d21",
            "emu8080.Core/Utils.cs", "emu8080.Core.Utils", "GetLow(System.UInt16):System.Byte",
            "1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6",
            "a84023dfcfd3bdc652fcd738045a17b3b1d4548c3edf62191993d04d375c41c3");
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
            var loader = new StudioWorkspaceLoader();
            int bindingReads = 0;
            var coordinator = new WorkspaceLoadCoordinator(
                loader.OpenAsync,
                (_, _, _, _) => Task.FromResult(new ProducerPublicationLoad(
                    new StudioLoadResult<StudioWorkspaceSession>(null, "unused producer route"), null)),
                (session, _) =>
                {
                    bindingReads++;
                    return Task.FromResult(BindingMatrixSnapshot.Empty(session.Project.ProjectId,
                        "NoArtifact", "Test boundary state"));
                });

            OperationTicket ticket = gate.Begin();
            WorkspaceLoadResult outcome = await coordinator.PrepareAsync(
                new WorkspaceLoadRequest(candidateAsManifestPath), accepted.Documents, [], ticket.Token);
            Check(outcome.Status == WorkspaceLoadStatus.Refused && outcome.Prepared is null,
                "normal publication coordinator refuses the candidate envelope as a project publication");
            Check(outcome.Error is not null && bindingReads == 0,
                "manifest refusal occurs before binding projection or accepted-state preparation");

            AcceptedWorkspaceState? afterRefusal = accepted.TryRetainAfterUnprepared(
                accepted.Identity, gate, ticket, outcome);
            Check(ReferenceEquals(afterRefusal, accepted),
                "candidate refusal does not transition accepted workspace state");
            Check(ReferenceEquals(afterRefusal!.Session, acceptedSession) &&
                ReferenceEquals(afterRefusal.Documents, acceptedDocuments) &&
                ReferenceEquals(afterRefusal.Bindings, acceptedBindings) && !afterRefusal.IsStale,
                "last-good session, tabs/documents and bindings retain exact identities after refusal");
        }
        finally
        {
            if (Directory.Exists(candidateRoot)) Directory.Delete(candidateRoot, recursive: true);
        }

        Console.WriteLine($"Candidate handoff boundary: {checks} checks passed; exact Core fixture stays CandidateOnly; normal Studio loader refuses it; last-good sample state retained. Sample is only a loader control, not GetLow equivalence evidence.");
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

namespace CircuitWeave.Studio.UIv2.Services
{
    // Narrow test DTO matching the linked coordinator's producer-route seam.
    // The test intentionally exercises only ordinary publication loading.
    internal sealed record ProducerPublicationLoad(
        StudioLoadResult<StudioWorkspaceSession> Result,
        StudioWorkspaceSession? ObservedPublication);
}
