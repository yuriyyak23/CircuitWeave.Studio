using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record CSharpHlsProjectCapturePreview(
    string ProjectRelativePath,
    string ProjectTreeSha256,
    long ProjectInputBytes,
    int ProjectInputFileCount,
    string TargetFramework,
    string Configuration,
    string CaptureRuntimeIdentitySha256,
    string ProducerImageSha256,
    string ProducerSourceSnapshotSha256,
    string SystemRuntimeIdentitySha256,
    string Boundary,
    string PreviewDigest)
{
    private int _approvalIssued;

    public CSharpHlsProjectCaptureApproval ApproveOnce()
    {
        if (Interlocked.CompareExchange(ref _approvalIssued, 1, 0) != 0)
            throw new InvalidOperationException("This Core project capture preview has already been approved.");
        return new CSharpHlsProjectCaptureApproval(PreviewDigest, Guid.NewGuid().ToString("N"));
    }

    internal bool Consume(CSharpHlsProjectCaptureApproval approval) => approval.Consume(PreviewDigest);
}

public sealed class CSharpHlsProjectCaptureApproval
{
    private readonly string _previewDigest;
    private int _consumed;

    internal CSharpHlsProjectCaptureApproval(string previewDigest, string nonce)
    { _previewDigest = previewDigest; Nonce = nonce; }

    public string Nonce { get; }

    internal bool Consume(string previewDigest) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(_previewDigest), Convert.FromHexString(previewDigest)) &&
        Interlocked.CompareExchange(ref _consumed, 1, 0) == 0;
}

public sealed record CSharpHlsProjectCaptureHostReceipt(
    string Schema,
    string ApprovalNonce,
    string ProjectRelativePath,
    string ProjectSourceRoot,
    string ProjectTreeSha256,
    long ProjectInputBytes,
    int ProjectInputFileCount,
    string CaptureSha256,
    string CaptureRuntimeIdentitySha256,
    string ProducerImageSha256,
    string ProducerSourceSnapshotSha256,
    string SystemRuntimeIdentitySha256,
    string TargetFramework,
    string Configuration,
    string Boundary,
    int ExitCode,
    string StandardOutputSha256,
    string StandardErrorSha256,
    long CaptureBytes,
    int CapturedSourceCount,
    int MetadataReferenceCount);

public sealed record CSharpHlsProjectCaptureRun(byte[] CaptureBytes, string CaptureSha256,
    CSharpHlsProjectCaptureHostReceipt HostReceipt);

/// <summary>Runs Core's evaluated project capture from a separately pinned Linux SDK bundle.</summary>
public static partial class CSharpHlsProducerHost
{
    private const string CaptureHostReceiptSchema = "circuitweave.studio.csharp-hls-project-capture-host-receipt/v1";
    private const int MaximumProjectFiles = 2048;
    private const int MaximumProjectDirectories = 20_000;
    private const long MaximumProjectFileBytes = 2L * 1024 * 1024;
    private const long MaximumProjectSourceBytes = 16L * 1024 * 1024;
    private const long MaximumProjectTreeBytes = 32L * 1024 * 1024;

