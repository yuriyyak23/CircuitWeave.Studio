using System.Security.Cryptography;

namespace CircuitWeave.Studio.Schematic.External;

/// <summary>Structural observation of the exact captured JSON bytes.</summary>
public sealed record YosysFileObservation(string AbsolutePath, string Sha256, long ByteLength,
    SchematicSnapshot Snapshot);

/// <summary>Reads an explicitly selected local Yosys JSON file without executing tools.</summary>
public sealed class YosysFileInspection
{
    private const int MaximumBytes = 4 * 1024 * 1024;

    public async Task<YosysFileObservation> LoadAsync(string path, string? topModule = null,
        CancellationToken cancellationToken = default)
    {
        byte[] bytes = await ReadAsync(path, cancellationToken);
        SchematicSnapshot snapshot = new YosysNetlistInspector().Parse(bytes, topModule, cancellationToken);
        string digest = Convert.ToHexString(SHA256.HashData(bytes));
        // Refuse changed files rather than displaying an already stale first read.
        byte[] current = await ReadAsync(path, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(current), Convert.FromHexString(digest)))
            throw new InvalidDataException("STALE: the Yosys JSON changed while loading.");
        return new(path, digest, bytes.Length, snapshot);
    }

    public async Task<bool> IsCurrentAsync(YosysFileObservation observation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        byte[] current = await ReadAsync(observation.AbsolutePath, cancellationToken);
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(current),
            Convert.FromHexString(observation.Sha256));
    }

    private static async Task<byte[]> ReadAsync(string path, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Choose an absolute path to a local Yosys JSON file.");
        string full = Path.GetFullPath(path);
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(full, path, comparison) ||
            (OperatingSystem.IsWindows() && full.StartsWith(@"\\", StringComparison.Ordinal)))
            throw new ArgumentException("Only canonical local paths are supported.");
        string root = Path.GetPathRoot(full) ?? throw new IOException("Path has no root.");
        if (OperatingSystem.IsWindows() && full.AsSpan(root.Length).Contains(':'))
            throw new ArgumentException("Alternate data streams are not supported.");
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar,
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("The selected path contains a link or junction.");
        }
        await using FileStream stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Yosys JSON must be between 1 byte and 4 MiB.");
        byte[] data = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(data, token);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("The Yosys JSON changed while reading.");
        return data;
    }
}
