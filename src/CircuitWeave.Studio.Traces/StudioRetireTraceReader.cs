using System.Globalization;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Traces.TraceComparison;

namespace CircuitWeave.Studio.Traces;

/// <summary>One immutable source-tagged candidate trace; never a verification proof.</summary>
public sealed record StudioRetireTraceDocument(
    string SchemaVersion, string SourceKind, string Disposition,
    string? EvidenceDigest, IReadOnlyList<StudioRetireEvent> Events);

/// <summary>
/// Strict, bounded reader for the producer's cwstudio.retire-trace/v1 JSONL.
/// No unknown or duplicate JSON properties, coercions, scripts, or proof promotion.
/// Paths must be explicit absolute file paths; manifest-relative security belongs
/// to the independent workspace artifact locator.
/// </summary>
public sealed class StudioCandidateRetireTraceReader : IRetireTraceReader
{
    public const string Schema = "cwstudio.retire-trace/v1";
    private const long MaxBytes = 16L * 1024 * 1024;
    private const int MaxEvents = 100_000;
    private const int MaxLine = 32_768;
    private const int MaxText = 4096;

    private static readonly string[] HeaderFields =
        ["schemaVersion", "sourceKind", "evidenceDigest", "disposition"];
    private static readonly string[] EventFields =
        ["sequence", "cycle", "contextId", "pc", "instruction", "slotClass",
         "registerWrite", "memoryEffects", "trap"];

    public async Task<StudioLoadResult<StudioRetireTraceDocument>> ReadDocumentAsync(
        string artifactPath, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(artifactPath) ||
                !Path.IsPathFullyQualified(artifactPath) ||
                artifactPath.Split('/', '\\').Any(part => part is "." or ".."))
                return new(null, "Retire trace requires a fully qualified path without traversal.");
            FileInfo file = new FileInfo(artifactPath);
            if (!file.Exists || file.Length == 0 || file.Length > MaxBytes)
                return new(null, "Retire trace missing, empty or exceeds 16 MiB.");
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                return new(null, "Retire trace symbolic links and reparse points are not supported.");
            for (DirectoryInfo? directory = file.Directory; directory is not null; directory = directory.Parent)
            {
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                    return new(null, "Retire trace ancestor reparse points are not supported.");
            }

            await using FileStream input = new FileStream(file.FullName, FileMode.Open,
                FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            // Recheck the opened handle: FileInfo.Length above is only a pre-open hint.
            if (input.Length == 0 || input.Length > MaxBytes)
                return new(null, "Opened retire trace is empty or exceeds 16 MiB.");
            BoundedJsonlLineReader reader = new BoundedJsonlLineReader(input);
            string? headerLine = await reader.ReadLineAsync(cancellationToken);
            if (headerLine is null)
                return new(null, "Retire trace header missing.");
            using JsonDocument headerJson = JsonDocument.Parse(headerLine!);
            JsonElement header = headerJson.RootElement;
            if (!HasOnlyFields(header, HeaderFields) ||
                !HasText(header, "schemaVersion", out string? schema) || schema != Schema ||
                !HasText(header, "sourceKind", out string? source) || source is not ("golden" or "rtl") ||
                !HasText(header, "disposition", out string? disposition) ||
                disposition != "candidateUnqualified")
                return new(null, "Unknown candidate retire trace schema, origin or disposition.");

            string? digest = null;
            if (header.TryGetProperty("evidenceDigest", out JsonElement proof))
            {
                if (proof.ValueKind == JsonValueKind.String)
                {
                    digest = proof.GetString();
                    if (digest is null || digest.Length != 64 ||
                        digest.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
                        return new(null, "Invalid candidate evidence digest format.");
                }
                else if (proof.ValueKind != JsonValueKind.Null)
                    return new(null, "Invalid candidate evidence digest type.");
            }

            List<StudioRetireEvent> events = new List<StudioRetireEvent>();
            long previous = -1;
            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken)) is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (events.Count >= MaxEvents)
                    return new(null, "Retire trace exceeds 100,000 event lines.");
                using JsonDocument json = JsonDocument.Parse(line);
                JsonElement obj = json.RootElement;
                if (!HasOnlyFields(obj, EventFields) ||
                    !obj.TryGetProperty("sequence", out JsonElement number) ||
                    number.ValueKind != JsonValueKind.Number ||
                    !number.TryGetInt64(out long sequence) ||
                    sequence < 0 || sequence <= previous ||
                    !obj.TryGetProperty("contextId", out JsonElement context) ||
                    context.ValueKind != JsonValueKind.Number ||
                    !context.TryGetInt32(out int contextId) || contextId is < 0 or > 1023 ||
                    !TryUnsigned(obj, "pc", out ulong pc) ||
                    !TryUnsigned(obj, "instruction", out ulong instruction) ||
                    !HasText(obj, "slotClass", out string? slotClass) ||
                    !HasText(obj, "registerWrite", out string? registerWrite) ||
                    !HasText(obj, "memoryEffects", out string? memoryEffects) ||
                    !HasText(obj, "trap", out string? trap))
                    return new(null, "Invalid, duplicate, unknown or nonmonotonic retire event.");