    public static async Task<CSharpHlsProjectCaptureRun?> RunApprovedProjectCaptureAsync(
        CSharpHlsProducerRuntimeProfile producerProfile,
        YosysWslRuntimeProfile systemProfile,
        CSharpHlsCaptureRuntimeProfile captureProfile,
        string projectRoot,
        string projectRelativePath,
        string targetFramework,
        string configuration,
        Func<CSharpHlsProjectCapturePreview, Task<CSharpHlsProjectCaptureApproval?>> approve,
        CancellationToken cancellationToken = default,
        IToolProcessRunner? processRunner = null)
    {
        ArgumentNullException.ThrowIfNull(producerProfile);
        ArgumentNullException.ThrowIfNull(systemProfile);
        ArgumentNullException.ThrowIfNull(captureProfile);
        ArgumentNullException.ThrowIfNull(approve);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Pinned Core project capture currently supports Windows x64 to WSL x64 only.");
        if (targetFramework is not ("net10.0" or "net11.0") || configuration is not ("Debug" or "Release"))
            throw new InvalidDataException("Core project capture requires net10.0/net11.0 and Debug/Release.");
        if (!string.Equals(producerProfile.Distribution, systemProfile.Distribution, StringComparison.Ordinal))
            throw new InvalidDataException("Core producer and WSL system runtime distributions differ.");

        string canonicalProjectRoot = SafeToolPaths.RequireCanonicalAbsolute(projectRoot);
        string relativeProject = ValidateProjectRelativePath(projectRelativePath);
        if (!Path.GetExtension(relativeProject).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Core project capture requires a selected .csproj file.");
        string sourceProject = Path.GetFullPath(Path.Combine(canonicalProjectRoot,
            relativeProject.Replace('/', Path.DirectorySeparatorChar)));
        if (!SafeToolPaths.IsWithin(canonicalProjectRoot, sourceProject) || !File.Exists(sourceProject))
            throw new InvalidDataException("Selected Core project must exist inside its approved source root.");
        SafeToolPaths.CheckComponentsNoLinks(canonicalProjectRoot, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(sourceProject, directory: false);
        ValidateDirectoryBuildImportsWithinApprovedRoot(canonicalProjectRoot);

        CSharpHlsProducerRuntimeSnapshot producer = await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(
            producerProfile, cancellationToken).ConfigureAwait(false);
        CSharpHlsCaptureRuntimeSnapshot captureRuntime = await CSharpHlsCaptureRuntimeSnapshot.CaptureAsync(
            captureProfile, cancellationToken).ConfigureAwait(false);
        YosysWslRuntimeSnapshot system = await YosysWslRuntimeSnapshot.CaptureAsync(
            systemProfile, cancellationToken).ConfigureAwait(false);

        DirectoryInfo stage = PrivateWindowsToolStage.Create("cw-project-capture-", compactPath: true);
        string stageRoot = stage.FullName;
        List<PinnedRuntimeLease> leases = new();
        try
        {
            string runtimeRoot = Path.Combine(stageRoot, "runtime");
            string coreRoot = Path.Combine(runtimeRoot, "core");
            string captureRuntimeRoot = Path.Combine(runtimeRoot, "capture", "dotnet");
            string inputRoot = Path.Combine(stageRoot, "input");
            string projectInputRoot = Path.Combine(inputRoot, "project");
            string outputRoot = Path.Combine(stageRoot, "output");
            Directory.CreateDirectory(coreRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(captureRuntimeRoot)!);
            Directory.CreateDirectory(inputRoot);
            Directory.CreateDirectory(outputRoot);

            long minimumFreeSpace = checked(captureRuntime.TotalBytes + producer.TotalBytes + system.TotalBytes +
                MaximumProjectTreeBytes + 128L * 1024 * 1024);
            string driveRoot = Path.GetPathRoot(stageRoot) ?? throw new InvalidDataException("Private capture stage has no drive root.");
            if (new DriveInfo(driveRoot).AvailableFreeSpace < minimumFreeSpace)
                throw new IOException("Insufficient local disk space for the pinned capture and Core runtimes.");

            await CopyPinnedFilesAsync(producerProfile.RuntimeDirectory, coreRoot,
                producer.Files.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                cancellationToken).ConfigureAwait(false);
            await CopyHashPinnedFilesAsync(system.RuntimeDirectory, runtimeRoot, system.FileSha256,
                YosysWslRuntimeSnapshot.MaximumFileBytes, cancellationToken).ConfigureAwait(false);
            await captureRuntime.CopyToAsync(captureRuntimeRoot, cancellationToken).ConfigureAwait(false);
            (string projectTreeSha, long projectBytes, List<ProjectInputFile> projectPins) = await CopyProjectTreeAsync(
                canonicalProjectRoot, projectInputRoot, cancellationToken).ConfigureAwait(false);
            string stagedProject = Path.Combine(projectInputRoot,
                relativeProject.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(stagedProject))
                throw new InvalidDataException("Selected project was not included in the bounded source snapshot.");

            Dictionary<string, string> runtimePins = new(system.FileSha256, StringComparer.Ordinal);
            foreach ((string relative, string sha) in captureRuntime.FileSha256)
                runtimePins.Add("capture/dotnet/" + relative, sha);
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, coreRoot,
                producer.Files.ToDictionary(pair => pair.Key, pair => pair.Value.Sha256, StringComparer.Ordinal),
                cancellationToken).ConfigureAwait(false));
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, runtimeRoot, runtimePins,
                cancellationToken).ConfigureAwait(false));
            List<FileStream> projectLeases = new(projectPins.Count);
            try
            {
                foreach (ProjectInputFile file in projectPins)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string path = Path.Combine(projectInputRoot, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                    projectLeases.Add(OpenPinnedProjectFile(path, file));
                }

                string previewDigest = HashText(string.Join('\n', projectTreeSha, projectBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    projectPins.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), relativeProject, targetFramework,
                    configuration, captureRuntime.IdentitySha256, producer.ImageIdentitySha256,
                    producer.SourceSnapshotSha256, system.IdentitySha256,
                    WslCgroupProcessRunner.BoundaryDescription, "capture-project-v2-graph-root", "closed-fs-v1", "network-disabled"));
                CSharpHlsProjectCapturePreview preview = new(relativeProject, projectTreeSha, projectBytes,
                    projectPins.Count, targetFramework,
                    configuration, captureRuntime.IdentitySha256, producer.ImageIdentitySha256,
                    producer.SourceSnapshotSha256, system.IdentitySha256,
                    WslCgroupProcessRunner.BoundaryDescription + " · bubblewrap closed root · network disabled",
                    previewDigest);
                CSharpHlsProjectCaptureApproval? approval = await approve(preview).ConfigureAwait(false);
                if (approval is null) return null;
                cancellationToken.ThrowIfCancellationRequested();
                if (!preview.Consume(approval))
                    throw new UnauthorizedAccessException("One-use Core project capture approval is invalid or already consumed.");

