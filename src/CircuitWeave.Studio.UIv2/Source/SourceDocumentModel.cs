namespace CircuitWeave.Studio.UIv2.Source;

/// <summary>Decoded read-only source text, not byte-identical original source evidence.</summary>
public sealed record SourceDocumentModel(string ArtifactId, string Sha256,
    IReadOnlyList<string> Lines, bool Truncated)
{
    public static SourceDocumentModel Create(
        string artifactId, string sha256, string decoded, int maxChars = 100_000)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactId);
        ArgumentNullException.ThrowIfNull(decoded);
        maxChars = Math.Clamp(maxChars, 128, 500_000);
        bool truncated = decoded.Length > maxChars;
        string preview = truncated ? decoded[..maxChars] : decoded;
        return new(artifactId, sha256,
            preview.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'), truncated);
    }
}

