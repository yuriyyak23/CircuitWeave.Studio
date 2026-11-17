// Read-only extension of existing one-shot approved tool registry; not a second executor.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Descriptive provider capability from trusted host registry; does not authorize launch.</summary>
public sealed record StudioExternalCapability(string ProviderId, string CapabilityId,
    string ToolVersion, string TargetOs, IReadOnlyList<string> InputFormats,
    IReadOnlyList<string> OutputFormats);

/// <summary>Future read-only projection over existing ApprovedToolRegistry.</summary>
public interface IStudioExternalCapabilityView
{
    IReadOnlyList<StudioExternalCapability> Describe();
}
