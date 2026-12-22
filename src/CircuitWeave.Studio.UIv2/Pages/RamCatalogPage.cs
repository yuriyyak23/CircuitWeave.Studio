using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Import;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record RamDetailsProps(IEnumerable<string> Rows, string? ComparisonLabel = null,
    StudioRamPortMapping? PortMapping = null);

internal sealed class RamDetails : Component<RamDetailsProps>
{
    public override Element Render()
    {
        const int size = 64;
        (int offset, Action<int> move) = UseState(0);
        (int portOffset, Action<int> movePort) = UseState(0);
        (bool expanded, Action<bool> expand) = UseState(false);
        if (Props.ComparisonLabel is { } label && !expanded)
            return Button("Inspect allocation · " + label, () => expand(true));
        string[] rows = Props.Rows.Skip(offset).Take(size + 1).ToArray();
        return VStack(4,
            Props.ComparisonLabel is null ? Empty() : Button("Hide allocation", () => expand(false)),
            offset > 0 || rows.Length > size ? HStack(6,
                offset > 0 ? Button("Previous", () => move(offset - size)) : Empty(),
                TextBlock($"{offset + 1}–{offset + Math.Min(size, rows.Length)}"),
                rows.Length > size ? Button("Next", () => move(offset + size)) : Empty()) : Empty(),
            TextBlock(string.Join("\n", rows.Take(size))).TextWrapping(TextWrapping.Wrap),
            Props.PortMapping is { } mapping ? VStack(4,
                TextBlock(RamArchitecturePresentation.DescribePortLineage(mapping, portOffset, 8))
                    .TextWrapping(TextWrapping.Wrap),
                mapping.Rows.Length > 8 ? HStack(6,
                    portOffset > 0 ? Button("Previous ports", () => movePort(portOffset - 8)) : Empty(),
                    TextBlock($"{portOffset + 1}–{Math.Min(portOffset + 8, mapping.Rows.Length)} / {mapping.Rows.Length}"),
                    portOffset + 8 < mapping.Rows.Length ? Button("Next ports", () => movePort(portOffset + 8)) : Empty())
                    : Empty()) : Empty());
    }
}

internal static class RamCatalogPage
{
    internal static StudioRamTargetSubject? TargetSubject(StudioWorkspaceSession? session)
    {
        if (session?.DesignCatalog is not { DefaultDesign: { } key } catalog ||
            catalog.Find(key) is not { } design ||
            design.RootId != session.SelectedCSharpHlsRootId) return null;
        return PinnedTargetSubject(design);
    }

    internal static StudioRamTargetSubject? PinnedTargetSubject(StudioCompiledDesign design)
    {
        if (design is not { RamPhysicalPins: { } physical, PinnedRamComparison: { } comparison,
            Rtl: { PinStatus: StudioCatalogArtifactPinStatus.Pinned, RawSha256: { } rtl } }) return null;
        try
        {
            StudioRamTargetSubject subject = StudioRamTargetSubject.FromPinnedComparison(physical, comparison);
            return subject.RtlSha256 == rtl ? subject : null;
        }
        catch (InvalidDataException) { return null; }
    }

    private static string? PinnedRtl(StudioCompiledDesign design)
    {
        if (design.RamPhysicalPins is not { } pins || design.PinnedRamComparison is not { } comparison)
            return null;
        return comparison.Rows.FirstOrDefault(row => row.Selection == pins.Selection &&
            row.ArchitectureCheckpointSha256 == pins.ArchitectureCheckpointSha256 &&
            row.HwirCheckpointSha256 == pins.HwirCheckpointSha256 && row.HwirSha256 == pins.HwirSha256)?.RtlSha256;
    }

