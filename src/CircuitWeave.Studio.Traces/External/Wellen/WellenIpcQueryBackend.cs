// SPDX-License-Identifier: GPL-3.0-only
// A bounded, versioned IPC client. It NEVER launches or discovers a native executable.
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Traces.External;

namespace CircuitWeave.Studio.Traces.External.Wellen;

/// <summary>
/// A process/pipe session already approved and established by Studio's existing executor.
/// The owner of the approved process must kill its job on cancellation, timeout or IPC error.
/// These streams are borrowed, not owned by this adapter; one session per pair of streams.
/// </summary>
public sealed class WellenIpcQueryBackend : IExternalWaveformQueryBackend, IDisposable
{
    public const int ProtocolVersion = 1;
    public const int MaxFrameBytes = 1_048_576;
    public const int MaxSignals = 16;
    public const int MaxTransitions = 4096;
    public const string PinnedReaderVersion = "wellen/0.25.6";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static readonly string[] ResponseFields =
    [
        "protocol_version", "request_id", "status", "waveform_sha256",
        "reader_version", "timebase", "transitions", "continuation_token", "error"
    ];
    private static readonly string[] TimebaseFields = ["factor", "unit"];
    private static readonly string[] TransitionFields = ["signal_id", "tick", "value"];
    private static readonly HashSet<string> AllowedTimeUnits = new(StringComparer.Ordinal)
    {
        "ZeptoSeconds", "AttoSeconds", "FemtoSeconds", "PicoSeconds",
        "NanoSeconds", "MicroSeconds", "MilliSeconds", "Seconds"
    };

    private readonly Stream _writer;
    private readonly Stream _reader;
    private readonly string _artifactPath;
    private readonly string _artifactSha256;
    private readonly string? _catalogSha256;
    private readonly SemaphoreSlim _mutex = new(1, 1);
    private bool _broken;
    private bool _disposed;

    /// <param name="writer">Already-authorized child stdin; caller retains ownership.</param>
    /// <param name="reader">Already-authorized child stdout; caller retains ownership.</param>
    /// <param name="artifactPath">Absolute immutable snapshot path, fixed for this session.</param>
    /// <param name="artifactSha256">Expected SHA-256, independently recorded by the host.</param>
    /// <param name="catalogSha256">Optional trusted selection catalog digest.</param>
    public WellenIpcQueryBackend(Stream writer, Stream reader, string artifactPath,
        string artifactSha256, string? catalogSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(reader);
        if (!writer.CanWrite || !reader.CanRead)
            throw new ArgumentException("A pre-established writable/readable IPC pipe is required.");
        if (string.IsNullOrWhiteSpace(artifactPath) || !Path.IsPathFullyQualified(artifactPath) ||
            artifactPath.Length > 4096 || artifactPath.Any(char.IsControl) ||
            (OperatingSystem.IsWindows() &&
                (artifactPath.StartsWith(@"\\", StringComparison.Ordinal) ||
                 artifactPath.IndexOf(':', 2) >= 0)))
            throw new ArgumentException("An absolute bounded snapshot path is required.");
        if (!IsHash(artifactSha256) || (catalogSha256 is not null && !IsHash(catalogSha256)))
            throw new ArgumentException("Invalid pinned SHA-256.");
        _writer = writer;
        _reader = reader;
        _artifactPath = artifactPath;
        _artifactSha256 = artifactSha256.ToLowerInvariant();
        _catalogSha256 = catalogSha256?.ToLowerInvariant();
    }

