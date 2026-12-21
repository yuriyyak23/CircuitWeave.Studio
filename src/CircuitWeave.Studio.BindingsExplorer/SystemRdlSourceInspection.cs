using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.BindingsExplorer;

public sealed record SystemRdlSourceObservation(string Path, string Sha256, string Preview, bool Truncated);

/// <summary>Explicit, bounded raw text observation; no SystemRDL parsing or tool execution.</summary>
public sealed class SystemRdlSourceInspection
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int PreviewLimit = 16384;

    public async Task<SystemRdlSourceObservation> LoadAsync(string? path, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Select a local .rdl file.", nameof(path));
        if (!Path.GetExtension(path).Equals(".rdl", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a local .rdl file.");
        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(path, token);
        string text = Utf8.GetString(bytes);
        if (IpBindingExampleInspection.UnsafeDisplayText(text))
            throw new InvalidDataException("Unsupported control or bidirectional formatting character in SystemRDL text.");
        int length = Math.Min(text.Length, PreviewLimit);
        if (length < text.Length && length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
        SystemRdlSourceObservation result = new SystemRdlSourceObservation(path, Convert.ToHexString(SHA256.HashData(bytes)),
            text[..length], length < text.Length);
        await RequireCurrentAsync(result, token);
        return result;
    }

    public async Task RequireCurrentAsync(SystemRdlSourceObservation observation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        byte[] expectedDigest = ParseObservationDigest(observation.Sha256);
        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(observation.Path, token);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), expectedDigest))
            throw new InvalidDataException("STALE: SystemRDL source changed.");
    }

    private static byte[] ParseObservationDigest(string? digest)
    {
        if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
            throw new InvalidDataException("SystemRDL observation digest is invalid.");
        try { return Convert.FromHexString(digest); }
        catch (FormatException ex) { throw new InvalidDataException("SystemRDL observation digest is invalid.", ex); }
    }
}
