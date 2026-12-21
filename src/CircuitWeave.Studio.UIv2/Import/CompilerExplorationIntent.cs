using System.Collections.Immutable;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Safety;

namespace CircuitWeave.Studio.UIv2.Import;

// Structural v3 supplies the comparison rows. Architecture search uses
// separate producer contracts and requires discovery on the pinned runtime.
internal abstract record CompilerExplorationIntent
{
    internal abstract string UnavailableReason { get; }

    // Neither architecture-capabilities/v1 nor structural v3 accepts a general
    // execution-model override. A specialized profile is never a substitute.
    internal sealed record Execution(HlsExecutionModel Model) : CompilerExplorationIntent
    {
        internal override string UnavailableReason => $"{Model} override blocked · " + (Model switch
        {
            HlsExecutionModel.Combinational => "Core must admit a pure root and confirm combinational lowering.",
            HlsExecutionModel.CycleExact => "A clocked request must bind sample, commit, reset and stall.",
            HlsExecutionModel.FixedLatency => "Requires an applied latency and transfer contract.",
            HlsExecutionModel.AutoScheduled => "Ranked RAM accepts TransactionFsm only. Use the RAM constraints without a model override.",
            HlsExecutionModel.Pipelined => "An II bound does not establish pipeline overlap or hazard handling.",
            HlsExecutionModel.Elastic => "No ready/valid publication capability is advertised.",
            _ => "Unknown execution model."
        });
    }

    internal sealed record RankedRam(StudioRamIntent Constraints, ImmutableArray<string> Priorities)
        : CompilerExplorationIntent
    {
        internal override string UnavailableReason =>
            "Structural rows · Core ranking requires capability discovery and separate approval. This selection resumes an exact structural HWIR.";

        internal static RankedRam ForReview(StudioRamStructuralReportV3 report, string first)
        {
            ImmutableArray<string> objectives = report.Pareto.Objectives;
            if (!objectives.Contains(first, StringComparer.Ordinal))
                throw new InvalidDataException("Priority is absent from the admitted Core objectives.");
            return new(new(report.RequestedSelections, report.Budget, report.MaximumEnabledEdges,
                report.MaximumInitiationInterval), [first, .. objectives.Where(name => name != first)]);
        }

        internal static string ParsePriorities(string text)
        {
            string[] names = text.Split(',', StringSplitOptions.TrimEntries);
            string[] supported = ["hwirNodes", "operations", "registers", "muxes",
                "maximumEnabledEdges", "declaredInitiationIntervalCeilingEnabledEdges"];
            if (names.Length > supported.Length || names.Distinct(StringComparer.Ordinal).Count() != names.Length ||
                names.Any(name => !supported.Contains(name, StringComparer.Ordinal)))
                throw new InvalidDataException("Ranked priorities must be distinct Core objective names.");
            return string.Join(",", names);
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
            : $"Temporal exploration ≤ {MaximumEnabledEdges} enabled edges · interface schedule required. Capability discovery and separate approval are required. Publication and target measurements remain unavailable.";
    }
}
