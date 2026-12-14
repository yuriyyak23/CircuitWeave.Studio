using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public enum StudioCSharpHlsCaptureRequestForm { Scalar, ExplicitTransition, DirectPacked }

// All pins are supplied independently by the owner of the frozen request/capture,
// never populated from the receipt being checked. SnapshotSha256 is the HB domain.
public sealed record StudioCSharpHlsCaptureBindingExpectedV1(
    StudioCSharpHlsCaptureRequestForm RequestForm, string RunId, string CaptureSha256,
    string SnapshotSha256, string RequestSha256, string? ScalarRequestSha256,
    string CscLogSha256, string CompilerSha256, string ResponseSha256,
    string TargetInputReceiptSha256, string ProjectSha256, string Configuration,
    string TargetFramework, string SdkVersion, string BuildRunId, string NodeKey);

public sealed record StudioCSharpHlsCaptureBindingReceiptV1(
    string Schema, string RunId, string CaptureSha256, string SnapshotSha256,
    string RequestSha256, string? ScalarRequestSha256, string CscLogSha256,
    string CompilerSha256, string ResponseSha256, string TargetInputReceiptSha256,
    string ProjectSha256, string Configuration, string TargetFramework, string SdkVersion,
    string BuildRunId, string NodeKey, string ReceiptSha256);

public enum StudioCSharpHlsCaptureBindingStatus { NotEstablished, StructuralBindingMatched }

public sealed record StudioCSharpHlsCaptureBindingReadResultV1(
    StudioCSharpHlsCaptureBindingStatus Status, StudioCSharpHlsCaptureBindingReceiptV1? Receipt,
    string? ReceiptBytesSha256)
{
    public const string EvidenceBoundary = "Structural provenance only; compiler consumption, approval and qualification are not established.";
}

