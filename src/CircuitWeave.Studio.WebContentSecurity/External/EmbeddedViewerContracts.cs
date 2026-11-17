// SPDX-License-Identifier: GPL-3.0-only
// Cross-origin/Flutter/web viewer message validation contract; strict global CSP unchanged.
// No external viewer is launched and no proof/verification status is accepted.
using System;

namespace CircuitWeave.Studio.WebContentSecurity.External;

/// <summary>Bounded selection from a separately audited, offline embedded viewer.</summary>
public sealed record ExternalEmbeddedViewerSelection(
    string ViewerId, string SnapshotDigest, string ArtifactDigest,
    string ElementId, string MessageSchemaVersion)
{
    // Optional for older contract producers; the EXT09 verifier requires BOTH.
    // A missing session or bundle digest must never default to a trusted value.
    public string? SessionId { get; init; }
    public string? AssetDigest { get; init; }
}

/// <summary>
/// A host-side verifier, not a permission to enable remote URLs or network.
/// Implementations must compare the actual WebView2 event Source and live
/// snapshot digest; never take these values from a project or message payload.
/// </summary>
public interface IExternalEmbeddedViewerMessageVerifier
{
    bool IsAllowed(ExternalEmbeddedViewerSelection message,
        string DocumentOrigin, string CurrentSnapshotDigest);
}
