using CircuitWeave.Studio.Contracts;
using System.Globalization;
using System.Text;

namespace CircuitWeave.Studio.Traces;

public sealed record StudioSignalDescription(
    string HierarchicalName, string VcdCode, int Width, string DataKind);

public sealed record StudioSignalCatalog(
    string SchemaVersion, string Source, IReadOnlyList<StudioSignalDescription> Signals,
    bool HasValueTransitions = false, string? Notice = null);

public interface IVcdSignalCatalogReader
{
    Task<StudioLoadResult<StudioSignalCatalog>> ReadHeaderAsync(
        string filePath, CancellationToken cancellationToken = default);
}

/// <summary>Parses VCD declarations only; NOT a waveform simulator or a full VCD parser.</summary>
public sealed class VcdCatalogReader : IVcdSignalCatalogReader
{
    public async Task<StudioLoadResult<StudioSignalCatalog>> ReadHeaderAsync(
        string filePath, CancellationToken cancellationToken = default)
    {
        try
        {
            FileInfo file = new FileInfo(filePath);
            if (!file.Exists || file.Length > 256L * 1024 * 1024)
                return new(null, "VCD absent or exceeds the 256 MiB reader cap.");
            // Do not silently replace malformed bytes in identifiers. A replacement
            // character could make distinct signal names appear identical in preview.
            using StreamReader reader = new StreamReader(file.OpenRead(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                detectEncodingFromByteOrderMarks: true);
            List<string> scopes = new List<string>();
            List<StudioSignalDescription> signals = new List<StudioSignalDescription>();
            long charsRead = 0;
            string[] lineTokens = [];
            int nextLineToken = 0;
            bool ended = false;

            async Task<string?> NextTokenAsync()
            {
                while (nextLineToken >= lineTokens.Length)
                {
                    string? line = await reader.ReadLineAsync(cancellationToken);
                    if (line is null) return null;
                    charsRead += line.Length + 1;
                    if (charsRead > 2 * 1024 * 1024)
                        throw new InvalidDataException("VCD header exceeds 2 MiB.");
                    lineTokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    nextLineToken = 0;
                }
                return lineTokens[nextLineToken++];
            }

            async Task<bool> RequireEndAsync() => await NextTokenAsync() == "$end";

            async Task<bool> SkipInformationalDirectiveAsync()
            {
                string? token;
                while ((token = await NextTokenAsync()) is not null)
                    if (token == "$end") return true;
                return false;
            }

            string? directive;
            while ((directive = await NextTokenAsync()) is not null)
            {
                if (directive is "$date" or "$version" or "$comment" or "$timescale")
                {
                    if (!await SkipInformationalDirectiveAsync())
                        return new(null, "Incomplete VCD informational directive.");
                    continue;
                }

                if (directive == "$scope")
                {
                    string? type = await NextTokenAsync();
                    string? name = await NextTokenAsync();
                    if (type is null || name is null || type.Length is < 1 or > 64 ||
                        name.Length is < 1 or > 256 || !await RequireEndAsync() || scopes.Count >= 64)
                        return new(null, "Invalid or unsupported VCD scope declaration.");
                    scopes.Add(name);
                }
                else if (directive == "$upscope")
                {
                    if (!await RequireEndAsync() || scopes.Count == 0)
                        return new(null, "Invalid or unbalanced VCD upscope directive.");
                    scopes.RemoveAt(scopes.Count - 1);
                }
                else if (directive == "$var")
                {
                    string? kind = await NextTokenAsync();
                    string? widthText = await NextTokenAsync();
                    string? code = await NextTokenAsync();
                    string? name = await NextTokenAsync();
                    if (kind is null || widthText is null || code is null || name is null ||
                        !SupportedKind(kind) || code.Length is < 1 or > 64 || name.Length is < 1 or > 256 ||
                        !int.TryParse(widthText, NumberStyles.None, CultureInfo.InvariantCulture, out int width) ||
                        width is < 1 or > 65536)
                        return new(null, "Invalid or unsupported VCD variable declaration.");

                    string? rangeOrEnd = await NextTokenAsync();
                    if (rangeOrEnd is null ||
                        (rangeOrEnd != "$end" &&
                         (!IsValidVarRange(rangeOrEnd, width) || !await RequireEndAsync())))
                        return new(null, "Invalid or unsupported VCD variable declaration.");

                    signals.Add(new(string.Join('.', scopes.Append(name)), code, width, kind));
                    if (signals.Count > 100_000)
                        return new(null, "Too many VCD signals.");
                }
                else if (directive == "$enddefinitions")
                {
                    if (!await RequireEndAsync() || scopes.Count != 0)
                        return new(null, "Invalid VCD enddefinitions directive or unclosed scope.");
                    ended = true;
                    break;
                }
                else
                {
                    return new(null, "Unsupported or unexpected VCD header directive.");
                }
            }
            if (!ended || scopes.Count != 0)
                return new(null, "VCD header incomplete or scopes not closed.");
            return new(new StudioSignalCatalog(
                StudioContractVersions.TraceCatalog, Path.GetFileName(filePath),
                signals, false, "Signal declarations only; no event transitions parsed."), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or
            UnauthorizedAccessException or DecoderFallbackException)
        {
            return new(null, ex.Message);
        }
    }

    private static bool SupportedKind(string type) =>
        type is "wire" or "reg" or "logic" or "tri" or "tri0" or "tri1" or
            "wand" or "wor" or "integer" or "supply0" or "supply1" or "bit";

    private static bool IsValidVarRange(string token, int width)
    {
        if (token.Length < 3 || token[0] != '[' || token[^1] != ']') return false;
        ReadOnlySpan<char> indices = token.AsSpan(1, token.Length - 2);
        int colon = indices.IndexOf(':');
        if (colon < 0)
            return width == 1 && long.TryParse(indices, NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out _);
        if (colon == 0 || colon == indices.Length - 1 ||
            !long.TryParse(indices[..colon], NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out long from) ||
            !long.TryParse(indices[(colon + 1)..], NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out long to))
            return false;
        return Math.Abs((decimal)from - to) + 1 == width;
    }
}
