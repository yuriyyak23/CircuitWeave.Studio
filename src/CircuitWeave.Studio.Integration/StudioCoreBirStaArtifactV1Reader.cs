using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Typed refusal returned while the Core BIR/STA artifact is unavailable or invalid.</summary>
public enum StudioCoreBirStaRefusalCode
{
    MissingArtifact,
    InvalidUtf8,
    MalformedArtifact,
    UnsupportedSchema,
    AttemptMismatch,
    PinMismatch,
    SourceDiagnosticsPresent,
    SemanticMismatch,
    UnsupportedStatus
}

/// <summary>Bounded source diagnostic carried by a draft Core semantic artifact.</summary>
public sealed record StudioCoreBirStaSourceDiagnostic(
    string Code, string Severity, string Message, string SourcePath, int Start, int Length);

/// <summary>
/// Host-owned pins and expected observations for one exact Core BIR/STA attempt. The draft
/// reader does not derive these values from the artifact.
/// </summary>
public sealed record StudioCoreBirStaExpectedContext(
    Guid InvocationId,
    Guid AttemptId,
    string ArtifactSha256,
    string SourcePath,
    string SourceSha256,
    string SelectedMethodDocumentationId,
    string SemanticSnapshotSha256,
    ushort ProgramCounter,
    byte Accumulator,
    ushort ImmediateLowAddress,
    ushort ImmediateHighAddress,
    ushort StoreAddress,
    ushort NextProgramCounter,
    int Cycles);

/// <summary>Accepted draft STA observation. It carries no publication or execution authority.</summary>
public sealed record StudioCoreBirStaArtifactV1(
    Guid InvocationId,
    Guid AttemptId,
    string SourcePath,
    string SourceSha256,
    string SelectedMethodDocumentationId,
    string SemanticSnapshotSha256,
    ushort ProgramCounter,
    byte Accumulator,
    ushort NextProgramCounter,
    int Cycles,
    IReadOnlyList<(ushort Address, byte Value)> Reads,
    (ushort Address, byte Value) Write,
    IReadOnlyList<StudioCoreBirStaSourceDiagnostic> Diagnostics)
{
    public const string Status = "CandidateOnly";
    public const string Admission = "NotRun";
    public const string Publication = "NotRun";
}

/// <summary>Result of a bounded read of the draft Core BIR/STA artifact.</summary>
public sealed record StudioCoreBirStaReadResult(
    StudioCoreBirStaArtifactV1? Artifact,
    StudioCoreBirStaRefusalCode? Refusal,
    string? Diagnostic,
    IReadOnlyList<StudioCoreBirStaSourceDiagnostic> SourceDiagnostics)
{
    public bool Accepted => Artifact is not null && Refusal is null;
    public bool CapabilityAvailable => false;
}

/// <summary>
/// Reader readiness for the bounded Core FG-02/04 STA artifact. This is a draft reader only.
/// It validates raw identity, same-attempt pins, the ordered two-read/one-write observation and
/// source diagnostics. It never activates a producer, publishes a capability or opens a path.
/// </summary>
public static class StudioCoreBirStaArtifactV1Reader
{
    public const string Schema = "circuitweave.core-bir-sta/v1-draft";
    public const string Kind = "core-bir-sta";
    public const int MaximumArtifactBytes = 256 * 1024;
    public const int MaximumDiagnostics = 128;
    public const int MaximumTextBytes = 4096;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static StudioCoreBirStaReadResult Read(
        ReadOnlyMemory<byte> artifact, StudioCoreBirStaExpectedContext expected,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(expected);
        token.ThrowIfCancellationRequested();
        IReadOnlyList<StudioCoreBirStaSourceDiagnostic> diagnostics = [];
        try
        {
            if (artifact.IsEmpty)
                return Refuse(StudioCoreBirStaRefusalCode.MissingArtifact, "Core BIR/STA artifact is absent.");
            if (artifact.Length > MaximumArtifactBytes)
                return Refuse(StudioCoreBirStaRefusalCode.MalformedArtifact, "Core BIR/STA artifact exceeds the bounded reader limit.");
            if (!ValidExpected(expected))
                return Refuse(StudioCoreBirStaRefusalCode.PinMismatch, "Expected Core BIR/STA pins are malformed.");

            // Hash and decode the same snapshot even when the Host reuses its buffer.
            byte[] snapshot = artifact.ToArray();
            string actualSha = Convert.ToHexString(SHA256.HashData(snapshot));
            if (!actualSha.Equals(expected.ArtifactSha256, StringComparison.OrdinalIgnoreCase))
                return Refuse(StudioCoreBirStaRefusalCode.PinMismatch, "Core BIR/STA artifact SHA-256 differs from the expected pin.");

            string json;
            try { json = StrictUtf8.GetString(snapshot); }
            catch (DecoderFallbackException)
            { return Refuse(StudioCoreBirStaRefusalCode.InvalidUtf8, "Core BIR/STA artifact is not strict UTF-8."); }

            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 16,
                AllowDuplicateProperties = false,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false
            });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Refuse(StudioCoreBirStaRefusalCode.MalformedArtifact, "Core BIR/STA artifact root is not an object.");
            Require(root, "schema", "kind", "status", "invocationId", "attemptId", "source",
                "semanticSnapshotSha256", "bir", "diagnostics");
            if (Text(root, "schema") != Schema || Text(root, "kind") != Kind)
                return Refuse(StudioCoreBirStaRefusalCode.UnsupportedSchema, "Core BIR/STA artifact schema or kind is unsupported.");
            if (Text(root, "status") != StudioCoreBirStaArtifactV1.Status)
                return Refuse(StudioCoreBirStaRefusalCode.UnsupportedStatus, "Core BIR/STA artifact is not CandidateOnly.");
            if (Guid(root, "invocationId") != expected.InvocationId || Guid(root, "attemptId") != expected.AttemptId)
                return Refuse(StudioCoreBirStaRefusalCode.AttemptMismatch, "Core BIR/STA artifact belongs to another invocation or attempt.");
            if (Text(root, "semanticSnapshotSha256") != expected.SemanticSnapshotSha256)
                return Refuse(StudioCoreBirStaRefusalCode.PinMismatch, "Core semantic snapshot pin differs from the expected context.");

