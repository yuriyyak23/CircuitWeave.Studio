using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Security.Cryptography;
namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Shared isolation implementation; callers validate exact executable and arguments.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsPinnedToolAppContainer
{
    public static async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, string fileName,
        string stagePrefix, string arguments, CancellationToken cancellationToken,
        ulong? testOnlyJobMemoryLimitBytes = null,
        Action<string, string, string>? testOnlyBeforeProcessCreate = null,
        Action<uint, string, string, string>? testOnlyAfterProcessCreate = null,
        Action<string, string, string>? testOnlyAfterPrivateStageFileCopied = null,
        long? testOnlyMaximumPrivateTempBytes = null)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Tool confinement requires Windows x64.");
        if (!string.Equals(Path.GetFileName(launch.ExecutablePath), fileName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected the pinned executable.");
        string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(launch.WorkingDirectory, directory: true);
        if (!SafeToolPaths.Equal(Path.GetDirectoryName(launch.WorkingDirectory)!, temp) ||
            !Path.GetFileName(launch.WorkingDirectory).StartsWith(stagePrefix, StringComparison.Ordinal))
            throw new InvalidDataException("Expected a temporary Studio tool stage.");
        using WindowsAppContainerRunJournal journal = WindowsAppContainerRunJournal.Begin();
        string installPath = Path.Combine(journal.RunDirectory, "install");
        Dictionary<string, string> installPins = new(StringComparer.OrdinalIgnoreCase)
        { [fileName] = launch.ExecutableSha256 };
        journal.PlanDirectory("install", installPath, installPins, [""]);
        Directory.CreateDirectory(installPath);
        DirectoryInfo install = new(installPath);
        string exe = Path.Combine(install.FullName, fileName);
        string profile = "CircuitWeave.Tool." + journal.RunId;
        journal.PlanProfile(profile);
        IntPtr sid = IntPtr.Zero;
        DirectoryInfo? privateStage = null;
        try
        {
            await using (FileStream source = new FileStream(launch.ExecutablePath, FileMode.Open, FileAccess.Read,
                FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (FileStream destination = new FileStream(exe, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await source.CopyToAsync(destination, cancellationToken);
            string hash = await SafeToolPaths.HashNativeExecutableAsync(exe, cancellationToken);
            if (!hash.Equals(launch.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("STALE: executable copy differs from its pin.");
            int hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profile, profile,
                "CircuitWeave temporary tool process", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            SecurityIdentifier container = new SecurityIdentifier(sid);
            string privateTemp = journal.CreatePrivateTempDirectory(container, profile);
            AppContainerInputTreeManifest installTree = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [fileName] = hash }, [""]);
            AppContainerInputTreeManifest workingTree = launch.AppContainerInputTree ??
                new AppContainerInputTreeManifest(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]);
            string privateStagePath = Path.Combine(journal.RunDirectory, "stage");
            journal.PlanDirectory("private-stage", privateStagePath, workingTree.FileSha256, workingTree.Directories);
            privateStage = await CopyInputTreeAsync(launch.WorkingDirectory, workingTree, stagePrefix,
                cancellationToken, privateStagePath, testOnlyAfterPrivateStageFileCopied is null ? null :
                    copiedFile => testOnlyAfterPrivateStageFileCopied(install.FullName, privateStagePath, profile));
            ToolLaunchSpec privateLaunch = new ToolLaunchSpec(launch.ExecutablePath, privateStage.FullName,
                launch.Arguments, launch.Environment, launch.MaximumOutputBytesPerStream,
                launch.ExecutableSha256, launch.MaximumInputBytes, workingTree);
            await using WindowsAppContainerReadOnlyTreeLease installLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(install.FullName,
                    installTree.FileSha256, installTree.Directories, container, cancellationToken);
            await using WindowsAppContainerReadOnlyTreeLease workingLease =
                await WindowsAppContainerReadOnlyTreeLease.AcquireAsync(privateStage.FullName,
                    workingTree.FileSha256, workingTree.Directories, container, cancellationToken);
            testOnlyBeforeProcessCreate?.Invoke(install.FullName, privateStage.FullName, profile);
            return await WindowsSlangAppContainerRunner.RunOneShotAsync(exe, arguments, privateLaunch, sid,
                cancellationToken, privateTemp, testOnlyJobMemoryLimitBytes: testOnlyJobMemoryLimitBytes,
                testOnlyAfterProcessCreate: testOnlyAfterProcessCreate,
                testOnlyAppContainerProfileName: testOnlyAfterProcessCreate is null ? null : profile,
                childCreated: journal.RecordChild,
                maximumPrivateTempBytes: testOnlyMaximumPrivateTempBytes ?? WindowsAppContainerRunJournal.MaximumPrivateTempBytes);
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            try { journal.CleanupAndComplete(); }
            catch (Exception ex) { throw new ToolCleanupUnconfirmedException("AppContainer journal cleanup unconfirmed.", ex); }
        }
    }

    internal static async Task<DirectoryInfo> CopyInputTreeAsync(string sourceRoot,
        AppContainerInputTreeManifest manifest, string stagePrefix, CancellationToken token,
        string? targetPath = null, Action<string>? testOnlyAfterFileCopied = null)
    {
        sourceRoot = SafeToolPaths.RequireCanonicalAbsolute(sourceRoot);
        SafeToolPaths.CheckComponentsNoLinks(sourceRoot, directory: true);
        if (manifest.FileSha256.Count > 1024 || manifest.Directories.Count > 1024)
            throw new InvalidDataException("Input tree entry limit exceeded before private staging.");

        HashSet<string> expectedFiles = new HashSet<string>(manifest.FileSha256.Keys.Select(NormalizeManifestPath),
            StringComparer.OrdinalIgnoreCase);
        HashSet<string> expectedDirs = new HashSet<string>(manifest.Directories.Select(NormalizeManifestPath),
            StringComparer.OrdinalIgnoreCase) { "" };
        if (expectedFiles.Count != manifest.FileSha256.Count || expectedDirs.Count != manifest.Directories.Count)
            throw new InvalidDataException("Duplicate path in the AppContainer input manifest.");
        foreach (string relative in expectedFiles)
            if (!manifest.FileSha256.TryGetValue(relative, out string? digest) || digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
                throw new InvalidDataException("Invalid file pin in the AppContainer input manifest.");
        HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "" };
        Stack<string> pending = new Stack<string>();
        pending.Push(sourceRoot);
        long total = 0;
        int entryCount = 0;
        while (pending.TryPop(out string? directory))
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++entryCount > 1024) throw new InvalidDataException("Input tree entry limit exceeded.");
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Links are not allowed in an AppContainer input tree.");
                string relative = Path.GetRelativePath(sourceRoot, entry).Replace('\\', '/');
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (!dirs.Add(relative)) throw new InvalidDataException("Duplicate path in the AppContainer input tree.");
                    pending.Push(entry);
                }
                else
                {
                    if (!files.Add(relative)) throw new InvalidDataException("Duplicate path in the AppContainer input tree.");
                    total = checked(total + new FileInfo(entry).Length);
                    if (total > WindowsAppContainerReadOnlyTreeLease.MaximumBytes)
                        throw new InvalidDataException("Input tree exceeds the private staging size limit.");
                }
            }
        }
        if (!files.SetEquals(expectedFiles) || !dirs.SetEquals(expectedDirs))
            throw new InvalidDataException("Input tree differs from its pinned manifest before private staging.");

        DirectoryInfo target;
        if (targetPath is null) target = Directory.CreateTempSubdirectory(stagePrefix);
        else
        {
            if (Directory.Exists(targetPath) || File.Exists(targetPath))
                throw new IOException("Planned private input stage already exists.");
            Directory.CreateDirectory(targetPath);
            target = new DirectoryInfo(targetPath);
        }
        long copiedBytes = 0;
        try
        {
            foreach (string relative in expectedDirs.Where(path => path.Length != 0).OrderBy(path => path.Count(c => c == '/')))
            {
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.Combine(target.FullName, relative.Replace('/', Path.DirectorySeparatorChar)));
            }
            foreach (string relative in expectedFiles)
            {
                token.ThrowIfCancellationRequested();
                string sourcePath = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                string targetFilePath = Path.Combine(target.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
                SafeToolPaths.CheckComponentsNoLinks(sourcePath, directory: false);
                string actualHash;
                await using (FileStream input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (FileStream output = new FileStream(targetFilePath, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    using IncrementalHash digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    byte[] buffer = new byte[65536];
                    while (true)
                    {
                        int read = await input.ReadAsync(buffer, token);
                        if (read == 0) break;
                        copiedBytes = checked(copiedBytes + read);
                        if (copiedBytes > WindowsAppContainerReadOnlyTreeLease.MaximumBytes)
                            throw new InvalidDataException("Input tree grew beyond the private staging size limit.");
                        digest.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), token);
                    }
                    actualHash = Convert.ToHexString(digest.GetHashAndReset());
                }
                if (!actualHash.Equals(manifest.FileSha256[relative], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Input changed while private staging copied its pinned bytes.");
                testOnlyAfterFileCopied?.Invoke(targetFilePath);
            }
            return target;
        }
        catch
        {
            try { target.Delete(recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static string NormalizeManifestPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string value = path.Replace('\\', '/');
        if (value.Length == 0) return "";
        if (value.StartsWith('/') || value.Contains(':') ||
            value.Split('/').Any(part => part.Length == 0 || part is "." or ".." ||
                part.EndsWith(' ') || part.EndsWith('.') || part.Contains('\0')))
            throw new InvalidDataException("Unsafe relative path in the AppContainer input manifest.");
        return value;
    }
}