    public async Task<ExternalWaveformPage> QueryAsync(ExternalWaveformQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.SignalIds is not { Count: >= 1 and <= MaxSignals })
            throw new ArgumentException("Signal count exceeds the IPC budget.");
        // Capture the caller's potentially mutable IReadOnlyList exactly once.
        // All validation, IPC serialization and response checks use this frozen selection.
        request = request with { SignalIds = Array.AsReadOnly(request.SignalIds.ToArray()) };
        Validate(request);
        cancellationToken.ThrowIfCancellationRequested();
        await _mutex.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_broken)
                throw new InvalidOperationException("The IPC session was invalidated; replace the approved child.");
            string requestId = Guid.NewGuid().ToString("N");
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                protocol_version = ProtocolVersion,
                request_id = requestId,
                path = _artifactPath,
                waveform_sha256 = _artifactSha256,
                signal_ids = request.SignalIds,
                start_tick = request.StartTick,
                end_tick = request.EndTick,
                maximum_transitions = request.MaximumTransitions
            });
            if (payload.Length > 32768)
                throw new ArgumentException("Request exceeds the bounded IPC frame size.");
            // Once a write begins, any interruption poisons this request/response stream.
            _broken = true;
            byte[] header = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)payload.Length);
            await _writer.WriteAsync(header, cancellationToken).ConfigureAwait(false);
            await _writer.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
            await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            byte[] frameHeader = new byte[4];
            await _reader.ReadExactlyAsync(frameHeader.AsMemory(), cancellationToken).ConfigureAwait(false);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(frameHeader);
            if (length is 0 or > MaxFrameBytes)
                throw new InvalidDataException("Oversized or empty wellen IPC response.");
            byte[] response = new byte[(int)length];
            await _reader.ReadExactlyAsync(response.AsMemory(), cancellationToken).ConfigureAwait(false);
            ExternalWaveformPage page = ParseResponse(response, request, requestId);
            _broken = false;
            return page;
        }
        finally
        {
            _mutex.Release();
        }
    }

    private void Validate(ExternalWaveformQuery request)
    {
        if (!TryParseHash(request.WaveformSha256, out byte[] requestDigest) ||
            !CryptographicOperations.FixedTimeEquals(requestDigest, Convert.FromHexString(_artifactSha256)))
            throw new ArgumentException("Waveform digest does not match this bound session.");
        if (request.SourceCatalogDigest != _catalogSha256 &&
            !(TryParseHash(request.SourceCatalogDigest, out byte[] requestCatalogDigest) &&
              _catalogSha256 is not null &&
              CryptographicOperations.FixedTimeEquals(
                  requestCatalogDigest, Convert.FromHexString(_catalogSha256))))
            throw new ArgumentException("Selection catalog digest does not match this session.");
        if (request.StartTick > request.EndTick ||
            request.MaximumTransitions is < 1 or > MaxTransitions ||
            request.SignalIds is null || request.SignalIds.Count is < 1 or > MaxSignals)
            throw new ArgumentException("Invalid bounded tick window, transition count or signal count.");
        HashSet<string> unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (string name in request.SignalIds)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 256 ||
                HasUnsafeDisplayCharacters(name) || !unique.Add(name))
                throw new ArgumentException("Signal IDs must be distinct, bounded exact names.");
            try { _ = StrictUtf8.GetByteCount(name); }
            catch (EncoderFallbackException ex) { throw new ArgumentException("Signal ID contains invalid Unicode.", ex); }
        }
    }

    private static bool HasUnsafeDisplayCharacters(string value)
    {
        foreach (Rune rune in value.EnumerateRunes())
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return true;
        return false;
    }

    private ExternalWaveformPage ParseResponse(ReadOnlySpan<byte> data,
        ExternalWaveformQuery request, string requestId)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(data.ToArray(), new JsonDocumentOptions
            {
                MaxDepth = 12,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid native IPC JSON.", ex);
        }
        using (document)
        {
            JsonElement root = document.RootElement;
        RequireExactFields(root, ResponseFields);
        if (RequiredInt(root, "protocol_version") != ProtocolVersion ||
            RequiredString(root, "request_id") != requestId ||
            RequiredString(root, "waveform_sha256") != _artifactSha256 ||
            RequiredString(root, "reader_version") != PinnedReaderVersion)
            throw new InvalidDataException("Unbound wellen response/version/identity.");
            string status = RequiredString(root, "status");
        if (status == "error")
        {
                string error = RequiredString(root, "error");
            // Native diagnostics are untrusted display text. Refuse invisible
            // direction controls and line breaks before any truncation can hide them.
            foreach (Rune rune in error.EnumerateRunes())
                if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                    throw new InvalidDataException("Native waveform query refused: unsafe diagnostic text.");
                int length = Math.Min(256, error.Length);
            if (length < error.Length && length > 0 && char.IsHighSurrogate(error[length - 1])) length--;
            throw new InvalidDataException("Native waveform query refused: " + error[..length]);
        }
        if (status != "ok")
            throw new InvalidDataException("Unknown wellen IPC status.");
        if (root.GetProperty("error").ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("Successful wellen response must not contain an error.");
        if (!root.TryGetProperty("continuation_token", out JsonElement cursor) ||
            cursor.ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("Unimplemented continuation token must be null.");
        if (!root.TryGetProperty("timebase", out JsonElement scale) ||
            scale.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Missing explicit timebase.");
        RequireExactFields(scale, TimebaseFields);
        if (!scale.TryGetProperty("factor", out JsonElement factor) ||
            factor.ValueKind != JsonValueKind.Number ||
            !factor.TryGetUInt32(out uint magnitude) || magnitude == 0 ||
            !AllowedTimeUnits.Contains(RequiredString(scale, "unit")))
            throw new InvalidDataException("Invalid or unknown wellen timescale.");
            string unit = RequiredString(scale, "unit");
        if (!root.TryGetProperty("transitions", out JsonElement array) ||
            array.ValueKind != JsonValueKind.Array ||
            array.GetArrayLength() > request.MaximumTransitions)
            throw new InvalidDataException("Transition count exceeds request budget.");
            HashSet<string> allowedNames = new HashSet<string>(request.SignalIds, StringComparer.Ordinal);
            List<ExternalWaveformTransition> transitions = new List<ExternalWaveformTransition>(array.GetArrayLength());
        ulong previousTick = 0;
        byte[] previousSignal = [];
        foreach (JsonElement item in array.EnumerateArray())
        {
            RequireExactFields(item, TransitionFields);
            string name = RequiredString(item, "signal_id");
            string value = RequiredString(item, "value");
            byte[] nameBytes;
            try { nameBytes = StrictUtf8.GetBytes(name); }
            catch (EncoderFallbackException ex) { throw new InvalidDataException("Invalid Unicode signal ID.", ex); }
            if (!item.TryGetProperty("tick", out JsonElement tickJson) ||
                tickJson.ValueKind != JsonValueKind.Number ||
                !tickJson.TryGetUInt64(out ulong tick) ||
                !allowedNames.Contains(name) || tick < request.StartTick ||
                tick > request.EndTick ||
                value.Length is < 1 or > 4096 ||
                value.Any(c => c is not ('0' or '1' or 'X' or 'Z')) ||
                (transitions.Count > 0 && (tick < previousTick ||
                    (tick == previousTick && nameBytes.AsSpan().SequenceCompareTo(previousSignal) < 0))))
                throw new InvalidDataException("Out-of-range, unordered or non-four-state waveform data.");
            transitions.Add(new(name, tick, value));
            previousTick = tick;
            previousSignal = nameBytes;
        }
        return new ExternalWaveformPage(transitions.AsReadOnly(), null,
            PinnedReaderVersion, new(magnitude, unit));
        }
    }

    private static void RequireExactFields(JsonElement value, string[] expected)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected a native IPC JSON object.");
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (!expected.Contains(property.Name, StringComparer.Ordinal) ||
                !seen.Add(property.Name))
                throw new InvalidDataException("Unexpected or duplicate native IPC property.");
        }
        if (seen.Count != expected.Length)
            throw new InvalidDataException("Missing native IPC property.");
    }

    private static int RequiredInt(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement val) || val.ValueKind != JsonValueKind.Number ||
            !val.TryGetInt32(out int value))
            throw new InvalidDataException("Missing wellen protocol integer: " + name);
        return value;
    }

    private static string RequiredString(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement val) || val.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Missing wellen protocol string: " + name);
        return val.GetString()!;
    }

    private static bool IsHash(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static bool TryParseHash(string? value, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();
        if (value is not { Length: 64 } ||
            !value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
            return false;
        bytes = Convert.FromHexString(value);
        return true;
    }

    public void Dispose()
    {
        _disposed = true;
        // Borrowed streams and external process are deliberately not killed/disposed here.
        // Disposing during an in-flight query is forbidden by the session owner.
    }
}
