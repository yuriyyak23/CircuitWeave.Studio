// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text.RegularExpressions;

using CircuitWeave.Studio.WaveformViewers;

namespace CircuitWeave.Studio.WaveformViewers.External;

/// <summary>
/// A typed in-process target injected by the trusted host. It is NOT a WCP/CXP TCP
/// connector: no port, hostname, URL, command or socket is accepted by this package.
/// </summary>
public interface IExternalViewerBoundTransport
{
    Task<bool> SendAsync(ExternalViewerNavigation navigation, CancellationToken cancellationToken);
}

/// <summary>Every navigation must be confirmed by the current UI session owner.</summary>
public interface IExternalViewerNavigationConsent
{
    ValueTask<bool> ConfirmAsync(ExternalWaveformViewerSession session,
        ExternalViewerNavigation request, CancellationToken cancellationToken);
}

/// <summary>
/// Host-trusted, immutable signal membership and time bounds for the exact waveform
/// and source-map snapshot. Never build this index from a viewer response or project
/// manifest; it is a read-only projection of the existing Studio selection mapping.
/// </summary>
public interface IExternalViewerSignalSelectionIndex
{
    string WaveformSha256 { get; }
    string WaveformVersion { get; }
    string SourceMapSha256 { get; }
    string Timebase { get; }
    ulong MaximumTick { get; }
    bool ContainsSignal(string signalId);
}

/// <summary>The immutable snapshot currently selected by the host (not project metadata).</summary>
public interface IExternalViewerSnapshotVersionSource
{
    string CurrentVersion { get; }
}

/// <summary>
/// One waveform-hash + version + tool-pin + source-map + timebase binding.
/// SessionNonceDigest is only an identity and MUST NOT be used as a network authenticator.
/// </summary>
public sealed class SessionBoundViewerControl : IExternalWaveformViewerControl, IDisposable
{
    private readonly ExternalWaveformViewerSession _session;
    private readonly string _waveformPath;
    private readonly string _waveformSha256;
    private readonly string _waveformVersion;
    private readonly string _toolPath;
    private readonly string _toolSha256;
    private readonly string _sourceMapSha256;
    private readonly string _timebase;
    private readonly IExternalViewerSnapshotVersionSource _snapshot;
    private readonly IExternalViewerSignalSelectionIndex _signals;
    private readonly IExternalViewerNavigationConsent _consent;
    private readonly IExternalViewerBoundTransport _transport;
    // A large file digest can take substantial time: never run multiple concurrent
    // hashes/consents/sends against the same viewer control.
    private readonly SemaphoreSlim _selectionGate = new(1, 1);
    private readonly CancellationTokenSource _closedSignal = new();
    private int _closed;

    public ExternalWaveformViewerSession Session => _session;
    public string Timebase => _timebase;
    public string WaveformVersion => _waveformVersion;

    private SessionBoundViewerControl(
        ExternalWaveformViewerSession session, ExternalViewerLaunchPreview preview,
        string sourceMapSha256, string timebase,
        IExternalViewerSnapshotVersionSource snapshot,
        IExternalViewerSignalSelectionIndex signals,
        IExternalViewerNavigationConsent consent, IExternalViewerBoundTransport transport)
    {
        _session = session;
        _waveformPath = preview.WaveformPath;
        _waveformSha256 = preview.WaveformSha256;
        _waveformVersion = preview.WaveformVersion;
        _toolPath = preview.ExecutablePath;
        _toolSha256 = preview.ExecutableSha256;
        _sourceMapSha256 = sourceMapSha256;
        _timebase = timebase;
        _snapshot = snapshot;
        _signals = signals;
        _consent = consent;
        _transport = transport;
    }

