using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal static class RamCatalogPage
{
    internal static Element Wrap(StudioWorkspaceSession? session, bool stale, int stage, Element page)
    {
        if (stale || session?.DesignCatalog is not { DefaultDesign: { } key } catalog ||
            catalog.Find(key) is not { RamArchitecture: { } ram, RamLoop: { } loop, RamCompletion: { } timing } design)
            return page;

        IEnumerable<string> lines = stage switch
        {
            2 => new[] { $"BIR {ram.RamBirSha256}", $"Allocation · {ram.Strategy} · {ram.SharedOpcode ?? "dedicated"}" }
                .Concat(ram.Allocation.Banks.Select(bank => $"Bank {bank.Ordinal} · {bank.Target} · {bank.Elements} elements")),
            3 => new[] { $"HWIR {ram.HwirSha256}",
                    $"Loop · {loop.MaximumIterations} iterations · {loop.CompareNode} · {loop.InductionRegister} → {loop.IncrementNode} · {loop.CompletionEdge}" }
                .Concat(ram.Allocation.Units.SelectMany(unit => unit.Uses.Select(use =>
                    $"{use.OriginalNode} → {unit.Id} · {unit.Opcode} · {unit.Width} bits · {(unit.Signed ? "signed" : "unsigned")} · phase {use.Phase} · {use.LeftMux ?? "fallback"} / {use.RightMux ?? "fallback"}"))),
            _ => new[] { $"Core HWIR counts · {ram.Metrics.Operations} operations · {ram.Metrics.SharedUnits} shared FU · {ram.Metrics.OperandMuxes} muxes · {ram.Metrics.Registers} registers",
                    $"Completion · {timing.MinimumCompletionEnabledEdges}–{timing.MaximumCompletionEnabledEdges} enabled edges · {timing.CompletionSignal} · {timing.StallSemantics}" }
                .Concat(ram.MultiCycleUnits.SelectMany(unit => new[]
                    { $"{unit.Id} · FU latency {unit.Timing.ResultLatency} · occupancy {unit.Timing.Occupancy} · FU II {unit.Timing.IssueInterval} · {unit.ResultRegister}" }
                    .Concat(unit.Uses.Select(use => $"{use.Result} · launch {use.Launch} · low {use.Low} · high {use.High} · commit {use.Commit}"))))
        };
        return Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star()],
            ScrollView(VStack(4,
                TextBlock($"RAM · {design.RootId} · CandidateOnly · Verification NotRun").Bold(),
                TextBlock(string.Join("\n", lines)).TextWrapping(TextWrapping.Wrap)
            ).Padding(8)).Height(155).Grid(row: 0, column: 0),
            page.Grid(row: 1, column: 0));
    }
}
