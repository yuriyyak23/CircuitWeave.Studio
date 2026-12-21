using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>A committed response authenticated by the original live delivery secret.</summary>
public sealed record CSharpHlsAuthenticatedCommitEvidence(string RequestSha256, string ManifestSha256,
    string ResponseSha256, int ProcessExitCode, bool OutputTruncated)
{
    public Guid? PublicationClaimAttemptId { get; internal init; }
}

/// <summary>One unresolved Core publication per live UI context. No paths or write authority escape.</summary>
public sealed class CSharpHlsPublicationSession : IDisposable
{
    private readonly object _gate = new();
    private Attempt? _pending;
    private Attempt? _activeClaim;
    private bool _closed;
    private long _approvalOrder;
    private long _lastTransferredOrder;

    internal long RegisterApproval()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            return checked(++_approvalOrder);
        }
    }

    internal void RequireCurrent(long approvalOrder)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (!IsCurrent(approvalOrder))
                throw new InvalidOperationException("STALE: this publication approval has been superseded.");
        }
    }

    internal bool TryAuthorizeClaim(Attempt attempt, Guid attemptId, CancellationToken token)
    {
        lock (_gate)
        {
            if (token.IsCancellationRequested || _closed || _activeClaim is not null ||
                !ReferenceEquals(attempt.Session, this) || !IsCurrent(attempt.ApprovalOrder) ||
                attempt.ClaimClosed || attempt.PublicationAttemptId is not null || attemptId == Guid.Empty)
                return false;

            attempt.PublicationAttemptId = attemptId;
            _activeClaim = attempt;
            return true;
        }
    }

    internal void ReleaseClaim(Attempt attempt)
    {
        lock (_gate)
        {
            attempt.ClaimClosed = true;
            if (ReferenceEquals(_activeClaim, attempt)) _activeClaim = null;
        }
    }

    // Called under _gate. Approval alone never supersedes a running publication.
    private bool IsCurrent(long order) => order > _lastTransferredOrder && order <= _approvalOrder &&
        (_pending is null || _pending.ApprovalOrder < order);

    internal bool TryTransferResult(long approvalOrder, CancellationToken token)
    {
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            if (_closed || !IsCurrent(approvalOrder)) return false;
            // Keep the unresolved attempt independently available for its diagnostic read.
            _lastTransferredOrder = approvalOrder;
            return true;
        }
    }

    internal sealed class Attempt : IDisposable
    {
        private readonly List<SafeFileHandle> _directories = [];
        internal readonly CSharpHlsPublicationSession Session;
        internal readonly string StageRoot;
        internal readonly string ApprovalNonce;
        internal readonly long ApprovalOrder;
        internal readonly string RequestSha256;
        internal readonly string PreviewDigest;
        internal string? ProposalSha256;
        internal Guid? PublicationAttemptId;
        internal bool ClaimClosed;
        // Null means the original attempt observed an absent predecessor.
        internal string? PredecessorManifestSha256;
        private byte[]? _authenticatedResponse;
        private CSharpHlsAuthenticatedCommitEvidence? _authenticatedCommit;

        internal void HoldAuthenticatedResponse(byte[] response, string request, string manifest,
            int exitCode, bool truncated, Guid? claimedAttempt)
        {
            if (_authenticatedResponse is not null)
                throw new InvalidOperationException("The original Core response is already retained.");
            _authenticatedResponse = response.ToArray();
            _authenticatedCommit = new(request, manifest,
                Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(_authenticatedResponse)),
                exitCode, truncated) { PublicationClaimAttemptId = claimedAttempt };
            ProposalSha256 = manifest;
        }

        internal CSharpHlsAuthenticatedCommitEvidence? AuthenticatedCommit
        {
            get
            {
                if (_authenticatedResponse is not null && _authenticatedCommit is { } evidence &&
                    Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(_authenticatedResponse)) ==
                        evidence.ResponseSha256)
                    return evidence;
                return null;
            }
        }

        internal bool ObservationStarted;
        internal bool Reading;
        internal bool OwnsStage;

        internal Attempt(CSharpHlsProducerRunPreview preview, CSharpHlsRunApproval approval)
        {
            Session = preview.PublicationSession ?? throw new InvalidOperationException("Publication attempt has no session.");
            StageRoot = preview.StageRoot;
            ApprovalNonce = approval.Nonce;
            ApprovalOrder = preview.PublicationApprovalOrder;
            if (ApprovalOrder <= 0) throw new InvalidOperationException("Publication attempt has no session approval.");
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
            _authenticatedResponse = null;
            _authenticatedCommit = null;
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
            if (ReferenceEquals(_pending, attempt)) return;
            attempt.OwnsStage = true;
            // Different previews may finish in reverse order. A delayed failure
            // cannot displace a newer unresolved approval, even during its read.
            if (_closed || _pending is { } held && held.ApprovalOrder >= attempt.ApprovalOrder)
                retired = attempt;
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
        CSharpHlsPublicationPointerState State, string? CurrentSha256)
    {
        public CSharpHlsAuthenticatedCommitEvidence? AuthenticatedCommit { get; init; }
        public Guid? PublicationAttemptId { get; init; }
        // When an attempt id is present, null records an expected-absent predecessor.
        public string? PredecessorManifestSha256 { get; init; }
    }

    /// <summary>One diagnostic read of the original workspace. Never grants admission.</summary>
    public async Task<Observation?> ObserveOnceAsync(string approvalNonce, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Attempt attempt;
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            if (_pending is not { ObservationStarted: false } current || current.ApprovalNonce != approvalNonce)
                return null;
            attempt = current;
            attempt.ObservationStarted = attempt.Reading = true;
        }
        try
        {
            (CSharpHlsPublicationPointerState state, string? digest) = await CSharpHlsProducerHost.ObserveUnconfirmedManifestAsync(attempt.StageRoot, token)
                .ConfigureAwait(false);
            lock (_gate)
            {
                token.ThrowIfCancellationRequested();
                return ReferenceEquals(_pending, attempt)
                    ? new Observation(attempt.RequestSha256, attempt.PreviewDigest, attempt.ProposalSha256, state, digest)
                    {
                        AuthenticatedCommit = attempt.AuthenticatedCommit,
                        PublicationAttemptId = attempt.PublicationAttemptId,
                        PredecessorManifestSha256 = attempt.PredecessorManifestSha256
                    }
                    : null;
            }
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
