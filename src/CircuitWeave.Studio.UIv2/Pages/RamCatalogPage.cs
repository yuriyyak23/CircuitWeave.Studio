using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Services;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal static class RamCatalogPage
{
    internal static Element Wrap(StudioWorkspaceSession? session, bool stale, int stage, Element page,
        IReadOnlyList<StudioSavedRamVariant>? openedVariants = null, string? discoveryStatus = null,
        Action<bool>? discover = null, Action<StudioSavedRamVariant>? openVariant = null,
        Action<StudioSavedRamVariant>? resumeVariant = null)
    {
        if (session?.DesignCatalog is not { DefaultDesign: { } key } catalog ||
            catalog.Find(key) is not { RamArchitecture: { } ram, RamLoop: { } loop, RamCompletion: { } timing } design)
            return page;
        if (stale || design.RootId != session.SelectedCSharpHlsRootId)
            return Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star()],
                TextBlock(stale
                    ? $"Last accepted RAM candidate · {design.RootId} · stale · reload before comparison or resume"
                    : "RAM allocation belongs to another root. Comparison and resume are unavailable.")
                    .TextWrapping(TextWrapping.Wrap).Grid(row: 0, column: 0),
                Border(page).Grid(row: 1, column: 0));

        IEnumerable<string> lines = stage switch
        {
            1 => (string[])[$"Request {ram.RequestSha256}", $"Reported snapshot {ram.SnapshotSha256}", $"BIR {ram.RamBirSha256}"],
            6 => (string[])[$"HWIR {ram.HwirSha256}", $"Declared completion · {timing.MinimumCompletionEnabledEdges}–{timing.MaximumCompletionEnabledEdges} enabled edges · {timing.CompletionSignal}",
                "Simulation results require separate trace evidence."],
            7 => (string[])[$"BIR {ram.RamBirSha256} → HWIR {ram.HwirSha256}",
                "The loop bound is a compiler witness. No independent verification is supplied by this candidate."],
            8 => (string[])[$"HWIR {ram.HwirSha256}", "Structural operator counts and declared bounds provide no target timing or area evidence."],
            2 => new[] { $"BIR {ram.RamBirSha256}", $"Allocation · {ram.Strategy} · {ram.SharedOpcode ?? "dedicated"}" }
                .Concat(ram.MemorySchedule is { } memory
                    ? [$"Memory schedule · {memory.WritePorts} write ports · {memory.Accesses.Count} accesses · {memory.Dependencies.Count} dependencies"]
                    : Array.Empty<string>())
                .Concat(ram.Allocation.Banks.Select(bank => $"Bank {bank.Ordinal} · {bank.Target} · {bank.Elements} elements"))
                .Concat(ram.Allocation.ChannelPools?.Select(pool =>
                    $"{pool.Opcode} pool · {pool.Capacity} channels · {pool.PeakConcurrentIssues} peak concurrent issues") ?? []),
            3 => new[] { $"HWIR {ram.HwirSha256}",
                    $"Loop · {loop.MaximumIterations} iterations · {loop.CompareNode} · {loop.InductionRegister} → {loop.IncrementNode} · {loop.CompletionEdge}" }
                .Concat(loop.ExecutionMap?.Phases.Select(phase => $"Phase {phase.Phase} · {phase.Action} · {phase.Block}") ?? [])
                .Concat(ram.Allocation.Units.SelectMany(unit => unit.Uses.Select(use =>
                    $"{use.OriginalNode} → {unit.Id} · {unit.Opcode} · {unit.Width} bits · {(unit.Signed ? "signed" : "unsigned")} · phase {use.Phase} · {use.LeftMux ?? "fallback"} / {use.RightMux ?? "fallback"}"))),
            5 => new[] { $"BIR {ram.RamBirSha256}",
                $"Architecture checkpoint · {ram.ArchitectureCheckpointSha256 ?? "EvidenceUnavailable"}",
                $"HWIR {ram.HwirSha256}",
                design.Rtl is { PinStatus: StudioCatalogArtifactPinStatus.Pinned, RawSha256: { } rtl }
                    ? $"SystemVerilog · CandidateOnly · {rtl}" : "SystemVerilog · EvidenceUnavailable" },
            _ => new[] { $"Structural HWIR metrics · {ram.Metrics.Operations} operations · {ram.Metrics.SharedUnits} shared FU · {ram.Metrics.OperandMuxes} muxes · {ram.Metrics.Registers} registers",
                    "Mapped PPA, Fmax, and throughput · EvidenceUnavailable",
                    $"Catalog record · {design.RamRecordSha256 ?? "EvidenceUnavailable"}",
                    $"Allocation · {design.RamAllocationSha256 ?? "EvidenceUnavailable"}",
                    $"Architecture lineage · {design.RamLineageSha256 ?? "EvidenceUnavailable"}",
                    $"BIR checkpoint pin · {design.RamBirCheckpointSha256 ?? "EvidenceUnavailable"}",
                    $"Architecture checkpoint pin · {ram.ArchitectureCheckpointSha256 ?? "EvidenceUnavailable"}",
                    $"HWIR checkpoint pin · {ram.HwirCheckpointSha256 ?? "EvidenceUnavailable"}",
                    $"Bounded completion · {timing.MinimumCompletionEnabledEdges}–{timing.MaximumCompletionEnabledEdges} enabled edges · {timing.CompletionSignal} · {timing.StallSemantics}" }
                .Concat(ram.Allocation.ChannelCapacity is { } capacity
                    ? [$"Requested capacity · ADD {capacity.Add} · MUL {capacity.Mul}"] : System.Array.Empty<string>())
                .Concat(ram.Allocation.UnitReservations?.Select(row =>
                    $"{row.UnitId} · result latency {row.Timing.ResultLatency} · occupancy {row.Timing.Occupancy} · FU II {row.Timing.IssueInterval}" +
                    (row.StructuralMinimumIntraTransactionIssueGapEnabledEdges is { } gap ? $" · structural issue gap {gap} enabled edges" : ""))
                    ?? ["FU reservations · EvidenceUnavailable"])
                .Concat(ram.MultiCycleUnits.SelectMany(unit => new[]
                    { $"{unit.Id} · FU latency {unit.Timing.ResultLatency} · occupancy {unit.Timing.Occupancy} · FU II {unit.Timing.IssueInterval} · {unit.ResultRegister}" }
                    .Concat(unit.Uses.Select(use => $"{use.Result} · launch {use.Launch} · low {use.Low} · high {use.High} · commit {use.Commit}"))))
        };
        if (stage == 4 && design.RamRetentionLocator is { } locator)
            lines = lines.Prepend($"HB locator · {locator.SourceProjectId} → {locator.VariantProjectId} · {locator.RetentionId}\n" +
                $"Capture {locator.CaptureSha256} · HB snapshot {locator.SnapshotSha256} · graph {locator.CompilerGraphSha256}\n" +
                "Retention must be confirmed by HardwareBridge on resume.");
        if (design.RankedReportSha256 is { } report)
            lines = lines.Prepend($"Core structural ranking · report {report}\nRanking lineage {design.RankingLineageSha256} · policy NotEstablished");
        if (stage == 4 && design.RankedSummary is { } summary) lines = lines.Prepend(summary);
        lines = lines.Prepend($"Accepted manifest {design.Key.ManifestSha256} · request {ram.RequestSha256}");
        var compatible = stage == 4 && openedVariants is not null
            ? openedVariants.Where(item => CompiledDesignCatalog.CanCompareRam(design, item.Design)).ToArray()
            : Array.Empty<StudioSavedRamVariant>();
        string? package = Path.GetDirectoryName(Path.GetDirectoryName(session.ProjectPath));
        StudioSavedRamVariant currentEntry = new(package is null ? null : Path.Combine(package, "variant.cw-ram"), design);
        var displayed = lines.Take(257).ToArray();
        string details = string.Join("\n", displayed.Take(256)) +
            (displayed.Length > 256 ? "\nShowing the first 256 entries." : "");
        return Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star()],
            ScrollView(VStack(4,
                TextBlock($"RAM · {design.RootId} · {design.RamPhysicalPins?.Selection ?? ram.SharedOpcode ?? "dedicated"} · CandidateOnly · Verification NotRun")
                    .TextWrapping(TextWrapping.Wrap).Bold(),
                stage == 4 && discover is not null ? HStack(6,
                    Button("Find saved RAM variants", () => discover(false)),
                    Button("Search another folder…", () => discover(true))) : Empty(),
                stage == 4 && discoveryStatus is not null ? TextBlock(discoveryStatus).TextWrapping(TextWrapping.Wrap) : Empty(),
                stage == 4 && resumeVariant is not null && currentEntry.RecordPath is not null
                    ? Button("Explore or resume current BIR…", () => resumeVariant(currentEntry)) : Empty(),
                TextBlock(details).TextWrapping(TextWrapping.Wrap),
                compatible.Length > 1 ? VStack(4,
                    TextBlock("Compatible variants · CandidateOnly").Bold(),
                    ForEach(compatible, entry =>
                    {
                        var variant = entry.Design.RamArchitecture!;
                        bool current = entry.Design.Key == design.Key &&
                            entry.Design.RamRecordSha256 == design.RamRecordSha256;
                        string selection = entry.Design.RamPhysicalPins?.Selection ?? variant.SharedOpcode ?? "dedicated";
                        return VStack(2,
                            TextBlock($"{selection} · HWIR {variant.HwirSha256[..12]} · " +
                                $"≤ {entry.Design.RamCompletion?.MaximumCompletionEnabledEdges} enabled edges · " +
                                $"{variant.Metrics.SharedUnits} shared FU · {variant.Metrics.OperandMuxes} muxes · " +
                                $"{variant.Metrics.Registers} registers").TextWrapping(TextWrapping.Wrap),
                            !current && StudioCompiledDesign.CompareStructural(design, entry.Design) is { Count: > 0 } differences
                                ? TextBlock("Structural change · " + string.Join(" · ", differences.Select(metric =>
                                    $"{metric.Name} {metric.Delta:+0;-0;0}"))).TextWrapping(TextWrapping.Wrap)
                                : Empty(),
                            variant.ArchitectureCheckpointSha256 is { } architecture
                                ? TextBlock($"Architecture checkpoint pin · {architecture}").TextWrapping(TextWrapping.Wrap) : Empty(),
                            current ? TextBlock("Current variant") :
                                entry.RecordPath is not null && openVariant is not null
                                    ? Button("Open variant", () => openVariant(entry))
                                        .AutomationName("Open RAM variant " + selection)
                                    : Empty(),
                            !current && entry.RecordPath is not null && resumeVariant is not null
                                ? Button("Resume from BIR…", () => resumeVariant(entry))
                                    .AutomationName("Resume RAM variant " + selection)
                                : Empty()).WithKey(entry.Design.Key.ManifestSha256 + ":" + entry.Design.RamRecordSha256);
                    })) : Empty()
            ).Padding(8)).Height(stage == 4 ? 220 : 155).Grid(row: 0, column: 0),
            Border(page).Grid(row: 1, column: 0));
    }
}
