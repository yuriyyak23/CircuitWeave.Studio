using System.Globalization;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record ProducerRunReceiptRow(string Title, IReadOnlyList<string> Details);

internal static class ProducerRunReceiptAccessibility
{
    internal static string ExpanderName(int count) =>
        "Captured producer run receipts, data only, unqualified, " +
        Math.Clamp(count, 0, 1000).ToString(CultureInfo.InvariantCulture) + " summaries";

    internal static string RowName(ProducerRunReceiptRow row) =>
        "Producer receipt summary, " + Token(row.Title) + ", unqualified, " +
        Math.Clamp(row.Details.Count, 0, 100).ToString(CultureInfo.InvariantCulture) + " details";

    private static string Token(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "unavailable";
        char[] safe = value.Take(160).Select(character =>
            char.IsAsciiLetterOrDigit(character) || " -_./:+·".Contains(character) ? character : '?').ToArray();
        return new string(safe).Trim();
    }
}

/// <summary>Projects loader-captured producer summaries as unqualified read-only observations.</summary>
internal static class ProducerRunReceiptProjection
{
    internal static IReadOnlyList<ProducerRunReceiptRow> Build(
        StudioWorkspaceSession workspace, string? warning)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (warning is not null)
            return [new("Producer receipt observations · STALE", [
                "The workspace snapshot is stale or loading. Receipt observations are not current.",
                "Open the accepted structural snapshot to inspect its captured summaries."] )];

        if (workspace.FormalRunCandidates is { Count: > 0 } formalCandidates)
            return formalCandidates.Take(8).Select(candidate => new ProducerRunReceiptRow(
                Token(candidate.ToolId).ToUpperInvariant() + " formal candidate · UNQUALIFIED", [
                    "Tool version: " + Token(candidate.ToolVersion) +
                        " · producer-reported status: " + Token(candidate.ClaimedStatus),
                    "Proof scope: " + Token(candidate.ProofScopeId) + " · report artifact: " + Token(candidate.ReportArtifactId),
                    "Manifest-bound report SHA-256: " + Digest(candidate.ReportSha256) +
                        " · receipt SHA-256: " + Digest(candidate.ReceiptSha256),
                    "Waveform witnesses: " + candidate.WitnessCount.ToString(CultureInfo.InvariantCulture),
                    "UNQUALIFIED producer declaration · StructuralOnly · Formal NotRun. No proof authority is granted.",
                    Token(candidate.Qualification)])).ToArray();

        string projectId = workspace.Project.ProjectId;
        if (projectId == ImmediateDispatchReceiptReader.SupportedProjectId)
        {
            StudioImmediateDispatchReceipt? receipt = workspace.ImmediateDispatchReceipt;
            return receipt is null ? Missing("Immediate-dispatch") :
            [new("Immediate-dispatch receipt · UNQUALIFIED", [
                "Project: " + Token(projectId),
                "Producer-reported status: " + Token(receipt.ProducerReportedStatus),
                "Profile: " + Token(receipt.ReceiptProfile) + " · cases: " + receipt.CaseCount.ToString(CultureInfo.InvariantCulture) + " (producer-reported)",
                "Receipt SHA-256: " + Digest(receipt.ReceiptSha256),
                "Manifest-bound linked artifact SHA-256 · MLIR: " + Digest(receipt.MlirSha256),
                "Manifest-bound linked artifact SHA-256 · RTL: " + Digest(receipt.RtlSha256),
                "Manifest-bound linked artifact SHA-256 · VCD: " + Digest(receipt.WaveformSha256),
                "StructuralOnly · Formal NotRun · no Golden, formal, or C#↔HWIR↔RTL equivalence claim.",
                Token(receipt.Qualification)])];
        }

        if (projectId == SchedulerRunEvidenceReceiptReader.SupportedProjectId)
        {
            StudioSchedulerRunEvidenceReceipt? receipt = workspace.SchedulerRunEvidenceReceipt;
            return receipt is null ? Missing("Scheduler run-evidence") :
            [new("Scheduler run-evidence receipt · UNQUALIFIED", [
                "Producer-reported run status: " + Token(receipt.ProducerReportedStatus),
                "Simulation: " + Token(receipt.SimulationResult) + " · vectors: " + receipt.SimulationVectors.ToString(CultureInfo.InvariantCulture),
                "Class admission: " + Token(receipt.ClassAdmissionResult) + " · cases: " + receipt.ClassAdmissionCases.ToString(CultureInfo.InvariantCulture),
                "Receipt SHA-256: " + Digest(receipt.ReceiptSha256),
                "Manifest-bound output links: " + receipt.BoundArtifactCount.ToString(CultureInfo.InvariantCulture) +
                    " · compile.log is unbound; canonical HWIR digest is not an artifact SHA.",
                "StructuralOnly · Formal NotRun · no processor or formal equivalence claim.",
                Token(receipt.Qualification)])];
        }

        if (projectId == SchedulerCycleCounterReceiptReader.SupportedProjectId)
        {
            StudioSchedulerCycleCounterReceipt? receipt = workspace.SchedulerCycleCounterReceipt;
            return receipt is null ? Missing("Scheduler cycle-counter") :
            [new("Scheduler cycle-counter receipt · UNQUALIFIED", [
                "Producer-reported status: " + Token(receipt.ProducerStatus),
                "Simulation counters: " + receipt.AcceptedCalls.ToString(CultureInfo.InvariantCulture) +
                    " accepted calls of " + receipt.SimulationAttempts.ToString(CultureInfo.InvariantCulture) +
                    " attempts · final count " + receipt.FinalCount.ToString(CultureInfo.InvariantCulture) +
                    " · TDM hits " + receipt.TdmHits.ToString(CultureInfo.InvariantCulture),
                "Producer-reported source vectors: " + receipt.SourceVectorCount.ToString(CultureInfo.InvariantCulture),
                "Receipt SHA-256: " + Digest(receipt.ReceiptSha256),
                "Manifest-bound artifact SHA-256 · RTL: " + Digest(receipt.RtlSha256) +
                    " · testbench: " + Digest(receipt.TestbenchSha256) +
                    " · simulation log: " + Digest(receipt.SimulationLogSha256) +
                    " · source vectors: " + Digest(receipt.SourceVectorSha256),
                "Scheduler/method source hashes and canonical HWIR digest are producer declarations, not independently authenticated artifact identities.",
                "StructuralOnly · Formal NotRun · no full scheduler, Processor, Golden, or hardware equivalence claim.",
                Token(receipt.Qualification)])];
        }

