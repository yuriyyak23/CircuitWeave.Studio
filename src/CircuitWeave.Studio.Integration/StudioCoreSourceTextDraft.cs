using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.Integration;

/// <summary>Source decoding checks only; these do not establish custody or artifact admission.</summary>
public static class StudioCoreSourceTextDraft
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool CapabilityAvailable => false;

    /// <summary>Checks independently supplied raw and semantic pins and a UTF-16 span.</summary>
    public static bool CheckSpan(ReadOnlySpan<byte> bytes, int expectedLength, int maximumBytes,
        string rawSha256, string semanticSha256, int start, int length)
    {
        if (maximumBytes <= 0 || bytes.Length > maximumBytes || bytes.Length != expectedLength ||
            !ValidHash(rawSha256) || !ValidHash(semanticSha256) || start < 0 || length <= 0)
            return false;
        // One private bounded snapshot binds both hashes and decoding to the same bytes.
        byte[] snapshot = bytes.ToArray();
        if (!Convert.ToHexString(SHA256.HashData(snapshot)).Equals(rawSha256, StringComparison.OrdinalIgnoreCase))
            return false;
        int offset = snapshot.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? 3 : 0;
        try
        {
            string text = StrictUtf8.GetString(snapshot, offset, snapshot.Length - offset);
            if (!Convert.ToHexString(SHA256.HashData(StrictUtf8.GetBytes(text))).Equals(semanticSha256, StringComparison.OrdinalIgnoreCase) ||
                start > text.Length || length > text.Length - start)
                return false;
            int end = start + length;
            return !SplitsSurrogate(text, start) && !SplitsSurrogate(text, end);
        }
        catch (DecoderFallbackException) { return false; }
    }

    /// <summary>Capture-aligned source pin check. SourceSha256 covers the exact captured bytes.</summary>
    public static bool CheckCapturedSpan(ReadOnlySpan<byte> bytes, int maximumBytes,
        string sourceSha256, string sourceText, int start, int length)
    {
        if (maximumBytes <= 0 || bytes.Length > maximumBytes || !ValidHash(sourceSha256) ||
            sourceText is null || sourceText.Length == 0 || start < 0 || length <= 0 || start > sourceText.Length ||
            length > sourceText.Length - start)
            return false;
        byte[] snapshot = bytes.ToArray();
        if (!Convert.ToHexString(SHA256.HashData(snapshot)).Equals(sourceSha256, StringComparison.OrdinalIgnoreCase))
            return false;
        int offset = snapshot.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? 3 : 0;
        try
        {
            string decoded = StrictUtf8.GetString(snapshot, offset, snapshot.Length - offset);
            int end = start + length;
            return decoded.Equals(sourceText, StringComparison.Ordinal) &&
                !SplitsSurrogate(decoded, start) && !SplitsSurrogate(decoded, end);
        }
        catch (DecoderFallbackException) { return false; }
    }

    private static bool SplitsSurrogate(string text, int position) =>
        position > 0 && position < text.Length && char.IsHighSurrogate(text[position - 1]) && char.IsLowSurrogate(text[position]);

    private static bool ValidHash(string? value) => value is { Length: 64 } && value.All(c =>
        c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
