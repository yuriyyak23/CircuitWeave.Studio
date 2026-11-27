using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.UIv2.Source;

/// <summary>
/// One displayed line of an already accepted decoded capture. Number and EOL are separate
/// from the copied source. Partial denotes an omitted suffix, never a complete source line.
/// </summary>
public sealed record SourceCodeLine(int Number, string Text, string Eol,
    int OriginalLength, bool Partial)
{
    internal int Offset { get; init; }
}

public sealed record SourceSearchHit(int Line, int Column, string Preview);

/// <summary>
/// UI-only bounded index. Raw byte integrity belongs exclusively to StudioWorkspaceLoader.
/// The decoded SHA below is a separately labelled hash of BOM-stripped UTF-8 display text,
/// NOT the producer's original-byte digest. No filesystem or semantic parser is used.
/// </summary>
public sealed class SourceDocumentModel
{
    public const int PageLines = 120;
    public const int MaxDecodedCharacters = 2_000_000;
    public const int MaxLines = 60_000;
    public const int MaxLineCharacters = 2_048;
    public const int MaxSearchHits = 256;
    public const int MaxCopyCharacters = 64_000;
    private readonly SourceCodeLine[] _lines;

    private SourceDocumentModel(string path, string rawSha, string decodedSha,
        SourceCodeLine[] lines, bool truncated, int decodedLength, string syntaxText)
    {
        ArtifactId = path;
        Sha256 = rawSha;
        DecodedTextSha256 = decodedSha;
        _lines = lines;
        Truncated = truncated;
        DecodedLength = decodedLength;
        SyntaxText = syntaxText;
    }

    // ArtifactId is retained for the S01-A consumer compatibility; it is a file path,
    // not the container artifact ID. SourceDocumentIdentity carries the latter.
    public string ArtifactId { get; }
    public string Sha256 { get; }
    public string DecodedTextSha256 { get; }
    public int DecodedLength { get; }
    internal string SyntaxText { get; }
    public IReadOnlyList<SourceCodeLine> Lines => _lines;
    public bool Truncated { get; }
    public int PageCount => Math.Max(1, (_lines.Length + PageLines - 1) / PageLines);

    public static SourceDocumentModel Create(
        string artifactId, string sha256, string decoded, int maxChars = MaxDecodedCharacters,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactId);
        ArgumentNullException.ThrowIfNull(decoded);
        maxChars = Math.Clamp(maxChars, 128, MaxDecodedCharacters);
        int limit = Math.Min(decoded.Length, maxChars);
        if (limit < decoded.Length && limit > 0 &&
            char.IsHighSurrogate(decoded[limit - 1]) && char.IsLowSurrogate(decoded[limit])) limit--;
        if (limit < decoded.Length && limit > 0 &&
            decoded[limit - 1] == '\r' && decoded[limit] == '\n') limit--;

