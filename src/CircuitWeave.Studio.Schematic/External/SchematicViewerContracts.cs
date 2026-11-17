// Viewer-neutral Yosys JSON schematic requests for ROHD/netlistsvg/Graphviz.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.Schematic.External;

/// <summary>Exact, already validated Yosys JSON netlist and view bounds.</summary>
public sealed record ExternalSchematicViewRequest(string NetlistDigest, string TopModule,
    string SelectedHierarchyPath, int MaximumVisibleElements);

/// <summary>Candidate display artifact from an external renderer, not evidence of RTL correctness.</summary>
public sealed record ExternalSchematicViewCandidate(string MediaType, string DisplayArtifactDigest,
    string? SelectionMapDigest, string? RendererVersion);

/// <summary>Future ROHD Schematic / netlistsvg render adapter requiring independent safe display validation.</summary>
public interface IExternalSchematicRenderer
{
    Task<ExternalSchematicViewCandidate> RenderAsync(ExternalSchematicViewRequest request,
        CancellationToken cancellationToken);
}