        if (projectId == StageflowCsrSemanticsReceiptReader.SupportedProjectId)
        {
            StudioStageflowCsrSemanticsReceipt? receipt = workspace.StageflowCsrSemanticsReceipt;
            return receipt is null ? Missing("StageFlow CSR semantics crosscheck") :
            [new("StageFlow CSR software-semantics crosscheck · UNQUALIFIED", [
                "Producer-reported status: " + Token(receipt.Status),
                "Producer-reported bounded vectors: " + receipt.VectorCount.ToString(CultureInfo.InvariantCulture) +
                    " · registered addresses: " + receipt.RegisteredAddressCount.ToString(CultureInfo.InvariantCulture) +
                    " · address inputs: " + receipt.AddressInputCount.ToString(CultureInfo.InvariantCulture),
                "Producer-reported dimensions · privilege values: " + receipt.PrivilegeValueCount.ToString(CultureInfo.InvariantCulture) +
                    " · operations: " + receipt.OperationCount.ToString(CultureInfo.InvariantCulture) +
                    " · state variants: " + receipt.StateVariantCount.ToString(CultureInfo.InvariantCulture) +
                    " · integrated call-event cases: " + receipt.IntegratedCallEventCaseCount.ToString(CultureInfo.InvariantCulture),
                "Receipt SHA-256: " + Digest(receipt.ReceiptSha256) +
                    " · source inventory SHA-256: " + Digest(receipt.SourceInventorySha256),
                "Manifest-bound capture index SHA-256: " + Digest(receipt.CaptureIndexSha256) +
                    " · capture receipt SHA-256: " + Digest(receipt.CaptureReceiptSha256),
                "Producer scope excludes RTL, clock/reset and Golden equivalence; source capture is partial excerpt-only.",
                "StructuralOnly · Formal NotRun · no C#↔HWIR↔RTL or hardware proof.",
                Token(receipt.Qualification)])];
        }

        if (projectId == VectorPodCsrReceiptReader.SupportedProjectId)
        {
            if (workspace.VectorPodCsrReceipts is { } current)
                return [new("VectorPod CSR receipts · UNQUALIFIED", [
                    "Profile: " + Token(current.ReceiptProfile),
                    "Candidate receipt SHA-256: " + Digest(current.CandidateReceiptSha256),
                    "Simulation receipt SHA-256: " + Digest(current.SimulationReceiptSha256),
                    "Verification receipt SHA-256: " + Digest(current.VerificationReceiptSha256),
                    "Producer-reported candidate/simulation/verification: " + Token(current.ProducerReportedCandidateStatus) +
                        " / " + Token(current.ProducerReportedSimulationTrust) + " / " + Token(current.ProducerReportedVerificationCandidateStatus),
                    "Producer-reported CSR vectors: " + current.ProducerReportedCsrVectorCount.ToString(CultureInfo.InvariantCulture) +
                        " · Icarus vectors: " + current.ProducerReportedIcarusVectorCount.ToString(CultureInfo.InvariantCulture),
                    "Producer assertions · Golden equivalence: " + current.ProducerReportsGoldenEquivalence +
                        " · stateful: " + current.ProducerReportsStatefulImplementation +
                        " · timing modeled: " + current.ProducerReportsPhysicalTimingModeled + " (not independently authenticated)",
                    "Source hash fields: " + current.SourceHashFieldCount.ToString(CultureInfo.InvariantCulture) +
                        " · projection modules: " + current.ProjectionModuleCount.ToString(CultureInfo.InvariantCulture) +
                        " (producer metadata, not source authentication)",
                    "StructuralOnly · Formal NotRun · producer PASS is not formal or hardware proof.",
                    Token(current.Qualification)])];

            if (workspace.LegacyVectorPodCsrReceipts is { } legacy)
                return [new("Legacy VectorPod CSR receipts · UNQUALIFIED", [
                    "Profile: " + Token(legacy.ReceiptProfile),
                    "Candidate receipt SHA-256: " + Digest(legacy.CandidateSha256),
                    "Simulation receipt SHA-256: " + Digest(legacy.SimulationSha256),
                    "Verification receipt SHA-256: " + Digest(legacy.VerificationSha256),
                    "Producer-reported simulation: " + Token(legacy.ProducerReportedSimulationStatus) +
                        " · vectors: " + legacy.ProducerReportedVectorCount.ToString(CultureInfo.InvariantCulture),
                    "Manifest-bound output links: " + legacy.BoundOutputCount.ToString(CultureInfo.InvariantCulture),
                    "StructuralOnly · Formal NotRun · no Golden/equivalence or hardware proof.",
                    Token(legacy.Qualification)])];
            return Missing("VectorPod CSR");
        }

        if (projectId == SmtRankTailReceiptReader.SupportedProjectId)
        {
            StudioSmtRankTailReceiptSummary? receipt = workspace.SmtRankTailReceipts;
            return receipt is null ? Missing("SMT rank-tail") :
            [new("SMT rank-tail receipts · UNQUALIFIED", [
                "Reference receipt SHA-256: " + Digest(receipt.ReferenceReceiptSha256),
                "Simulation receipt SHA-256: " + Digest(receipt.SimulationReceiptSha256),
                "Producer-reported reference cases: " + receipt.ProducerReportedReferenceCases.ToString(CultureInfo.InvariantCulture),
                "Producer-reported RTL vectors: " + receipt.ProducerReportedRtlVectors.ToString(CultureInfo.InvariantCulture),
                "Manifest-bound artifact links: " + receipt.BoundArtifactCount.ToString(CultureInfo.InvariantCulture) +
                    " · declared source paths and unbound hashes are not inspected artifacts.",
                "StructuralOnly · Formal NotRun · no C#↔HWIR↔RTL, scheduler, Golden, or formal equivalence claim.",
                Token(receipt.Qualification)])];
        }

