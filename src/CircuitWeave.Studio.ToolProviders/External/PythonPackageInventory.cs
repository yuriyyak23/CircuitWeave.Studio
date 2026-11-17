using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record PythonPackageObservation(string Name, string Version, string MetadataPath, string Sha256);

/// <summary>Declared package metadata in an explicitly captured venv; never imports Python code.</summary>
public static class PythonPackageInventory
{
    public static async Task<IReadOnlyList<PythonPackageObservation>> ReadAsync(
        PythonRuntimeSnapshot snapshot, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string prefix = "venv/Lib/site-packages/";
        KeyValuePair<string, string>[] entries = snapshot.FileSha256.Where(x => x.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Where(x =>
            {
                string[] rest = x.Key[prefix.Length..].Split('/');
                return rest.Length == 2 && rest[0].EndsWith(".dist-info", StringComparison.OrdinalIgnoreCase)
                    && rest[1].Equals("METADATA", StringComparison.OrdinalIgnoreCase);
            }).OrderBy(x => x.Key, StringComparer.Ordinal).ToArray();
        if (entries.Length > 512) throw new InvalidDataException("Too many Python package metadata files.");
        List<PythonPackageObservation> result = new List<PythonPackageObservation>(entries.Length);
        foreach (KeyValuePair<string, string> entry in entries)
        {
            token.ThrowIfCancellationRequested();
            string relative = entry.Key["venv/".Length..].Replace('/', Path.DirectorySeparatorChar);
            string path = Path.Combine(snapshot.VenvDirectory, relative);
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 16384,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length is < 1 or > 262144) throw new InvalidDataException("Package metadata size is outside the limit.");
            byte[] bytes = new byte[(int)file.Length];
            await file.ReadExactlyAsync(bytes, token);
            if (file.ReadByte() != -1 || !CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(bytes), Convert.FromHexString(entry.Value)))
                throw new InvalidDataException("STALE: package metadata differs from the captured snapshot.");
            string metadata;
            try { metadata = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException ex) { throw new InvalidDataException("Invalid package metadata UTF-8.", ex); }
            string? name = null, version = null;
            foreach (string line in metadata.Split('\n'))
            {
                string header = line.TrimEnd('\r');
                if (header.Length == 0) break;
                if (header.StartsWith("Name: ", StringComparison.OrdinalIgnoreCase))
                { if (name is not null) throw new InvalidDataException("Duplicate package Name."); name = header[6..]; }
                else if (header.StartsWith("Version: ", StringComparison.OrdinalIgnoreCase))
                { if (version is not null) throw new InvalidDataException("Duplicate package Version."); version = header[9..]; }
            }
            if (!Valid(name) || !Valid(version)) throw new InvalidDataException("Invalid package Name or Version.");
            result.Add(new(name!, version!, entry.Key, entry.Value));
        }
        return result.AsReadOnly();
    }

    private static bool Valid(string? value) => value is { Length: > 0 and <= 200 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+' or '!');
}