                long? cycle = null;
                if (obj.TryGetProperty("cycle", out JsonElement c) && c.ValueKind != JsonValueKind.Null)
                {
                    if (c.ValueKind != JsonValueKind.Number ||
                        !c.TryGetInt64(out long value) || value < 0)
                        return new(null, "Invalid retire cycle.");
                    cycle = value;
                }
                events.Add(new(sequence, cycle, contextId,
                    "0x" + pc.ToString("x", CultureInfo.InvariantCulture),
                    "0x" + instruction.ToString("x", CultureInfo.InvariantCulture),
                    slotClass, registerWrite, memoryEffects, trap));
                previous = sequence;
            }
            // This is transport metadata, not independent evidence; even a valid
            // evidenceDigest must never influence StudioEvidenceStatus.
            return new(new(Schema, source, disposition, digest, events), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or DecoderFallbackException
            or NotSupportedException or InvalidDataException)
        {
            return new(null, ex.Message);
        }
    }

    public async Task<StudioLoadResult<IReadOnlyList<StudioRetireEvent>>> ReadAsync(
        string artifactPath, CancellationToken cancellationToken = default)
    {
        StudioLoadResult<StudioRetireTraceDocument> result = await ReadDocumentAsync(artifactPath, cancellationToken).ConfigureAwait(false);
        return result.Success ? new(result.Value!.Events, null) : new(null, result.Error);
    }

    /// <summary>
    /// Byte-bounded JSONL scanner. A line is never materialized before its bound is
    /// checked; the aggregate limit counts the actual bytes read, even if a file
    /// grows after its metadata or opened-handle length was inspected. LF, CRLF and
    /// bare CR match the previous StreamReader line-separator behavior.
    /// </summary>
    private sealed class BoundedJsonlLineReader(Stream input)
    {
        private static readonly UTF8Encoding StrictUtf8 = new(false, true);
        private readonly byte[] _chunk = new byte[8192];
        private readonly byte[] _line = new byte[MaxLine];
        private int _position;
        private int _available;
        private int _lineLength;
        private long _consumedBytes;
        private bool _skipLfAfterCr;

        public async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_position >= _available)
                {
                    _available = await input.ReadAsync(_chunk.AsMemory(), cancellationToken)
                        .ConfigureAwait(false);
                    _position = 0;
                    if (_available == 0)
                        return _lineLength == 0 ? null : FinishLine();
                }

                byte next = _chunk[_position++];
                if (++_consumedBytes > MaxBytes)
                    throw new InvalidDataException("Retire trace exceeds 16 MiB during reading.");

                if (_skipLfAfterCr)
                {
                    _skipLfAfterCr = false;
                    if (next == (byte)'\n')
                        continue;
                }

                if (next == (byte)'\n' || next == (byte)'\r')
                {
                    _skipLfAfterCr = next == (byte)'\r';
                    return FinishLine();
                }

                if (_lineLength >= MaxLine)
                    throw new InvalidDataException("Retire JSONL line exceeds 32,768 UTF-8 bytes.");

                _line[_lineLength++] = next;
            }
        }

        private string FinishLine()
        {
            if (_lineLength == 0)
                throw new InvalidDataException("Blank retire JSONL line is not allowed.");

            // Strict decoder rejects invalid UTF-8, including fractured multibyte
            // sequences. No replacement-character coercion is permitted.
            string result = StrictUtf8.GetString(_line, 0, _lineLength);
            _lineLength = 0;
            return result;
        }
    }

    private static bool HasOnlyFields(JsonElement obj, string[] fields)
    {
        if (obj.ValueKind != JsonValueKind.Object) return false;
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!seen.Add(property.Name) || Array.IndexOf(fields, property.Name) < 0)
                return false;
        return true;
    }

    private static bool HasText(JsonElement obj, string key, out string value)
    {
        value = "";
        if (!obj.TryGetProperty(key, out JsonElement property) ||
            property.ValueKind != JsonValueKind.String) return false;
        string? text = property.GetString();
        if (text is null || text.Length > MaxText) return false;
        value = text;
        return true;
    }

    private static bool TryUnsigned(JsonElement obj, string key, out ulong value)
    {
        value = 0;
        return obj.TryGetProperty(key, out JsonElement property) &&
            property.ValueKind == JsonValueKind.Number &&
            property.TryGetUInt64(out value);
    }
}

/// <summary>
/// Compatibility adapter for the existing WinUI pane; richer category/index details
/// are available through StudioCandidateTraceAligner. Never returns Passed.
/// </summary>
public sealed class StudioCandidateRetireDiff : ITraceComparisonPresenter
{
    public StudioTraceComparison Describe(
        IReadOnlyList<StudioRetireEvent> golden,
        IReadOnlyList<StudioRetireEvent> rtl,
        string? VerificationEvidenceDigest)
    {
        // VerificationEvidenceDigest is caller-supplied data, not an attestation.
        StudioTraceDiagnostic result = new StudioCandidateTraceAligner().Align(golden, rtl);
        return new(StudioEvidenceStatus.NotRun, result.FirstMismatchSequence,
            result.Message + " [" + result.Kind + "]", null, null);
    }
}