        if (projectId == SmtRankCollectedCrosscheckReader.SupportedProjectId)
        {
            StudioSmtRankCollectedCrosscheck? crosscheck = workspace.SmtRankCollectedCrosscheck;
            return crosscheck is null ? Missing("SMT rank-collected semantic cross-check") :
            [new("SMT rank-collected software cross-check · UNQUALIFIED", [
                "Manifest-bound artifact SHA-256: " + Digest(crosscheck.ArtifactSha256),
                "Producer-reported vectors: " + crosscheck.ProducerVectors.ToString(CultureInfo.InvariantCulture),
                "Producer-reported status: " + Token(crosscheck.ProducerStatus),
                "Oracle: " + Token(crosscheck.ProducerOracle),
                "Scope: " + Token(crosscheck.ProducerScope),
                "StructuralOnly · Formal NotRun · does not authenticate source or prove RTL, Golden, C# ↔ HWIR ↔ RTL, or formal equivalence.",
                Token(crosscheck.Qualification)])];
        }

        if (projectId == CsrStorageEventCrosscheckReader.SupportedProjectId)
        {
            StudioCsrStorageEventCrosscheck? crosscheck = workspace.CsrStorageEventCrosscheck;
            return crosscheck is null ? Missing("CSR storage-event semantic cross-check") :
            [new("CSR storage-event software cross-check · UNQUALIFIED", [
                "Manifest-bound artifact SHA-256: " + Digest(crosscheck.ArtifactSha256),
                "Producer-reported status: " + Token(crosscheck.ProducerStatus),
                "Producer-reported vectors: " + crosscheck.VectorCount.ToString(CultureInfo.InvariantCulture) +
                    " · registered addresses: " + crosscheck.RegisteredAddressCount.ToString(CultureInfo.InvariantCulture) +
                    " · address inputs: " + crosscheck.AddressInputCount.ToString(CultureInfo.InvariantCulture),
                "Producer-reported dimensions · privilege values: " + crosscheck.PrivilegeValueCount.ToString(CultureInfo.InvariantCulture) +
                    " · operations: " + crosscheck.OperationCount.ToString(CultureInfo.InvariantCulture) +
                    " · state variants: " + crosscheck.StateVariantCount.ToString(CultureInfo.InvariantCulture) +
                    " · integrated call-event cases: " + crosscheck.IntegratedCallEventVectorCount.ToString(CultureInfo.InvariantCulture),
                "Scope: " + Token(crosscheck.Scope),
                "StructuralOnly · Formal NotRun · no RTL, Golden, clock/reset, or hardware equivalence claim.",
                Token(crosscheck.Qualification)])];
        }

        if (projectId == MemoryLogicalEventCandidateReader.SupportedProjectId)
        {
            StudioMemoryLogicalEventCandidate? candidate = workspace.MemoryLogicalEventCandidate;
            return candidate is null ? Missing("Memory logical-event candidate") :
            [new("Memory logical-event candidate · UNQUALIFIED", [
                "Producer-declared disposition: " + Token(candidate.Disposition) +
                    " · nodes: " + candidate.Nodes.ToString(CultureInfo.InvariantCulture),
                "Logical event horizon: " + candidate.EventHorizon.ToString(CultureInfo.InvariantCulture) +
                    " · outstanding capacity: " + candidate.OutstandingCapacity.ToString(CultureInfo.InvariantCulture) +
                    " · time basis: " + Token(candidate.TimeBasis),
                "Receipt SHA-256: " + Digest(candidate.ArtifactSha256),
                "Producer source digests are unauthenticated declarations; HWIR digest is semantic metadata, not a file pin.",
                "Excluded claims: " + string.Join(", ", candidate.ExcludedClaims.Select(Token)),
                "physicalCyclesEstablished: " + candidate.PhysicalCyclesEstablished +
                    " · StructuralOnly · Formal NotRun · no physical timing, RTL or CPU equivalence claim.",
                Token(candidate.Qualification)])];
        }

        if (projectId == PipelineMemoryStepReceiptReader.SupportedProjectId)
        {
            StudioPipelineMemoryStepReceipts? receipt = workspace.PipelineMemoryStepReceipts;
            return receipt is null ? Missing("Pipeline memory-step") :
            [new("Pipeline memory-step RTL run and evaluator · UNQUALIFIED", [
                "Evaluator result: PASS · producer-reported only (UNQUALIFIED) · vectors: " +
                    receipt.Vectors.ToString(CultureInfo.InvariantCulture) +
                    " · modules: " + receipt.Modules.ToString(CultureInfo.InvariantCulture),
                "Manifest-bound receipt SHA-256 · candidate: " + Digest(receipt.CandidateReceiptSha256) +
                    " · RTL run: " + Digest(receipt.RunReceiptSha256) +
                    " · evaluator: " + Digest(receipt.EvaluatorReceiptSha256),
                "Manifest-bound outputs · MLIR: " + Digest(receipt.MlirSha256) +
                    " · RTL: " + Digest(receipt.RtlSha256) +
                    " · vectors: " + Digest(receipt.VectorsSha256) +
                    " · testbench: " + Digest(receipt.TestbenchSha256) +
                    " · simulation log: " + Digest(receipt.SimulationLogSha256),
                "Evaluator checks · disabled-hold: " + receipt.PipelineDisabledHoldChecks.ToString(CultureInfo.InvariantCulture) +
                    " · post-stall advance: " + receipt.EnabledPostEdgeStallAdvanceChecks.ToString(CultureInfo.InvariantCulture) +
                    " · second-edge publication: " + receipt.SecondEnabledControllerEdgePublicationChecks.ToString(CultureInfo.InvariantCulture),
                "Additional cancellation checks · queued-head skip: " + receipt.StaleQueuedHeadSkippedChecks.ToString(CultureInfo.InvariantCulture) +
                    " · in-service suppression: " + receipt.CanceledInServiceCompletionSuppressedChecks.ToString(CultureInfo.InvariantCulture) +
                    " · published completion unavailable: " + receipt.CanceledPublishedCompletionUnavailableToTakeChecks.ToString(CultureInfo.InvariantCulture),
                "Canonical HWIR digest is semantic metadata, not the manifest SHA of the preview file.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun · no physical clock/reset/RAM, CPU, or Golden equivalence claim.",
                "Producer-reported limitations: " + string.Join("; ", receipt.Limitations.Select(Token)),
                Token(receipt.Qualification)])];
        }

