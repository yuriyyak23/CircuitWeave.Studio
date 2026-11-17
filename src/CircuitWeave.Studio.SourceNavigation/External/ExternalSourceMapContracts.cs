// Mapping external HDL source locations to read-only trusted checkouts.
// Contract-only extension point: no viewer is launched and no proof is accepted.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.SourceNavigation.External;

/// <summary>Raw tool location tied to exact project snapshot; not permission to open arbitrary path.</summary>
public sealed record ExternalSourceReference(string SnapshotDigest, string SourceSetDigest,
    string ExternalFileId, int Line, int Column, string? ExternalSymbolId);

/// <summary>Future translation to approved local source identity; no untrusted filesystem traversal.</summary>
public interface IExternalSourceReferenceMapper
{
    Task<string?> ResolveTrustedSourceIdAsync(ExternalSourceReference reference,
        CancellationToken cancellationToken);
}
