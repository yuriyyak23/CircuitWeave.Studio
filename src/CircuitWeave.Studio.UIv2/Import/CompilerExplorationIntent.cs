using System.Collections.Immutable;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Import;

// Structural v3 supplies the comparison rows. Architecture search uses
// separate producer contracts and requires discovery on the pinned runtime.
internal abstract record CompilerExplorationIntent
{
    internal abstract string UnavailableReason { get; }

    internal sealed record RankedRam(StudioRamIntent Constraints, ImmutableArray<string> Priorities)
        : CompilerExplorationIntent
    {
        internal override string UnavailableReason =>
            "Core ranking NotRun · ram-ranked-v1 requires architecture-capabilities/v1 discovery and an approved ranked run. This view displays manually selected structural rows.";

        internal static RankedRam ForReview(StudioRamStructuralReportV3 report, string first)
        {
            var objectives = report.Pareto.Objectives;
            if (!objectives.Contains(first, StringComparer.Ordinal))
                throw new InvalidDataException("Priority is absent from the admitted Core objectives.");
            return new(new(report.RequestedSelections, report.Budget, report.MaximumEnabledEdges,
                report.MaximumInitiationInterval), [first, .. objectives.Where(name => name != first)]);
        }

        // Change column order only. Candidate order, Pareto membership and
        // the selected physical checkpoint always come from the original run.
        internal string Describe(StudioRamStructuralReport.Row row)
        {
            if (!Constraints.Policies.Contains(row.Selection, StringComparer.Ordinal))
                throw new InvalidDataException("Selection is outside the requested physical policies.");
            return string.Join(" · ", Priorities.Select(name => name switch
            {
                "hwirNodes" => $"{row.HwirNodes} HWIR nodes",
                "operations" => $"{row.Metrics.Operations} operations",
                "registers" => $"{row.Metrics.Registers} registers",
                "muxes" => $"{row.Muxes} muxes",
                "maximumEnabledEdges" => $"≤ {row.Timing.MaximumEnabledEdges} enabled edges",
                "declaredInitiationIntervalCeilingEnabledEdges" => $"II ceiling {row.DeclaredInitiationIntervalCeilingEnabledEdges} enabled edges",
                _ => throw new InvalidDataException("Unknown Core structural objective.")
            }));
        }
    }

    internal sealed record Temporal(int MaximumEnabledEdges) : CompilerExplorationIntent
    {
        internal override string UnavailableReason => MaximumEnabledEdges is < 4 or > 18
            ? "temporal-structural-v1 accepts 4–18 enabled edges for one scalar root."
            : $"Temporal exploration ≤ {MaximumEnabledEdges} enabled edges · NotRun. The pinned runtime must advertise temporal-structural-v1 through architecture-capabilities/v1. An interface schedule and separate approval are required.";
    }
}