        if (projectId == AssistRankedCandidateChainReader.SupportedProjectId)
        {
            StudioAssistRankedCandidateChain? receipt = workspace.AssistRankedCandidateChain;
            return receipt is null ? Missing("Assist-ranked candidate chain") :
            [new("Assist-ranked RTL differential receipt · UNQUALIFIED", [
                "Compile claim: passed · producer trust label IndependentCombinationalDifferential · producer-reported only (UNQUALIFIED), not an attestation.",
                "Evaluator claim: generated expected values · trust label StructuralOnly · producer-reported only (UNQUALIFIED); no independent authority is established.",
                "Producer-reported vectors: " + receipt.Vectors.ToString(CultureInfo.InvariantCulture) +
                    " (" + receipt.DirectedVectors.ToString(CultureInfo.InvariantCulture) + " directed + " +
                    receipt.RandomVectors.ToString(CultureInfo.InvariantCulture) + " random) · outputs/vector: " +
                    receipt.OutputsPerVector.ToString(CultureInfo.InvariantCulture) + " · comparisons: " +
                    receipt.OutputComparisons.ToString(CultureInfo.InvariantCulture),
                "Producer-reported rank commits: " + string.Join(", ", receipt.RankCommitVectorCounts.Select(
                    (count, index) => "rank" + index.ToString(CultureInfo.InvariantCulture) + "=" +
                        count.ToString(CultureInfo.InvariantCulture))),
                "Manifest-bound receipt SHA-256 · compile: " + Digest(receipt.CompileReceiptSha256) +
                    " · evaluator: " + Digest(receipt.EvaluatorReceiptSha256),
                "Manifest-bound artifacts · MLIR: " + Digest(receipt.MlirSha256) +
                    " · ranked RTL: " + Digest(receipt.RankedRtlSha256) +
                    " · testbench: " + Digest(receipt.TestbenchSha256) +
                    " · simulation log: " + Digest(receipt.SimulationLogSha256) +
                    " · waveform: " + Digest(receipt.WaveformSha256) +
                    " · fact-bus layout: " + Digest(receipt.FactBusLayoutSha256),
                "Attempt HWIR/MLIR/RTL and tool/source identities are not manifest-bound. Ranked HWIR digest is semantic metadata, not an artifact SHA.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun · no source-level, sequential reset/stall/replay, Golden, or CPU equivalence claim.",
                Token(receipt.Qualification)])];
        }

        if (projectId == AssistReservationReader.SupportedProjectId)
        {
            StudioAssistReservationSummary? receipt = workspace.AssistReservation;
            return receipt is null ? Missing("Assist reservation") :
            [new("Assist reservation simulation receipts · UNQUALIFIED", [
                "Semantic crosscheck: " + Token(receipt.SemanticStatus) + " · simulation: " +
                    Token(receipt.SimulationStatus) + " · producer-reported only.",
                "Producer-reported counts: " + receipt.SemanticVectors.ToString(CultureInfo.InvariantCulture) +
                    " semantic vectors · " + receipt.RtlScenarios.ToString(CultureInfo.InvariantCulture) +
                    " directed RTL scenarios.",
                "Manifest-bound receipt SHA-256 · semantic crosscheck: " + Digest(receipt.SemanticReceiptSha256) +
                    " · simulation: " + Digest(receipt.SimulationReceiptSha256),
                "Manifest-bound outputs · RTL: " + Digest(receipt.RtlSha256) +
                    " · testbench: " + Digest(receipt.TestbenchSha256) +
                    " · simulation log: " + Digest(receipt.SimulationLogSha256) +
                    " · waveform: " + Digest(receipt.WaveformSha256),
                "Tool hashes and source pins are producer data, not installed tool pins or source-byte attestation. Testbench is manifest-pinned but not receipt-linked.",
                "Producer-reported scope: " + Token(receipt.Scope),
                "UNQUALIFIED · StructuralOnly · Formal NotRun · no dynamic scheduler, full SRF, Golden equivalence, CPU cycle, clock, or reset proof.",
                Token(receipt.Qualification)])];
        }

        if (projectId == AssistAttemptChainReader.SupportedProjectId)
        {
            StudioAssistAttemptChainSummary? receipt = workspace.AssistAttemptChain;
            return receipt is null ? Missing("Assist attempt chain") :
            [new("Assist attempt-chain RTL receipt · UNQUALIFIED", [
                "Semantic observation: " + receipt.SemanticVectors.ToString(CultureInfo.InvariantCulture) +
                    " vectors · RTL receipt: " + receipt.RtlSemanticVectors.ToString(CultureInfo.InvariantCulture) +
                    " semantic vectors including " + receipt.DirectedScenarios.ToString(CultureInfo.InvariantCulture) +
                    " directed cases · producer-reported only.",
                "RTL receipt: " + Token(receipt.Status) + " · trust label: " + Token(receipt.Trust) +
                    " · UNQUALIFIED; producer assertion, not an attestation.",
                "Manifest-bound receipt SHA-256 · semantic: " + Digest(receipt.SemanticReceiptSha256) +
                    " · RTL receipt: " + Digest(receipt.RtlReceiptSha256),
                "Manifest-bound artifacts · RTL: " + Digest(receipt.RtlSha256) +
                    " · testbench: " + Digest(receipt.TestbenchSha256) +
                    " · simulation log: " + Digest(receipt.SimulationLogSha256),
                "VCD was not emitted (combinational-only). Source and tool hashes are producer data, not source/binary attestation.",
                "Producer-reported scope: " + Token(receipt.Scope),
                "UNQUALIFIED · StructuralOnly · Formal NotRun · sampled rank, runtime port, Stage A/B and quota/backpressure inputs; no reservation-state cascade, cycle lifecycle, full Processor, or Golden equivalence.",
                Token(receipt.Qualification)])];
        }

