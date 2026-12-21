using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.BindingsExplorer;

public sealed record EdalizeConfigObservation(string Path, string Sha256, string Preview, bool Truncated);

/// <summary>Bounded raw Edalize config preview; YAML, hooks, dependencies and tools are never interpreted or run.</summary>
public sealed class EdalizeConfigInspection
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int PreviewLimit = 16_384;

    public async Task<EdalizeConfigObservation> LoadAsync(string? path, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Select a local *.eda.yml or *.eda.yaml file.", nameof(path));
        string name = Path.GetFileName(path);
        if (!name.EndsWith(".eda.yml", StringComparison.OrdinalIgnoreCase) &&
            !name.EndsWith(".eda.yaml", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a local *.eda.yml or *.eda.yaml file.");

        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(path, token);
        string text = Utf8.GetString(bytes);
        if (IpBindingExampleInspection.UnsafeDisplayText(text))
            throw new InvalidDataException("Unsupported control or bidirectional formatting character in Edalize config text.");
        int length = Math.Min(text.Length, PreviewLimit);
        if (length < text.Length && length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
        EdalizeConfigObservation observation = new EdalizeConfigObservation(path,
            Convert.ToHexString(SHA256.HashData(bytes)), text[..length], length < text.Length);
        await RequireCurrentAsync(observation, token);
        return observation;
    }

    public async Task RequireCurrentAsync(EdalizeConfigObservation observation,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        byte[] expected;
        string? digest = observation.Sha256;
        if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid captured Edalize config digest.");
        try { expected = Convert.FromHexString(digest); }
        catch (FormatException ex) { throw new InvalidDataException("Invalid captured Edalize config digest.", ex); }
        byte[] bytes = await IpBindingExampleInspection.ReadLocalBytesAsync(observation.Path, token);
        if (expected.Length != 32 ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), expected))
            throw new InvalidDataException("STALE: Edalize config changed.");
    }
}
