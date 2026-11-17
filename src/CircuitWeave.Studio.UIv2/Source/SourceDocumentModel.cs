namespace CircuitWeave.Studio.UIv2.Source;

/// <summary>
/// Decoded, bounded read-only source text. A BOM-stripped preview is not byte evidence:
/// the accepted loader, not this model, validates the original raw captured SHA/length.
/// </summary>
public sealed record SourceDocumentModel(string ArtifactId, string Sha256,
    IReadOnlyList<string> Lines, bool Truncated)
{
    public const int PageLines = 120;

    public static SourceDocumentModel Create(
        string artifactId, string sha256, string decoded, int maxChars = 100_000)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactId);
        ArgumentNullException.ThrowIfNull(decoded);
        maxChars = Math.Clamp(maxChars, 128, 500_000);
        bool truncated = decoded.Length > maxChars;
        string preview = truncated ? decoded[..maxChars] : decoded;
        return new(artifactId, sha256,
            preview.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n').Split('\n'), truncated);
    }

    public int ClampLine(int requested) => Math.Clamp(requested, 1, Math.Max(1, Lines.Count));

    /// <summary>One-based line number of the next exact preview-text match.</summary>
    public int? FindFirst(string? text, int startingLine = 1)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 256) return null;
        for (int i = ClampLine(startingLine) - 1; i < Lines.Count; i++)
            if (Lines[i].Contains(text, StringComparison.OrdinalIgnoreCase))
                return i + 1;
        return null;
    }

    public IReadOnlyList<(int Number, string Text)> Window(int firstLine, int count = PageLines)
    {
        int start = ClampLine(firstLine) - 1;
        int length = Math.Min(Math.Clamp(count, 1, PageLines), Lines.Count - start);
        var result = new (int Number, string Text)[length];
        for (int i = 0; i < length; i++)
            result[i] = (start + i + 1, Lines[start + i]);
        return result;
    }
}
