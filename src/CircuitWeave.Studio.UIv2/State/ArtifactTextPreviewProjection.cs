using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.State;

/// <summary>Bounded plain-text rendering of one exact, already verified artifact.</summary>
public sealed record ArtifactTextPreview(bool CanDisplay, string? Text, string Reason);

public static class ArtifactTextPreviewProjection
{
    public const int MaxBytes = 256 * 1024;
    public const int MaxCharacters = 256 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool Supports(StudioArtifactKind kind) => kind is
        StudioArtifactKind.HardwareIr or StudioArtifactKind.DotGraph or StudioArtifactKind.Mlir or
        StudioArtifactKind.SourceMap or StudioArtifactKind.BridgeProvenance or StudioArtifactKind.CandidateRunProvenance;

    /// <summary>
    /// Projects bytes supplied by an approved bounded reader. This function does
    /// not open a path; it rechecks every identity value before decoding.
    /// </summary>
    public static ArtifactTextPreview Project(StudioArtifactReference artifact,
        string? actualSha256, long actualSize, string? verifiedSha256,
        ReadOnlyMemory<byte> bytes)
    {
        ArgumentNullException.ThrowIfNull(artifact);

        if (!Supports(artifact.Kind))
            return Unavailable("Unsupported artifact kind; this viewer accepts pinned text formats only.");

        if (!IsSha256(artifact.Sha256) || !IsSha256(actualSha256) || !IsSha256(verifiedSha256) ||
            artifact.ByteLength is not long declaredSize || declaredSize <= 0 || actualSize <= 0)
            return Unavailable("Missing or invalid SHA-256/byte-length identity.");

        if (declaredSize != actualSize || actualSize != bytes.Length ||
            !Same(artifact.Sha256, actualSha256) || !Same(actualSha256, verifiedSha256))
            return Unavailable("Declared, admitted and securely-read artifact identities differ.");

        if (bytes.Length > MaxBytes)
            return Unavailable($"Text artifact exceeds the {MaxBytes}-byte preview limit.");

        byte[] content = bytes.ToArray();
        string contentSha = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
        if (!Same(contentSha, verifiedSha256))
            return Unavailable("Secure-read digest does not match the supplied bytes.");

        string text;
        try
        {
            text = StrictUtf8.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return Unavailable("Artifact is not valid UTF-8 text.");
        }

        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        if (text.Length > MaxCharacters)
            return Unavailable($"Decoded text exceeds the {MaxCharacters}-character preview limit.");

        text = Sanitize(text);
        return new(true, text, "Pinned UTF-8 text · read-only · not execution or verification evidence.");
    }

    private static string Sanitize(string text)
    {
        StringBuilder? sanitized = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool allowedWhitespace = c is '\t' or '\r' or '\n';
            bool unsafeControl = char.IsControl(c) && !allowedWhitespace;
            bool bidiOverride = c is '\u061C' or '\u200E' or '\u200F' or
                '\u202A' or '\u202B' or '\u202D' or '\u202E' or '\u202C' or
                '\u2066' or '\u2067' or '\u2068' or '\u2069';
            if (!unsafeControl && !bidiOverride)
            {
                sanitized?.Append(c);
                continue;
            }

            sanitized ??= new StringBuilder(text.Length).Append(text, 0, i);
            sanitized.Append('\uFFFD');
        }

        return sanitized?.ToString() ?? text;
    }

    private static ArtifactTextPreview Unavailable(string reason) => new(false, null, reason);

    private static bool IsSha256(string? sha256) => sha256 is { Length: 64 } &&
        sha256.All(Uri.IsHexDigit);

    private static bool Same(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
