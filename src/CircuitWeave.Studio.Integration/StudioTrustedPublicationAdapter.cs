using System.Security.Cryptography;

namespace CircuitWeave.Studio.Integration;

/// <summary>Receives a validated applied-run publication from trusted Host delivery.</summary>
public interface IAcceptedPublicationConsumer
{
    void Accept(StudioAppliedRunV2 publication);
}

/// <summary>Consumer-side adapter for a trusted Host delivery. The Host owns the
/// HB call and CAS. This adapter validates the owned draft 1 bytes before exposing
/// an accepted Studio session.</summary>
public sealed class StudioTrustedPublicationAdapter
{
    public delegate Task<TrustedPublicationDelivery?> TrustedDelivery(CancellationToken token);

    public sealed record TrustedPublicationDelivery(
        StudioAppliedRunV2Documents Documents,
        string WorkspaceManifestSha256,
        StudioAppliedRunV2ExpectedContext ExpectedContext);

    private readonly TrustedDelivery _delivery;
    private readonly Action<StudioAppliedRunV2> _accept;
    private readonly Action? _revalidateHost;
    private readonly object _claimGate = new();
    private Guid? _acceptedClaim;

    public enum RefusalReason
    {
        DeliveryUnavailable,
        Expired,
        DuplicateClaim,
        PinMismatch,
        ReaderRejected,
        ConsumerRejected,
        LeaseRevoked
    }

    public sealed class RefusedException(RefusalReason reason, string message, Exception? inner = null)
        : InvalidOperationException($"CWHLS2010 · applied-run/v2 · {reason} · {message}", inner)
    {
        public RefusalReason Reason { get; } = reason;
    }

    public StudioTrustedPublicationAdapter(TrustedDelivery delivery,
        Action<StudioAppliedRunV2> accept)
    {
        _delivery = delivery ?? throw new ArgumentNullException(nameof(delivery));
        _accept = accept ?? throw new ArgumentNullException(nameof(accept));
    }

    public StudioTrustedPublicationAdapter(TrustedDelivery delivery,
        IAcceptedPublicationConsumer consumer, Action revalidateHost)
    {
        _delivery = delivery ?? throw new ArgumentNullException(nameof(delivery));
        ArgumentNullException.ThrowIfNull(consumer);
        _accept = consumer.Accept;
        _revalidateHost = revalidateHost ?? throw new ArgumentNullException(nameof(revalidateHost));
    }

    public Task<StudioAppliedRunV2> AcceptAsync(CancellationToken token = default) => AcceptCoreAsync(_revalidateHost, token);