// Mirrors only the portable wire/digest boundary, not the compiler's semantic admission.
// HB CoreHlsSdkProjectCaptureAdapterV1 / Core CSharpHlsProduceCommand.Capture, v1.
public static class CSharpHlsCaptureBindingReceiptReaderV1
{
    public const string Schema = "hardwarebridge/csc-request-binding-receipt/v1";
    public const string SnapshotDomain = "hardwarebridge/core-hls-compilation-snapshot/v1";
    public const int MaximumReceiptBytes = 32 * 1024;
    private const int MaximumRequestBytes = 384 * 1024 * 1024;
    private const string WrapperSchema = "circuitweave.csharp-hls-transition-request/v1";
    private const string RequestPrefix = "circuitweave.csharp-hls-request/v";
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 2,
        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    // requestBytes must be the caller's frozen private bytes, not a path or a
    // mutable buffer shared with an external producer. Optional absence is not success.
    public static StudioCSharpHlsCaptureBindingReadResultV1 Read(
        ReadOnlySpan<byte> receiptBytes, string? expectedReceiptSha256,
        ReadOnlyMemory<byte> requestBytes, StudioCSharpHlsCaptureBindingExpectedV1 expected,
        bool required)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (receiptBytes.IsEmpty && expectedReceiptSha256 is null && !required)
            return new(StudioCSharpHlsCaptureBindingStatus.NotEstablished, null, null);
        if (receiptBytes.Length is < 1 or > MaximumReceiptBytes || !Digest(expectedReceiptSha256))
            throw new InvalidDataException("Capture binding receipt is missing, oversized or unpinned.");
        byte[] frozen = receiptBytes.ToArray();
        string externalSha = Sha(frozen);
        if (!string.Equals(externalSha, expectedReceiptSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Capture binding receipt external byte pin mismatch.");

        try
        {
            var r = JsonSerializer.Deserialize<StudioCSharpHlsCaptureBindingReceiptV1>(frozen, Wire)
                ?? throw new InvalidDataException("Capture binding receipt is empty.");
            if (r.Schema != Schema || r.RunId is not { Length: 32 } || !r.RunId.All(Uri.IsHexDigit) ||
                !Identity(r.BuildRunId, 128) || !Identity(r.NodeKey, 512) ||
                !Identity(r.Configuration, 64) || !Identity(r.TargetFramework, 128) || !Identity(r.SdkVersion, 64) ||
                !Digest(r.CaptureSha256) || !Digest(r.SnapshotSha256) || !Digest(r.RequestSha256) ||
                !Digest(r.CscLogSha256) || !Digest(r.CompilerSha256) || !Digest(r.ResponseSha256) ||
                !Digest(r.TargetInputReceiptSha256) || !Digest(r.ProjectSha256) || !Digest(r.ReceiptSha256) ||
                (r.ScalarRequestSha256 is not null && !Digest(r.ScalarRequestSha256)))
                throw new InvalidDataException("Capture binding receipt schema or identity is invalid.");

            // Default serializer (PascalCase, explicit null, declaration order):
            // this is the HB ReceiptContent digest, not a hash of the camelCase wire.
            string contentSha = Sha(JsonSerializer.SerializeToUtf8Bytes(new
            {
                r.Schema, r.RunId, r.CaptureSha256, r.SnapshotSha256, r.RequestSha256, r.ScalarRequestSha256,
                r.CscLogSha256, r.CompilerSha256, r.ResponseSha256, r.TargetInputReceiptSha256, r.ProjectSha256,
                r.Configuration, r.TargetFramework, r.SdkVersion, r.BuildRunId, r.NodeKey
            }));
            if (r.ReceiptSha256 != contentSha)
                throw new InvalidDataException("Capture binding receipt content digest mismatch.");
            if (r.RunId != expected.RunId || r.CaptureSha256 != expected.CaptureSha256 ||
                r.SnapshotSha256 != expected.SnapshotSha256 || r.RequestSha256 != expected.RequestSha256 ||
                r.ScalarRequestSha256 != expected.ScalarRequestSha256 || r.CscLogSha256 != expected.CscLogSha256 ||
                r.CompilerSha256 != expected.CompilerSha256 || r.ResponseSha256 != expected.ResponseSha256 ||
                r.TargetInputReceiptSha256 != expected.TargetInputReceiptSha256 || r.ProjectSha256 != expected.ProjectSha256 ||
                r.Configuration != expected.Configuration || r.TargetFramework != expected.TargetFramework ||
                r.SdkVersion != expected.SdkVersion || r.BuildRunId != expected.BuildRunId || r.NodeKey != expected.NodeKey)
                throw new InvalidDataException("Capture binding receipt differs from the independently pinned run context.");

            VerifyRequest(requestBytes, expected);
            return new(StudioCSharpHlsCaptureBindingStatus.StructuralBindingMatched, r, externalSha);
        }
        catch (JsonException ex) { throw new InvalidDataException("Malformed capture binding receipt or request JSON.", ex); }
        catch (InvalidOperationException ex) { throw new InvalidDataException("Malformed capture binding request shape.", ex); }
        catch (KeyNotFoundException ex) { throw new InvalidDataException("Missing capture binding request field.", ex); }
    }

    private static void VerifyRequest(ReadOnlyMemory<byte> bytes, StudioCSharpHlsCaptureBindingExpectedV1 expected)
    {
        if (bytes.Length is < 1 or > MaximumRequestBytes || Sha(bytes.Span) != expected.RequestSha256)
            throw new InvalidDataException("Frozen request byte pin mismatch.");
        if (!Enum.IsDefined(expected.RequestForm))
            throw new InvalidDataException("Unknown capture binding request form.");
        bool wrapper = expected.RequestForm == StudioCSharpHlsCaptureRequestForm.ExplicitTransition;
        if (wrapper != (expected.ScalarRequestSha256 is not null))
            throw new InvalidDataException("Scalar inner pin is permitted only on explicit transition wrappers.");

        ReadOnlyMemory<byte> inner = wrapper ? ExtractScalar(bytes, expected.ScalarRequestSha256!) : bytes;
        using JsonDocument doc = JsonDocument.Parse(inner, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        JsonElement root = doc.RootElement;
        string schema = Text(root, "schemaVersion"), profile = Text(root, "profileId");
        // Capture identity starts at request v10. This is only a digest/profile
        // cross-check, not an extension of the legacy execution version gate.
        if (!schema.StartsWith(RequestPrefix, StringComparison.Ordinal) ||
            !int.TryParse(schema.AsSpan(RequestPrefix.Length), out int version) || version is < 10 or > 17 ||
            schema != RequestPrefix + version.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
            profile != (expected.RequestForm == StudioCSharpHlsCaptureRequestForm.DirectPacked
                ? "hwp-packed-transition-v1" : "hwp-scalar-v1"))
            throw new InvalidDataException("Capture binding request schema/profile mismatch.");
        JsonElement snapshot = root.GetProperty("snapshot");
        if (Text(root, "captureSha256") != expected.CaptureSha256 || Text(root, "configuration") != expected.Configuration ||
            Text(snapshot, "projectSha256") != expected.ProjectSha256 || Text(snapshot, "targetFramework") != expected.TargetFramework)
            throw new InvalidDataException("Capture binding request project/configuration/TFM mismatch.");
        var toolchain = root.GetProperty("toolchain").Deserialize<Toolchain>(Wire)
            ?? throw new InvalidDataException("Capture binding request toolchain is missing.");
        var sourceIdentity = root.GetProperty("sourceIdentity").Deserialize<SourceIdentity>(Wire)
            ?? throw new InvalidDataException("Capture binding request source identity is missing.");
        if (toolchain.SdkVersion != expected.SdkVersion || !Identity(toolchain.LanguageVersion, 64) ||
            !Identity(toolchain.RoslynVersion, 64) || !Identity(toolchain.BackendId, 64) ||
            !Identity(sourceIdentity.Repository, 512) || sourceIdentity.Commit is not { Length: 40 } ||
            !sourceIdentity.Commit.All(Uri.IsHexDigit) ||
            (toolchain.CirctExecutablePath is null) != (toolchain.CirctExecutableSha256 is null) ||
            (toolchain.CirctExecutableSha256 is not null && !Digest(toolchain.CirctExecutableSha256)))
            throw new InvalidDataException("Capture binding request toolchain/source identity mismatch.");

        // Match HB snapshot and Core's independent check without serializing an
        // additional potentially large byte array. Default typed properties are PascalCase.
        using var sha = SHA256.Create();
        using var sink = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
        JsonSerializer.Serialize(sink, new
        {
            domain = SnapshotDomain, schema, profile, configuration = expected.Configuration,
            captureSha256 = expected.CaptureSha256, projectSha256 = expected.ProjectSha256,
            snapshot, toolchain, sourceIdentity
        });
        sink.FlushFinalBlock();
        if (Convert.ToHexStringLower(sha.Hash!) != expected.SnapshotSha256)
            throw new InvalidDataException("Capture binding HB snapshot digest mismatch.");
    }

    private static ReadOnlyMemory<byte> ExtractScalar(ReadOnlyMemory<byte> bytes, string pin)
    {
        var reader = new Utf8JsonReader(bytes.Span, new JsonReaderOptions { MaxDepth = 17 });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject ||
            !Next(ref reader, "schemaVersion") || reader.TokenType != JsonTokenType.String ||
            !reader.ValueTextEquals(WrapperSchema) || !Next(ref reader, "transition") ||
            reader.TokenType != JsonTokenType.StartObject)
            throw new InvalidDataException("Malformed explicit transition envelope.");
        long contractStart = reader.TokenStartIndex;
        reader.Skip();
        if (reader.BytesConsumed - contractStart > 16 * 1024 ||
            !Next(ref reader, "requestSha256") || reader.TokenType != JsonTokenType.String ||
            !reader.ValueTextEquals(pin) || !Next(ref reader, "request") ||
            reader.TokenType != JsonTokenType.StartObject)
            throw new InvalidDataException("Explicit transition contract or scalar pin mismatch.");
        int start = checked((int)reader.TokenStartIndex);
        reader.Skip();
        int length = checked((int)reader.BytesConsumed - start);
        if (!reader.Read() || reader.TokenType != JsonTokenType.EndObject || reader.Read())
            throw new InvalidDataException("Unexpected explicit transition envelope fields.");
        ReadOnlyMemory<byte> inner = bytes.Slice(start, length);
        if (Sha(inner.Span) != pin)
            throw new InvalidDataException("Explicit transition inner request byte pin mismatch.");
        return inner;
    }

    private static bool Next(ref Utf8JsonReader reader, string name) =>
        reader.Read() && reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals(name) && reader.Read();
    private static string Text(JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? throw new InvalidDataException("Null capture binding field: " + name);
    private static bool Identity(string? value, int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Sha(ReadOnlySpan<byte> value) => Convert.ToHexStringLower(SHA256.HashData(value));

    // Exact upstream declaration order; optional toolchain members are serialized
    // as null by the default serializer in the HB snapshot digest.
    private sealed record Toolchain(string SdkVersion, string LanguageVersion, string RoslynVersion,
        string BackendId = "circt", string? CirctExecutablePath = null, string? CirctExecutableSha256 = null);
    private sealed record SourceIdentity(string Repository, string Commit);
}
