using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>One-use reader for a protected Core G3 applied-pin handoff session.</summary>
public sealed class StudioG3AppliedPinSession : IDisposable
{
    private static readonly byte[] Magic = "CW-G3-PINS/1\n"u8.ToArray();
    private readonly object gate = new();
    private readonly CancellationToken sessionLifetime;
    private byte[]? key;
    private readonly ExpectedContext expected;
    private int consumed;

    public StudioG3AppliedPinSession(ReadOnlySpan<byte> key, ExpectedContext expected,
        CancellationToken sessionLifetime)
    {
        if (key.Length != 32) throw new ArgumentException("A 32-byte session key is required.", nameof(key));
        this.expected = expected ?? throw new ArgumentNullException(nameof(expected));
        expected.Validate();
        this.sessionLifetime = sessionLifetime;
        this.key = key.ToArray();
    }

    public sealed record ExpectedContext(string Challenge, string Invocation, string Attempt, string ManifestSha256,
        string RuntimeLockSha256, string SupervisorApprovalSha256, string ProducerExecutableSha256,
        string ProducerImageSha256, string ProducerSourceSnapshotSha256, StudioRunPolicyRequestPins RequestPins)
    {
        internal void Validate()
        {
            ArgumentNullException.ThrowIfNull(RequestPins);
            foreach (string value in new[] { Challenge, ManifestSha256, RuntimeLockSha256, SupervisorApprovalSha256,
                         ProducerExecutableSha256, ProducerImageSha256, ProducerSourceSnapshotSha256,
                         RequestPins.RequestSha256, RequestPins.SnapshotSha256, RequestPins.ProducerImageSha256,
                         RequestPins.ProducerSourceSnapshotSha256, RequestPins.SessionBytesSha256 })
                if (!LowerDigest(value)) throw new ArgumentException("Invalid expected SHA-256 pin.");
            if (string.IsNullOrEmpty(RequestPins.SemanticProfile) || RequestPins.SemanticProfile.Length > 256 ||
                ProducerImageSha256 != RequestPins.ProducerImageSha256 ||
                ProducerSourceSnapshotSha256 != RequestPins.ProducerSourceSnapshotSha256)
                throw new ArgumentException("Invalid expected producer or semantic identity.");
            if (!Guid.TryParseExact(Invocation, "D", out Guid invocation) || invocation == Guid.Empty ||
                invocation.ToString("D") != Invocation ||
                !Guid.TryParseExact(Attempt, "D", out Guid attempt) || attempt == Guid.Empty ||
                attempt.ToString("D") != Attempt)
                throw new ArgumentException("Invalid expected invocation or attempt.");
        }
    }

    public StudioAppliedRunV1 Consume(ReadOnlyMemory<byte> frame, StudioAppliedRunPublication publication,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(publication);
        cancellationToken.ThrowIfCancellationRequested();
        sessionLifetime.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (key is null || Interlocked.Exchange(ref consumed, 1) != 0)
                throw new InvalidDataException("G3 applied-pin session is closed or consumed.");
        }

        try
        {
            if (frame.Length < Magic.Length + sizeof(uint) + 1 + 32 ||
                frame.Length > Magic.Length + sizeof(uint) + 16384 + 32)
                throw new InvalidDataException("G3 frame exceeds its bound.");
            byte[] frozenFrame = frame.ToArray();
            ReadOnlySpan<byte> bytes = frozenFrame;
            int header = Magic.Length + sizeof(uint);
            if (bytes.Length < header + 1 + 32 || !bytes[..Magic.Length].SequenceEqual(Magic))
                throw new InvalidDataException("Invalid G3 frame header.");
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(Magic.Length, sizeof(uint)));
            if (length is < 1 or > 16384 || bytes.Length != header + (int)length + 32)
                throw new InvalidDataException("Invalid G3 frame length.");
            cancellationToken.ThrowIfCancellationRequested();
            sessionLifetime.ThrowIfCancellationRequested();

            byte[] localKey;
            lock (gate) localKey = key?.ToArray() ?? throw new InvalidDataException("G3 session is closed.");
            try
            {
                byte[] tag = HMACSHA256.HashData(localKey, bytes[..(header + (int)length)]);
                if (!CryptographicOperations.FixedTimeEquals(tag, bytes[(header + (int)length)..]))
                    throw new InvalidDataException("G3 frame authentication failed.");
            }
            finally { CryptographicOperations.ZeroMemory(localKey); }
            cancellationToken.ThrowIfCancellationRequested();
            sessionLifetime.ThrowIfCancellationRequested();