            JsonElement source = root.GetProperty("source");
            Require(source, "path", "sha256", "selectedMethodDocumentationId");
            if (Text(source, "path") != expected.SourcePath ||
                !Text(source, "sha256").Equals(expected.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                Text(source, "selectedMethodDocumentationId") != expected.SelectedMethodDocumentationId)
                return Refuse(StudioCoreBirStaRefusalCode.PinMismatch, "Core source or selected-symbol pin differs from the expected context.");

            diagnostics = Array.AsReadOnly(ReadDiagnostics(root.GetProperty("diagnostics"), expected.SourcePath));
            if (diagnostics.Any(d => d.Severity.Equals("error", StringComparison.OrdinalIgnoreCase)))
                return new(null, StudioCoreBirStaRefusalCode.SourceDiagnosticsPresent,
                    "Core source diagnostics contain an error.", diagnostics);

            JsonElement bir = root.GetProperty("bir");
            Require(bir, "profile", "programCounter", "accumulator", "nextProgramCounter", "cycles", "reads", "write");
            if (Text(bir, "profile") != "fg02-sta-v1")
                return Refuse(StudioCoreBirStaRefusalCode.UnsupportedSchema, "Core BIR profile is unsupported.", diagnostics);
            ushort pc = UShort(bir, "programCounter");
            byte accumulator = Byte(bir, "accumulator");
            ushort nextPc = UShort(bir, "nextProgramCounter");
            int cycles = Int32(bir, "cycles");
            JsonElement reads = bir.GetProperty("reads");
            if (reads.ValueKind != JsonValueKind.Array || reads.GetArrayLength() != 2)
                return Refuse(StudioCoreBirStaRefusalCode.SemanticMismatch, "STA BIR must contain exactly two ordered memory reads.", diagnostics);
            (ushort Address, byte Value)[] readValues = reads.EnumerateArray().Select(ReadAccess).ToArray();
            (ushort Address, byte Value) write = ReadAccess(bir.GetProperty("write"));
            // STA consumes a little-endian address. Its two operand reads exclude opcode fetch.
            int operandAddress = readValues[0].Value | (readValues[1].Value << 8);
            if (readValues[0].Address != unchecked((ushort)(pc + 1)) ||
                readValues[1].Address != unchecked((ushort)(pc + 2)) ||
                write.Address != operandAddress || nextPc != unchecked((ushort)(pc + 3)) || cycles != 13)
                return Refuse(StudioCoreBirStaRefusalCode.SemanticMismatch,
                    "STA operand reads, store address or retirement violate the STA profile.", diagnostics);
            if (pc != expected.ProgramCounter || accumulator != expected.Accumulator ||
                nextPc != expected.NextProgramCounter || cycles != expected.Cycles ||
                readValues[0].Address != expected.ImmediateLowAddress ||
                readValues[1].Address != expected.ImmediateHighAddress ||
                write.Address != expected.StoreAddress || write.Value != accumulator)
                return Refuse(StudioCoreBirStaRefusalCode.SemanticMismatch, "STA BIR observation differs from the expected read/write or retirement tuple.", diagnostics);

            return new(new(expected.InvocationId, expected.AttemptId, expected.SourcePath,
                expected.SourceSha256, expected.SelectedMethodDocumentationId, expected.SemanticSnapshotSha256,
                pc, accumulator, nextPc, cycles, Array.AsReadOnly(readValues), write,
                diagnostics), null, null, diagnostics);
        }
        catch (JsonException) { return Refuse(StudioCoreBirStaRefusalCode.MalformedArtifact, "Core BIR/STA artifact JSON is malformed.", diagnostics); }
        catch (EncoderFallbackException) { return Refuse(StudioCoreBirStaRefusalCode.MalformedArtifact, "Core BIR/STA artifact contains invalid Unicode text.", diagnostics); }
        catch (InvalidOperationException) { return Refuse(StudioCoreBirStaRefusalCode.MalformedArtifact, "Core BIR/STA artifact contains an invalid JSON value.", diagnostics); }
        catch (InvalidDataException error) { return Refuse(StudioCoreBirStaRefusalCode.MalformedArtifact, error.Message, diagnostics); }
        catch (FormatException) { return Refuse(StudioCoreBirStaRefusalCode.MalformedArtifact, "Core BIR/STA artifact contains an invalid scalar.", diagnostics); }
        catch (OverflowException) { return Refuse(StudioCoreBirStaRefusalCode.MalformedArtifact, "Core BIR/STA artifact scalar exceeds its bound.", diagnostics); }
    }

    private static StudioCoreBirStaSourceDiagnostic[] ReadDiagnostics(JsonElement value, string sourcePath)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaximumDiagnostics)
            throw new InvalidDataException("Source diagnostics are absent or exceed the bounded count.");
        List<StudioCoreBirStaSourceDiagnostic> result = new(value.GetArrayLength());
        foreach (JsonElement row in value.EnumerateArray())
        {
            Require(row, "code", "severity", "message", "sourcePath", "start", "length");
            string code = Text(row, "code");
            string severity = Text(row, "severity");
            string message = Text(row, "message");
            string path = Text(row, "sourcePath");
            int start = Int32(row, "start");
            int length = Int32(row, "length");
            if (code.Length > 128 ||
                (severity != "info" && severity != "warning" && severity != "error") ||
                path != sourcePath || start < 0 || length < 0 || start > int.MaxValue - length)
                throw new InvalidDataException("Core source diagnostic is outside the bounded source contract.");
            result.Add(new(code, severity, message, path, start, length));
        }
        return [.. result];
    }

    private static (ushort Address, byte Value) ReadAccess(JsonElement value)
    {
        Require(value, "address", "value");
        return (UShort(value, "address"), Byte(value, "value"));
    }

    private static bool ValidExpected(StudioCoreBirStaExpectedContext value) =>
        value.InvocationId != System.Guid.Empty && value.AttemptId != System.Guid.Empty &&
        Digest(value.ArtifactSha256) && Digest(value.SourceSha256) && Digest(value.SemanticSnapshotSha256) &&
        !string.IsNullOrWhiteSpace(value.SourcePath) && value.SourcePath.Length <= 4096 &&
        !string.IsNullOrWhiteSpace(value.SelectedMethodDocumentationId) && value.SelectedMethodDocumentationId.Length <= 512 &&
        value.Cycles >= 0;

    private static StudioCoreBirStaReadResult Refuse(StudioCoreBirStaRefusalCode code, string message,
        IReadOnlyList<StudioCoreBirStaSourceDiagnostic>? diagnostics = null) =>
        new(null, code, message, diagnostics ?? Array.Empty<StudioCoreBirStaSourceDiagnostic>());

    private static void Require(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object || names.Any(name => !value.TryGetProperty(name, out _)))
            throw new InvalidDataException("Core BIR/STA artifact is missing a required field.");
    }

    private static string Text(JsonElement value, string name)
    {
        JsonElement element = value.GetProperty(name);
        string? text = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
        if (string.IsNullOrEmpty(text) || StrictUtf8.GetByteCount(text) > MaximumTextBytes)
            throw new InvalidDataException("Core BIR/STA text field is invalid.");
        return text;
    }

    private static Guid Guid(JsonElement value, string name) =>
        value.GetProperty(name).GetGuid();

    private static ushort UShort(JsonElement value, string name) =>
        value.GetProperty(name).GetUInt16();

    private static byte Byte(JsonElement value, string name) =>
        value.GetProperty(name).GetByte();

    private static int Int32(JsonElement value, string name) =>
        value.GetProperty(name).GetInt32();

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
