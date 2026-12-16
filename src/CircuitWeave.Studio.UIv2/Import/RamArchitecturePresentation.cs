using System.Text;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Import;

internal static class RamArchitecturePresentation
{
    public static string Describe(CSharpHlsProducerRun run)
    {
        var result = run.TransitionResult ?? throw new InvalidDataException("Missing RAM transition result.");
        var text = new StringBuilder()
            .AppendLine($"{result.Profile} · {result.PublicationStatus} · independent verification NotRun")
            .AppendLine($"Request {result.RequestSha256}")
            .AppendLine($"Snapshot {result.CoreSnapshotSha256}")
            .AppendLine($"HWIR {result.HwirSha256}")
            .AppendLine($"RTL {result.ManagedRtl} · {result.RtlSha256}")
            .AppendLine("Diagnostic observation only. The accepted workspace is unchanged.");
        if (result.TransactionCompletion is not { } timing)
            return text.AppendLine($"Latency · {result.LatencyCycles} cycles").ToString();

        var architecture = run.RamArchitecture ?? throw new InvalidDataException("Missing RAM allocation.");
        var loop = run.RamLoop ?? throw new InvalidDataException("Missing RAM loop witness.");
        var metrics = architecture.Metrics;
        text.AppendLine($"BIR {architecture.RamBirSha256}")
            .AppendLine($"{architecture.Strategy} · {architecture.SharedOpcode ?? "dedicated"}")
            .AppendLine($"Completion · {timing.MinimumCompletionEnabledEdges}–{timing.MaximumCompletionEnabledEdges} enabled edges · {timing.CompletionSignal}")
            .AppendLine($"Start · {timing.StartPolicy} · {timing.EnableSignal} · {timing.StallSemantics}")
            .AppendLine($"Loop bound · {loop.MaximumIterations} iterations · {loop.Clock} / {loop.Enable}")
            .AppendLine($"Induction {loop.InductionRegister} · increment {loop.IncrementNode} · compare {loop.CompareNode} · completion {loop.CompletionEdge}")
            .AppendLine($"Core HWIR counts · {metrics.Operations} operations · {metrics.SharedUnits} shared units · {metrics.OperandMuxes} operand muxes · {metrics.Registers} registers");
        foreach (var bank in architecture.Allocation.Banks)
            text.AppendLine($"Bank {bank.Ordinal} · {bank.Target} · {bank.Elements} elements");
        foreach (var unit in architecture.Allocation.Units)
        {
            text.AppendLine($"FU {unit.Id} · {unit.Opcode} · {unit.Width} bits · {(unit.Signed ? "signed" : "unsigned")}");
            foreach (var use in unit.Uses)
                text.AppendLine($"  {use.OriginalNode} → {use.Result} · phase {use.Phase} · {use.Left} / {use.Right} · mux {use.LeftMux ?? "fallback"} / {use.RightMux ?? "fallback"}");
        }
        foreach (var unit in architecture.MultiCycleUnits)
        {
            text.AppendLine($"{unit.Id} → {unit.ResultRegister} · FU latency {unit.Timing.ResultLatency} · occupancy {unit.Timing.Occupancy} · FU II {unit.Timing.IssueInterval}");
            foreach (var use in unit.Uses)
                text.AppendLine($"  {use.Result} · launch {use.Launch} · low {use.Low} · high {use.High} · commit {use.Commit}");
        }
        return text.ToString();
    }
}