                foreach (ProjectInputFile file in projectPins)
                    await VerifyProjectFileAsync(projectInputRoot, file, cancellationToken).ConfigureAwait(false);
                await using FileStream captureLock = OpenRuntimeLockLease(captureRuntime.LockFilePath,
                    CSharpHlsCaptureRuntimeSnapshot.MaximumLockBytes);
                if (!EqualDigest(Convert.ToHexString(await SHA256.HashDataAsync(captureLock, cancellationToken)
                        .ConfigureAwait(false)), captureRuntime.LockSha256))
                    throw new InvalidDataException("STALE: capture runtime lock changed after approval.");

                string wslStage = ToWslPath(stageRoot);
                string systemWsl = wslStage + "/runtime";
                string inputWsl = wslStage + "/input";
                string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
                    throw new InvalidDataException("Windows system root is unavailable.");
                string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
                SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
                Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
                {
                    ["SystemRoot"] = systemRoot,
                    ["WINDIR"] = systemRoot,
                    ["PATH"] = Path.Combine(systemRoot, "System32")
                };
                IToolProcessRunner runner = processRunner ?? new BoundedProcessRunner();
                await using WslPrivateOutputStage privateOutput = await WslPrivateOutputStage.CreateAsync(
                    runner, wslExe, producerProfile.Distribution, stageRoot, environment,
                    allowSandboxWriter: true, cancellationToken).ConfigureAwait(false);
                string outputWsl = privateOutput.DirectoryWsl;
                string cgroupLoader = systemWsl + "/" + LoaderRelative;
                string cgroupLibrary = systemWsl + "/" + LibraryRelative;
                string bwrap = systemWsl + "/usr/bin/bwrap";
                string guestCli = "/runtime/core/" + Entrypoint;
                string referencePackVersion = targetFramework == "net10.0" ? "10.0.15" : "11.0.0";
                string referencePack = "/runtime/capture/dotnet/packs/Microsoft.NETCore.App.Ref/" +
                    referencePackVersion + "/ref/" + targetFramework;
                string projectPath = "/input/project/" + relativeProject;
                const string projectGraphRoot = "/input/project";
                string[] guestArgs =
                [
                    cgroupLoader, "--library-path", cgroupLibrary, bwrap,
                    "--unshare-user", "--uid", "0", "--gid", "0", "--unshare-all",
                    "--as-pid-1", "--die-with-parent", "--cap-drop", "ALL",
                    "--tmpfs", "/", "--dir", "/runtime", "--dir", "/input", "--dir", "/output",
                    "--dir", "/usr", "--dir", "/usr/lib", "--dir", "/usr/lib/x86_64-linux-gnu",
                    "--dir", "/lib", "--dir", "/lib/x86_64-linux-gnu", "--dir", "/lib64",
                    "--dir", "/tmp", "--size", "67108864", "--tmpfs", "/tmp",
                    "--chmod", "1777", "/tmp", "--proc", "/proc", "--dev", "/dev",
                    "--ro-bind", systemWsl, "/runtime",
                    "--ro-bind", systemWsl + "/" + LoaderRelative, "/lib64/ld-linux-x86-64.so.2",
                    // Core's isolated MSBuild child clears its inherited environment, including LD_LIBRARY_PATH.
                    // Expose only the already pinned system-library closure at the loader's standard lookup paths.
                    "--ro-bind", systemWsl + "/" + LibraryRelative, "/usr/lib/x86_64-linux-gnu",
                    "--ro-bind", systemWsl + "/" + LibraryRelative, "/lib/x86_64-linux-gnu",
                    "--ro-bind", inputWsl, "/input", "--bind", outputWsl, "/output",
                    "--setenv", "DOTNET_ROOT", "/runtime/capture/dotnet",
                    "--setenv", "DOTNET_MULTILEVEL_LOOKUP", "0",
                    "--setenv", "DOTNET_CLI_TELEMETRY_OPTOUT", "1",
                    "--setenv", "DOTNET_NOLOGO", "1",
                    "--setenv", "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "1",
                    "--setenv", "LD_LIBRARY_PATH", "/runtime/usr/lib/x86_64-linux-gnu:/runtime/lib/x86_64-linux-gnu",
                    "--setenv", "DOTNET_CLI_HOME", "/tmp/dotnet-home",
                    "--setenv", "HOME", "/tmp", "--setenv", "TMPDIR", "/tmp",
                    "--setenv", "PATH", "/runtime/capture/dotnet:/runtime/core",
                    "--chdir", "/tmp",
                    guestCli, "csharp-hls", "capture-project",
                    "--project", projectPath, "--tfm", targetFramework,
                    "--configuration", configuration, "--reference-pack", referencePack,
                    "--output", "/output/capture.json", "--dotnet-root", "/runtime/capture/dotnet",
                    "--graph-root", projectGraphRoot
                ];
                ToolProcessResult process = await WslCgroupProcessRunner.RunAsync(
                    runner, wslExe, producerProfile.Distribution,
                    systemWsl, cgroupLoader, cgroupLibrary, systemWsl + "/usr/bin/dash", guestArgs,
                    stageRoot, environment, MaximumOutputBytesPerStream, TimeSpan.FromMinutes(2),
                    cancellationToken, memoryLimitBytes: 1024L * 1024 * 1024,
                    shellLoaderWsl: "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
                    shellLibraryWsl: "/usr/lib/x86_64-linux-gnu",
                    runtimeExecutablePaths: YosysWslRuntimeSnapshot.ExecutableFileKeys.Concat(new[]
                    {
                        "capture/dotnet/dotnet", "core/CircuitWeave.Cli"
                    }).ToArray(),
                    shellDashWsl: "/usr/bin/dash").ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (process.OutputTruncated)
                    throw new InvalidDataException("Core project capture exceeded the bounded host output limit.");
                if (process.ExitCode != 0)
                {
                    string diagnostic = (process.StderrText + " " + process.StdoutText).Trim();
                    if (diagnostic.Length > 768) diagnostic = diagnostic[..768];
                    throw new InvalidDataException("Core capture-project refused the selected input (exit " +
                        process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + "): " + diagnostic);
                }

