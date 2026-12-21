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
        }
    }

    internal void Retain(Attempt attempt)
    {
        lock (_gate)
        {
            if (_closed) { attempt.Dispose(); return; }
            _pending?.Dispose();
            _pending = attempt;
        }
    }

    public bool HoldsAttempt(string? approvalNonce)
    {
        lock (_gate) return _pending is { } attempt && attempt.ApprovalNonce == approvalNonce;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
            _pending?.Dispose();
            _pending = null;
        }
    }
}
