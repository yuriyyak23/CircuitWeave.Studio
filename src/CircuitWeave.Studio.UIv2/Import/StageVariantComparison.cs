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
            (run.Elastic is null || Pin(run.Elastic.ArchitectureSha256) &&
             Pin(run.Elastic.WrapperSha256) && Pin(run.Elastic.HandshakeSha256));

        if (!Complete(selected))
            return "Variant comparison unavailable · select a completed RTL observation with producer and runtime pins.";

        var rows = new List<string>();
        var seen = new HashSet<Guid>();
        int inspected = 0, incompatible = 0;
        foreach (var run in runs)
        {
            if (++inspected > 64) break;
            if (!Complete(run) || run.RequestSha256 != selected.RequestSha256 ||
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
            string description = run.Elastic is { } elastic
                ? $"Elastic · output stages {elastic.OutputStages} · maximum inflight {elastic.MaximumInflight} · unstalled edges {elastic.UnstalledEdges} · output register bits {elastic.OutputRegisterBits} · wrapper {elastic.WrapperSha256}"
                : run.FixedBindings is { } plan
                    ? $"Scalar · {plan.EnabledEdges} enabled edges · II {plan.InitiationInterval} enabled edges · {plan.Operations.Count} bindings · {plan.Registers} forwarding registers"
                    : $"Scalar · forwarding registers {run.ForwardingRegisters?.ToString() ?? "Unknown"}";
            rows.Add($"{run.Invocation} · CandidateOnly · {description}\nCore architecture {run.ArchitectureId} · schedule {run.StageKeys[3].Sha256}" +
                (run.Elastic is { } wrapper ? $"\nElastic architecture {wrapper.ArchitectureSha256} · handshake {wrapper.HandshakeSha256}" : "") +
                $"\nHWIR {run.HwirSha256}\nCore RTL {run.RtlSha256}\nProducer report {run.StdoutSha256}");
        }
        return $"Common BIR {selected.BirId} · snapshot {selected.SnapshotSha256}\nBIR stage {selected.StageKeys[1].Sha256}\n" +
            string.Join("\n", rows) +
            $"\nExcluded {incompatible} · {(inspected > 64 ? "inventory limited to 64" : "bounded inventory")} · verification NotRun · target NotAssessed";
    }
}
