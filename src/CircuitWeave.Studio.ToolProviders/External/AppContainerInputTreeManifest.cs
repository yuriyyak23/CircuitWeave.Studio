using System.Security.Cryptography;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Host-created file pins and directory names for one confined input tree.</summary>
internal sealed class AppContainerInputTreeManifest
{
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public IReadOnlyCollection<string> Directories { get; }

    public AppContainerInputTreeManifest(IReadOnlyDictionary<string, string> fileSha256,
        IReadOnlyCollection<string> directories)
    {
        ArgumentNullException.ThrowIfNull(fileSha256);
        ArgumentNullException.ThrowIfNull(directories);
        FileSha256 = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(fileSha256, OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal));
        Directories = Array.AsReadOnly(directories.ToArray());
    }

    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