    /// <summary>Holds the loader-admitted workspace through the typed Host delivery.</summary>
    public async Task<StudioAppliedRunV2> AcceptWorkspaceAsync(StudioWorkspaceSession session, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_revalidateHost is null)
            throw new InvalidOperationException("Workspace acceptance requires a bound Host lease.");
        using var lease = await StudioPublicationFiles.HoldAsync(session, token).ConfigureAwait(false);
        return await AcceptCoreAsync(_revalidateHost, token, session).ConfigureAwait(false);
    }

    /// <summary>Revalidates the original Host lease immediately before consuming the claim.</summary>
    public Task<StudioAppliedRunV2> AcceptAsync(Action revalidateHost, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(revalidateHost);
        return AcceptCoreAsync(_revalidateHost ?? revalidateHost, token);
    }

    /// <summary>Delivers the exact held workspace to an owning consumer. The owner calls
    /// the supplied action at its commit boundary to revalidate and notify the typed consumer.</summary>
    public async Task<StudioAppliedRunV2> AcceptWorkspaceAsync(StudioWorkspaceSession session,
        Func<StudioWorkspaceSession, StudioAppliedRunV2, Action, CancellationToken, Task> acceptWorkspace,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(acceptWorkspace);
        if (_revalidateHost is null)
            throw new InvalidOperationException("Workspace acceptance requires a bound Host lease.");
        using var lease = await StudioPublicationFiles.HoldAsync(session, token).ConfigureAwait(false);
        return await AcceptCoreAsync(_revalidateHost, token, session, acceptWorkspace).ConfigureAwait(false);
    }

    private async Task<StudioAppliedRunV2> AcceptCoreAsync(Action? revalidateHost, CancellationToken token,
        StudioWorkspaceSession? workspace = null,
        Func<StudioWorkspaceSession, StudioAppliedRunV2, Action, CancellationToken, Task>? acceptWorkspace = null)
    {
        token.ThrowIfCancellationRequested();
        TrustedPublicationDelivery? delivered;
        try
        {
            delivered = await _delivery(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException)
        {
            throw new RefusedException(RefusalReason.DeliveryUnavailable, "Trusted Host delivery was unavailable.", error);
        }
        TrustedPublicationDelivery delivery = delivered ??
            throw new RefusedException(RefusalReason.DeliveryUnavailable, "Trusted Host delivery was unavailable.");
        if (workspace is not null && !string.Equals(workspace.ProjectManifestSha256,
            delivery.ExpectedContext.WorkspaceManifestSha256, StringComparison.OrdinalIgnoreCase))
            throw new RefusedException(RefusalReason.PinMismatch, "The loaded workspace differs from the original Host publication.");
        token.ThrowIfCancellationRequested();
        if (delivery.ExpectedContext.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw new RefusedException(RefusalReason.Expired, "The Host lease deadline has elapsed.");
        lock (_claimGate)
        {
            if (_acceptedClaim == delivery.ExpectedContext.ClaimId)
                throw new RefusedException(RefusalReason.DuplicateClaim, "The publication claim was already consumed.");
        }
        bool readerAccepted = CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV2(
                delivery.Documents, delivery.WorkspaceManifestSha256,
                delivery.ExpectedContext, token, out StudioAppliedRunV2? applied);
        token.ThrowIfCancellationRequested();
        if (delivery.ExpectedContext.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw new RefusedException(RefusalReason.Expired, "The Host lease deadline has elapsed.");
        if (!readerAccepted || applied is null)
            throw new RefusedException(RefusalReason.ReaderRejected,
                "Studio rejected the applied-run/v2 documents or ExpectedContext.");

        byte[] manifest = delivery.Documents.Manifest.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(manifest)) != delivery.ExpectedContext.Documents.Manifest)
            throw new RefusedException(RefusalReason.PinMismatch,
                "Applied-run manifest bytes changed during Studio admission.");

        void RequireLiveHost()
        {
            try { revalidateHost?.Invoke(); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException or OperationCanceledException)
            {
                throw new RefusedException(RefusalReason.LeaseRevoked, "The original Host lease could not be revalidated.", error);
            }
        }
        RequireLiveHost();
        lock (_claimGate)
        {
            token.ThrowIfCancellationRequested();
            if (delivery.ExpectedContext.DeadlineUtc <= DateTimeOffset.UtcNow)
                throw new RefusedException(RefusalReason.Expired, "The Host lease deadline has elapsed.");
            if (_acceptedClaim is not null)
                throw new RefusedException(RefusalReason.DuplicateClaim, "A publication claim is already accepted.");
            _acceptedClaim = delivery.ExpectedContext.ClaimId;
        }
        try
        {
            if (acceptWorkspace is null)
            {
                _accept(applied);
            }
            else
            {
                object commitGate = new();
                bool closed = false;
                bool invoked = false;
                bool completed = false;
                void AcceptForCommit()
                {
                    lock (commitGate)
                    {
                        if (closed)
                            throw new RefusedException(RefusalReason.DeliveryUnavailable, "Workspace delivery has ended.");
                        if (invoked)
                            throw new RefusedException(RefusalReason.DuplicateClaim, "The workspace claim was already consumed.");
                        token.ThrowIfCancellationRequested();
                        // Monitor locks are reentrant. Consume the action before invoking Host code.
                        invoked = true;
                        RequireLiveHost();
                        token.ThrowIfCancellationRequested();
                        if (delivery.ExpectedContext.DeadlineUtc <= DateTimeOffset.UtcNow)
                            throw new RefusedException(RefusalReason.Expired, "The Host lease deadline has elapsed.");
                        _accept(applied);
                        completed = true;
                    }
                }

                try { await acceptWorkspace(workspace!, applied, AcceptForCommit, token).ConfigureAwait(false); }
                finally
                {
                    lock (commitGate) closed = true;
                }
                if (!completed)
                    throw new RefusedException(RefusalReason.ConsumerRejected,
                        "Workspace owner did not consume the original Host claim.");
            }
        }
        catch (RefusedException) { throw; }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException)
        {
            throw new RefusedException(RefusalReason.ConsumerRejected,
                "The accepted publication consumer rejected the reader result.", error);
        }
        return applied;
    }
}