    /// <summary>
    /// A session can be issued ONLY from a completed explicit approved handoff result,
    /// never from arbitrary external JSON or from a project opening.
    /// </summary>
    public static SessionBoundViewerControl? TryCreate(
        ExternalViewerOpenResult handoff, string sourceMapSha256, string timebase,
        IExternalViewerSnapshotVersionSource snapshot,
        IExternalViewerSignalSelectionIndex signals,
        IExternalViewerNavigationConsent consent,
        IExternalViewerBoundTransport transport)
    {
        if (timebase is null)
            return null;

        if (handoff is null || handoff.Status != ViewerStatus.Launched || handoff.Candidate is not { } p ||
            p.Product != ExternalViewerProduct.WaveCrux ||
            snapshot is null || signals is null || consent is null || transport is null ||
            !ExternalPinnedFile.IsSha(sourceMapSha256) ||
            !ExternalPinnedFile.IsSha(p.WaveformSha256) ||
            !ExternalPinnedFile.IsSha(p.ExecutableSha256) ||
            !ExternalPinnedFile.ValidId(p.ToolVersion) ||
            !ExternalPinnedFile.ValidId(p.WaveformVersion) ||
            !string.Equals(snapshot.CurrentVersion, p.WaveformVersion, StringComparison.Ordinal) ||
            !string.Equals(signals.WaveformVersion, p.WaveformVersion, StringComparison.Ordinal) ||
            !string.Equals(signals.WaveformSha256, p.WaveformSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(signals.SourceMapSha256, sourceMapSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(signals.Timebase, timebase, StringComparison.Ordinal) ||
            !Regex.IsMatch(timebase, @"\A[1-9][0-9]{0,8}(?:fs|ps|ns|us|ms|s)\z",
                RegexOptions.CultureInvariant))
            return null;

        // Public records are forgeable. The internal completion proof is bound to the
        // original preview object and can be claimed exactly once.
        if (handoff.TrustedCompletion is null || !handoff.TrustedCompletion.TryClaim(p))
            return null;

        // The digest is an opaque correlation identifier; transport authentication
        // remains blocked until a separately reviewed bounded IPC implementation exists.
        string nonceDigest = Convert.ToHexString(SHA256.HashData(RandomNumberGenerator.GetBytes(32)));
        ExternalWaveformViewerSession session = new ExternalWaveformViewerSession(p.ProfileId, p.WaveformSha256,
            nonceDigest, "user-approved-handoff", "typed-inprocess-v1")
        {
            WaveformVersion = p.WaveformVersion,
            ToolVersion = p.ToolVersion,
            ExecutableSha256 = p.ExecutableSha256,
            Timebase = timebase
        };
        return new SessionBoundViewerControl(session, p, sourceMapSha256, timebase,
            snapshot, signals, consent, transport);
    }

    public async Task<bool> SelectAsync(ExternalWaveformViewerSession session,
        ExternalViewerNavigation request, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _closed) != 0 || session is null || request is null ||
            session != _session ||
            request.SessionNonceDigest != _session.SessionNonceDigest ||
            !string.Equals(request.SelectionSourceDigest, _sourceMapSha256,
                StringComparison.OrdinalIgnoreCase) ||
            !SafeSignalId(request.SignalId) ||
            request.StartTick > request.EndTick ||
            request.EndTick - request.StartTick > 1_000_000_000_000UL)
            return false;

        bool acquired = false;
        try
        {
            // Disposing the session cancels in-flight hashing, consent and dispatch.
            // A second concurrent selection is refused rather than queued indefinitely.
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken, _closedSignal.Token);
            CancellationToken ct = linked.Token;
            if (!await _selectionGate.WaitAsync(0, ct).ConfigureAwait(false))
                return false;
            acquired = true;
            if (Volatile.Read(ref _closed) != 0 ||
                request.EndTick > _signals.MaximumTick ||
                !MatchesSignal(request.SignalId) ||
                !await MatchesCurrentSnapshotAsync(ct).ConfigureAwait(false))
                return false;
            if (!await _consent.ConfirmAsync(_session, request, ct).ConfigureAwait(false))
                return false;

            // Reject changed signal mapping, tool, trace bytes or project version
            // even if the replacement occurred while consent was displayed.
            if (Volatile.Read(ref _closed) != 0 ||
                request.EndTick > _signals.MaximumTick ||
                !MatchesSignal(request.SignalId) ||
                !await MatchesCurrentSnapshotAsync(ct).ConfigureAwait(false))
                return false;
            ct.ThrowIfCancellationRequested();
            return await _transport.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested ||
                                                 _closedSignal.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or
                                   UnauthorizedAccessException or ArgumentException or
                                   InvalidOperationException or PlatformNotSupportedException)
        {
            return false;
        }
        finally
        {
            if (acquired)
                _selectionGate.Release();
        }
    }

    private bool MatchesSignal(string signalId) =>
        string.Equals(_signals.WaveformVersion, _waveformVersion, StringComparison.Ordinal) &&
        string.Equals(_signals.WaveformSha256, _waveformSha256, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(_signals.SourceMapSha256, _sourceMapSha256, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(_signals.Timebase, _timebase, StringComparison.Ordinal) &&
        _signals.ContainsSignal(signalId);

    private async Task<bool> MatchesCurrentSnapshotAsync(CancellationToken ct)
    {
        if (!string.Equals(_snapshot.CurrentVersion, _waveformVersion, StringComparison.Ordinal))
            return false;
        string tool = ExternalPinnedFile.CanonicalLocalPath(_toolPath);
        string toolDigest = await ExternalPinnedFile.HashAsync(tool, 256L * 1024 * 1024, true, ct)
            .ConfigureAwait(false);
        if (!toolDigest.Equals(_toolSha256, StringComparison.OrdinalIgnoreCase))
            return false;
        string path = ExternalPinnedFile.CanonicalLocalPath(_waveformPath);
        string digest = await ExternalPinnedFile.HashAsync(path, 8L * 1024 * 1024 * 1024, false, ct)
            .ConfigureAwait(false);
        return digest.Equals(_waveformSha256, StringComparison.OrdinalIgnoreCase);
    }

    private static bool SafeSignalId(string? id) =>
        id is { Length: > 0 and <= 256 } &&
        Regex.IsMatch(id, @"\A[A-Za-z_][A-Za-z0-9_.$/\[\]:-]*\z",
            RegexOptions.CultureInvariant);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
            _closedSignal.Cancel();
        // Do not dispose the CTS/semaphore while an asynchronous selection still
        // owns their token/gate; they become collectible with the closed session.
    }
}
