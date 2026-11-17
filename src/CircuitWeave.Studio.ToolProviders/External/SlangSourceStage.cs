using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.RtlSource.External.Lsp;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Materializes explicitly selected source bytes and generated LSP configuration.
/// The caller must separately confine the server and protect the stage against writers.
/// </summary>
public sealed class SlangSourceStage : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly List<string> _files = [];
    private readonly List<string> _directories = [];
    private bool _disposed;

    public string Root { get; }
    public PinnedHdlWorkspace Workspace { get; private set; } = null!;
    public IHdlCurrentSourceProbe SourceProbe { get; private set; } = null!;

    internal AppContainerInputTreeManifest CreateAppContainerInputManifest()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Dictionary<string, string> files = Workspace.Files.ToDictionary(file => file.RelativePath,
            file => AppContainerInputTreeManifest.Hash(Utf8.GetBytes(file.Utf8Text)),
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        files.Add("ext01.f", AppContainerInputTreeManifest.Hash(Utf8.GetBytes(Workspace.ExactFileList)));
        files.Add(".slang/server.json",
            AppContainerInputTreeManifest.Hash(Utf8.GetBytes(Workspace.ServerConfigurationJson)));
        string[] directories = ["", .. _directories.Select(path =>
            Path.GetRelativePath(Root, path).Replace('\\', '/'))];
        return new AppContainerInputTreeManifest(files, directories);
    }

    private SlangSourceStage(string root) => Root = root;

    public static async Task<SlangSourceStage> CreateAsync(string sourceRoot,
        IReadOnlyList<string> relativeFiles, string topModule,
        IReadOnlyList<string> includeDirectories, IReadOnlyDictionary<string, string> defines,
        CancellationToken cancellationToken = default)
        => await CreateCoreAsync(sourceRoot, relativeFiles, topModule, includeDirectories, defines,
            "cw-slang-", cancellationToken);

    internal static Task<SlangSourceStage> CreateYosysAsync(string sourceRoot,
        IReadOnlyList<string> relativeFiles, string topModule,
        IReadOnlyList<string> includeDirectories, IReadOnlyDictionary<string, string> defines,
        CancellationToken cancellationToken) => CreateCoreAsync(sourceRoot, relativeFiles, topModule,
            includeDirectories, defines, "cw-yosys-", cancellationToken);

    private static async Task<SlangSourceStage> CreateCoreAsync(string sourceRoot,
        IReadOnlyList<string> relativeFiles, string topModule,
        IReadOnlyList<string> includeDirectories, IReadOnlyDictionary<string, string> defines,
        string prefix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(relativeFiles);
        ArgumentNullException.ThrowIfNull(includeDirectories);
        ArgumentNullException.ThrowIfNull(defines);
        if (relativeFiles.Count is < 1 or > PinnedHdlWorkspace.MaximumFiles ||
            includeDirectories.Count > 32 || defines.Count > 64)
            throw new ArgumentException("Invalid source selection or context limits.");
        // Freeze caller-owned collections before validation or the first await.
        relativeFiles = Array.AsReadOnly(relativeFiles.ToArray());
        includeDirectories = Array.AsReadOnly(includeDirectories.ToArray());
        defines = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            defines.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal));
        if (relativeFiles.Count is < 1 or > PinnedHdlWorkspace.MaximumFiles ||
            includeDirectories.Count > 32 || defines.Count > 64)
            throw new ArgumentException("Invalid source selection or context limits.");
        string source = SafeToolPaths.RequireCanonicalAbsolute(sourceRoot);
        SafeToolPaths.CheckComponentsNoLinks(source, directory: true);
        string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
        DirectoryInfo directory = Directory.CreateTempSubdirectory(prefix);
        SlangSourceStage stage = new SlangSourceStage(directory.FullName);
        try
        {
            // Validate all relative paths and context before opening selected source files.
            _ = PinnedHdlWorkspace.Create(stage.Root, new string('0', 64), topModule,
                relativeFiles.Select(path => new HdlPinnedText(path, "", 1)),
                includeDirectories, defines);
            LocalSourceProbe probe = new LocalSourceProbe(source, relativeFiles);
            List<HdlPinnedText> inputs = new List<HdlPinnedText>(relativeFiles.Count);
            using IncrementalHash sourceHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            int total = 0;
            foreach (string relative in relativeFiles)
            {
                HdlSourceObservation observation = await probe.ReadCurrentAsync(relative, cancellationToken);
                total = checked(total + observation.Bytes.Length);
                if (total > 8 * 1024 * 1024)
                    throw new InvalidDataException("Selected HDL sources exceed 8 MiB.");
                byte[] pathBytes = Utf8.GetBytes(relative);
                sourceHash.AppendData(BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(pathBytes.Length)));
                sourceHash.AppendData(pathBytes);
                sourceHash.AppendData(SHA256.HashData(observation.Bytes));
                inputs.Add(new HdlPinnedText(relative, Utf8.GetString(observation.Bytes), 1));
            }
            stage.Workspace = PinnedHdlWorkspace.Create(stage.Root,
                Convert.ToHexString(sourceHash.GetHashAndReset()), topModule,
                inputs, includeDirectories, defines);
            stage.SourceProbe = probe;

            foreach (HdlPinnedFile file in stage.Workspace.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string target = Path.Combine(stage.Root, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                stage.EnsureDirectory(Path.GetDirectoryName(target)!);
                await stage.WriteNewAsync(target, Utf8.GetBytes(file.Utf8Text), cancellationToken);
            }
            foreach (string include in includeDirectories)
                stage.EnsureDirectory(Path.Combine(stage.Root, include.Replace('/', Path.DirectorySeparatorChar)));
            stage.EnsureDirectory(Path.Combine(stage.Root, ".slang"));
            await stage.WriteNewAsync(Path.Combine(stage.Root, "ext01.f"),
                Utf8.GetBytes(stage.Workspace.ExactFileList), cancellationToken);
            await stage.WriteNewAsync(Path.Combine(stage.Root, ".slang", "server.json"),
                Utf8.GetBytes(stage.Workspace.ServerConfigurationJson), cancellationToken);
            await stage.RequireCurrentAsync(cancellationToken);
            return stage;
        }
        catch
        {
            stage.Dispose();
            throw;
        }
    }

    /// <summary>Rejects changed sources, staged bytes, links and unexpected entries.</summary>
    public async Task RequireCurrentAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await Workspace.RequireCurrentAsync(SourceProbe, cancellationToken);
        SafeToolPaths.CheckComponentsNoLinks(Root, directory: true);
        Dictionary<string, byte[]> expectedFiles = Workspace.Files.ToDictionary(
            file => Path.Combine(Root, file.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            file => Utf8.GetBytes(file.Utf8Text), OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        expectedFiles.Add(Path.Combine(Root, "ext01.f"), Utf8.GetBytes(Workspace.ExactFileList));
        expectedFiles.Add(Path.Combine(Root, ".slang", "server.json"),
            Utf8.GetBytes(Workspace.ServerConfigurationJson));
        HashSet<string> expectedDirectories = new HashSet<string>(_directories,
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        Stack<string> pending = new Stack<string>();
        pending.Push(Root);
        int entries = 0;
        while (pending.TryPop(out string? directory))
        {
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++entries > 1024)
                    throw new InvalidDataException("Staging entry limit exceeded.");
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Staging links are not allowed.");
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (!expectedDirectories.Remove(entry))
                        throw new InvalidDataException("Unexpected staging directory.");
                    pending.Push(entry);
                    continue;
                }
                if (!expectedFiles.Remove(entry, out byte[]? expected))
                    throw new InvalidDataException("Unexpected staging file.");
                await using FileStream file = new FileStream(entry, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (file.Length != expected.Length)
                    throw new InvalidDataException("Staged file length changed.");
                byte[] actualHash = await SHA256.HashDataAsync(file, cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(actualHash, SHA256.HashData(expected)))
                    throw new InvalidDataException("Staged file contents changed.");
            }
        }
        if (expectedFiles.Count != 0 || expectedDirectories.Count != 0)
            throw new InvalidDataException("Staging entries are missing.");
        await Workspace.RequireCurrentAsync(SourceProbe, cancellationToken);
    }

    private void EnsureDirectory(string path)
    {
        if (string.Equals(path, Root, SafeToolPaths.Comparison)) return;
        if (Directory.Exists(path))
        {
            SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
            return;
        }
        EnsureDirectory(Path.GetDirectoryName(path)!);
        Directory.CreateDirectory(path);
        _directories.Add(path);
        SafeToolPaths.CheckComponentsNoLinks(path, directory: true);
    }

    private async Task WriteNewAsync(string path, byte[] bytes, CancellationToken token)
    {
        await using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 65536, FileOptions.Asynchronous);
        _files.Add(path);
        await stream.WriteAsync(bytes, token);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            SafeToolPaths.CheckComponentsNoLinks(Root, directory: true);
            foreach (string file in _files)
            {
                string parent = Path.GetDirectoryName(file)!;
                SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
                File.Delete(file);
            }
            foreach (string? directory in _directories.AsEnumerable().Reverse())
            {
                SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
                Directory.Delete(directory);
            }
            Directory.Delete(Root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private sealed class LocalSourceProbe : IHdlCurrentSourceProbe
    {
        private readonly string _root;
        private readonly HashSet<string> _files;

        public LocalSourceProbe(string root, IEnumerable<string> files)
        {
            _root = root;
            _files = new HashSet<string>(files, StringComparer.Ordinal);
        }

        public async Task<HdlSourceObservation> ReadCurrentAsync(string relativePath, CancellationToken token)
        {
            if (!_files.Contains(relativePath))
                throw new InvalidDataException("Source is outside the selected file set.");
            string path = SafeToolPaths.RequireCanonicalAbsolute(Path.Combine(_root,
                relativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!SafeToolPaths.IsWithin(_root, path))
                throw new InvalidDataException("Source escapes the selected root.");
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length > PinnedHdlWorkspace.MaximumFileBytes)
                throw new InvalidDataException("Selected HDL source exceeds 1 MiB.");
            byte[] bytes = new byte[(int)file.Length];
            await file.ReadExactlyAsync(bytes, token);
            if (file.ReadByte() != -1)
                throw new InvalidDataException("Selected HDL source changed during read.");
            return new HdlSourceObservation(bytes, 1);
        }
    }
}
