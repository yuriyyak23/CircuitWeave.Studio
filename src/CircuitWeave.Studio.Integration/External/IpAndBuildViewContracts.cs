// Read-only CSR/IP catalog and build reports emitted by CircuitWeave compiler.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.Integration.External;

/// <summary>Immutable generated IP/CSR/build artifact for Studio display only.</summary>
public sealed record ExternalIpBuildArtifact(string SnapshotDigest, string Role,
    string ArtifactDigest, string? IpProviderId, string? LicensePolicyDigest,
    string? TargetDigest, string? QualificationEvidenceDigest);

/// <summary>Future read-only projection of FuseSoC/PeakRDL/PULP inputs from compiler publication.</summary>
public interface IExternalIpBuildArtifactView
{
    Task<IReadOnlyList<ExternalIpBuildArtifact>> ListAsync(string SnapshotDigest,
        CancellationToken cancellationToken);
}
