using System.Collections.Immutable;

namespace CircuitWeave.Studio.HybridCpuInspector;

public sealed record CpuProbeSelection(int? ContextId = null, int? LaneId = null,
    long? FromCycle = null, long? ThroughCycle = null);

/// <summary>Each cell counts ACTUAL supplied probe records, not occupied cycles
/// or inferred scheduler activity. There are no fabricated empty or busy cells.</summary>
public sealed record CpuHeatmapCell(int ContextId, int LaneId, long Cycle,
    int ProbeCount, int IssueProbes, int RetireProbes);

public static class CpuInspectorQueries
{
    public static ImmutableArray<CpuProbeObservation> Select(
        CpuInspectionSnapshot snapshot, CpuProbeSelection? selection = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        selection ??= new CpuProbeSelection();
        Validate(selection);
        return snapshot.Observations.Where(p =>
            (!selection.ContextId.HasValue || p.ContextId == selection.ContextId.Value) &&
            (!selection.LaneId.HasValue || p.LaneId == selection.LaneId.Value) &&
            (!selection.FromCycle.HasValue || p.Cycle >= selection.FromCycle.Value) &&
            (!selection.ThroughCycle.HasValue || p.Cycle <= selection.ThroughCycle.Value))
            .ToImmutableArray();
    }

    public static ImmutableArray<CpuHeatmapCell> Heatmap(
        CpuInspectionSnapshot snapshot, CpuProbeSelection? selection = null) =>
        Select(snapshot, selection)
            .GroupBy(p => (p.ContextId, p.LaneId, p.Cycle))
            .OrderBy(g => g.Key.Cycle)
            .ThenBy(g => g.Key.ContextId)
            .ThenBy(g => g.Key.LaneId)
            .Select(g => new CpuHeatmapCell(g.Key.ContextId, g.Key.LaneId, g.Key.Cycle,
                g.Count(), g.Count(p => p.Kind == CpuProbeKind.Issue),
                g.Count(p => p.Kind == CpuProbeKind.Retire)))
            .ToImmutableArray();

    private static void Validate(CpuProbeSelection selection)
    {
        if (selection.ContextId is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(selection), "SMT context must be 0..3.");
        if (selection.LaneId is < 0 or > 7)
            throw new ArgumentOutOfRangeException(nameof(selection), "Lane must be 0..7.");
        if (selection.FromCycle is < 0 || selection.ThroughCycle is < 0 ||
            selection.FromCycle > selection.ThroughCycle)
            throw new ArgumentOutOfRangeException(nameof(selection), "Invalid cycle interval.");
    }
}
