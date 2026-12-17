using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Import;

internal sealed record RamArchitecturePresentation(string Label, string Details, string Request,
    string Snapshot, string? Bir, string Producer, string Runtime, string? Policy, int? Edges,
    int? Units, int? Muxes, int? Registers)
{
    public static string DescribeInput(ReadOnlyMemory<byte> request)
    {
        var options = new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 64 };
        using var document = JsonDocument.Parse(request, options);
        var root = document.RootElement;
        if (root.GetProperty("profileId").GetString() != "hwp-bounded-ram-1r1w-v1")
            throw new InvalidDataException("Choose a bounded RAM request.");
        var companion = root.GetProperty("companion");
        if (companion.GetProperty("base64").GetString() is not { Length: > 0 and <= 21848 } encoded)
            throw new InvalidDataException("Invalid RAM descriptor size.");
        var bytes = Convert.FromBase64String(encoded);
        if (bytes.Length > 16384 || !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),
            companion.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("RAM companion digest mismatch.");
        using var descriptor = JsonDocument.Parse(bytes, options);
        var row = descriptor.RootElement;
        string Field(string key) => row.GetProperty(key).GetString() is { Length: > 0 and <= 4096 } value &&
            !value.Any(char.IsControl) ? value : throw new InvalidDataException("Invalid RAM descriptor field " + key);
        if (Field("schema") != "circuitweave.ram-transition/v1")
            throw new InvalidDataException("Unsupported RAM descriptor.");
        return $"{Field("assemblyName")} · {Field("sourcePath")}\nRoot symbol {Field("symbolSha256")}\nSource {Field("sourceSha256")}\nClock {Field("clockPort")} · read data {Field("readDataPort")}\nInitial image {Field("initialBytesSha256")}";
    }

    public static RamArchitecturePresentation Capture(CSharpHlsProducerRun run)
        => Capture(run.TransitionResult ?? throw new InvalidDataException("Missing RAM transition result."),
            run.RamArchitecture, run.RamLoop, run.HostReceipt);

    public static RamArchitecturePresentation Capture(StudioCSharpHlsTransitionResultV1 result,
        StudioRamArchitecture? plan, StudioRamLoopWitness? loop, CSharpHlsHostReceipt receipt)
    {
        string? policy = plan is null ? null : plan.SharedOpcode ?? "dedicated";
        return new($"{policy ?? "RAM"} · HWIR {result.HwirSha256[..12]} · {receipt.StandardOutputSha256[..10]}",
            Describe(result, plan, loop), result.RequestSha256, result.CoreSnapshotSha256, plan?.RamBirSha256,
            receipt.ProducerImageSha256, receipt.ProducerIdentitySha256 + receipt.FirtoolRuntimeIdentitySha256 + receipt.SystemRuntimeIdentitySha256, policy,
            result.TransactionCompletion?.MaximumCompletionEnabledEdges, plan?.Metrics.SharedUnits,
            plan?.Metrics.OperandMuxes, plan?.Metrics.Registers);
    }

    public string Compare(IEnumerable<RamArchitecturePresentation> history)
    {
        if (Bir is null) return "No cyclic RAM allocation evidence for comparison.";
        var rows = history.Where(x => x.Request == Request && x.Snapshot == Snapshot && x.Bir == Bir &&
            x.Producer == Producer && x.Runtime == Runtime).ToArray();
        if (rows.Length < 2) return "Run another allocation on this RAM request to compare Core HWIR counts.";
        return "Same request and BIR · Structural HWIR comparison\n" +
            "Mapped PPA, Fmax, and throughput · EvidenceUnavailable\n" +
            string.Join("\n", rows.Select(x => $"{x.Label} · ≤ {x.Edges} enabled edges · {x.Units} shared FU · {x.Muxes} mux · {x.Registers} registers"));
    }

    private static string Describe(StudioCSharpHlsTransitionResultV1 result,
        StudioRamArchitecture? plan, StudioRamLoopWitness? witness)
    {
        var text = new StringBuilder()
            .AppendLine($"{result.Profile} · {result.PublicationStatus} · independent verification NotRun")
            .AppendLine($"Request {result.RequestSha256}")
            .AppendLine($"Snapshot {result.CoreSnapshotSha256}")
            .AppendLine($"HWIR {result.HwirSha256}")
            .AppendLine($"RTL {result.ManagedRtl} · {result.RtlSha256}")
            .AppendLine("Diagnostic observation only. The accepted workspace is unchanged.");
        if (result.TransactionCompletion is not { } timing)
            return text.AppendLine($"Latency · {result.LatencyCycles} cycles").ToString();

        var architecture = plan ?? throw new InvalidDataException("Missing RAM allocation.");
        var loop = witness ?? throw new InvalidDataException("Missing RAM loop witness.");
        var metrics = architecture.Metrics;
        text.AppendLine("S02 · Bindings and architecture intent")
            .AppendLine($"BIR {architecture.RamBirSha256}")
            .AppendLine($"{architecture.Strategy} · {architecture.SharedOpcode ?? "dedicated"}")
            .AppendLine($"Completion · {timing.MinimumCompletionEnabledEdges}–{timing.MaximumCompletionEnabledEdges} enabled edges · {timing.CompletionSignal}")
            .AppendLine($"Start · {timing.StartPolicy} · {timing.EnableSignal} · {timing.StallSemantics}")
            .AppendLine($"Loop bound · {loop.MaximumIterations} iterations · {loop.Clock} / {loop.Enable}")
            .AppendLine($"Induction {loop.InductionRegister} · increment {loop.IncrementNode} · compare {loop.CompareNode} · completion {loop.CompletionEdge}")
            .AppendLine($"Structural HWIR metrics · {metrics.Operations} operations · {metrics.SharedUnits} shared units · {metrics.OperandMuxes} operand muxes · {metrics.Registers} registers")
            .AppendLine("Mapped PPA, Fmax, and throughput · EvidenceUnavailable");
        foreach (var bank in architecture.Allocation.Banks)
            text.AppendLine($"Bank {bank.Ordinal} · {bank.Target} · {bank.Elements} elements");
        text.AppendLine("S03 · Logical uses and physical units");
        foreach (var unit in architecture.Allocation.Units)
        {
            text.AppendLine($"FU {unit.Id} · {unit.Opcode} · {unit.Width} bits · {(unit.Signed ? "signed" : "unsigned")}");
            foreach (var use in unit.Uses)
                text.AppendLine($"  {use.OriginalNode} → {use.Result} · phase {use.Phase} · {use.Left} / {use.Right} · mux {use.LeftMux ?? "fallback"} / {use.RightMux ?? "fallback"}");
        }
        text.AppendLine("S04 · Physical allocation timing");
        foreach (var unit in architecture.MultiCycleUnits)
        {
            text.AppendLine($"{unit.Id} → {unit.ResultRegister} · FU latency {unit.Timing.ResultLatency} · occupancy {unit.Timing.Occupancy} · FU II {unit.Timing.IssueInterval}");
            foreach (var use in unit.Uses)
                text.AppendLine($"  {use.Result} · launch {use.Launch} · low {use.Low} · high {use.High} · commit {use.Commit}");
        }
        return text.ToString();
    }
}
