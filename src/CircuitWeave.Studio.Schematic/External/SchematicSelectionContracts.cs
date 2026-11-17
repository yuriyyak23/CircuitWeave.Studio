// Schematic selection identities to keep net/instance cross-probing stable across renderers.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.Schematic.External;

/// <summary>Typed candidate selection in a specific synthesized netlist snapshot.</summary>
public sealed record ExternalSchematicSelection(string NetlistDigest, string InstancePath,
    string? NetName, string? BitRange, string? SourceLocationDigest);

/// <summary>Future mapping of rendered element ids to checked netlist identities.</summary>
public interface IExternalSchematicSelectionMap
{
    Task<ExternalSchematicSelection?> LookupAsync(string NetlistDigest,
        string RendererElementId, CancellationToken cancellationToken);
}
