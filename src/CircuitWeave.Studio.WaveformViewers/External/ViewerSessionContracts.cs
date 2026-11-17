// SPDX-License-Identifier: GPL-3.0-only
// Session identity for read-only external viewer control; never a proof authority.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Studio.WaveformViewers.External;

/// <summary>
/// UI-approved viewer identity. Properties are optional for binary compatibility with the
/// PR #43 declarations; EXT03-issued sessions always populate all version/pin fields.
/// Nonce DIGEST is correlation only, NOT a secret for TCP authentication.
/// </summary>
public sealed record ExternalWaveformViewerSession(string ViewerProfileId, string WaveformDigest,
    string SessionNonceDigest, string ApprovedActionId, string? ControlProtocolVersion)
{
    public string WaveformVersion { get; init; } = string.Empty;
    public string ToolVersion { get; init; } = string.Empty;
    public string ExecutableSha256 { get; init; } = string.Empty;
    public string Timebase { get; init; } = string.Empty;
}

/// <summary>Bounded selection request; never accept an arbitrary source path or URL.</summary>
public sealed record ExternalViewerNavigation(string SessionNonceDigest, string SignalId,
    ulong StartTick, ulong EndTick, string? SelectionSourceDigest);

/// <summary>Typed, opt-in session control. No native process or socket is created here.</summary>
public interface IExternalWaveformViewerControl
{
    Task<bool> SelectAsync(ExternalWaveformViewerSession session,
        ExternalViewerNavigation request, CancellationToken cancellationToken);
}
