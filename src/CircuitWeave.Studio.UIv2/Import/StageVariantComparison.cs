using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Import;

/// <summary>Compares admitted observations of one semantic BIR. No ranking or qualification is inferred.</summary>
internal static class StageVariantComparison
{
    internal static string Describe(CSharpHlsStageObservation selected, IEnumerable<CSharpHlsStageObservation> runs)
    {
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        static bool Complete(CSharpHlsStageObservation run) =>
            run.Stage == CSharpHlsStopStage.Rtl && run.Invocation != Guid.Empty &&
            Pin(run.SemanticId) && Pin(run.BirId) && Pin(run.ArchitectureId) &&
            run.StageKeys.Count is 6 or 7 &&
            run.StageKeys[0].Stage == "Semantic" && Pin(run.StageKeys[0].Sha256) &&
            run.StageKeys[1].Stage == "BIR" && Pin(run.StageKeys[1].Sha256) &&
            run.StageKeys[2].Stage == "Architecture" &&
            string.Equals(run.StageKeys[2].Sha256, run.ArchitectureId, StringComparison.OrdinalIgnoreCase) &&
            run.StageKeys[3].Stage == "Schedule" && Pin(run.StageKeys[3].Sha256) &&
            run.StageKeys[4].Stage == "HWIR" && Pin(run.StageKeys[4].Sha256) &&
            run.StageKeys[5].Stage == "RTL" && Pin(run.StageKeys[5].Sha256) &&
            Pin(run.RequestSha256) && Pin(run.SnapshotSha256) && Pin(run.HwirSha256) && Pin(run.RtlSha256) &&
            Pin(run.ProducerImageSha256) && Pin(run.ProducerSourceSnapshotSha256) &&
            Pin(run.ProducerRuntimeIdentitySha256) && Pin(run.SystemRuntimeIdentitySha256) &&
            Pin(run.FirtoolRuntimeIdentitySha256) && Pin(run.StdoutSha256) &&
            (run.Elastic is not { } elastic ? run.StageKeys.Count == 6 :
                Pin(elastic.ArchitectureSha256) && Pin(elastic.WrapperSha256) && Pin(elastic.HandshakeSha256) &&
                Pin(elastic.CoreCheckpointSha256) && elastic.BufferSummary.Count == elastic.OutputStages &&
                (run.StageKeys.Count == 6 ? elastic.CheckpointSha256 is null :
                    run.StageKeys[6].Stage == "Elastic" && Pin(run.StageKeys[6].Sha256) &&
                    run.StageKeys[6].Dependencies is [var parent] && parent == run.StageKeys[5].Sha256 &&
                    elastic.RtlParent?.Sha256 == elastic.CoreCheckpointSha256));

        if (!Complete(selected))
            return "Variant comparison unavailable · select a completed RTL observation with producer and runtime pins.";

        List<string> rows = new List<string>();
        HashSet<Guid> seen = new HashSet<Guid>();
        int inspected = 0, incompatible = 0;
        foreach (CSharpHlsStageObservation run in runs)
        {
            if (++inspected > 64) break;
            if (!Complete(run) ||
                run.StageKeys[0].Sha256 != selected.StageKeys[0].Sha256 ||
                run.StageKeys[1].Sha256 != selected.StageKeys[1].Sha256 ||
                run.SnapshotSha256 != selected.SnapshotSha256 || run.SemanticId != selected.SemanticId ||
                run.BirId != selected.BirId || run.ProducerImageSha256 != selected.ProducerImageSha256 ||
                run.ProducerSourceSnapshotSha256 != selected.ProducerSourceSnapshotSha256 ||
                run.ProducerRuntimeIdentitySha256 != selected.ProducerRuntimeIdentitySha256 ||
                run.SystemRuntimeIdentitySha256 != selected.SystemRuntimeIdentitySha256 ||
                run.FirtoolRuntimeIdentitySha256 != selected.FirtoolRuntimeIdentitySha256 ||
                !seen.Add(run.Invocation))
            {
                incompatible++;
                continue;
            }
            bool Different(string? a, string? b) => !string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            bool distinct = Different(run.ArchitectureId, selected.ArchitectureId) &&
                Different(run.StageKeys[3].Sha256, selected.StageKeys[3].Sha256) &&
                Different(run.StageKeys[4].Sha256, selected.StageKeys[4].Sha256) &&
                Different(run.StageKeys[5].Sha256, selected.StageKeys[5].Sha256) &&
                Different(run.HwirSha256, selected.HwirSha256) && Different(run.RtlSha256, selected.RtlSha256);
            string relation = run.Invocation == selected.Invocation ? "Selected" :
                distinct ? "Distinct implementation" :
                run.Elastic is { } child && selected.Elastic is { } reference &&
                child.CoreCheckpointSha256 == reference.CoreCheckpointSha256 &&
                Different(child.WrapperSha256, reference.WrapperSha256)
                    ? "Different wrapper on the same RTL parent" : "Distinct implementation not established";
            string description = run.Elastic is { } elastic
                ? $"Elastic · output stages {elastic.OutputStages} · maximum inflight {elastic.MaximumInflight} · unstalled edges {elastic.UnstalledEdges} · output register bits {elastic.OutputRegisterBits} · wrapper {elastic.WrapperSha256}"
                : run.FixedBindings is { } plan
                    ? $"Scalar · {plan.EnabledEdges} enabled edges · II {plan.InitiationInterval} enabled edges · {plan.Operations.Count} bindings · {plan.Registers} forwarding registers"
                    : $"Scalar · forwarding registers {run.ForwardingRegisters?.ToString() ?? "Unknown"}";
            rows.Add($"{relation} · {run.Invocation} · CandidateOnly · {description}\nRequest {run.RequestSha256} · Core architecture {run.ArchitectureId} · schedule {run.StageKeys[3].Sha256}" +
                (run.Elastic is { } wrapper ? $"\nRTL parent {wrapper.CoreCheckpointSha256} · Elastic architecture {wrapper.ArchitectureSha256} · handshake {wrapper.HandshakeSha256}" : "") +
                $"\nHWIR {run.HwirSha256}\nCore RTL {run.RtlSha256}\nProducer report {run.StdoutSha256}");
        }
        return $"Common BIR {selected.BirId} · snapshot {selected.SnapshotSha256}\nBIR stage {selected.StageKeys[1].Sha256}\n" +
            string.Join("\n", rows) +
            $"\nExcluded {incompatible} · {(inspected > 64 ? "inventory limited to 64" : "bounded inventory")} · verification NotRun · target/tool/constraints comparability NotEstablished · PairForReview Blocked · structural observations only · estimated and measured metrics EvidenceUnavailable";
    }
}
