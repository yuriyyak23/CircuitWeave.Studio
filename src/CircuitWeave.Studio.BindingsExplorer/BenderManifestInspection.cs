using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.BindingsExplorer;

public sealed record BenderManifestObservation(string Path, string Sha256, string Preview, bool Truncated);

/// <summary>Explicit raw Bender manifest/lock observation; no YAML evaluation or dependency resolution.</summary>
public sealed class BenderManifestInspection
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int PreviewLimit = 16_384;

    public async Task<BenderManifestObservation> LoadAsync(string path, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Select a local Bender file.", nameof(path));
        string name = Path.GetFileName(path);
        if (!name.Equals("Bender.yml", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("Bender.yaml", StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("Bender.lock", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a local Bender.yml, Bender.yaml or Bender.lock file.");
        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(path, token);
        string text = Utf8.GetString(bytes);
        if (IpBindingExampleInspection.UnsafeDisplayText(text))
            throw new InvalidDataException("Unsupported control or bidirectional formatting character in Bender text.");
        int length = Math.Min(text.Length, PreviewLimit);
        if (length < text.Length && length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
        BenderManifestObservation observation = new BenderManifestObservation(path, Convert.ToHexString(SHA256.HashData(bytes)),
            text[..length], length < text.Length);
        await RequireCurrentAsync(observation, token);
        return observation;
    }

    public async Task RequireCurrentAsync(BenderManifestObservation observation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        string? digest = observation.Sha256;
        if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
            throw new InvalidDataException("Bender observation digest is invalid.");
        byte[] expectedDigest;
        try { expectedDigest = Convert.FromHexString(digest); }
        catch (FormatException ex)
        { throw new InvalidDataException("Bender observation digest is invalid.", ex); }

        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(observation.Path, token);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), expectedDigest))
            throw new InvalidDataException("STALE: Bender file changed.");
    }
}
