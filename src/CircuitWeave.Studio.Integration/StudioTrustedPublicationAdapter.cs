using System.Security.Cryptography;

namespace CircuitWeave.Studio.Integration;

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
    private readonly object _claimGate = new();
    private Guid? _acceptedClaim;

    public enum RefusalReason
    {
        DeliveryUnavailable,
        Expired,
        DuplicateClaim,
        PinMismatch,
        ReaderRejected,
        ConsumerRejected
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

    public async Task<StudioAppliedRunV2> AcceptAsync(CancellationToken token = default)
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
        token.ThrowIfCancellationRequested();
        if (delivery.ExpectedContext.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw new RefusedException(RefusalReason.Expired, "The Host lease deadline has elapsed.");
        lock (_claimGate)
        {
            if (_acceptedClaim == delivery.ExpectedContext.ClaimId)
                throw new RefusedException(RefusalReason.DuplicateClaim, "The publication claim was already consumed.");
        }
        if (!CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV2(
                delivery.Documents, delivery.WorkspaceManifestSha256,
                delivery.ExpectedContext, token, out StudioAppliedRunV2? applied) || applied is null)
            throw new RefusedException(RefusalReason.ReaderRejected,
                "Studio rejected the applied-run/v2 documents or ExpectedContext.");

        byte[] manifest = delivery.Documents.Manifest.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(manifest)) != delivery.ExpectedContext.Documents.Manifest)
            throw new RefusedException(RefusalReason.PinMismatch,
                "Applied-run manifest bytes changed during Studio admission.");

        token.ThrowIfCancellationRequested();
        lock (_claimGate)
        {
            if (_acceptedClaim is not null)
                throw new RefusedException(RefusalReason.DuplicateClaim, "A publication claim is already accepted.");
            _acceptedClaim = delivery.ExpectedContext.ClaimId;
        }
        try { _accept(applied); }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException)
        {
            throw new RefusedException(RefusalReason.ConsumerRejected,
                "The accepted publication consumer rejected the reader result.", error);
        }
        return applied;
    }
}




