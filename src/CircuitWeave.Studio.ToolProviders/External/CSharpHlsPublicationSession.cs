using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>One unresolved Core publication per live UI context. No paths or write authority escape.</summary>
public sealed class CSharpHlsPublicationSession : IDisposable
{
    private readonly object _gate = new();
    private Attempt? _pending;
    private bool _closed;

    internal sealed class Attempt : IDisposable
    {
        private readonly List<SafeFileHandle> _directories = [];
        internal readonly string StageRoot;
        internal readonly string ApprovalNonce;
        internal readonly string RequestSha256;
        internal readonly string PreviewDigest;
        internal string? ProposalSha256;
        internal bool ObservationStarted;
        internal bool Reading;
        internal bool OwnsStage;

        internal Attempt(CSharpHlsProducerRunPreview preview, CSharpHlsRunApproval approval)
        {
            StageRoot = preview.StageRoot;
            ApprovalNonce = approval.Nonce;
            RequestSha256 = preview.RequestSha256;
            PreviewDigest = preview.PreviewDigest;
            try
            {
                _directories.Add(PinnedRuntimeLease.HoldStageRoot(StageRoot));
                _directories.Add(PinnedRuntimeLease.HoldStageRoot(preview.OutputDirectory));
                _directories.Add(PinnedRuntimeLease.HoldStageRoot(Path.Combine(preview.OutputDirectory, "workspace")));
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            for (int i = _directories.Count - 1; i >= 0; --i) _directories[i].Dispose();
            _directories.Clear();
            if (OwnsStage)
            {
                OwnsStage = false;
                CSharpHlsProducerHost.RemoveStage(StageRoot);
            }
        }
    }

    internal void Retain(Attempt attempt)
    {
        Attempt? retired;
        lock (_gate)
        {
            attempt.OwnsStage = true;
            if (_closed) retired = attempt;
            else
            {
                retired = _pending is { Reading: false } previous ? previous : null;
                _pending = attempt;
            }
        }
        retired?.Dispose();
    }

    public bool HoldsAttempt(string? approvalNonce)
    {
        lock (_gate) return _pending is { } attempt && attempt.ApprovalNonce == approvalNonce;
    }

    public sealed record Observation(string RequestSha256, string PreviewDigest, string? ProposalSha256,
        CSharpHlsPublicationPointerState State, string? CurrentSha256);

    /// <summary>One diagnostic read of the original workspace. Never grants admission.</summary>
    public async Task<Observation?> ObserveOnceAsync(string approvalNonce, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Attempt attempt;
        lock (_gate)
        {
            if (_pending is not { ObservationStarted: false } current || current.ApprovalNonce != approvalNonce)
                return null;
            attempt = current;
            attempt.ObservationStarted = attempt.Reading = true;
        }
        try
        {
            (CSharpHlsPublicationPointerState state, string? digest) = await CSharpHlsProducerHost.ObserveUnconfirmedManifestAsync(attempt.StageRoot, token)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            lock (_gate)
                return ReferenceEquals(_pending, attempt)
                    ? new(attempt.RequestSha256, attempt.PreviewDigest, attempt.ProposalSha256, state, digest)
                    : null;
        }
        finally
        {
            bool retired;
            lock (_gate)
            {
                attempt.Reading = false;
                retired = !ReferenceEquals(_pending, attempt);
            }
            if (retired) attempt.Dispose();
        }
    }

    public void Dispose()
    {
        Attempt? retired;
        lock (_gate)
        {
            _closed = true;
            retired = _pending is { Reading: false } current ? current : null;
            _pending = null;
        }
        retired?.Dispose();
    }
}
