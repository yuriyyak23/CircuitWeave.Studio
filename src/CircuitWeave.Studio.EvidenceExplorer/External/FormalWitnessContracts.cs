// Counterexample/witness event navigation for independent solver outputs.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.EvidenceExplorer.External;

/// <summary>Selected proof witness and property with exact independent artifact identity.</summary>
public sealed record ExternalWitnessSelection(string EvidenceArtifactDigest,
    string WitnessArtifactDigest, string PropertyId, ulong? TimeTick,
    string? SignalId, string? SourceReferenceDigest);

/// <summary>Future witness navigation; UI can highlight but cannot prove a property.</summary>
public interface IExternalWitnessNavigator
{
    Task<IReadOnlyList<ExternalWitnessSelection>> LocateAsync(string WitnessArtifactDigest,
        string PropertyId, CancellationToken cancellationToken);
}
