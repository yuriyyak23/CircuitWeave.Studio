using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record PythonRuntimeDifference(string Path, string Change);
public sealed record PythonRuntimeComparison(int Added, int Removed, int Changed,
    IReadOnlyList<PythonRuntimeDifference> Examples);

/// <summary>Read-only byte inventory of two explicitly selected trees, not an execution grant or dependency audit.</summary>
public sealed class PythonRuntimeSnapshot
{
    private const int MaxEntries = 50000;
    private const long MaxBytes = 2L * 1024 * 1024 * 1024;
    private const long MaxFileBytes = 256L * 1024 * 1024;
    public string? BaseDirectory { get; }
    public string VenvDirectory { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }

    private PythonRuntimeSnapshot(string? baseDirectory, string venvDirectory, Dictionary<string, string> hashes)
    {
        BaseDirectory = baseDirectory;
        VenvDirectory = venvDirectory;
        FileSha256 = new ReadOnlyDictionary<string, string>(hashes);
        string canonical = string.Join('\n', hashes.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value)) + "\n";
        IdentitySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static async Task<PythonRuntimeSnapshot> CaptureAsync(string baseDirectory, string venvDirectory,
        CancellationToken token = default)
    {
        string baseRoot = SafeToolPaths.RequireCanonicalAbsolute(baseDirectory);
        string venvRoot = SafeToolPaths.RequireCanonicalAbsolute(venvDirectory);
        SafeToolPaths.CheckComponentsNoLinks(baseRoot, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(venvRoot, directory: true);
        if (SafeToolPaths.IsWithin(baseRoot, venvRoot) || SafeToolPaths.IsWithin(venvRoot, baseRoot) ||
            SafeToolPaths.Equal(baseRoot, venvRoot))
            throw new ArgumentException("Select separate, non-overlapping Python and venv directories.");
        return await CaptureCoreAsync(baseRoot, venvRoot, token).ConfigureAwait(false);
    }

    /// <summary>Capture a self-contained development venv without inventing a separate base interpreter root.</summary>
    public static async Task<PythonRuntimeSnapshot> CaptureVenvAsync(string venvDirectory,
        CancellationToken token = default)
    {
        string venvRoot = SafeToolPaths.RequireCanonicalAbsolute(venvDirectory);
        SafeToolPaths.CheckComponentsNoLinks(venvRoot, directory: true);
        return await CaptureCoreAsync(null, venvRoot, token).ConfigureAwait(false);
    }

    private static async Task<PythonRuntimeSnapshot> CaptureCoreAsync(string? baseRoot, string venvRoot,
        CancellationToken token)
    {
        List<(string Key, string Path)> entries = new List<(string Key, string Path)>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int count = 0;
        IEnumerable<(string Label, string Root)> roots = baseRoot is null
            ? [("venv", venvRoot)]
            : [("python", baseRoot), ("venv", venvRoot)];
        foreach ((string label, string root) in roots)
        {
            Stack<string> pending = new Stack<string>(); pending.Push(root);
            while (pending.Count != 0)
            {
                token.ThrowIfCancellationRequested();
                string directory = pending.Pop();
                SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
                foreach (string item in Directory.EnumerateFileSystemEntries(directory))
                {
                    token.ThrowIfCancellationRequested();
                    if (++count > MaxEntries) throw new InvalidDataException("Python runtime entry limit exceeded.");
                    FileAttributes attributes = File.GetAttributes(item);
                    if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Runtime links are not allowed.");
                    string relative = Path.GetRelativePath(root, item).Replace('\\', '/');
                    if (relative.Length > 1024 || relative.Any(c => char.IsControl(c) || c == ':'))
                        throw new InvalidDataException("Unsupported runtime path.");
                    string key = label + "/" + relative;
                    if (!seen.Add(key)) throw new InvalidDataException("Case-aliased runtime entries are not allowed.");
                    if ((attributes & FileAttributes.Directory) != 0) pending.Push(item);
                    else entries.Add((key, item));
                }
            }
        }
        if (entries.Count == 0) throw new InvalidDataException("Empty Python runtime inventory.");
        Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        long total = 0;
        foreach ((string? key, string? path) in entries.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = file.Length;
            if (length > MaxFileBytes || (total = checked(total + length)) > MaxBytes)
                throw new InvalidDataException("Python runtime byte limit exceeded.");
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[65536];
            long remaining = length;
            while (remaining > 0)
            {
                int read = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), token);
                if (read == 0) throw new InvalidDataException("Runtime file shrank while hashing.");
                hash.AppendData(buffer, 0, read);
                remaining -= read;
            }
            if (file.ReadByte() != -1 || file.Length != length)
                throw new InvalidDataException("Runtime file changed length while hashing.");
            hashes.Add(key, Convert.ToHexString(hash.GetHashAndReset()));
        }
        return new PythonRuntimeSnapshot(baseRoot, venvRoot, hashes);
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        PythonRuntimeSnapshot current = await CaptureCurrentModeAsync(token);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(IdentitySha256), Convert.FromHexString(current.IdentitySha256)))
            throw new InvalidDataException("STALE: Python runtime inventory changed.");
    }

    /// <summary>Compare file inventories only; empty directories and non-file dependencies are outside the identity.</summary>
    public async Task<PythonRuntimeComparison> CompareCurrentAsync(CancellationToken token = default)
    {
        PythonRuntimeSnapshot current = await CaptureCurrentModeAsync(token);
        List<PythonRuntimeDifference> examples = new List<PythonRuntimeDifference>();
        int added = 0, removed = 0, changed = 0;
        foreach (string? key in FileSha256.Keys.Union(current.FileSha256.Keys, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            bool before = FileSha256.TryGetValue(key, out string? oldHash);
            bool after = current.FileSha256.TryGetValue(key, out string? newHash);
            string? change = !before ? "added" : !after ? "removed" : oldHash != newHash ? "changed" : null;
            if (change is null) continue;
            if (change == "added") added++; else if (change == "removed") removed++; else changed++;
            if (examples.Count < 100) examples.Add(new(key, change));
        }
        return new(added, removed, changed, examples.AsReadOnly());
    }

    private Task<PythonRuntimeSnapshot> CaptureCurrentModeAsync(CancellationToken token) =>
        BaseDirectory is null
            ? CaptureVenvAsync(VenvDirectory, token)
            : CaptureAsync(BaseDirectory, VenvDirectory, token);
}
