using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Import;

internal sealed record RamArchitecturePresentation(string Label, string Details, string Request,
    string Snapshot, string? Bir, string Producer, string Runtime, string? Policy, int? Edges,
    int? Units, int? Muxes, int? Registers, string Manifest, StudioCSharpHlsTransactionCompletionV1? Completion,
    IReadOnlyList<StudioRamRegisterBank>? Banks, int? RegisteredUnits, int? SingleUseUnits)
{
    internal static string DescribeInterruptedPrefix(StudioRamSearchPrefixV1 prefix)
    {
        string summary = $"RAM · {prefix.Status} · {prefix.CompletedSelectionCount}/{prefix.RequestedSelections.Length}" +
            $" selections completed · {prefix.Rows.Length} checkpoint candidates verified · publication {prefix.Publication}" +
            $" · verification {prefix.Verification}";
        return string.Join("\n", new[] { summary }.Concat(prefix.Rows.Select(row =>
            row.ScheduleSha256 is { } schedule
                ? $"{row.Selection} · HWIR {row.HwirSha256} · schedule {schedule}"
                : $"{row.Selection} · HWIR {row.HwirSha256}")));
    }

    internal static IEnumerable<string> DescribeHeaders(IEnumerable<StudioRamStructuralReport.LoopWitness> headers)
    {
        foreach (StudioRamStructuralReport.LoopWitness header in headers)
        {
            StudioRamInductionRange? range = header.Induction;
            string domain = range is null ? "start 0 · stride 1" :
                $"start {range.Start} · stride {range.Stride} · [{range.LowerInclusive}, {range.ExclusiveExtent})";
            yield return $"Header {header.Header} · preheader {header.Preheader} · up to {header.MaximumIterations} iterations · {domain}";
            if (header.LatchBindings.IsDefault)
                yield return $"Latch {header.Latch} → {header.Header} · update {header.Increment}";
            else
                foreach (StudioRamStructuralReport.LoopLatchBinding edge in header.LatchBindings)
                    yield return $"Latch {edge.Block} → {header.Header} · update {edge.Increment} · bank exit versions {string.Join(", ", edge.BankExitVersions)}";
        }
    }

    private static string DescribeBounds(StudioRamStructuralReport.LoopWitness loop) =>
        $"Combined logical ceiling {loop.MaximumEnabledEdges} enabled edges\n" +
        string.Join("\n", DescribeHeaders(new[] { loop }.Concat(loop.NestedLoops.IsDefault ? [] : loop.NestedLoops)));

    internal static string DescribeOperands(StudioRamSharedUnit unit, StudioRamUnitUse use)
    {
        string steering = unit is { Timing: not null, Uses.Count: 1 }
            ? "single registered use · direct operands"
            : $"mux {use.LeftMux ?? "fallback"} / {use.RightMux ?? "fallback"}";
        return use.ReadyAfter is { } predecessor
            ? $"{steering} · issue +{use.IssueOffset} enabled edges after registered reads · ready after {predecessor}"
            : steering;
    }

    internal static string DescribeWindow(StudioRamMultiCycleUnit unit, StudioRamMultiCycleUse use) =>
        unit.Timing.ResultLatency == 2
            ? $"{use.Result} · launch {use.Launch} · issue {use.Low} · capture {use.High} · commit {use.Commit}"
            : $"{use.Result} · launch {use.Launch} · low {use.Low} · high {use.High} · commit {use.Commit}";

    public static string DescribeSearch(CSharpHlsProducerHost.RamExplorationRun run)
    {
        StudioRamStructuralReport r = run.Report;
        StringBuilder text = new StringBuilder()
            .AppendLine($"{r.Disposition()} · {r.EvidenceScope} · Publication {r.Publication} · Verification {r.Verification}")
            .AppendLine($"{r.Schema} · {run.Contract.ContractSha256()}")
            .AppendLine("Results apply only to the requested selections and operator budget.")
            .AppendLine(r.Disposition() switch
            {
                StudioRamDisposition.SearchExhausted or StudioRamDisposition.LegacyNoCandidate =>
                    "No candidate found. This does not prove infeasibility.",
                StudioRamDisposition.LowerBoundExceeded => "Reported lower bounds exceed the requested budget.",
                StudioRamDisposition.MeasuredBudgetExceeded => "Measured HWIR operator counts exceed the budget.",
                _ => "Search stops at HWIR. RTL and publication require a separate approval."
            })
            .AppendLine("Core objectives · " + string.Join(", ", r.Objectives.Select(x => $"{x.Name} ({x.Unit})")))
            .AppendLine($"Request {r.RequestSha256} · reported snapshot {r.SnapshotSha256}")
            .AppendLine($"BIR {r.BirSha256} · checkpoint {r.BirCheckpointSha256}")
            .AppendLine($"Producer {run.ProducerImageSha256} · runtime {run.RuntimeIdentitySha256} · response {run.StdoutSha256}")
            .AppendLine($"{r.Search.Argument()} · all HWIR operator budget {r.Budget?.Argument() ?? "none"}")
            .AppendLine($"{r.Banks.Length} banks · {r.Fields.Length} fields")
            .AppendLine(DescribeBounds(r.Loop))
            .AppendLine($"Feasible {r.Variants.Length} · refused {r.Infeasible.Length} · Core structural Pareto {r.Pareto.Selections.Length}")
            .AppendLine("Declared bounds in enabled edges. Target timing, throughput and PPA unavailable.");
        HashSet<string> front = r.Pareto.Selections.ToHashSet(StringComparer.Ordinal);
        foreach ((StudioRamStructuralReport.Variant? v, StudioRamStructuralReport.Row? row) in r.Variants.Zip(r.StructuralRows))
        {
            foreach (StudioRamStructuralReport.Pool pool in row.ChannelPools)
                text.AppendLine($"{v.Selection} · {pool.Opcode} {pool.Width}-bit · capacity {pool.Capacity} · peak issues {pool.PeakConcurrentIssues}");
            foreach (IGrouping<StudioRamUnitTiming, StudioRamUnitReservation> group in row.UnitReservations.GroupBy(x => x.Timing))
                text.AppendLine($"{v.Selection} · {group.Count()} FU · latency {group.Key.ResultLatency} · occupancy {group.Key.Occupancy} · issue interval {group.Key.IssueInterval} enabled edges");
            text.AppendLine($"{v.Selection}{(front.Contains(v.Selection) ? " · Pareto" : "")} · {row.PhysicalOperators.Argument()} HWIR operators")
                .AppendLine($"{row.HwirNodes} nodes · {row.Metrics.Operations} operations · {row.Metrics.Registers} registers · {row.Muxes} muxes")
                .AppendLine($"Completion {row.Timing.MinimumEnabledEdges}–{row.Timing.MaximumEnabledEdges} · declared II ceiling {row.DeclaredInitiationIntervalCeilingEnabledEdges} enabled edges")
                .AppendLine($"Architecture checkpoint {v.ArchitectureCheckpointSha256} → HWIR checkpoint {v.HwirCheckpointSha256} · HWIR {v.HwirSha256}");
        }
        foreach (StudioRamStructuralReport.Refusal item in r.Infeasible)
            text.AppendLine($"{item.Selection} · {item.ReasonCode} · required {item.Required?.Argument() ?? "n/a"} · available {item.Available?.Argument() ?? "n/a"} · lower bound {item.IsLowerBound} · {item.Reason}");
        return text.ToString();
    }

    public static string DescribeExploration(CSharpHlsProducerHost.RamExplorationRun run)
    {
        string baseline = run.ReportV3 is { } report
            ? DescribeSearchV3(report, run.VerifiedComparison, run.ComparisonIncompleteReason)
            : DescribeSearch(run);
        if (run.FoldedSearch is not { } folded) return baseline;
        return baseline + "\n" + DescribeFoldedProgress(folded);
    }

    public static string DescribeFoldedProgress(StudioRamFoldedSearchV1 folded)
    {
        string coverage = folded.IsPartial ? $" · {folded.Status} ({folded.CompletedCount}/{folded.TotalCount} reviewed)" : "";
        string alternatives = string.Join("\n", folded.Alternatives.Select(DescribeFoldedAlternative));
        return $"Folded RAM alternatives{coverage} · reported Core candidates · Publication NotRun · Verification NotRun" +
            (alternatives.Length == 0 ? "\nNo folded alternatives were reported." : "\n" + alternatives);
    }

    public static string DescribeFoldedAlternative(StudioRamFoldedAlternativeV1 row)
    {
        if (row.Disposition == "CandidateOnly")
            return $"{row.Selection} · folded CandidateOnly · loop II {row.CertifiedInitiationInterval} enabled edges · parent loop II {row.ParentInitiationInterval}\n" +
                $"Lowered HWIR {row.LoweredHwirSha256}\nCertificate {row.CertificateSha256} · mapping {row.MappingSha256}";
        return row.ScheduleRefusal is { } refusal
            ? $"{row.Selection} · folded {row.Disposition} · {refusal.Outcome} · requested II {refusal.InitiationInterval} · resource minimum {refusal.ResourceMinimumII} · recurrence minimum {refusal.RecurrenceMinimumII?.ToString() ?? "unavailable"}"
            : $"{row.Selection} · folded {row.Disposition}";
    }

    public static string DescribeSearchV3(StudioRamStructuralReportV3 r,
        StudioRamVariantComparisonV1? comparison = null, string? incompleteReason = null)
    {
        StringBuilder text = new StringBuilder()
            .AppendLine($"{r.Schema} · {r.Status} · {r.EvidenceScope}")
            .AppendLine($"Request {r.RequestSha256} · snapshot {r.SnapshotSha256}")
            .AppendLine($"BIR {r.BirSha256} · checkpoint {r.BirCheckpointSha256}")
            .AppendLine(DescribeBounds(r.Loop))
            .AppendLine($"Execution {r.ExecutionModel} · {r.TimingUnit} · max edges {r.MaximumEnabledEdges?.ToString() ?? "unbounded"} · max II {r.MaximumInitiationInterval?.ToString() ?? "unbounded"}")
            .AppendLine($"Budget {r.Budget?.Argument() ?? "none"} · {r.BudgetScope}")
            .AppendLine($"Requested policies ({r.RequestedSelections.Length}) · {string.Join("; ", r.RequestedSelections)}")
            .AppendLine($"Core objectives · {string.Join(", ", r.Objectives.Select(x => $"{x.Name} ({x.Unit})"))}")
            .AppendLine($"Candidates {r.Variants.Length} · refused {r.Rejected.Length} · Pareto {r.Pareto.Selections.Length}")
            .AppendLine("Structural bounds only · publication, verification and target measurements NotRun.");
        if (comparison is not null)
        {
            text.AppendLine($"Checkpoint comparison · {comparison.Status} · {comparison.Rows.Length}/{r.Variants.Length} verified · target evidence status {comparison.TargetMeasurements}");
            foreach (StudioRamVariantRowV1? row in comparison.Rows.Take(32))
                text.AppendLine($"Verified {row.Selection} · Architecture {row.ArchitectureCheckpointSha256} · HWIR {row.HwirCheckpointSha256}");
            if (comparison.Rows.Length > 32) text.AppendLine("Additional verified selections omitted from this view.");
        }
        if (incompleteReason is not null) text.AppendLine("Checkpoint comparison · " + incompleteReason);
        if (r.Compiler is { } compiler)
            text.AppendLine($"Core · extractions {compiler.Extractions} · fresh plans {compiler.FreshPlans} · plan revalidations {compiler.PlanRevalidations} · replay materializations {compiler.ReplayMaterializations}");
        text.AppendLine($"Core store · manifests opened {r.Store.ManifestOpens} · bytes read {r.Store.ManifestBytesRead} · retained reads {r.Store.RetainedReads}");
        foreach ((StudioRamStructuralReport.Variant? variant, StudioRamStructuralReport.Row? row) in r.Variants.Zip(r.StructuralRows))
        {
            text.AppendLine($"{variant.Selection}{(r.Pareto.Selections.Contains(variant.Selection) ? " · Pareto" : "")} · {row.HwirNodes} nodes · {row.Metrics.Operations} operations · {row.Metrics.Registers} registers · {row.Muxes} muxes")
                .AppendLine($"Completion {row.Timing.MinimumEnabledEdges}–{row.Timing.MaximumEnabledEdges} enabled edges · II ceiling {row.DeclaredInitiationIntervalCeilingEnabledEdges}")
                .AppendLine($"Architecture {variant.ArchitectureCheckpointSha256} · HWIR {variant.HwirCheckpointSha256}");
            foreach (IGrouping<StudioRamUnitTiming, StudioRamUnitReservation> group in row.UnitReservations.GroupBy(x => x.Timing))
                text.AppendLine($"FU × {group.Count()} · latency {group.Key.ResultLatency} · occupancy {group.Key.Occupancy} · issue interval {group.Key.IssueInterval} enabled edges");
            foreach (StudioRamMemoryReservation memory in row.MemoryReservations ?? [])
                text.AppendLine($"Bank {memory.Bank} · {memory.Target} · read ports {memory.ReadPorts} · write ports {memory.WritePorts} · peak write lanes {memory.PeakWriteLanes} · max read cycles {memory.MaximumReadCycles}");
        }
        foreach (StudioRamRefusalV3 refusal in r.Rejected)
        {
            text.AppendLine($"{refusal.Selection} · {refusal.ReasonCode} · {refusal.Reason}");
            if (refusal.AtomicWriteDemand is { } demand)
                text.AppendLine($"Bank {demand.Bank} · phase {demand.Phase} · atomic lanes {demand.Required} / {demand.Available}");
            if (refusal.Timing is { } timing)
                text.AppendLine($"Declared completion {timing.MaximumEnabledEdges} enabled edges · II {timing.InitiationInterval}");
        }
        return text.ToString();
    }

    public static string DescribePortLineage(StudioRamPortMapping mapping, int offset = 0, int count = 32)
    {
        if (mapping.Disposition == "Unmapped")
            return $"Port mapping unavailable · {mapping.SelectionId} · {mapping.Reason ?? "reason unavailable"}\n";
        offset = Math.Clamp(offset, 0, mapping.Rows.Length);
        count = Math.Clamp(count, 1, 32);
        int length = Math.Min(count, mapping.Rows.Length - offset);
        StringBuilder text = new StringBuilder().AppendLine($"Memory ports · {mapping.SelectionId} · {mapping.Rows.Length} mapped accesses · schedule {mapping.ScheduleSha256}")
            .AppendLine($"Architecture checkpoint {mapping.ArchitectureCheckpointSha256} · HWIR checkpoint {mapping.HwirCheckpointSha256} · HWIR {mapping.HwirSha256}");
        for (int i = offset; i < offset + length; i++)
        {
            StudioRamPortRow row = mapping.Rows[i];
            text.AppendLine($"{i + 1} · {row.InstancePathId} · logical {row.LogicalNodeId} · selection {row.SelectionId}")
                .AppendLine($"Source {row.SourceOrigin.FileId}[{row.SourceOrigin.SpanStart}+{row.SourceOrigin.SpanLength}] · SHA-256 {row.SourceOrigin.SourceSha256}")
                .AppendLine($"Bank {row.Bank} · phase {row.Phase} · order {row.Order} · resource {row.PhysicalResourceId} · port {row.PortId} · backing {row.BackingId}")
                .AppendLine($"Version {row.InputVersion} → {row.OutputVersion?.ToString() ?? "read"} · {row.TimingUnit} cycle {row.Cycle} · latency {row.LatencyCycles} · occupancy {row.OccupancyCycles} · issue interval {row.IssueIntervalCycles}");
        }
        if (mapping.Rows.Length > length)
            text.AppendLine($"Showing {length} of {mapping.Rows.Length} mapped accesses · offset {offset}.");
        return text.ToString();
    }
    public static string DescribeInput(ReadOnlyMemory<byte> request, bool structuralSearch = false)
    {
        JsonDocumentOptions options = new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 64 };
        using JsonDocument document = JsonDocument.Parse(request, options);
        JsonElement root = document.RootElement;
        if (root.GetProperty("profileId").GetString() != "hwp-bounded-ram-1r1w-v1")
            throw new InvalidDataException("Choose a bounded RAM request.");
        JsonElement companion = root.GetProperty("companion");
        if (companion.GetProperty("base64").GetString() is not { Length: > 0 and <= 21848 } encoded)
            throw new InvalidDataException("Invalid RAM descriptor size.");
        byte[] bytes = Convert.FromBase64String(encoded);
        if (bytes.Length > 16384 || !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),
            companion.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("RAM companion digest mismatch.");
        using JsonDocument descriptor = JsonDocument.Parse(bytes, options);
        JsonElement row = descriptor.RootElement;
        string Field(string key) => row.GetProperty(key).GetString() is { Length: > 0 and <= 4096 } value &&
            !value.Any(char.IsControl) ? value : throw new InvalidDataException("Invalid RAM descriptor field " + key);
        if (Field("schema") != "circuitweave.ram-transition/v1")
            throw new InvalidDataException("Unsupported RAM descriptor.");
        string Image(JsonElement image, bool cyclic)
        {
            byte[] data = image.GetProperty("initialBytes").GetBytesFromBase64();
            string sha = Convert.ToHexStringLower(SHA256.HashData(data));
            if (data.Length is < 2 or > 4096 || !System.Numerics.BitOperations.IsPow2(data.Length) ||
                image.GetProperty("initialBytesSha256").GetString() != sha)
                throw new InvalidDataException("RAM image depth or SHA-256 differs from the declared input.");
            return $"{data.Length} bytes · {sha}" +
                (cyclic ? " · cyclic bank depth subject to Core admission" : "");
        }
        bool multiple = row.TryGetProperty("additionalImages", out JsonElement extra) && extra.ValueKind != JsonValueKind.Null;
        StringBuilder images = new StringBuilder(Image(row, structuralSearch || multiple));
        if (multiple)
        {
            if (extra.ValueKind != JsonValueKind.Array || extra.GetArrayLength() is < 1 or > 3)
                throw new InvalidDataException("Invalid RAM image inventory.");
            foreach (JsonElement image in extra.EnumerateArray())
                images.Append($"\nParameter {image.GetProperty("parameterOrdinal").GetInt32()} · {Image(image, true)}");
        }
        return $"{Field("assemblyName")} · {Field("sourcePath")}\nRoot symbol {Field("symbolSha256")}\nSource {Field("sourceSha256")}\nClock {Field("clockPort")} · read data {Field("readDataPort")}\nInitial image {images}";
    }

    public static RamArchitecturePresentation Capture(CSharpHlsProducerRun run)
        => Capture(run.TransitionResult ?? throw new InvalidDataException("Missing RAM transition result."),
            run.RamArchitecture, run.RamLoop, run.HostReceipt);

    public static RamArchitecturePresentation Capture(StudioCSharpHlsTransitionResultV1 result,
        StudioRamArchitecture? plan, StudioRamLoopWitness? loop, CSharpHlsHostReceipt receipt)
    {
        string? policy = plan is null ? null : plan.SharedOpcode ?? "dedicated";
        string delivery = receipt.Delivery is { } transport ? $" · recovered via {transport.Channel}" : "";
        if (receipt.Delivery?.StdoutPrefixBytes is int prefixBytes)
            delivery += $" · {prefixBytes} stdout bytes received";
        return new($"{policy ?? "RAM"} · HWIR {result.HwirSha256[..12]} · {receipt.ResponseSha256[..10]}{delivery}",
            Describe(result, plan, loop), result.RequestSha256, result.CoreSnapshotSha256, plan?.RamBirSha256,
            receipt.ProducerImageSha256, Services.SavedRamVariants.RuntimeIdentity(receipt), policy,
            result.TransactionCompletion?.MaximumCompletionEnabledEdges, plan?.Metrics.SharedUnits,
            plan?.Metrics.OperandMuxes, plan?.Metrics.Registers, receipt.ManifestSha256, result.TransactionCompletion,
            plan?.Allocation.Banks, plan?.MultiCycleUnits.Count, plan?.MultiCycleUnits.Count(unit => unit.Uses.Count == 1));
    }

    public string Compare(IEnumerable<RamArchitecturePresentation> history)
    {
        if (Bir is null) return "No cyclic RAM allocation evidence for comparison.";
        RamArchitecturePresentation[] rows = history.Where(x => x.Request == Request && x.Snapshot == Snapshot && x.Bir == Bir &&
            x.Producer == Producer && x.Runtime == Runtime &&
            CompiledDesignCatalog.SameTransactionInterface(Completion, x.Completion) &&
            Banks is not null && x.Banks is not null && Banks.SequenceEqual(x.Banks)).ToArray();
        if (rows.Length < 2) return "Run another allocation on this RAM request to compare Core HWIR counts.";
        return "Same request and BIR · Structural HWIR comparison\n" +
            "Mapped PPA, Fmax, and throughput · EvidenceUnavailable\n" +
            string.Join("\n", rows.Select(x => $"{x.Label} · ≤ {x.Edges} enabled edges · {x.Units} allocated FU · {x.RegisteredUnits} registered ({x.SingleUseUnits} single-use) · {x.Muxes} mux · {x.Registers} registers"));
    }

    private static string Describe(StudioCSharpHlsTransitionResultV1 result,
        StudioRamArchitecture? plan, StudioRamLoopWitness? witness)
    {
        StringBuilder text = new StringBuilder()
            .AppendLine($"{result.Profile} · {result.PublicationStatus} · independent verification NotRun")
            .AppendLine($"Request {result.RequestSha256}")
            .AppendLine($"Snapshot {result.CoreSnapshotSha256}")
            .AppendLine($"HWIR {result.HwirSha256}")
            .AppendLine($"RTL {result.ManagedRtl} · {result.RtlSha256}")
            .AppendLine("Diagnostic observation only. The accepted workspace is unchanged.");
        if (result.TransactionCompletion is not { } timing)
            return text.AppendLine(result.LatencyCycles is { } cycles
                ? $"Fixed latency · {cycles} cycles" : "Latency · unavailable").ToString();

        StudioRamArchitecture architecture = plan ?? throw new InvalidDataException("Missing RAM allocation.");
        StudioRamLoopWitness loop = witness ?? throw new InvalidDataException("Missing RAM loop witness.");
        StudioRamMetrics metrics = architecture.Metrics;
        text.AppendLine("S02 · Bindings and architecture intent")
            .AppendLine($"BIR {architecture.RamBirSha256}")
            .AppendLine($"{architecture.Strategy} · {architecture.SharedOpcode ?? "dedicated"}")
            .AppendLine($"Bounded completion · {timing.MinimumCompletionEnabledEdges}–{timing.MaximumCompletionEnabledEdges} enabled edges · {timing.CompletionSignal}")
            .AppendLine($"Start · {timing.StartPolicy} · {timing.EnableSignal} · {timing.StallSemantics}")
            .AppendLine($"Combined logical ceiling {loop.LogicalMaximumEnabledEdges} enabled edges · {loop.Clock} / {loop.Enable}")
            .AppendLine(string.Join("\n", DescribeHeaders(loop.Headers)))
            .AppendLine($"Primary induction {loop.InductionRegister} · increment {loop.IncrementNode} · compare {loop.CompareNode} · completion {loop.CompletionEdge}")
            .AppendLine($"Structural HWIR metrics · {metrics.Operations} operations · {metrics.SharedUnits} allocated FU · {metrics.OperandMuxes} operand muxes · {metrics.Registers} registers")
            .AppendLine("Mapped PPA, Fmax, and throughput · EvidenceUnavailable");
        foreach (StudioRamRegisterBank bank in architecture.Allocation.Banks)
            text.AppendLine($"Bank {bank.Ordinal} · {bank.Target} · {bank.Elements} elements");
        text.AppendLine("S03 · Logical uses and physical units");
        foreach (StudioRamSharedUnit unit in architecture.Allocation.Units)
        {
            text.AppendLine($"FU {unit.Id} · {unit.Opcode} · {unit.Width} bits · {(unit.Signed ? "signed" : "unsigned")}");
            foreach (StudioRamUnitUse use in unit.Uses)
                text.AppendLine($"  {use.OriginalNode} → {use.Result} · phase {use.Phase} · {use.Left} / {use.Right} · {DescribeOperands(unit, use)}");
        }
        text.AppendLine("S04 · Physical allocation timing");
        foreach (StudioRamMultiCycleUnit unit in architecture.MultiCycleUnits)
        {
            text.AppendLine($"{unit.Id} → {unit.ResultRegister} · FU latency {unit.Timing.ResultLatency} · occupancy {unit.Timing.Occupancy} · FU II {unit.Timing.IssueInterval}");
            foreach (StudioRamMultiCycleUse use in unit.Uses)
                text.AppendLine("  " + DescribeWindow(unit, use));
        }
        return text.ToString();
    }
}
