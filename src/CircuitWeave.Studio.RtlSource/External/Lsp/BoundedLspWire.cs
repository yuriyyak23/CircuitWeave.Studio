using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.RtlSource.External.Lsp;

/// <summary>
/// Bounded JSON-RPC 2.0 stdio framing over ALREADY APPROVED, HOST-OWNED streams.
/// Does not create processes, sockets, workspace files, URI handlers or executable permissions.
/// </summary>
public sealed class BoundedLspWire(Stream serverOutput, Stream serverInput, TimeSpan timeout)
{
    public const int MaximumMessageBytes = 1024 * 1024;
    public const int MaximumOutboundMessageBytes = 8 * 1024 * 1024;
    private const int MaximumHeaderBytes = 512;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public TimeSpan Timeout { get; } = timeout > TimeSpan.Zero && timeout <= TimeSpan.FromSeconds(10)
        ? timeout : throw new ArgumentOutOfRangeException(nameof(timeout));

    public async Task SendAsync(object message, CancellationToken token)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(message);
        if (data.Length > MaximumOutboundMessageBytes)
            throw new InvalidDataException("Oversized outbound LSP message.");
        byte[] header = Encoding.ASCII.GetBytes("Content-Length: " +
            data.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");
        await serverInput.WriteAsync(header, token);
        await serverInput.WriteAsync(data, token);
        await serverInput.FlushAsync(token);
    }

    public async Task<JsonDocument> ReadAsync(CancellationToken token)
    {
        byte[] header = new byte[MaximumHeaderBytes];
        int length = 0;
        while (length < header.Length)
        {
            int n = await serverOutput.ReadAsync(header.AsMemory(length, 1), token);
            if (n == 0) throw new EndOfStreamException("LSP stream ended before a complete header.");
            length++;
            if (length >= 4 && header[length - 4] == '\r' &&
                header[length - 3] == '\n' && header[length - 2] == '\r' &&
                header[length - 1] == '\n') break;
        }
        if (length >= MaximumHeaderBytes && !(header[length - 4] == '\r' &&
            header[length - 3] == '\n' && header[length - 2] == '\r' && header[length - 1] == '\n'))
            throw new InvalidDataException("Oversized LSP header.");
        // Encoding.ASCII replaces non-ASCII bytes with '?' by default. Refuse
        // such headers instead of normalizing attacker-controlled framing.
        for (int i = 0; i < length; i++)
            if (header[i] is 0 or > 127)
                throw new InvalidDataException("Non-ASCII or NUL LSP header.");
        string[] lines = Encoding.ASCII.GetString(header, 0, length - 4)
            .Split("\r\n", StringSplitOptions.None);
        int declared = -1;
        foreach (string line in lines)
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
            {
                if (declared != -1 || !int.TryParse(line["Content-Length:".Length..].Trim(),
                    NumberStyles.None, CultureInfo.InvariantCulture, out declared))
                    throw new InvalidDataException("Invalid or duplicate Content-Length.");
            }
            else if (!line.StartsWith("Content-Type:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected LSP framing header.");
        }
        if (declared < 1 || declared > MaximumMessageBytes)
            throw new InvalidDataException("LSP message exceeds bound.");
        byte[] payload = new byte[declared];
        await serverOutput.ReadExactlyAsync(payload, token);
        try
        {
            // JsonDocument may replace invalid UTF-8 inside strings on some runtime
            // paths. Reject malformed bytes before parsing untrusted server output.
            _ = Utf8.GetCharCount(payload);
            JsonDocument parsed = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 32 });
            try
            {
                if (parsed.RootElement.ValueKind != JsonValueKind.Object ||
                    !parsed.RootElement.TryGetProperty("jsonrpc", out JsonElement version) ||
                    version.ValueKind != JsonValueKind.String ||
                    version.GetString() != "2.0")
                    throw new InvalidDataException("Invalid JSON-RPC envelope.");
                return parsed;
            }
            catch { parsed.Dispose(); throw; }
        }
        catch (JsonException ex)
        { throw new InvalidDataException($"Invalid JSON in LSP message at line {ex.LineNumber}, byte {ex.BytePositionInLine}.", ex); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Invalid UTF-8 LSP message.", ex); }
    }
}
