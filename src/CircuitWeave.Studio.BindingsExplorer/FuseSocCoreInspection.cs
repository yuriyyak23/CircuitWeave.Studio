using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.BindingsExplorer;

public sealed record FuseSocCoreObservation(string Path, string Sha256, string Header,
    string Preview, bool Truncated);

/// <summary>Bounded raw CAPI=2 text observation; it never evaluates YAML or executes hooks.</summary>
public sealed class FuseSocCoreInspection
{
    private const int MaxPreviewCharacters = 16_384;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public async Task<FuseSocCoreObservation> LoadAsync(string? path, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Select a local .core file.", nameof(path));
        if (!Path.GetExtension(path).Equals(".core", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a local .core file.");
        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(path, token);
        string text = Utf8.GetString(bytes);
        if (IpBindingExampleInspection.UnsafeDisplayText(text))
            throw new InvalidDataException("Unsupported control or bidirectional formatting character in core text.");
        string header = text.Split('\n', 2)[0].TrimEnd('\r');
        if (!string.Equals(header, "CAPI=2:", StringComparison.Ordinal))
            throw new InvalidDataException("Only the CAPI=2 text header is recognized.");
        int length = Math.Min(text.Length, MaxPreviewCharacters);
        if (length < text.Length && length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
        FuseSocCoreObservation observation = new FuseSocCoreObservation(path, Convert.ToHexString(SHA256.HashData(bytes)),
            header, text[..length], length < text.Length);
        await RequireCurrentAsync(observation, token);
        return observation;
    }

    public async Task RequireCurrentAsync(FuseSocCoreObservation observation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        byte[] expectedDigest = ParseObservationDigest(observation.Sha256);
        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(observation.Path, token);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), expectedDigest))
            throw new InvalidDataException("STALE: FuseSoC core file changed.");
    }

    private static byte[] ParseObservationDigest(string? digest)
    {
        if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
            throw new InvalidDataException("FuseSoC observation digest is invalid.");
        try { return Convert.FromHexString(digest); }
        catch (FormatException ex) { throw new InvalidDataException("FuseSoC observation digest is invalid.", ex); }
    }
}
