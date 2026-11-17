// Cross-tool source/RTL/netlist/waveform selection mapping with exact immutable snapshot identity.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.Integration.External;

/// <summary>Stable source kind and artifact identity, not an assumed address-equivalence.</summary>
public sealed record ExternalSelectionAnchor(string SnapshotDigest, string ArtifactDigest,
    string RepresentationKind, string SelectionId, string? SemanticScopeDigest);

/// <summary>Candidate relation between external representations; may be missing or ambiguous.</summary>
public sealed record ExternalSelectionRelation(ExternalSelectionAnchor From,
    ExternalSelectionAnchor To, string MappingProvenanceDigest, string RelationKind);

/// <summary>Future read-only cross-probing index constrained by exact snapshot version and provenance.</summary>
public interface IExternalSelectionMapper
{
    Task<IReadOnlyList<ExternalSelectionRelation>> MapAsync(
        ExternalSelectionAnchor selection, CancellationToken cancellationToken);
}