            using JsonDocument doc = JsonDocument.Parse(bytes.Slice(header, (int)length).ToArray(),
                new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            JsonElement root = doc.RootElement;
            Exact(root, "challenge manifestSha256 runtimeLockSha256 supervisorApprovalSha256 producerExecutableSha256 producerImageSha256 producerSourceSnapshotSha256 envelopeSha256 schema invocation attempt requestPins appliedPins");
            Eq(root, "schema", "circuitweave.g3-applied-pin-handoff/v1");
            Eq(root, "challenge", expected.Challenge);
            Eq(root, "invocation", expected.Invocation);
            Eq(root, "attempt", expected.Attempt);
            Eq(root, "manifestSha256", expected.ManifestSha256);
            Eq(root, "runtimeLockSha256", expected.RuntimeLockSha256);
            Eq(root, "supervisorApprovalSha256", expected.SupervisorApprovalSha256);
            Eq(root, "producerExecutableSha256", expected.ProducerExecutableSha256);
            Eq(root, "producerImageSha256", expected.ProducerImageSha256);
            Eq(root, "producerSourceSnapshotSha256", expected.ProducerSourceSnapshotSha256);

            JsonElement request = root.GetProperty("requestPins");
            Exact(request, "requestSha256 snapshotSha256 producerImageSha256 producerSourceSnapshotSha256 semanticProfile sessionBytesSha256");
            StudioRunPolicyRequestPins actualRequest = new(Text(request, "requestSha256"), Text(request, "snapshotSha256"),
                Text(request, "producerImageSha256"), Text(request, "producerSourceSnapshotSha256"),
                Text(request, "semanticProfile"), Text(request, "sessionBytesSha256"));
            if (actualRequest != expected.RequestPins) throw new InvalidDataException("G3 request pins differ from the original session.");
            foreach (string digest in new[] { actualRequest.RequestSha256, actualRequest.SnapshotSha256,
                         actualRequest.ProducerImageSha256, actualRequest.ProducerSourceSnapshotSha256,
                         actualRequest.SessionBytesSha256 })
                if (!LowerDigest(digest)) throw new InvalidDataException("Invalid G3 request digest.");
            if (actualRequest.SemanticProfile.Length is < 1 or > 256 ||
                actualRequest.ProducerImageSha256 != expected.ProducerImageSha256 ||
                actualRequest.ProducerSourceSnapshotSha256 != expected.ProducerSourceSnapshotSha256)
                throw new InvalidDataException("Invalid G3 request identity.");

            JsonElement applied = root.GetProperty("appliedPins");
            Exact(applied, "runId producerId semanticProfile mode requestSha256 snapshotSha256 sessionSha256 isolationReceiptSha256 compilationSha256 inventorySha256 designSetSha256 sessionLockSha256 independentDecisionSha256 policySha256 resultSha256");
            if (!Enum.TryParse(Text(applied, "mode"), false, out StudioCSharpHlsValidationMode mode) ||
                !Enum.IsDefined(mode) ||
                mode.ToString() != Text(applied, "mode"))
                throw new InvalidDataException("Invalid G3 mode.");
            StudioAppliedRunPinsV1 pins = new(Text(applied, "runId"), Text(applied, "producerId"),
                Text(applied, "semanticProfile"), mode, Text(applied, "requestSha256"), Text(applied, "snapshotSha256"),
                Text(applied, "sessionSha256"), Text(applied, "isolationReceiptSha256"), Text(applied, "compilationSha256"),
                Text(applied, "inventorySha256"), Text(applied, "designSetSha256"), NullableText(applied, "sessionLockSha256"),
                NullableText(applied, "independentDecisionSha256"), Text(applied, "policySha256"), Text(applied, "resultSha256"));
            foreach (string identity in new[] { pins.RunId, pins.ProducerId, pins.SemanticProfile })
                if (identity.Length is < 1 or > 256) throw new InvalidDataException("Invalid G3 applied identity.");
            foreach (string? digest in new[] { pins.RequestSha256, pins.SnapshotSha256, pins.SessionSha256,
                         pins.IsolationReceiptSha256, pins.CompilationSha256, pins.InventorySha256, pins.DesignSetSha256,
                         pins.SessionLockSha256, pins.IndependentDecisionSha256, pins.PolicySha256, pins.ResultSha256 })
                if (digest is not null && !LowerDigest(digest)) throw new InvalidDataException("Invalid G3 applied digest.");
            if (pins.SemanticProfile != actualRequest.SemanticProfile ||
                pins.RequestSha256 != actualRequest.RequestSha256 || pins.SnapshotSha256 != actualRequest.SnapshotSha256 ||
                pins.SessionSha256 != actualRequest.SessionBytesSha256 ||
                mode != StudioCSharpHlsValidationMode.Prototype && pins.SessionLockSha256 is null ||
                mode == StudioCSharpHlsValidationMode.Qualification && pins.IndependentDecisionSha256 is null)
                throw new InvalidDataException("G3 policy pins do not satisfy the requested mode.");
            cancellationToken.ThrowIfCancellationRequested();
            sessionLifetime.ThrowIfCancellationRequested();
            if (!publication.TryRead(Text(root, "envelopeSha256"), actualRequest, pins, out StudioAppliedRunV1? result) ||
                result is null) throw new InvalidDataException("G3 applied-run does not match the admitted publication.");
            cancellationToken.ThrowIfCancellationRequested();
            lock (gate)
            {
                if (key is null) throw new InvalidDataException("G3 session closed before disclosure.");
                sessionLifetime.ThrowIfCancellationRequested();
                cancellationToken.ThrowIfCancellationRequested();
                return result;
            }
        }
        catch (JsonException error) { throw new InvalidDataException("Malformed G3 JSON.", error); }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (key is not null) CryptographicOperations.ZeroMemory(key);
            key = null;
        }
    }

    private static bool LowerDigest(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitLower);
    private static void Exact(JsonElement element, string fields)
    {
        string[] expected = fields.Split(' ');
        if (element.ValueKind != JsonValueKind.Object ||
            !element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(expected.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Unexpected G3 object fields.");
    }
    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()! : throw new InvalidDataException("Invalid G3 string field " + name);
    private static string? NullableText(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value)) throw new InvalidDataException("Missing G3 field " + name);
        return value.ValueKind == JsonValueKind.Null ? null :
            value.ValueKind == JsonValueKind.String ? value.GetString() : throw new InvalidDataException("Invalid G3 field " + name);
    }
    private static void Eq(JsonElement element, string name, string expected) {
        if (Text(element, name) != expected) throw new InvalidDataException("G3 identity mismatch " + name);
    }
}
