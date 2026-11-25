// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Passive bounded identity for the nextpnr package's embedded CPython library tree.
/// This does not make arbitrary Python hooks safe or authorize nextpnr execution.
/// </summary>
public sealed class NextpnrPythonRuntimeSnapshot
{
    private const int MaximumConcurrentFileHashes = 8;
    public const long MaximumTotalBytes = 320L * 1024 * 1024;
    public const long MaximumFileBytes = 64L * 1024 * 1024;
    public const int MaximumFileCount = 12_000;
    public const int MaximumTreeEntries = 20_000;

    private NextpnrPythonRuntimeSnapshot(string libraryDirectory, string identitySha256,
        int fileCount, long totalBytes)
    {
        LibraryDirectory = libraryDirectory;
        IdentitySha256 = identitySha256;
        FileCount = fileCount;
        TotalBytes = totalBytes;
    }

    public string LibraryDirectory { get; }
    public string IdentitySha256 { get; }
    public int FileCount { get; }
    public long TotalBytes { get; }

    public static async Task<NextpnrPythonRuntimeSnapshot> CaptureAsync(string executablePath,
        CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        if (!Path.GetFileName(executable).Equals("nextpnr-ice40.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("nextpnr Python runtime inventory requires the pinned nextpnr-ice40.exe.");
        string bin = Path.GetDirectoryName(executable)!;
        string suiteRoot = SafeToolPaths.RequireCanonicalAbsolute(Directory.GetParent(bin)?.FullName ??
            throw new InvalidDataException("nextpnr-ice40 must be below its package bin directory."));
        string library = SafeToolPaths.RequireCanonicalAbsolute(Path.Combine(suiteRoot, "lib", "python3.11"));
        SafeToolPaths.CheckComponentsNoLinks(executable, directory: false);
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        using StudioSecureFileTree secureTree = StudioSecureFileTree.Open(library);

        HashSet<string> pathKeysIgnoreCase = new(StringComparer.OrdinalIgnoreCase);
        ConcurrentDictionary<string, (long Length, string Sha256)> files = new(StringComparer.Ordinal);
        using CancellationTokenSource workersStop = CancellationTokenSource.CreateLinkedTokenSource(token);
        Channel<(string Path, string Relative)> pendingFiles = Channel.CreateBounded<(string, string)>(
            new BoundedChannelOptions(MaximumConcurrentFileHashes * 2)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleWriter = true,
                SingleReader = false
            });
        long totalBytes = 0;
        int fileCount = 0;
        Task[] workers = Enumerable.Range(0, MaximumConcurrentFileHashes)
            .Select(_ => Task.Run(async () =>
            {
                try
                {
                    await foreach ((string path, string relative) in pendingFiles.Reader
                        .ReadAllAsync(workersStop.Token))
                    {
                        try
                        {
                            StudioSecureFileHash snapshot = secureTree.HashRegularFile(
                                relative, MaximumFileBytes, workersStop.Token);
                            if (Interlocked.Add(ref totalBytes, snapshot.ByteLength) > MaximumTotalBytes)
                                throw new InvalidDataException(
                                    "nextpnr Python library tree exceeds its file or aggregate byte bound.");
                            if (!files.TryAdd(relative, (snapshot.ByteLength, snapshot.Sha256)))
                                throw new InvalidDataException(
                                    "nextpnr Python library tree contains a duplicate relative path.");
                        }
                        catch
                        {
                            workersStop.Cancel();
                            throw;
                        }
                    }
                }
                catch
                {
                    workersStop.Cancel();
                    throw;
                }
            }, CancellationToken.None)).ToArray();
        Stack<string> directories = new();
        directories.Push(library);
        int entries = 0;
        try
        {
            while (directories.Count > 0)
            {
                workersStop.Token.ThrowIfCancellationRequested();
                string directory = directories.Pop();
                SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
                foreach (string childDirectory in Directory.EnumerateDirectories(directory))
                {
                    workersStop.Token.ThrowIfCancellationRequested();
                    if (++entries > MaximumTreeEntries)
                        throw new InvalidDataException("nextpnr Python library tree exceeds its entry bound.");
                    CheckDirectChildNoLinks(childDirectory, directory: true);
                    string relative = NormalizeRelative(library, childDirectory);
                    if (!pathKeysIgnoreCase.Add(relative))
                        throw new InvalidDataException("nextpnr Python library tree contains a case-colliding path.");
                    directories.Push(childDirectory);
                }
                foreach (string file in Directory.EnumerateFiles(directory))
                {
                    workersStop.Token.ThrowIfCancellationRequested();
                    if (++entries > MaximumTreeEntries || fileCount >= MaximumFileCount)
                        throw new InvalidDataException("nextpnr Python library tree exceeds its file or entry bound.");
                    CheckDirectChildNoLinks(file, directory: false);
                    string relative = NormalizeRelative(library, file);
                    if (!pathKeysIgnoreCase.Add(relative))
                        throw new InvalidDataException("nextpnr Python library tree contains a case-colliding path.");
                    fileCount++;
                    await pendingFiles.Writer.WriteAsync((file, relative), workersStop.Token);
                }
            }
            pendingFiles.Writer.TryComplete();
            await Task.WhenAll(workers);
        }
        catch
        {
            workersStop.Cancel();
            pendingFiles.Writer.TryComplete();
            try { await Task.WhenAll(workers); }
            catch { }
            Exception? workerFailure = workers.SelectMany(worker => worker.Exception?.Flatten().InnerExceptions ?? [])
                .FirstOrDefault(exception => exception is not OperationCanceledException);
            if (workerFailure is not null)
                ExceptionDispatchInfo.Capture(workerFailure).Throw();
            throw;
        }
        if (fileCount == 0)
            throw new InvalidDataException("nextpnr Python library tree is empty.");
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        return new NextpnrPythonRuntimeSnapshot(library,
            ComputeIdentity(files), fileCount, Interlocked.Read(ref totalBytes));
    }

    private static void CheckDirectChildNoLinks(string path, bool directory)
    {
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0 ||
            ((attributes & FileAttributes.Directory) != 0) != directory)
            throw new IOException("nextpnr Python tree contains a linked or unexpected filesystem entry.");
    }

