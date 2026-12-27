using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Validates a prebuilt Bridge bundle against an externally pinned lock; does not authorize execution.</summary>
public sealed record Intel8080BridgeRuntimeLock(IReadOnlyDictionary<string, string> Files, string LockSha256)
{
    public const int MaximumFiles = 1024;
    public const long MaximumTotalBytes = 256L * 1024 * 1024;
    private const long MaximumFileBytes = 64L * 1024 * 1024;
    private const string Executable = "HardwareBridge.Intel8080.AddMlir";

    public static async Task<Intel8080BridgeRuntimeLock> VerifyAsync(string runtimeDirectory, string lockPath,
        string expectedLockSha256, CancellationToken token = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Bridge runtime verification requires Windows.");
        if (expectedLockSha256 is not { Length: 64 } || expectedLockSha256.Any(c => !char.IsAsciiHexDigit(c)))
            throw new InvalidDataException("An externally pinned Bridge lock SHA-256 is required.");
        string root = SafeToolPaths.RequireCanonicalAbsolute(runtimeDirectory);
        string manifest = SafeToolPaths.RequireCanonicalAbsolute(lockPath);
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(manifest, directory: false);
        byte[] json;
        await using (FileStream stream = new(manifest, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous))
        {
            if (stream.Length is < 1 or > 1024 * 1024) throw new InvalidDataException("Bridge runtime lock exceeds its bound.");
            long expectedLength = stream.Length;
            json = new byte[checked((int)expectedLength)];
            await stream.ReadExactlyAsync(json, token);
            if (stream.Length != expectedLength || stream.ReadByte() != -1)
                throw new IOException("Bridge runtime lock changed while reading.");
        }
        string lockSha = Convert.ToHexString(SHA256.HashData(json));
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(lockSha), Convert.FromHexString(expectedLockSha256)))
            throw new InvalidDataException("STALE: Bridge runtime lock differs from its external SHA-256 pin.");
        using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement data = document.RootElement;
        if (data.ValueKind != JsonValueKind.Object || data.EnumerateObject().Count() != 3 ||
            data.GetProperty("schema").GetString() != "studio.intel8080-bridge-runtime-lock/v1" ||
            data.GetProperty("entrypoint").GetString() != Executable)
            throw new InvalidDataException("Unsupported Bridge runtime lock.");
        JsonElement files = data.GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() is < 1 or > MaximumFiles)
            throw new InvalidDataException("Invalid Bridge runtime file count.");
        Dictionary<string, string> pins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (JsonElement entry in files.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (entry.ValueKind != JsonValueKind.Object || entry.EnumerateObject().Count() != 3)
                throw new InvalidDataException("Invalid Bridge runtime entry.");
            string relative = entry.GetProperty("path").GetString() ?? "";
            string sha = entry.GetProperty("sha256").GetString() ?? "";
            long length = entry.GetProperty("length").GetInt64();
            if (!Regex.IsMatch(relative, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z", RegexOptions.CultureInvariant) ||
                relative.Split('/').Any(x => x is "." or "..") || sha.Length != 64 || sha.Any(c => !char.IsAsciiHexDigit(c)) ||
                length is < 0 or > MaximumFileBytes || !pins.TryAdd(relative, sha.ToUpperInvariant()))
                throw new InvalidDataException("Invalid or duplicate Bridge runtime pin.");
            total = checked(total + length);
            if (total > MaximumTotalBytes) throw new InvalidDataException("Bridge runtime exceeds its byte limit.");
            string file = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(file, directory: false);
            await using FileStream input = new(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (input.Length != length)
                throw new InvalidDataException("STALE: Bridge runtime file differs from its pin: " + relative);
            byte[] digest = await SHA256.HashDataAsync(input, token);
            if (input.Length != length || !CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(sha)))
                throw new InvalidDataException("STALE: Bridge runtime file differs from its pin: " + relative);
        }
        if (!pins.ContainsKey(Executable)) throw new InvalidDataException("Bridge entrypoint is missing.");
        // Reject unpinned files and directory links without traversing those links.
        Stack<string> pending = new Stack<string>(); pending.Push(root); int entries = 0;
        while (pending.TryPop(out string? directory))
            foreach (string path in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                if (++entries > MaximumFiles * 3) throw new InvalidDataException("Bridge runtime inventory exceeds its bound.");
                FileAttributes attr = File.GetAttributes(path);
                if ((attr & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked Bridge runtime entry refused.");
                if ((attr & FileAttributes.Directory) != 0) pending.Push(path);
                else if (!pins.ContainsKey(Path.GetRelativePath(root, path).Replace('\\', '/')))
                    throw new InvalidDataException("Unpinned Bridge runtime file refused.");
            }
        return new(new ReadOnlyDictionary<string, string>(pins), lockSha);
    }
}