    internal static Element Wrap(StudioWorkspaceSession? session, bool stale, int stage, Element page,
        IReadOnlyList<StudioSavedRamVariant>? openedVariants = null, string? discoveryStatus = null,
        Action<bool>? discover = null, Action<StudioSavedRamVariant>? openVariant = null,
        Action<StudioSavedRamVariant>? resumeVariant = null,
        Action<StudioRamTargetSubject>? inspectTarget = null,
        Action? stopSavedRamSearch = null)
    {
        if (session?.DesignCatalog is not { DefaultDesign: { } key } catalog ||
            catalog.Find(key) is not { RamArchitecture: { } ram, RamLoop: { } loop,
                RamCompletion: { } timing, PhysicalVariant: not null } design)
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
            8 => (string[])[$"Snapshot {ram.SnapshotSha256} · BIR {ram.RamBirSha256}",
                $"HWIR {ram.HwirSha256} · RTL {design.Rtl?.RawSha256 ?? "EvidenceUnavailable"}",
                "Target · NotAssessed · latencyCycles and initiationIntervalCycles unavailable",
                "Requires Core-bound Target evidence v2 for this compilation, external run, target, tool image and constraints. Enabled edges are structural bounds."],
            2 => new[] { $"BIR {ram.RamBirSha256}", $"Allocation · {ram.Strategy} · {ram.SharedOpcode ?? "dedicated"}" }
                .Concat(ram.MemorySchedule is { } memory
                    ? [$"Memory schedule · {memory.WritePorts} write ports · {memory.Accesses.Count} accesses · {memory.Dependencies.Count} dependencies"]
                    : Array.Empty<string>())
                .Concat(ram.Allocation.Banks.Select(bank => $"Bank {bank.Ordinal} · {bank.Target} · {bank.Elements} elements"))
                .Concat(ram.Allocation.ChannelPools?.Select(pool =>
                    $"{pool.Opcode} pool · {pool.Capacity} channels · {pool.PeakConcurrentIssues} peak concurrent issues") ?? []),
            3 => new[] { $"HWIR {ram.HwirSha256}",
                    $"Primary guard · {loop.CompareNode} · {loop.InductionRegister} → {loop.IncrementNode} · {loop.CompletionEdge}" }
                .Concat(RamArchitecturePresentation.DescribeHeaders(loop.Headers))
                .Concat(loop.ExecutionMap?.Phases.Select(phase => $"Phase {phase.Phase} · {phase.Action} · {phase.Block}") ?? [])
                .Concat(ram.Allocation.Units.SelectMany(unit => unit.Uses.Select(use =>
                    $"{use.OriginalNode} → {unit.Id} · {unit.Opcode} · {unit.Width} bits · {(unit.Signed ? "signed" : "unsigned")} · phase {use.Phase} · {RamArchitecturePresentation.DescribeOperands(unit, use)}"))),
            5 => new[] { $"BIR {ram.RamBirSha256}",
                $"Architecture checkpoint · {ram.ArchitectureCheckpointSha256 ?? "EvidenceUnavailable"}",
                $"HWIR {ram.HwirSha256}",
                design.Rtl is { PinStatus: StudioCatalogArtifactPinStatus.Pinned, RawSha256: { } rtl }
                    ? $"SystemVerilog · CandidateOnly · {rtl}" : "SystemVerilog · EvidenceUnavailable" },
            _ => new[] { $"Structural HWIR metrics · {ram.Metrics.Operations} operations · {ram.Metrics.SharedUnits} allocated FU · {ram.Metrics.OperandMuxes} muxes · {ram.Metrics.Registers} registers",
                    "Independent semantic equivalence, reset/hold, and target measurements · EvidenceUnavailable",
                    $"Catalog record · {design.RamRecordSha256 ?? "EvidenceUnavailable"}",
                    $"Allocation · {design.RamAllocationSha256 ?? "EvidenceUnavailable"}",
                    $"Architecture lineage · {design.RamLineageSha256 ?? "EvidenceUnavailable"}",
                    $"BIR checkpoint pin · {design.RamBirCheckpointSha256 ?? "EvidenceUnavailable"}",
                    $"Architecture checkpoint pin · {ram.ArchitectureCheckpointSha256 ?? "EvidenceUnavailable"}",
                    $"HWIR checkpoint pin · {ram.HwirCheckpointSha256 ?? "EvidenceUnavailable"}",
                    $"Bounded completion · {timing.MinimumCompletionEnabledEdges}–{timing.MaximumCompletionEnabledEdges} enabled edges · {timing.CompletionSignal} · {timing.StallSemantics}" }
                .Concat(ram.Allocation.ChannelCapacity is { } capacity
                    ? [$"Requested capacity · ADD {capacity.Add} · MUL {capacity.Mul}"] : System.Array.Empty<string>())
                .Concat(ram.MultiCycleUnits.SelectMany(unit => new[]
                    { $"{unit.Id} · FU latency {unit.Timing.ResultLatency} · occupancy {unit.Timing.Occupancy} · FU II {unit.Timing.IssueInterval} · {unit.ResultRegister}" }
                    .Concat(unit.Uses.Select(use => RamArchitecturePresentation.DescribeWindow(unit, use)))))
        };
        if (stage == 4) lines = lines.Concat(CompiledDesignCatalog.DescribeRamPlan(design));
        if (stage == 4 && design.RamRetentionLocator is { } locator)
            lines = lines.Prepend($"HB locator · {locator.SourceProjectId} → {locator.VariantProjectId} · {locator.RetentionId}\n" +
                $"Capture {locator.CaptureSha256} · HB snapshot {locator.SnapshotSha256} · graph {locator.CompilerGraphSha256}\n" +
                "Retention must be confirmed by HardwareBridge on resume.");
        if (design.RankedReportSha256 is { } report)
            lines = lines.Prepend($"Core structural ranking · report {report}\nRanking lineage {design.RankingLineageSha256} · policy NotEstablished");
        if (stage == 4 && design.RankedSummary is { } summary)
            lines = summary.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Concat(lines);
        lines = lines.Prepend($"Accepted manifest {design.Key.ManifestSha256} · request {ram.RequestSha256}");
        static bool NeedsAuthority(StudioCompiledDesign item) =>
            item.RamRetentionLocator is not null && CSharpHlsProducerHost.BridgeStatus != BridgeRetentionStatus.Ready;
        static Element MissingAuthority() =>
            TextBlock($"Resume unavailable · HB {CSharpHlsProducerHost.BridgeStatus} · the saved locator requires its original authority.")
                .TextWrapping(TextWrapping.Wrap);
        StudioSavedRamVariant[] compatible = stage == 4 && openedVariants is not null
            ? openedVariants.Where(item => CompiledDesignCatalog.CanCompareRam(design, item.Design)).ToArray()
            : Array.Empty<StudioSavedRamVariant>();
        string? package = Path.GetDirectoryName(Path.GetDirectoryName(session.ProjectPath));
        StudioSavedRamVariant currentEntry = new(package is null ? null : Path.Combine(package, "variant.cw-ram"), design);
        ComponentElement<RamDetailsProps> details = Microsoft.UI.Reactor.Factories.Component<RamDetails, RamDetailsProps>(
            new(lines, PortMapping: stage == 4 ? design.PortMapping : null))
            .WithKey($"ram-details:{stage}:{design.Key.ManifestSha256}:{design.RamRecordSha256}");
        return Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star()],
            ScrollView(VStack(4,
                TextBlock($"RAM · {design.RootId} · {design.RamPhysicalPins?.Selection ?? ram.SharedOpcode ?? "dedicated"} · CandidateOnly · Verification NotRun")
                    .TextWrapping(TextWrapping.Wrap).Bold(),
                design.PinnedRamComparison is { } comparison
                    ? TextBlock($"RAM search constraints SHA-256 · {comparison.Rows[0].ConstraintsSha256} · Target evidence status {comparison.TargetMeasurements}")
                        .TextWrapping(TextWrapping.Wrap)
                    : TextBlock("RAM search constraints · EvidenceUnavailable"),
                (design.PortScheduleSha256 ?? design.PortMapping?.ScheduleSha256) is { } selectedPortSchedule
                    ? TextBlock($"Memory port schedule · {selectedPortSchedule}").TextWrapping(TextWrapping.Wrap)
                    : Empty(),
                stage == 4 && discover is not null ? HStack(6,
                    Button("Find saved RAM variants", () => discover(false)),
                    Button("Search another folder…", () => discover(true))) : Empty(),
                stage == 4 && discoveryStatus is not null ? TextBlock(discoveryStatus).TextWrapping(TextWrapping.Wrap) : Empty(),
                stage == 4 && stopSavedRamSearch is not null
                    ? Button("Stop RAM search and show progress", stopSavedRamSearch)
                        .AutomationName("Stop RAM search and show progress")
                    : Empty(),
                stage == 8 && inspectTarget is not null && TargetSubject(session) is { } target
                    ? Button("Inspect pinned target review…", () => inspectTarget(target)) : Empty(),
                stage == 4 && resumeVariant is not null && currentEntry.RecordPath is not null
                    ? NeedsAuthority(design) ? MissingAuthority() : Button("Explore or resume current BIR…", () => resumeVariant(currentEntry)) : Empty(),
                details,
                compatible.Length > 1 ? VStack(4,
                    TextBlock(design.PinnedRamComparison is null
                        ? "Structural comparison · CandidateOnly · search constraints EvidenceUnavailable"
                        : "Compatible variants · CandidateOnly").Bold(),
                    ForEach(compatible, entry =>
                    {
                        StudioRamArchitecture variant = entry.Design.RamArchitecture!;
                        bool current = entry.Design.Key == design.Key &&
                            entry.Design.RamRecordSha256 == design.RamRecordSha256;
                        string selection = entry.Design.RamPhysicalPins?.Selection ?? variant.SharedOpcode ?? "dedicated";
                        return VStack(2,
                            TextBlock($"RTL · {PinnedRtl(entry.Design) ?? "EvidenceUnavailable"}")
                                .TextWrapping(TextWrapping.Wrap),
                            (entry.Design.PortScheduleSha256 ?? entry.Design.PortMapping?.ScheduleSha256) is { } portSchedule
                                ? TextBlock($"Memory port schedule · {portSchedule}").TextWrapping(TextWrapping.Wrap)
                                : Empty(),
                            TextBlock($"{selection} · HWIR {variant.HwirSha256[..12]} · " +
                                $"≤ {entry.Design.RamCompletion?.MaximumCompletionEnabledEdges} enabled edges · " +
                                $"{variant.Metrics.SharedUnits} allocated FU · {variant.Metrics.OperandMuxes} muxes · " +
                                $"{variant.Metrics.Registers} registers").TextWrapping(TextWrapping.Wrap),
                            variant.Allocation.ChannelCapacity is { } channels
                                ? TextBlock($"Requested channels · ADD {channels.Add} · MUL {channels.Mul}") : Empty(),
                            variant.MemorySchedule is { } schedule
                                ? TextBlock($"Scheduled write ports · {schedule.WritePorts}") : Empty(),
                            variant.Allocation.UnitReservations is { Count: > 0 } reservations
                                ? TextBlock("FU latency / occupancy / II · enabled edges · " +
                                    string.Join(" · ", reservations.Take(6).Select(unit =>
                                        $"{unit.UnitId} {unit.Timing.ResultLatency}/{unit.Timing.Occupancy}/{unit.Timing.IssueInterval}")) +
                                    (reservations.Count > 6 ? " …" : "")).TextWrapping(TextWrapping.Wrap) : Empty(),
                            !current && StudioCompiledDesign.CompareStructural(design, entry.Design) is { Count: > 0 } differences
                                ? TextBlock("Current → candidate · " + string.Join(" · ", differences.Select(metric =>
                                    $"{metric.Name} {metric.Baseline} → {metric.Candidate} ({metric.Delta:+0;-0;0})"))).TextWrapping(TextWrapping.Wrap)
                                : Empty(),
                            TextBlock($"Common BIR {variant.RamBirSha256}\nBIR checkpoint {entry.Design.RamBirCheckpointSha256 ?? "Unavailable"} · " +
                                (entry.Design.RamRetentionLocator is null ? "Local package" : "HB locator · ownership checked on reopen"))
                                .TextWrapping(TextWrapping.Wrap),
                            variant.ArchitectureCheckpointSha256 is { } architecture
                                ? TextBlock($"Architecture checkpoint pin · {architecture}").TextWrapping(TextWrapping.Wrap) : Empty(),
                            !current ? Microsoft.UI.Reactor.Factories.Component<RamDetails, RamDetailsProps>(
                                new(CompiledDesignCatalog.DescribeRamPlan(entry.Design), selection, entry.Design.PortMapping))
                                .WithKey($"compare-plan:{entry.Design.Key.ManifestSha256}:{entry.Design.RamRecordSha256}") : Empty(),
                            current ? TextBlock("Current variant") :
                                entry.RecordPath is not null && openVariant is not null
                                    ? Button("Open variant", () => openVariant(entry))
                                        .AutomationName("Open RAM variant " + selection)
                                    : Empty(),
                            !current && entry.RecordPath is not null && resumeVariant is not null
                                ? NeedsAuthority(entry.Design) ? MissingAuthority() : Button("Resume from BIR…", () => resumeVariant(entry))
                                    .AutomationName("Resume RAM variant " + selection)
                                : Empty()).WithKey(entry.Design.Key.ManifestSha256 + ":" + entry.Design.RamRecordSha256);
                    })) : Empty()
            ).Padding(8)).Height(stage == 4 ? 220 : 155).Grid(row: 0, column: 0),
            Border(page).Grid(row: 1, column: 0));
    }
}
