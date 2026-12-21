using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Explicitly selected machine-local setup; hashes are configuration, not execution evidence.</summary>
public sealed record Intel8080BridgeLocalProfile(string RuntimeDirectory, string RuntimeLock, string RuntimeLockSha256,
    string Distribution, string NativeDirectory, IReadOnlyDictionary<string, string> NativeFileSha256,
    string ProjectionPath, string ProjectionSha256)
{
    public static async Task<Intel8080BridgeLocalProfile> ReadAsync(string path, CancellationToken token = default)
    {
        string full = SafeToolPaths.RequireCanonicalAbsolute(path);
        byte[] bytes = await ReadBoundedAsync(full, 64 * 1024, token).ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 5 });
        JsonElement root = document.RootElement;
        string[] allowed = ["schema", "runtimeDirectory", "runtimeLock", "runtimeLockSha256", "distribution", "nativeDirectory", "nativeFileSha256", "projectionPath", "projectionSha256", "status"];
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != allowed.Length ||
            root.EnumerateObject().Select(x => x.Name).Distinct(StringComparer.Ordinal).Count() != allowed.Length ||
            root.EnumerateObject().Any(x => !allowed.Contains(x.Name, StringComparer.Ordinal)))
            throw new InvalidDataException("Invalid Intel 8080 Bridge profile fields.");
        string Field(string name) => root.GetProperty(name).GetString() ?? throw new InvalidDataException("Missing " + name);
        if (Field("schema") != "studio.intel8080-bridge-profile-draft/v1" || Field("status") != "candidate-only")
            throw new InvalidDataException("Unsupported Bridge profile.");
        string lockName = Field("runtimeLock");
        if (Path.GetFileName(lockName) != lockName || lockName is "." or "..") throw new InvalidDataException("Runtime lock must be next to the profile.");
        JsonElement native = root.GetProperty("nativeFileSha256");
        if (native.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid native pins.");
        Dictionary<string, string> pins = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty p in native.EnumerateObject())
            if (!pins.TryAdd(p.Name, p.Value.GetString() ?? "")) throw new InvalidDataException("Duplicate native pin.");
        return new(SafeToolPaths.RequireCanonicalAbsolute(Field("runtimeDirectory")), Path.Combine(Path.GetDirectoryName(full)!, lockName),
            Field("runtimeLockSha256"), Field("distribution"), SafeToolPaths.RequireCanonicalAbsolute(Field("nativeDirectory")),
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(pins), SafeToolPaths.RequireCanonicalAbsolute(Field("projectionPath")), Field("projectionSha256"));
    }

    public async Task<byte[]> ReadPinnedProjectionAsync(CancellationToken token = default)
    {
        byte[] data = await ReadBoundedAsync(ProjectionPath, 1024 * 1024, token).ConfigureAwait(false);
        if (ProjectionSha256 is not { Length: 64 } || ProjectionSha256.Any(c => !char.IsAsciiHexDigit(c)) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(data), Convert.FromHexString(ProjectionSha256)))
            throw new InvalidDataException("STALE: Bridge projection differs from its selected profile pin.");
        return data;
    }

    private static async Task<byte[]> ReadBoundedAsync(string path, int limit, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        if (stream.Length is < 1 || stream.Length > limit) throw new InvalidDataException("Bridge profile or projection is outside its size bound.");
        byte[] bytes = new byte[(int)stream.Length]; await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new IOException("Bridge input changed while reading.");
        return bytes;
    }
}
