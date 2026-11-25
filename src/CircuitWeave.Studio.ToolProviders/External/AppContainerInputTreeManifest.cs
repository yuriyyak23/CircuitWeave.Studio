using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Host-created file pins and directory names for one confined input tree.</summary>
internal sealed class AppContainerInputTreeManifest
{
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public IReadOnlyCollection<string> Directories { get; }
    public string IdentitySha256 { get; }

    public AppContainerInputTreeManifest(IReadOnlyDictionary<string, string> fileSha256,
        IReadOnlyCollection<string> directories)
    {
        ArgumentNullException.ThrowIfNull(fileSha256);
        ArgumentNullException.ThrowIfNull(directories);
        FileSha256 = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(fileSha256, OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal));
        Directories = Array.AsReadOnly(directories.ToArray());
        IdentitySha256 = ComputeIdentity(FileSha256, Directories);
    }

    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    public StudioToolRequest Bind(StudioToolRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request with { InputTreeSha256 = IdentitySha256 };
    }

    private static string ComputeIdentity(IReadOnlyDictionary<string, string> files,
        IReadOnlyCollection<string> directories)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        static void Add(IncrementalHash target, string value)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(value);
            target.AppendData(BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(bytes.Length)));
            target.AppendData(bytes);
        }
        Add(hash, "circuitweave.appcontainer-input-tree/v1");
        Add(hash, "files");
        Add(hash, files.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        foreach ((string path, string digest) in files.OrderBy(item => item.Key, comparer)
                     .ThenBy(item => item.Key, StringComparer.Ordinal))
        { Add(hash, "file"); Add(hash, path); Add(hash, digest.ToUpperInvariant()); }
        Add(hash, "directories");
        Add(hash, directories.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (string directory in directories.OrderBy(path => path, comparer)
                     .ThenBy(path => path, StringComparer.Ordinal))
        { Add(hash, "directory"); Add(hash, directory); }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