                byte[] captureBytes = await privateOutput.ReadFileAsync("capture.json",
                    checked((int)MaximumRequestBytes), cancellationToken).ConfigureAwait(false);
                string captureSha = Convert.ToHexString(SHA256.HashData(captureBytes)).ToLowerInvariant();
                using JsonDocument summary = JsonDocument.Parse(process.StandardOutput,
                    new JsonDocumentOptions { MaxDepth = 8 });
                JsonElement summaryRoot = summary.RootElement;
                if (StringField(summaryRoot, "status") != "CapturedSdkEvaluatedCompileItems" ||
                    StringField(summaryRoot, "code") != "CWHLS3000" ||
                    !EqualDigest(StringField(summaryRoot, "captureSha256"), captureSha) ||
                    StringField(summaryRoot, "coverage") != "ProjectEvaluated" ||
                    StringField(summaryRoot, "targetFramework") != targetFramework ||
                    StringField(summaryRoot, "configuration") != configuration)
                    throw new InvalidDataException("Core capture response did not bind the exact evaluated capture bytes and selection.");
                (int sourceCount, int metadataCount) = ValidateCaptureEnvelope(
                    captureBytes, targetFramework, configuration, projectGraphRoot);
                CSharpHlsProjectCaptureHostReceipt receipt = new(CaptureHostReceiptSchema,
                    approval.Nonce, relativeProject, canonicalProjectRoot, projectTreeSha, projectBytes, projectPins.Count, captureSha,
                    captureRuntime.IdentitySha256, producer.ImageIdentitySha256,
                    producer.SourceSnapshotSha256, system.IdentitySha256,
                    targetFramework, configuration, preview.Boundary, process.ExitCode,
                    process.CapturedStdoutSha256, process.CapturedStderrSha256,
                    captureBytes.LongLength, sourceCount, metadataCount);
                return new(captureBytes, captureSha, receipt);
            }
            finally
            {
                foreach (FileStream lease in projectLeases) await lease.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            foreach (PinnedRuntimeLease lease in leases) await lease.DisposeAsync().ConfigureAwait(false);
            RemoveStage(stageRoot);
        }
    }

    private static async Task<(string Sha256, long Bytes, List<ProjectInputFile> Files)> CopyProjectTreeAsync(
        string sourceRoot, string destinationRoot, CancellationToken token)
    {
        Directory.CreateDirectory(destinationRoot);
        List<ProjectInputFile> files = new();
        Stack<string> pending = new();
        pending.Push(sourceRoot);
        int visitedDirectories = 0;
        int visitedEntries = 0;
        long total = 0;
        long treeTotal = 0;
        while (pending.TryPop(out string? directory))
        {
            token.ThrowIfCancellationRequested();
            if (++visitedDirectories > MaximumProjectDirectories)
                throw new InvalidDataException("Project source tree exceeds the directory bound.");
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string child in Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal))
            {
                if (++visitedEntries > 100_000)
                    throw new InvalidDataException("Project source tree exceeds the 100,000-entry scan bound.");
                FileAttributes attributes = File.GetAttributes(child);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Project source tree contains a reparse-point directory.");
                string name = Path.GetFileName(child);
                if (name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals(".vs", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("obj", StringComparison.OrdinalIgnoreCase)) continue;
                pending.Push(child);
            }
            foreach (string source in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
            {
                if (++visitedEntries > 100_000)
                    throw new InvalidDataException("Project source tree exceeds the 100,000-entry scan bound.");
                token.ThrowIfCancellationRequested();
                FileAttributes attributes = File.GetAttributes(source);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Project source tree contains a reparse-point file.");
                string extension = Path.GetExtension(source);
                string name = Path.GetFileName(source);
                if (!extension.Equals(".cs", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".props", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".targets", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("NuGet.Config", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("global.json", StringComparison.OrdinalIgnoreCase)) continue;
                if (files.Count >= MaximumProjectFiles)
                    throw new InvalidDataException("Project source snapshot exceeds the 2048-file staging bound.");
                string relative = Path.GetRelativePath(sourceRoot, source).Replace(Path.DirectorySeparatorChar, '/');
                if (!SafeProjectRelative(relative)) throw new InvalidDataException("Project source path is not a safe relative path.");
                SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
                FileInfo info = new(source);
                if (info.Length is < 1 or > MaximumProjectFileBytes)
                    throw new InvalidDataException("Project source or project file exceeds the 2 MiB per-file bound: " + relative);
                treeTotal = checked(treeTotal + info.Length);
                if (treeTotal > MaximumProjectTreeBytes)
                    throw new InvalidDataException("Project source/configuration snapshot exceeds the 32 MiB total byte bound.");
                if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
                {
                    total = checked(total + info.Length);
                    if (total > MaximumProjectSourceBytes)
                        throw new InvalidDataException("Project source tree exceeds the 16 MiB source-byte bound.");
                }
                string target = Path.Combine(destinationRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string sha = await CopyProjectFileAsync(source, target, info.Length, token).ConfigureAwait(false);
                files.Add(new(relative, info.Length, sha));
            }
        }
        if (files.Count == 0 || files.All(file => !file.RelativePath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Selected source root contains no staged C# project files.");
        string canonical = string.Join('\n', files.OrderBy(file => file.RelativePath, StringComparer.Ordinal)
            .Select(file => file.RelativePath + "\0" + file.Bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                "\0" + file.Sha256)) + "\n";
        return (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant(),
            files.Sum(file => file.Bytes), files.OrderBy(file => file.RelativePath, StringComparer.Ordinal).ToList());
    }

    private static async Task<string> CopyProjectFileAsync(string source, string target, long expectedBytes,
        CancellationToken token)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (input.Length != expectedBytes) throw new InvalidDataException("Project file changed before staging.");
        await using FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] buffer = new byte[65536];
        long copied = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            copied = checked(copied + read);
            if (copied > expectedBytes || copied > MaximumProjectFileBytes)
                throw new InvalidDataException("Project file grew beyond its staging bound.");
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        await output.FlushAsync(token).ConfigureAwait(false);
        if (copied != expectedBytes || input.Length != expectedBytes)
            throw new InvalidDataException("Project file changed while it was staged.");
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static FileStream OpenPinnedProjectFile(string path, ProjectInputFile expected)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length != expected.Bytes)
        { stream.Dispose(); throw new InvalidDataException("STALE: staged project input changed before capture."); }
        string sha = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        stream.Position = 0;
        if (!EqualDigest(sha, expected.Sha256))
        { stream.Dispose(); throw new InvalidDataException("STALE: staged project input SHA changed before capture."); }
        return stream;
    }

    private static async Task VerifyProjectFileAsync(string root, ProjectInputFile expected, CancellationToken token)
    {
        string path = Path.Combine(root, expected.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length != expected.Bytes || !EqualDigest(
                Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false)), expected.Sha256))
            throw new InvalidDataException("STALE: staged project input changed after capture approval: " + expected.RelativePath);
    }

    private static async Task<byte[]> ReadBoundedFileAsync(string path, long maximumBytes, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maximumBytes)
            throw new InvalidDataException("Core project capture output is empty or exceeds its bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return bytes;
    }

    private static FileStream OpenRuntimeLockLease(string path, int maximumBytes)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maximumBytes)
        { stream.Dispose(); throw new InvalidDataException("Capture runtime lock is outside its byte bound."); }
        return stream;
    }

    private static string ValidateProjectRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(':') || path.Contains('\\'))
            throw new InvalidDataException("Project path must be a normalized relative path under the approved project root.");
        string normalized = path.Replace(Path.DirectorySeparatorChar, '/');
        string[] parts = normalized.Split('/');
        if (!SafeProjectRelative(normalized))
            throw new InvalidDataException("Project path contains an unsafe path component.");
        return normalized;
    }

    private static bool SafeProjectRelative(string path) => path.Length is > 0 and <= 4096 &&
        !path.Contains('\\') && !path.Contains(':') && !path.Any(char.IsControl) &&
        path.Split('/').All(part => part.Length > 0 && part is not ("." or ".."));

    private static void ValidateDirectoryBuildImportsWithinApprovedRoot(string root)
    {
        string canonicalRoot = SafeToolPaths.RequireCanonicalAbsolute(root);
        for (DirectoryInfo? directory = new(canonicalRoot); directory is not null; directory = directory.Parent)
        {
            string directoryPath = SafeToolPaths.RequireCanonicalAbsolute(directory.FullName);
            bool insideApprovedTree = SafeToolPaths.IsWithin(canonicalRoot, directoryPath);
            if (File.Exists(Path.Combine(directoryPath, "Directory.Packages.props")))
                throw new InvalidDataException("Directory.Packages.props prevents restricted Core project capture.");
            if (!insideApprovedTree && new[] { "Directory.Build.props", "Directory.Build.targets" }
                    .Any(name => File.Exists(Path.Combine(directoryPath, name))))
                throw new InvalidDataException("Directory.Build imports above the approved staged project tree cannot be captured.");
        }
    }

    internal static (int SourceCount, int MetadataReferenceCount) ValidateCaptureEnvelope(
        ReadOnlyMemory<byte> captureBytes, string targetFramework, string configuration, string expectedGraphRoot)
    {
        using JsonDocument capture = JsonDocument.Parse(captureBytes,
            new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement captureRoot = capture.RootElement;
        ValidateLegacyCaptureVersionFields(captureRoot);
        string captureSchema = StringField(captureRoot, "schemaVersion");
        if (captureSchema is not (
                "circuitweave.csharp-hls-sdk-project-capture/v1" or
                "circuitweave.csharp-hls-sdk-project-capture/v2" or
                "circuitweave.csharp-hls-sdk-project-capture/v3" or
                "circuitweave.csharp-hls-sdk-project-capture/v4" or
                "circuitweave.csharp-hls-sdk-project-capture/v5" or
                "circuitweave.csharp-hls-sdk-project-capture/v6" or
                "circuitweave.csharp-hls-sdk-project-capture/v7" or
                "circuitweave.csharp-hls-sdk-project-capture/v8" or
                "circuitweave.csharp-hls-sdk-project-capture/v9" or
                "circuitweave.csharp-hls-sdk-project-capture/v10") ||
            StringField(captureRoot, "status") != "CapturedSdkEvaluatedCompileItems" ||
            StringField(captureRoot, "coverage") != "ProjectEvaluated" ||
            StringField(captureRoot, "targetFramework") != targetFramework ||
            StringField(captureRoot, "configuration") != configuration)
            throw new InvalidDataException("Core capture JSON does not match the approved project capture request.");
        bool requiresGraphRoot = captureSchema is "circuitweave.csharp-hls-sdk-project-capture/v4" or
            "circuitweave.csharp-hls-sdk-project-capture/v5" or "circuitweave.csharp-hls-sdk-project-capture/v6" or
            "circuitweave.csharp-hls-sdk-project-capture/v7" or "circuitweave.csharp-hls-sdk-project-capture/v8" or
            "circuitweave.csharp-hls-sdk-project-capture/v9" or "circuitweave.csharp-hls-sdk-project-capture/v10";
        bool requiresSdkRoslynFalse = captureSchema is "circuitweave.csharp-hls-sdk-project-capture/v5" or
            "circuitweave.csharp-hls-sdk-project-capture/v6" or "circuitweave.csharp-hls-sdk-project-capture/v7" or
            "circuitweave.csharp-hls-sdk-project-capture/v8" or "circuitweave.csharp-hls-sdk-project-capture/v9" or "circuitweave.csharp-hls-sdk-project-capture/v10";
        if (requiresGraphRoot)
        {
            if (StringField(captureRoot, "graphRoot") != expectedGraphRoot)
                throw new InvalidDataException("Core capture graphRoot does not match the exact staged project tree.");
        }
        else if (captureRoot.TryGetProperty("graphRoot", out _))
            throw new InvalidDataException("An older Core capture cannot carry an unversioned graphRoot.");
        if (requiresSdkRoslynFalse)
        {
            if (!captureRoot.TryGetProperty("useSdkRoslynForCompanion", out JsonElement sdkRoslynProfile) ||
                sdkRoslynProfile.ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Core capture v5+ must pin useSdkRoslynForCompanion=false.");
        }
        else if (captureRoot.TryGetProperty("useSdkRoslynForCompanion", out _))
            throw new InvalidDataException("An older Core capture cannot carry an unversioned SDK Roslyn marker.");

        JsonElement snapshot = captureRoot.GetProperty("snapshot");
        if (captureSchema is "circuitweave.csharp-hls-sdk-project-capture/v6" or "circuitweave.csharp-hls-sdk-project-capture/v7" or
            "circuitweave.csharp-hls-sdk-project-capture/v8" or "circuitweave.csharp-hls-sdk-project-capture/v9" or "circuitweave.csharp-hls-sdk-project-capture/v10")
            ValidateProjectLanguageVersions(snapshot, depth: 0);
        else if (ContainsProjectLanguageVersion(snapshot, depth: 0))
            throw new InvalidDataException("Project languageVersion is supported only by Core capture v6.");
        if (captureSchema is "circuitweave.csharp-hls-sdk-project-capture/v7" or "circuitweave.csharp-hls-sdk-project-capture/v8" or
            "circuitweave.csharp-hls-sdk-project-capture/v9" or "circuitweave.csharp-hls-sdk-project-capture/v10")
            ValidateProjectOutputTypes(snapshot, depth: 0);
        else if (ContainsProjectOutputType(snapshot, depth: 0))
            throw new InvalidDataException("Project outputType is supported only by Core capture v7 or later.");
        ValidateCaptureVersionedProfiles(captureRoot, snapshot, captureSchema);
        if (captureSchema is "circuitweave.csharp-hls-sdk-project-capture/v9" or "circuitweave.csharp-hls-sdk-project-capture/v10")
            ValidateProjectNodeTfmsAndEdges(snapshot, depth: 0);
        else if (ContainsProjectNodeTfmsOrEdges(snapshot, depth: 0))
            throw new InvalidDataException("Per-node targetFramework and globalPropertiesToRemove require Core capture v9.");
        else
            ValidateLegacyProjectNodeTfms(snapshot, targetFramework, depth: 0);
        return (snapshot.GetProperty("sources").GetArrayLength(),
            snapshot.GetProperty("metadataReferences").GetArrayLength());
    }

    // Shared by captured-project admission and the semantic request-factory input boundary.
    private static void ValidateCaptureVersionedProfiles(JsonElement envelope, JsonElement snapshot, string schema)
    {
        if (schema is "circuitweave.csharp-hls-sdk-project-capture/v8" or
            "circuitweave.csharp-hls-sdk-project-capture/v9" or "circuitweave.csharp-hls-sdk-project-capture/v10")
        {
            CSharpHlsNuGetBuildEffectProfileReaderV1.ValidateTree(snapshot,
                requireAtLeastOne: schema == "circuitweave.csharp-hls-sdk-project-capture/v8");
            RequireProfileLocation(envelope, snapshot, "nuGetBuildEffects", generatorInputs: true);
        }
        else if (CSharpHlsNuGetBuildEffectProfileReaderV1.HasProfile(snapshot) ||
            CountProfileFields(envelope, "nuGetBuildEffects") != 0)
            throw new InvalidDataException("NuGet build-effect profiles are supported only by Core capture v8 or later.");
        if (schema == "circuitweave.csharp-hls-sdk-project-capture/v10")
        {
            CSharpHlsFrameworkReferenceProfileReaderV1.ValidateTree(snapshot, requireAtLeastOne: false);
            RequireProfileLocation(envelope, snapshot, "frameworkReferenceProfile", generatorInputs: false);
        }
        else if (CSharpHlsFrameworkReferenceProfileReaderV1.HasProfileTree(snapshot) ||
            CountProfileFields(envelope, "frameworkReferenceProfile") != 0)
            throw new InvalidDataException("Framework-reference profiles are supported only by Core capture v10.");
        if (schema is "circuitweave.csharp-hls-sdk-project-capture/v9" or "circuitweave.csharp-hls-sdk-project-capture/v10")
        {
            if (!snapshot.TryGetProperty("projectReferences", out JsonElement children) ||
                children.ValueKind != JsonValueKind.Array || children.GetArrayLength() is < 1 or > 64)
                throw new InvalidDataException("Capture v9+ requires a non-empty bounded ProjectReference graph.");
        }
    }

    // Count exact field occurrences, including null and fields at unrecognized locations.
    // The version-specific profile readers validate their own admitted shapes and byte pins.
    private static int CountProfileFields(JsonElement element, string name)
    {
        int count = 0;
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
                count += (property.NameEquals(name) ? 1 : 0) + CountProfileFields(property.Value, name);
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
                count += CountProfileFields(item, name);
        }
        return count;
    }

    private static int CountProjectProfileFields(JsonElement node, string name, bool generatorInputs)
    {
        if (node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core project node must be an object.");
        JsonElement owner = node;
        if (generatorInputs && !node.TryGetProperty("generatorInputs", out owner))
            owner = default;
        int count = owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out _) ? 1 : 0;
        if (!node.TryGetProperty("projectReferences", out JsonElement children)) return count;
        if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > 64)
            throw new InvalidDataException("Core projectReferences is outside its bound.");
        foreach (JsonElement child in children.EnumerateArray())
            count += CountProjectProfileFields(child, name, generatorInputs);
        return count;
    }

    private static void RequireProfileLocation(JsonElement envelope, JsonElement snapshot, string name, bool generatorInputs)
    {
        if (CountProfileFields(envelope, name) != CountProjectProfileFields(snapshot, name, generatorInputs))
            throw new InvalidDataException(name + " appears outside its versioned project-node location.");
    }

    private static bool ContainsProjectOutputType(JsonElement node, int depth)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core capture project graph is malformed or too deep.");
        if (node.TryGetProperty("outputType", out _)) return true;
        if (!node.TryGetProperty("projectReferences", out JsonElement references)) return false;
        if (references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > 64)
            throw new InvalidDataException("Core capture projectReferences is outside its bound.");
        return references.EnumerateArray().Any(child => ContainsProjectOutputType(child, depth + 1));
    }

    private static void ValidateProjectOutputTypes(JsonElement node, int depth)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core capture v7 project graph is malformed or too deep.");
        if (!node.TryGetProperty("outputType", out JsonElement outputType) ||
            outputType.ValueKind != JsonValueKind.String || outputType.GetString() is not ("Library" or "Exe"))
            throw new InvalidDataException("Core capture v7 project node has a missing or unsupported outputType.");
        if (!node.TryGetProperty("projectReferences", out JsonElement references)) return;
        if (references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > 64)
            throw new InvalidDataException("Core capture v7 projectReferences is outside its bound.");
        foreach (JsonElement child in references.EnumerateArray())
            ValidateProjectOutputTypes(child, depth + 1);
    }

    private static bool ContainsProjectLanguageVersion(JsonElement node, int depth)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core capture project graph is malformed or too deep.");
        if (node.TryGetProperty("languageVersion", out _)) return true;
        if (!node.TryGetProperty("projectReferences", out JsonElement references)) return false;
        if (references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > 64)
            throw new InvalidDataException("Core capture projectReferences is outside its bound.");
        return references.EnumerateArray().Any(child => ContainsProjectLanguageVersion(child, depth + 1));
    }

    private static void ValidateProjectLanguageVersions(JsonElement node, int depth)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core capture v6 project graph is malformed or too deep.");
        if (!node.TryGetProperty("languageVersion", out JsonElement languageVersion) ||
            languageVersion.ValueKind != JsonValueKind.String || languageVersion.GetString() is not ("13.0" or "15.0"))
            throw new InvalidDataException("Core capture v6 project node has a missing or unsupported languageVersion.");
        if (!node.TryGetProperty("projectReferences", out JsonElement references)) return;
        if (references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > 64)
            throw new InvalidDataException("Core capture v6 projectReferences is outside its bound.");
        foreach (JsonElement child in references.EnumerateArray())
            ValidateProjectLanguageVersions(child, depth + 1);
    }

    private static void ValidateProjectNodeTfmsAndEdges(JsonElement node, int depth)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core capture v9 project graph is malformed or too deep.");
        bool projectNode = node.TryGetProperty("projectId", out _);
        string tfm;
        if (!projectNode)
        {
            if (!node.TryGetProperty("targetFramework", out JsonElement rootTfm) ||
                rootTfm.ValueKind != JsonValueKind.String || rootTfm.GetString() is not ("net10.0" or "net11.0"))
                throw new InvalidDataException("Core capture v9 root targetFramework is unsupported.");
            tfm = rootTfm.GetString()!;
        }
        else
        {
            if (!node.TryGetProperty("targetFramework", out JsonElement tfmValue) || tfmValue.ValueKind != JsonValueKind.String ||
                tfmValue.GetString() is not ("net10.0" or "net11.0" or "netstandard2.0"))
                throw new InvalidDataException("Core capture v9 project node targetFramework is unsupported.");
            tfm = tfmValue.GetString()!;
            _ = CSharpHlsFrameworkReferenceProfileReaderV1.ValidateNode(node, tfm);
            if (!node.TryGetProperty("globalPropertiesToRemove", out JsonElement removalValues) ||
                removalValues.ValueKind != JsonValueKind.Array || removalValues.GetArrayLength() > 32)
                throw new InvalidDataException("Core capture v9 project node requires a bounded globalPropertiesToRemove array.");
            string[] names = removalValues.EnumerateArray().Select(value =>
            {
                if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= 128 } name ||
                    !(char.IsAsciiLetter(name[0]) || name[0] == '_') ||
                    name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                    throw new InvalidDataException("Core capture v9 globalPropertiesToRemove contains a noncanonical property name.");
                return name;
            }).ToArray();
            if (!names.SequenceEqual(names.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length)
                throw new InvalidDataException("Core capture v9 globalPropertiesToRemove must be sorted and unique.");
        }
        if (!node.TryGetProperty("metadataReferences", out JsonElement references) ||
            references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > 1_000_000)
            throw new InvalidDataException("Core capture v9 metadataReferences must be a bounded array.");
        foreach (JsonElement reference in references.EnumerateArray())
        {
            if (reference.ValueKind != JsonValueKind.Object || !reference.TryGetProperty("path", out JsonElement pathValue) ||
                pathValue.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(pathValue.GetString()))
                throw new InvalidDataException("Core capture v9 metadata reference row is malformed.");
            string path = pathValue.GetString()!;
            if (!path.StartsWith("refs/" + tfm + "/", StringComparison.Ordinal) &&
                !path.StartsWith("refs/project/", StringComparison.Ordinal) &&
                !path.StartsWith("refs/packages/", StringComparison.Ordinal))
                throw new InvalidDataException("Core capture v9 metadata reference path does not match the node targetFramework.");
        }
        if (!node.TryGetProperty("projectReferences", out JsonElement children)) return;
        if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > 64)
            throw new InvalidDataException("Core capture v9 projectReferences is outside its bound.");
        foreach (JsonElement child in children.EnumerateArray())
            ValidateProjectNodeTfmsAndEdges(child, depth + 1);
    }

    private static bool ContainsProjectNodeTfmsOrEdges(JsonElement node, int depth)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core capture project graph is malformed or too deep.");
        if (node.TryGetProperty("globalPropertiesToRemove", out _) || node.TryGetProperty("frameworkReferenceProfile", out _)) return true;
        if (!node.TryGetProperty("projectReferences", out JsonElement children)) return false;
        if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > 64)
            throw new InvalidDataException("Core capture projectReferences is outside its bound.");
        return children.EnumerateArray().Any(child => ContainsProjectNodeTfmsOrEdges(child, depth + 1));
    }

    private static void ValidateLegacyProjectNodeTfms(JsonElement node, string rootTfm, int depth)
    {
        if (depth > 32 || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core capture project graph is malformed or too deep.");
        if (!node.TryGetProperty("projectReferences", out JsonElement children)) return;
        if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > 64)
            throw new InvalidDataException("Core capture projectReferences is outside its bound.");
        foreach (JsonElement child in children.EnumerateArray())
        {
            if (!child.TryGetProperty("targetFramework", out JsonElement tfm) || tfm.ValueKind != JsonValueKind.String ||
                tfm.GetString() != rootTfm)
                throw new InvalidDataException("Before capture v9, every ProjectReference node must use the root targetFramework.");
            ValidateLegacyProjectNodeTfms(child, rootTfm, depth + 1);
        }
    }

    private static string StringField(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out JsonElement value) ||
            value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException("Core capture response is missing " + name + ".");
        return value.GetString()!;
    }

    private sealed record ProjectInputFile(string RelativePath, long Bytes, string Sha256);
}