        List<SourceCodeLine> lines = new(Math.Min(4096, Math.Max(1, limit / 40)));
        int cursor = 0;
        while (cursor <= limit && lines.Count < MaxLines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = cursor;
            while (cursor < limit && decoded[cursor] is not ('\r' or '\n')) cursor++;
            int length = cursor - start;
            int visible = Math.Min(length, MaxLineCharacters);
            if (visible > 0 && visible < length &&
                char.IsHighSurrogate(decoded[start + visible - 1]) &&
                char.IsLowSurrogate(decoded[start + visible])) visible--;
            string prefix = decoded.Substring(start, visible);
            string eol = "";
            if (cursor < limit)
            {
                if (decoded[cursor] == '\r' && cursor + 1 < limit && decoded[cursor + 1] == '\n')
                { eol = "\r\n"; cursor += 2; }
                else eol = decoded[cursor++].ToString();
            }
            bool endsAtLimit = cursor == limit && limit < decoded.Length && eol.Length == 0;
            lines.Add(new SourceCodeLine(lines.Count + 1, prefix, eol, length,
                visible < length || endsAtLimit) { Offset = start });
            if (cursor == limit && eol.Length == 0) break;
        }
        bool omitted = cursor < limit ||
            (lines.Count == MaxLines && cursor == limit && lines[^1].Eol.Length > 0);
        // This is a digest of the decoded UI representation, intentionally distinct
        // from CapturedSourceFile.Sha256 which covers ORIGINAL captured bytes.
        string decodedSha = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(decoded))).ToLowerInvariant();
        return new(artifactId, sha256, decodedSha, lines.ToArray(),
            limit < decoded.Length || omitted || lines.Any(x => x.Partial), decoded.Length, decoded[..cursor]);
    }

    public int ClampLine(int requested) => Math.Clamp(requested, 1, Math.Max(1, _lines.Length));

    public bool TryLine(string? value, out int line) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out line) &&
        line >= 1 && line <= _lines.Length;

    public IReadOnlyList<SourceCodeLine> VisibleWindow(int firstLine, int count = PageLines)
    {
        if (_lines.Length == 0) return [];
        int start = ClampLine(firstLine) - 1;
        return _lines.Skip(start).Take(Math.Clamp(count, 1, PageLines)).ToArray();
    }

    // S01-A API retained for existing independent smoke consumers.
    public IReadOnlyList<(int Number, string Text)> Window(int firstLine, int count = PageLines) =>
        VisibleWindow(firstLine, count).Select(x => (x.Number, x.Text)).ToArray();

    public int? FindFirst(string? text, int startingLine = 1)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 256) return null;
        for (int i = ClampLine(startingLine) - 1; i < _lines.Length; i++)
            if (_lines[i].Text.Contains(text, StringComparison.OrdinalIgnoreCase)) return i + 1;
        return null;
    }

    /// <summary>Bounded first 256 matches in displayed prefixes; never claims completeness.</summary>
    public IReadOnlyList<SourceSearchHit> Search(string? text, CancellationToken token = default)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 128) return [];
        List<SourceSearchHit> result = [];
        foreach (SourceCodeLine line in _lines)
        {
            token.ThrowIfCancellationRequested();
            int from = 0;
            while (from < line.Text.Length)
            {
                int position = line.Text.IndexOf(text, from, StringComparison.OrdinalIgnoreCase);
                if (position < 0) break;
                int offset = Math.Max(0, position - 22);
                result.Add(new(line.Number, position + 1,
                    line.Text.Substring(offset, Math.Min(84, line.Text.Length - offset))));
                if (result.Count == MaxSearchHits) return result;
                // Match navigation includes overlapping occurrences as well.
                from = position + 1;
            }
        }
        return result;
    }

    /// <summary>Search all displayed prefixes in the requested direction, with wrap-around.</summary>
    public SourceSearchHit? Navigate(string? text, int currentLine, int currentColumn, bool backward)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 128 || _lines.Length == 0) return null;
        int line = ClampLine(currentLine) - 1;
        for (int step = 0; step <= _lines.Length; step++)
        {
            int index = backward
                ? (line - step + _lines.Length) % _lines.Length
                : (line + step) % _lines.Length;
            string value = _lines[index].Text;
            int position = -1;
            if (backward)
            {
                // Columns identify the start of a match (one-based). LastIndexOf's
                // startIndex limits the *end* of the match, so it would skip an
                // overlapping previous hit. Compare start positions explicitly.
                int exclusive = step == 0 ? Math.Clamp(currentColumn - 1, 0, value.Length) : value.Length;
                int from = 0;
                while (from < exclusive)
                {
                    int candidate = value.IndexOf(text, from, StringComparison.OrdinalIgnoreCase);
                    if (candidate < 0 || candidate >= exclusive) break;
                    position = candidate;
                    from = candidate + 1;
                }
            }
            else
            {
                int from = step == 0 ? Math.Clamp(currentColumn, 0, value.Length) : 0;
                position = value.IndexOf(text, from, StringComparison.OrdinalIgnoreCase);
            }
            if (position < 0) continue;
            int offset = Math.Max(0, position - 22);
            return new(index + 1, position + 1,
                value.Substring(offset, Math.Min(84, value.Length - offset)));
        }
        return null;
    }

    /// <summary>Copies exactly shown decoded text/EOLs, never byte-identical original data.</summary>
    public bool TryCopyDisplayed(int from, int through, out string copied, out string reason)
    {
        copied = "";
        if (from < 1 || through < from || through > _lines.Length ||
            through - from >= PageLines)
        { reason = "Select at most 120 existing displayed lines."; return false; }
        SourceCodeLine[] section = _lines.Skip(from - 1).Take(through - from + 1).ToArray();
        if (section.Length > 1 && section.Any(x => x.Partial))
        { reason = "A partial line hides a suffix. Copy it alone, not as a contiguous range."; return false; }
        long size = section.Sum(x => (long)x.Text.Length + (x.Partial ? 0 : x.Eol.Length));
        if (size > MaxCopyCharacters)
        { reason = "Displayed copy exceeds the 64,000-character safety budget."; return false; }
        copied = string.Concat(section.Select(x => x.Text + (x.Partial ? "" : x.Eol)));
        reason = section.Any(x => x.Partial)
            ? "Copied a visible PARTIAL prefix only; original suffix/BOM/encoding omitted."
            : "Copied decoded displayed source and its original decoded EOLs, not original bytes.";
        return true;
    }
}

