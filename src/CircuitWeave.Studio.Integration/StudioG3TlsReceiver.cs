using System.Buffers.Binary;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Receives one approved transaction on a caller-owned transport. Does not open a listener or grant publication authority.</summary>
public static class StudioG3TlsReceiver
{
    private static readonly SslApplicationProtocol Protocol = new("cw-g3-provision/1");

    public static async Task<StudioAppliedRunV1> ReceiveAsync(Stream transport,
        X509Certificate2 serverCertificate, string approvedClientLeafSha256,
        StudioG3AppliedPinSession.ExpectedContext expected,
        StudioAppliedRunPublication publication, TimeSpan timeout,
        CancellationToken sessionLifetime, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(serverCertificate);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(publication);
        expected.Validate();
        if (!serverCertificate.HasPrivateKey || approvedClientLeafSha256 is not { Length: 64 } ||
            !approvedClientLeafSha256.All(char.IsAsciiHexDigitLower) ||
            timeout <= TimeSpan.Zero || timeout > TimeSpan.FromSeconds(30))
            throw new ArgumentException("Invalid approved G3 receiver configuration.");
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(sessionLifetime, cancellationToken);
        lifetime.CancelAfter(timeout);
        CancellationToken token = lifetime.Token;
        using SslStream tls = new(transport, leaveInnerStreamOpen: false, (_, certificate, _, errors) =>
            errors == SslPolicyErrors.None && certificate is not null &&
            Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData())) == approvedClientLeafSha256);
        byte[] key = new byte[32];
        using CancellationTokenRegistration abort = token.Register(() => tls.Dispose());
        try
        {
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = serverCertificate,
                ClientCertificateRequired = true,
                EnabledSslProtocols = SslProtocols.Tls13,
                ApplicationProtocols = [Protocol],
                CertificateRevocationCheckMode = X509RevocationMode.Online
            }, token).ConfigureAwait(false);
            if (!tls.IsMutuallyAuthenticated || tls.SslProtocol != SslProtocols.Tls13 ||
                tls.NegotiatedApplicationProtocol != Protocol)
                throw new AuthenticationException("G3 transport did not negotiate the approved mutual TLS profile.");
            int contextLength = await ReadHeaderAsync(tls, "CW-G3-SESSION/1\n"u8.ToArray(), token).ConfigureAwait(false);
            await tls.ReadExactlyAsync(key, token).ConfigureAwait(false);
            byte[] context = new byte[contextLength];
            await tls.ReadExactlyAsync(context, token).ConfigureAwait(false);
            MatchContext(context, expected);
            using StudioG3AppliedPinSession session = new(key, expected, token);
            CryptographicOperations.ZeroMemory(key);
            byte[] magic = "CW-G3-PINS/1\n"u8.ToArray();
            int payloadLength = await ReadHeaderAsync(tls, magic, token).ConfigureAwait(false);
            byte[] frame = new byte[magic.Length + 4 + payloadLength + 32];
            magic.CopyTo(frame, 0);
            BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(magic.Length, 4), (uint)payloadLength);
            await tls.ReadExactlyAsync(frame.AsMemory(magic.Length + 4), token).ConfigureAwait(false);
            StudioAppliedRunV1 result = session.Consume(frame, publication, token);
            token.ThrowIfCancellationRequested();
            await tls.WriteAsync(new byte[] { 1 }, token).ConfigureAwait(false);
            await tls.FlushAsync(token).ConfigureAwait(false);
            // The parent closes its provisioning scope after the acknowledgement.
            byte[] trailing = new byte[1];
            if (await tls.ReadAsync(trailing, token).ConfigureAwait(false) != 0)
                throw new InvalidDataException("Unexpected data after the single G3 transaction.");
            await tls.ShutdownAsync().WaitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return result;
        }
        catch (Exception error) when (token.IsCancellationRequested &&
            error is IOException or ObjectDisposedException or AuthenticationException)
        {
            throw new OperationCanceledException("G3 transport session was cancelled or expired.", error, token);
        }
        finally
        {
            lifetime.Cancel();
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static async Task<int> ReadHeaderAsync(Stream stream, byte[] magic, CancellationToken token)
    {
        byte[] header = new byte[magic.Length + 4];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        if (!header.AsSpan(0, magic.Length).SequenceEqual(magic))
            throw new InvalidDataException("Invalid G3 transport magic.");
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(magic.Length));
        if (length is < 1 or > 16384) throw new InvalidDataException("G3 transport payload exceeds its bound.");
        return (int)length;
    }

    private static void MatchContext(byte[] bytes, StudioG3AppliedPinSession.ExpectedContext expected)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            JsonElement root = document.RootElement;
            Exact(root, ["challenge", "invocation", "attempt", "manifestSha256", "runtimeLockSha256",
                "supervisorApprovalSha256", "producerExecutableSha256", "producerImageSha256",
                "producerSourceSnapshotSha256", "requestPins"]);
            string[] names = ["challenge", "invocation", "attempt", "manifestSha256", "runtimeLockSha256",
                "supervisorApprovalSha256", "producerExecutableSha256", "producerImageSha256", "producerSourceSnapshotSha256"];
            string[] values = [expected.Challenge, expected.Invocation, expected.Attempt, expected.ManifestSha256,
                expected.RuntimeLockSha256, expected.SupervisorApprovalSha256, expected.ProducerExecutableSha256,
                expected.ProducerImageSha256, expected.ProducerSourceSnapshotSha256];
            for (int i = 0; i < names.Length; i++) Match(root, names[i], values[i]);
            JsonElement request = root.GetProperty("requestPins");
            string[] requestNames = ["requestSha256", "snapshotSha256", "producerImageSha256",
                "producerSourceSnapshotSha256", "semanticProfile", "sessionBytesSha256"];
            Exact(request, requestNames);
            StudioRunPolicyRequestPins pins = expected.RequestPins;
            string[] requestValues = [pins.RequestSha256, pins.SnapshotSha256, pins.ProducerImageSha256,
                pins.ProducerSourceSnapshotSha256, pins.SemanticProfile, pins.SessionBytesSha256];
            for (int i = 0; i < requestNames.Length; i++) Match(request, requestNames[i], requestValues[i]);
        }
        catch (JsonException error) { throw new InvalidDataException("Malformed G3 provisioning context.", error); }
    }

    private static void Exact(JsonElement element, string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(fields.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Unexpected G3 provisioning fields.");
    }

    private static void Match(JsonElement element, string name, string expected)
    {
        JsonElement value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || value.GetString() != expected)
            throw new InvalidDataException("G3 provisioning differs from the original session.");
    }
}