        if (projectId == StageBLaneReader.SupportedProjectId)
        {
            StudioStageBLaneSummary? receipt = workspace.StageBLane;
            return receipt is null ? Missing("Stage B lane") :
            [new("Stage B lane receipts · UNQUALIFIED", [
                "Semantic crosscheck: " + Token(receipt.SemanticStatus) + " · simulation: " +
                    Token(receipt.SimulationStatus) + " · producer-reported only.",
                "Producer-reported counts: " + receipt.Vectors.ToString(CultureInfo.InvariantCulture) +
                    " vectors · exhaustive lane-6 masks: " + receipt.ExhaustiveLaneMasks.ToString(CultureInfo.InvariantCulture) +
                    " · replay chooser cases: " + receipt.ReplayChooserCases.ToString(CultureInfo.InvariantCulture) +
                    " · directed RTL scenarios: " + receipt.DirectedRtlScenarios.ToString(CultureInfo.InvariantCulture),
                "Manifest-bound receipts · semantic: " + Digest(receipt.SemanticReceiptSha256) +
                    " · simulation: " + Digest(receipt.SimulationReceiptSha256),
                "Manifest-bound simulation outputs · RTL: " + Digest(receipt.RtlSha256) +
                    " · log: " + Digest(receipt.SimulationLogSha256) +
                    " · waveform: " + Digest(receipt.WaveformSha256),
                "Producer-reported scope: " + Token(receipt.Scope),
                "UNQUALIFIED · StructuralOnly · Formal NotRun · excludes Stage A, scheduler state mutation/commit, CPU cycle/reset/stall/replay, and Golden equivalence.",
                Token(receipt.Qualification)])];
        }

        if (projectId == SmtAssistRankReachabilityReader.SupportedProjectId)
        {
            StudioSmtAssistRankReachabilitySummary? receipt = workspace.SmtAssistRankReachability;
            return receipt is null ? Missing("SMT Assist rank reachability") :
            [new("SMT Assist semantic crosscheck · UNQUALIFIED", [
                "Producer-reported result: " + Token(receipt.Status) + " · vectors: " +
                    receipt.Vectors.ToString(CultureInfo.InvariantCulture) + " · receipt SHA-256: " +
                    Digest(receipt.ReceiptSha256),
                "Claim type: semantic crosscheck data only. No SMT solver executable, run log or solver result is published.",
                "Producer-reported oracle: " + Token(receipt.Oracle),
                "Producer-reported scope: " + Token(receipt.Scope),
                "The capture index/source paths are not inspected or displayed. This does not establish source closure or formal proof.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.",
                Token(receipt.Qualification)])];
        }

        if (projectId == ConsumedDecodedBundleSlotsReader.SupportedProjectId)
        {
            StudioConsumedDecodedBundleSlotsSummary? receipt = workspace.ConsumedDecodedBundleSlots;
            return receipt is null ? Missing("Consumed decoded-bundle slots") :
            [new("Consumed decoded-bundle slots · producer simulation claim", [
                "Producer status: " + Token(receipt.Status) + " · source-facts-only claim · UNQUALIFIED.",
                "Producer-reported oracle vectors: " + receipt.OracleVectors.ToString(CultureInfo.InvariantCulture) +
                    " · simulation claim: " + Token(receipt.SimulationClaim),
                "Manifest-bound SHA-256 · receipt: " + Digest(receipt.ReceiptSha256) +
                    " · RTL: " + Digest(receipt.RtlSha256) + " · oracle: " + Digest(receipt.OracleSha256) +
                    " · vectors: " + Digest(receipt.VectorsSha256),
                "Manifest-bound artifact hashes: " + receipt.ManifestBoundReceiptArtifactHashes.ToString(CultureInfo.InvariantCulture) +
                    " of 12; other receipt artifact hashes are producer declarations only.",
                "Source hash claims: " + receipt.SourceHashClaims.ToString(CultureInfo.InvariantCulture) +
                    " · not source-byte attestation. HWIR semantic digest " + Digest(receipt.HwirSemanticDigest) +
                    " differs from preview-file SHA " + Digest(receipt.HwirPreviewFileSha256) + ".",
                "Fact boundary: " + Token(receipt.FactBoundary),
                "No proof that packet lanes and current transport descriptors share one live Processor cycle; no Golden or hardware equivalence claim.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.",
                Token(receipt.Qualification)])];
        }

        if (projectId == PageFaultDeliveryRtlReceiptReader.SupportedProjectId)
        {
            StudioPageFaultDeliveryRtlReceipt? receipt = workspace.PageFaultDeliveryRtlReceipt;
            return receipt is null ? Missing("Page-fault delivery RTL receipt") :
            [new("Page-fault delivery RTL check · producer claim", [
                "Producer-reported candidate result: " + Token(receipt.CandidateClaim) +
                    " · mutant: " + Token(receipt.MutantClaim) + " · UNQUALIFIED.",
                "Producer-reported vectors: " + receipt.VectorCount.ToString(CultureInfo.InvariantCulture) +
                    " total · " + receipt.RuntimeDerivedVectors.ToString(CultureInfo.InvariantCulture) + " runtime-derived.",
                "Manifest-bound SHA-256 · receipt: " + Digest(receipt.ReceiptSha256) +
                    " · RTL: " + Digest(receipt.CandidateRtlSha256) + " · vectors: " + Digest(receipt.VectorsSha256) +
                    " · HWIR: " + Digest(receipt.HwirSha256) + " · MLIR: " + Digest(receipt.MlirSha256),
                "Declared tool identity: Icarus " + Token(receipt.IcarusVersion) + " / vvp " +
                    Token(receipt.VvpVersion) + " · receipt scope: " + Token(receipt.Scope),
                "Scope is only the combinational delivery branch after a source-resolved winner; excludes arbitration, cycle/CSR/sequential behavior and Golden equivalence.",
                "Neighboring runtime-comparison, captured source and inventory artifacts are excluded from this view.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.",
                Token(receipt.Qualification)])];
        }

