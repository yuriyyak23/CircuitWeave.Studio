using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Bounded observation of dot.exe, direct-bin DLLs, and all files under the
/// explicitly selected Graphviz plugin/config directory. This is not launch
/// approval, publisher authentication, or complete dependency closure.
/// </summary>
public sealed class GraphvizRuntimeSnapshot
{
    public const int MaximumEntries = 8192;
    public const int MaximumFiles = 2048;
    public const int MaximumDepth = 32;
    public const long MaximumFileBytes = 256L * 1024 * 1024;
    public const long MaximumTotalBytes = 1024L * 1024 * 1024;

    private static readonly Regex SafeSegment = new("\\A[A-Za-z0-9][A-Za-z0-9._+ -]{0,127}\\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex DllName = new("\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,123}\\.dll\\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex PluginConfigName = new("\\Aconfig[0-9]*\\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private GraphvizRuntimeSnapshot(string executablePath, string pluginDirectory,
        SortedDictionary<string, string> fileSha256, string identitySha256)
    {
        ExecutablePath = executablePath;
        PluginDirectory = pluginDirectory;
        FileSha256 = fileSha256;
        IdentitySha256 = identitySha256;
    }

    public string ExecutablePath { get; }
    public string PluginDirectory { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }

    public static async Task<GraphvizRuntimeSnapshot> CaptureAsync(string executablePath,
        string pluginDirectory, CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        string pluginRoot = SafeToolPaths.RequireCanonicalAbsolute(pluginDirectory);
        if (!Path.GetFileName(executable).Equals("dot.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Graphviz runtime identity is pinned to dot.exe.");

        string bin = Path.GetDirectoryName(executable)!;
        string installRoot = Directory.GetParent(bin)?.FullName ??
            throw new InvalidDataException("Graphviz executable must be below an installation root.");
        installRoot = SafeToolPaths.RequireCanonicalAbsolute(installRoot);
        if (!SafeToolPaths.IsWithin(installRoot, pluginRoot) ||
            (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(executable)!).DriveType == DriveType.Network))
            throw new IOException("Graphviz plugin/config directory must be under the local installation root.");
        SafeToolPaths.CheckComponentsNoLinks(installRoot, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(executable, directory: false);
        SafeToolPaths.CheckComponentsNoLinks(pluginRoot, directory: true);

        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        List<string> executableAndDlls = [executable];
        int binVisited = 0;
        string[] binEntries = EnumerateBounded(bin, ref binVisited, includeDirectories: true);
        // The helper's traversal counter is needed only for the plugin tree. The direct
        // bin inventory is capped separately and is not recursively traversed.
        if (binEntries.Length > MaximumEntries)
            throw new InvalidDataException("Graphviz bin entry limit exceeded.");
        HashSet<string> dllNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (string path in binEntries)
        {
            token.ThrowIfCancellationRequested();
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Graphviz bin contains a reparse point.");
            if ((attributes & FileAttributes.Directory) != 0) continue;
            string name = Path.GetFileName(path);
            if (!Path.GetExtension(name).Equals(".dll", StringComparison.OrdinalIgnoreCase)) continue;
            if (!DllName.IsMatch(name) || !dllNames.Add(name))
                throw new InvalidDataException("Unsupported or case-aliased Graphviz bin DLL.");
            executableAndDlls.Add(path);
        }

        int visited = 0;
        List<string> pluginFiles = EnumeratePluginFiles(pluginRoot, ref visited, 0);
        if (visited > MaximumEntries) throw new InvalidDataException("Graphviz plugin/config entry limit exceeded.");
        if (!pluginFiles.Any(path => PluginConfigName.IsMatch(Path.GetFileName(path))))
            throw new InvalidDataException("Selected Graphviz GVBINDIR has no config[version] plugin index.");

        if (executableAndDlls.Count + pluginFiles.Count > MaximumFiles)
            throw new InvalidDataException("Graphviz runtime file count exceeds the bound.");
        ByteBudget budget = new();
        foreach (string path in executableAndDlls.OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            string key = Path.GetFullPath(path).Equals(executable, SafeToolPaths.Comparison)
                ? "bin/dot.exe" : "bin/" + Path.GetFileName(path);
            string hash = await HashCheckedAsync(path,
                Path.GetFullPath(path).Equals(executable, SafeToolPaths.Comparison) ? executable : null,
                budget, token);
            hashes.Add(key, hash);
        }

        foreach (string path in pluginFiles.OrderBy(x => Path.GetRelativePath(pluginRoot, x), StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            string relative = Path.GetRelativePath(pluginRoot, path).Replace(Path.DirectorySeparatorChar, '/');
            string key = "plugins/" + relative;
            string hash = await HashCheckedAsync(path, executable: null, budget, token);
            if (!hashes.TryAdd(key, hash))
                throw new InvalidDataException("Graphviz runtime path alias or duplicate key.");
        }

        string identity = ComputeIdentity(hashes);
        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(pluginRoot, directory: true);
        int afterBinVisited = 0;
        string[] binAfter = EnumerateBounded(bin, ref afterBinVisited, includeDirectories: true);
        int afterVisited = 0;
        List<string> pluginAfter = EnumeratePluginFiles(pluginRoot, ref afterVisited, 0);
        string[] beforeDlls = binEntries.Where(path => !Directory.Exists(path) &&
                Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetFileName(path)!).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        string[] afterDlls = binAfter.Where(path => !Directory.Exists(path) &&
                Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetFileName(path)!).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        string[] beforePlugin = pluginFiles.Select(x => Path.GetRelativePath(pluginRoot, x).Replace(Path.DirectorySeparatorChar, '/'))
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        string[] afterPlugin = pluginAfter.Select(x => Path.GetRelativePath(pluginRoot, x).Replace(Path.DirectorySeparatorChar, '/'))
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        if (binAfter.Length > MaximumEntries || !beforeDlls.SequenceEqual(afterDlls, StringComparer.OrdinalIgnoreCase) ||
            !beforePlugin.SequenceEqual(afterPlugin, StringComparer.Ordinal))
            throw new InvalidDataException("STALE: Graphviz runtime inventory changed during capture.");
        foreach (string path in executableAndDlls.Concat(pluginFiles))
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);

        return new(executable, pluginRoot, hashes, identity);
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        GraphvizRuntimeSnapshot current = await CaptureAsync(ExecutablePath, PluginDirectory, token);
        if (!string.Equals(current.IdentitySha256, IdentitySha256, StringComparison.Ordinal) ||
            current.FileSha256.Count != FileSha256.Count ||
            current.FileSha256.Any(x => !FileSha256.TryGetValue(x.Key, out string? hash) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), Convert.FromHexString(x.Value))))
            throw new InvalidDataException("STALE: Graphviz runtime identity changed.");
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> hashes)
    {
        string canonical = string.Join('\n', hashes.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static string[] EnumerateBounded(string root, ref int counter, bool includeDirectories)
    {
        List<string> result = [];
        foreach (string path in Directory.EnumerateFileSystemEntries(root))
        {
            if (++counter > MaximumEntries) throw new InvalidDataException("Graphviz bin entry limit exceeded.");
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Graphviz bin contains a reparse point.");
            if (includeDirectories || (attributes & FileAttributes.Directory) == 0) result.Add(path);
        }
        return result.ToArray();
    }

    private static List<string> EnumeratePluginFiles(string directory, ref int visited, int depth)
    {
        if (depth > MaximumDepth) throw new InvalidDataException("Graphviz plugin/config depth limit exceeded.");
        SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
        List<string> result = [];
        foreach (string path in Directory.EnumerateFileSystemEntries(directory)
                     .OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            if (++visited > MaximumEntries) throw new InvalidDataException("Graphviz plugin/config entry limit exceeded.");
            string name = Path.GetFileName(path);
            if (!SafeSegment.IsMatch(name) || name.EndsWith(' ') || name.EndsWith('.'))
                throw new InvalidDataException("Unsupported Graphviz plugin/config path segment.");
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Graphviz plugin/config tree contains a reparse point.");
            if ((attributes & FileAttributes.Directory) != 0)
                result.AddRange(EnumeratePluginFiles(path, ref visited, depth + 1));
            else
                result.Add(path);
        }
        return result;
    }

    private static async Task<string> HashCheckedAsync(string path, string? executable,
        ByteBudget budget, CancellationToken token)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long length = stream.Length;
        if (length is < 1 or > MaximumFileBytes || !budget.Add(length))
            throw new InvalidDataException("Graphviz runtime file or aggregate size exceeds its bound.");
        if (executable is not null || Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            ValidatePe(stream, executable is not null, Path.GetFileName(path));
        stream.Position = 0;
        byte[] digest = await SHA256.HashDataAsync(stream, token);
        if (stream.Length != length) throw new InvalidDataException("STALE: Graphviz runtime file changed while reading.");
        return Convert.ToHexString(digest);
    }

    private static void ValidatePe(string path, string? executable, string key)
    {
        if (!OperatingSystem.IsWindows()) return;
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        ValidatePe(stream, executable is not null, key);
    }

    private static void ValidatePe(FileStream stream, bool executable, string name)
    {
        try
        {
            using PEReader reader = new(stream, PEStreamOptions.LeaveOpen);
            PEHeaders headers = reader.PEHeaders;
            if (headers.PEHeader?.Magic != PEMagic.PE32Plus || headers.CoffHeader.Machine != Machine.Amd64 ||
                headers.IsDll == executable || headers.CorHeader is not null)
                throw new InvalidDataException("Graphviz runtime must use native AMD64 PE32+ files of the expected type: " + name);
        }
        catch (BadImageFormatException ex)
        {
            throw new InvalidDataException("Malformed Graphviz runtime PE: " + name, ex);
        }
    }

    private sealed class ByteBudget
    {
        private long _total;
        public bool Add(long length)
        {
            if (length > MaximumTotalBytes - _total) return false;
            _total += length;
            return true;
        }
    }
}