    private static string NormalizeRelative(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        if (Path.IsPathRooted(relative) || relative is "." or ".." || relative.StartsWith("../", StringComparison.Ordinal) ||
            relative.Contains(':') || relative.Split('/').Any(part => part.Length == 0 || part is "." or ".."))
            throw new InvalidDataException("nextpnr Python library tree contains an unsafe relative path.");
        return relative;
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, (long Length, string Sha256)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count is < 1 or > MaximumFileCount)
            throw new InvalidDataException("nextpnr Python runtime identity file count is outside policy.");
        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (KeyValuePair<string, (long Length, string Sha256)> file in files)
        {
            string normalized = file.Key.Replace('\\', '/');
            if (normalized != file.Key || Path.IsPathRooted(normalized) || normalized.StartsWith("../", StringComparison.Ordinal) ||
                normalized.Contains(':') || normalized.Split('/').Any(part => part.Length == 0 || part is "." or "..") ||
                !paths.Add(normalized))
                throw new InvalidDataException("nextpnr Python runtime identity contains an unsafe or duplicate relative path.");
            if (file.Value.Length < 0 || file.Value.Length > MaximumFileBytes ||
                file.Value.Sha256 is not { Length: 64 } || file.Value.Sha256.Any(c => !Uri.IsHexDigit(c)))
                throw new InvalidDataException("nextpnr Python runtime identity contains an invalid file pin.");
            totalBytes = checked(totalBytes + file.Value.Length);
            if (totalBytes > MaximumTotalBytes)
                throw new InvalidDataException("nextpnr Python runtime identity exceeds its aggregate byte bound.");
        }
        string canonical = string.Join('\n', files.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                x.Value.Sha256.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public bool Matches(NextpnrIce40RuntimeProfile profile) => profile is not null &&
        SafeToolPaths.Equal(LibraryDirectory, profile.PythonLibraryDirectory) &&
        string.Equals(IdentitySha256, profile.PythonTreeIdentitySha256, StringComparison.OrdinalIgnoreCase) &&
        FileCount == profile.PythonFileCount && TotalBytes == profile.PythonTotalBytes;
}