        if (projectId == PageFaultComposedRtlReceiptReader.SupportedProjectId)
        {
            StudioPageFaultComposedRtlReceipt? receipt = workspace.PageFaultComposedRtlReceipt;
            return receipt is null ? Missing("Composed page-fault RTL receipt") :
            [new("Composed page-fault winner RTL · producer claim", [
                "Receipt schema: " + Token(receipt.ReceiptSchema) + " · producer claims remain unqualified.",
                "Producer-reported candidate result: " + Token(receipt.CandidateClaim) + " · UNQUALIFIED.",
                "Producer-reported vectors: " + receipt.VectorCount.ToString(CultureInfo.InvariantCulture) +
                    " total · " + receipt.RuntimeDerivedVectors.ToString(CultureInfo.InvariantCulture) + " runtime-derived · " +
                    receipt.ActiveGoldenRuntimeMetadataMatches.ToString(CultureInfo.InvariantCulture) + " active/Golden metadata matches.",
                "Producer-declared candidate RTL SHA-256 (" +
                    (receipt.CandidateRtlDigestMatchesArtifact ? "manifest-bound byte association" : "unbound") + "): " +
                    Digest(receipt.CandidateRtlSha256) +
                    " · published composed RTL manifest SHA-256 (separate artifact): " + Digest(receipt.ComposedRtlArtifactSha256),
                "Manifest-bound SHA-256 · receipt: " + Digest(receipt.ReceiptSha256) +
                    " · vectors: " + Digest(receipt.VectorsSha256) +
                    " · HWIR preview: " + Digest(receipt.HwirSha256) + " · MLIR: " + Digest(receipt.MlirSha256),
                "Receipt RTL digest matches published composed RTL: " + (receipt.CandidateRtlDigestMatchesArtifact ? "yes · bytes only" : "NO — inconsistent producer receipt; association blocked."),
                "Receipt vectors digest matches published vector bytes: " +
                    (receipt.VectorsDigestMatchesArtifact ? "yes · bytes only" : "no receipt link in this legacy schema."),
                "Producer reports selected source-instrumented observations and translation-fault payload fields; all counts and claims remain producer-reported.",
                "No C# ↔ HWIR ↔ RTL equivalence or proof is established; no external tools ran in Studio.",
                "Captured sources, source inventory/map, runtime comparisons, graph, mutants and neighboring stage-aware receipts are excluded.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.",
                Token(receipt.Qualification)])];
        }

        if (projectId == StageAwareFaultWinnerRtlReceiptReader.SupportedProjectId)
        {
            StudioStageAwareFaultWinnerRtlReceipt? receipt = workspace.StageAwareFaultWinnerRtlReceipt;
            return receipt is null ? Missing("Stage-aware fault-winner RTL receipt") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("Stage-aware fault-winner RTL check · producer claim",
                Array.AsReadOnly(new[] {
                "Producer-reported candidate result: " + Token(receipt.CandidateClaim) +
                    " · mutant: " + Token(receipt.MutantClaim) + " · UNQUALIFIED.",
                "Producer-reported vectors: " + receipt.VectorCount.ToString(CultureInfo.InvariantCulture) +
                    " total · " + receipt.RuntimeDerivedVectors.ToString(CultureInfo.InvariantCulture) + " runtime-derived.",
                "Manifest-bound SHA-256 · receipt: " + Digest(receipt.ReceiptSha256) +
                    " · RTL: " + Digest(receipt.CandidateRtlSha256) + " · vectors: " + Digest(receipt.VectorsSha256) +
                    " · HWIR: " + Digest(receipt.HwirSha256) + " · MLIR: " + Digest(receipt.MlirSha256),
                "Declared tool identity: Icarus " + Token(receipt.IcarusVersion) + " / vvp " +
                    Token(receipt.VvpVersion) + " · receipt scope: " + Token(receipt.Scope),
                "Scope starts from materialized lane facts; excludes clock, reset, stall, replay and downstream trap equivalence.",
                "Captured sources, source inventory/map/disposition and the unbound RTL mutant are excluded.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.",
                Token(receipt.Qualification)
            })) });
        }

        if (projectId == TrapEntryRetireRtlReceiptReader.SupportedProjectId)
        {
            StudioTrapEntryRetireRtlReceipt? receipt = workspace.TrapEntryRetireRtlReceipt;
            return receipt is null ? Missing("Trap-entry/retire RTL receipt") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("Trap-entry/retire combinational RTL check · producer claim",
                Array.AsReadOnly(new[] {
                "Producer-reported result: " + Token(receipt.Status) + " · claim level: " +
                    Token(receipt.ClaimLevel) + " · UNQUALIFIED.",
                "Producer-reported rows: " + receipt.Rows.ToString(CultureInfo.InvariantCulture) +
                    " · mismatches: " + receipt.Mismatches.ToString(CultureInfo.InvariantCulture) +
                    " · module: " + Token(receipt.Module),
                "Manifest-bound SHA-256 · receipt: " + Digest(receipt.ReceiptSha256) +
                    " · SystemVerilog input: " + Digest(receipt.RtlSha256) +
                    " · MLIR input: " + Digest(receipt.MlirSha256) +
                    " · vectors input: " + Digest(receipt.VectorsSha256),
                "Producer-reported scope: " + Token(receipt.Scope),
                "Combinational projection only; excludes retirement state, pipeline timing, stalls, replay and C# / HWIR / RTL or hardware equivalence.",
                "Source pins, tool paths, simulation output and sibling source/runtime artifacts are not displayed or interpreted.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.",
                Token(receipt.Qualification)
            })) });
        }

        if (projectId == SchedulerTdmPhaseReceiptReader.SupportedProjectId)
        {
            StudioSchedulerTdmPhaseReceipt? receipt = workspace.SchedulerTdmPhaseReceipt;
            return receipt is null ? Missing("Scheduler TDM phase candidate receipt") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("Scheduler TDM phase simulation · producer candidate claim",
                Array.AsReadOnly(new[] {
                "Producer-reported status: " + Token(receipt.Status) + " · simulation tool claim: Icarus Verilog 12.0 · UNQUALIFIED.",
                "Producer-reported simulation counts: " + receipt.Attempts.ToString(CultureInfo.InvariantCulture) +
                    " attempts · " + receipt.AcceptedCalls.ToString(CultureInfo.InvariantCulture) + " accepted · " +
                    receipt.PhaseHits.ToString(CultureInfo.InvariantCulture) + " phase hits · " +
                    receipt.ForcedHits.ToString(CultureInfo.InvariantCulture) + " forced · " +
                    receipt.LegacyRotateHits.ToString(CultureInfo.InvariantCulture) + " legacy rotate · final " +
                    receipt.FinalCount.ToString(CultureInfo.InvariantCulture) + ".",
                "Manifest-bound SHA-256: receipt " + Digest(receipt.ReceiptSha256) +
                    " · RTL " + Digest(receipt.RtlSha256) + " · testbench " + Digest(receipt.TestbenchSha256) +
                    " · simulation log " + Digest(receipt.SimulationLogSha256) + ".",
                "Producer-declared scheduler, method and HWIR digests are claims; their source files are not manifest-bound by this publication.",
                "Candidate model only. Excludes full ordering/admission, outer-gate elaboration, physical reset/clock mapping, target initialization, and C#-to-RTL or Processor equivalence.",
                "Source-map paths and unrelated sibling metadata are not displayed or resolved.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.", Token(receipt.Scope), Token(receipt.Qualification)
            })) });
        }

        if (projectId == VectorSegmentReadRtlReceiptReader.SupportedProjectId)
        {
            StudioVectorSegmentReadRtlReceipt? receipt = workspace.VectorSegmentReadRtlReceipt;
            return receipt is null ? Missing("Vector-segment lifecycle RTL receipt") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("Vector-segment lifecycle RTL · producer structural claim",
                Array.AsReadOnly(new[] {
                "Producer-reported result: " + Token(receipt.Status) + " · StructuralOnly · UNQUALIFIED.",
                "Producer-reported dimensions: " + receipt.Vectors.ToString(CultureInfo.InvariantCulture) +
                    " vectors · " + receipt.InputPorts.ToString(CultureInfo.InvariantCulture) + " inputs · " +
                    receipt.OutputPorts.ToString(CultureInfo.InvariantCulture) + " outputs.",
                "Manifest-bound SHA-256: receipt " + Digest(receipt.ReceiptSha256) + " · MLIR " + Digest(receipt.MlirSha256) +
                    " · lifecycle HWIR " + Digest(receipt.LifecycleHwirSha256) + " · RTL " + Digest(receipt.RtlSha256) +
                    " · vectors " + Digest(receipt.VectorsSha256) + " · testbench " + Digest(receipt.TestbenchSha256) + ".",
                "Producer-declared simulation-log hash " + Digest(receipt.SimulationLogSha256) + " is not bound to a manifest artifact in this publication.",
                "Comparison is a CIRCT combinational lifecycle projection against independent software-oracle event vectors; no active/Golden runtime comparison or physical sequential controller.",
                "CIRCT/Icarus/vvp tool claims, paths, simulation output, runtime traces, source map and external semantic-report reference are not displayed or followed.",
                "This does not establish C#-to-RTL, active/Golden runtime, sequential-controller, or Processor equivalence.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.", Token(receipt.Qualification)
            })) });
        }

        if (projectId == SchedulerTdmLegacyRankReceiptReader.SupportedProjectId)
        {
            StudioSchedulerTdmLegacyRankReceipt? receipt = workspace.SchedulerTdmLegacyRankReceipt;
            return receipt is null ? Missing("Scheduler TDM legacy-rank receipt") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("Scheduler TDM legacy rank · producer candidate claim",
                Array.AsReadOnly(new[] {
                "Producer-reported status: " + Token(receipt.Status) + " · Icarus Verilog 12.0 claim · UNQUALIFIED.",
                "Producer-reported counts: " + receipt.Attempts.ToString(CultureInfo.InvariantCulture) +
                    " attempts · " + receipt.AcceptedCalls.ToString(CultureInfo.InvariantCulture) + " accepted · " +
                    receipt.PhaseHits.ToString(CultureInfo.InvariantCulture) + " phase hits · " +
                    receipt.ForcedHits.ToString(CultureInfo.InvariantCulture) + " forced · " +
                    receipt.LegacyRotateHits.ToString(CultureInfo.InvariantCulture) + " legacy rotations · final " +
                    receipt.FinalCount.ToString(CultureInfo.InvariantCulture) + ".",
                "Producer-reported legacy rank claims: " + string.Join(" · ", receipt.LegacyRanks.Select(Token)) + ".",
                "Dynamic gate inputs are explicit producer claims: " +
                    string.Join(" · ", receipt.DynamicGateInputs.Select(Token)) + ".",
                "Manifest-bound SHA-256: receipt " + Digest(receipt.ReceiptSha256) + " · RTL " + Digest(receipt.RtlSha256) +
                    " · testbench " + Digest(receipt.TestbenchSha256) + " · simulation log " + Digest(receipt.SimulationLogSha256) + ".",
                "Producer-declared scheduler, method, admission, eligibility and HWIR digests are not manifest-bound inputs in this publication.",
                "Does not prove boundary-decision logic, ready-mask construction, credit-ranked order/admission, source-to-RTL or Processor equivalence, physical reset/clock mapping, or target initialization.",
                "Large captured-source, dependency, inventory and source-map artifacts are excluded from this summary.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.", Token(receipt.Scope), Token(receipt.Qualification)
            })) });
        }

        if (projectId == SmtLegalityGuardPlaneCrosscheckReader.SupportedProjectId)
        {
            StudioSmtLegalityGuardPlaneCrosscheck? receipt = workspace.SmtLegalityGuardPlaneCrosscheck;
            return receipt is null ? Missing("SMT legality guard-plane crosscheck") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("SMT legality guard plane · producer crosscheck",
                Array.AsReadOnly(new[] {
                "Producer-reported status: " + Token(receipt.Status) + " · UNQUALIFIED · StructuralOnly.",
                "Producer-reported vectors: " + receipt.Vectors.ToString(CultureInfo.InvariantCulture) + ".",
                "Producer-reported oracle: " + Token(receipt.Oracle) + ".",
                "Manifest-bound receipt SHA-256: " + Digest(receipt.ReceiptSha256) + ". No other result artifacts are claimed as crosscheck-bound.",
                "Producer-reported scope: " + Token(receipt.Scope) + ".",
                "The certificate allow result is a supplied input. This does not establish C#-to-HWIR/RTL equivalence, proof, runtime wiring, or Processor verification.",
                "Testbench, simulation/tool/version metadata, source pins, source map and paths are excluded from this summary.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.", Token(receipt.Qualification)
            })) });
        }

        if (projectId == SmtDuplicateRetryCrosscheckReader.SupportedProjectId)
        {
            StudioSmtDuplicateRetryCrosscheck? receipt = workspace.SmtDuplicateRetryCrosscheck;
            return receipt is null ? Missing("SMT duplicate-retry crosscheck") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("SMT duplicate retry · producer crosscheck",
                Array.AsReadOnly(new[] {
                "Producer-reported status: " + Token(receipt.Status) + " · UNQUALIFIED · StructuralOnly.",
                "Producer-reported vectors: " + receipt.Vectors.ToString(CultureInfo.InvariantCulture) + ".",
                "Producer-reported oracle: " + Token(receipt.Oracle) + ".",
                "Manifest-bound receipt SHA-256: " + Digest(receipt.ReceiptSha256) + ". Receipt has no output artifact digest links.",
                "Producer-reported abstract attempt scope: " + Token(receipt.Scope) + ".",
                "This is not full policy, temporal behavior, RTL or Golden equivalence, and is not a proof.",
                "Graph, HWIR, MLIR, captured sources, inventory, source pins, source map and paths are excluded from this summary.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.", Token(receipt.Qualification)
            })) });
        }

        if (projectId == SmtNominationRepeatCandidateReader.SupportedProjectId)
        {
            StudioSmtNominationRepeatCandidate? candidate = workspace.SmtNominationRepeatCandidate;
            return candidate is null ? Missing("SMT nomination-repeat admission candidate") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("SMT nomination repeat · producer admission candidate",
                Array.AsReadOnly(new[] {
                "Producer-reported status: " + Token(candidate.Status) + " · UNQUALIFIED · StructuralOnly.",
                "Producer-reported source input records: " + candidate.SourceCount.ToString(CultureInfo.InvariantCulture) + " (paths and digests omitted).",
                "Manifest-bound receipt SHA-256: " + Digest(candidate.ReceiptSha256) + ". The receipt does not bind a result artifact.",
                "Producer-reported scope: " + Token(candidate.Scope) + ". Legality and other state remain external.",
                "No source, RTL, temporal or Golden equivalence is established; no proof is reported.",
                "Graph, HWIR, MLIR, captured source, dependency, inventory and source-map artifacts are excluded from this summary.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.", Token(candidate.Qualification)
            })) });
        }

        if (projectId == TypedSlotFactsRunReceiptReader.SupportedProjectId)
        {
            StudioTypedSlotFactsRunReceipt? receipt = workspace.TypedSlotFactsRunReceipt;
            return receipt is null ? Missing("typed-slot producer run") :
            Array.AsReadOnly(new[] { new ProducerRunReceiptRow("Typed-slot facts · producer-reported simulation receipt",
                Array.AsReadOnly(new[] {
                "Producer-reported simulation: " + Token(receipt.Status) + " · " + receipt.ComparedVectors.ToString(CultureInfo.InvariantCulture) + " compared vectors · " + receipt.Errors.ToString(CultureInfo.InvariantCulture) + " reported errors.",
                "Studio did not run the producer's simulation; this is a bounded receipt summary, not execution evidence.",
                "Manifest-bound receipt SHA-256: " + Digest(receipt.ReceiptSha256) + ". Output artifact pins were matched to this workspace snapshot.",
                "Reported scope: " + Token(receipt.Scope),
                "No C#-to-HWIR/RTL, scheduler, temporal or Golden equivalence is established; no proof is reported.",
                "Receipt paths, commands, source records, commit IDs and tool-version strings are omitted.",
                "UNQUALIFIED · StructuralOnly · Formal NotRun.", Token(receipt.Qualification)
            })) });
        }

        return [];
    }

    private static IReadOnlyList<ProducerRunReceiptRow> Missing(string title) =>
        [new(title + " receipt observation unavailable", [
            "No valid summary was captured for this project snapshot. Structural workspace remains available.",
            "UNQUALIFIED · StructuralOnly · Formal NotRun."] )];

    private static string Digest(string? value) => value is { Length: 64 } &&
        value.All(Uri.IsHexDigit) ? value.ToLowerInvariant() : "unavailable";

    private static string Token(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "unavailable";
        char[] safe = value.Take(128).Select(character =>
            char.IsAsciiLetterOrDigit(character) || " -_./:+[]=(),".Contains(character) ? character : '?').ToArray();
        return new string(safe).Trim();
    }
}
