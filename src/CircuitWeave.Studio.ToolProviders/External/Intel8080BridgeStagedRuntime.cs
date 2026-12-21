using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.ToolProviders;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Private pinned Bridge and WSL launcher copies held under read-only leases.
/// This is staging only: it neither launches a process nor qualifies isolation.
/// </summary>
public sealed class Intel8080BridgeStagedRuntime : IAsyncDisposable
{
    private readonly PinnedRuntimeLease _bridgeLease;
    private readonly PinnedRuntimeLease _sandboxLease;
    private readonly PinnedRuntimeLease _nativeLease;
    private readonly SemaphoreSlim _operations = new(1, 1);
    private bool _disposed;
    public string Root { get; }
    public string BridgeRoot { get; }
    public string SandboxRoot { get; }
    public string NativeRoot { get; }
    public string BridgeLockSha256 { get; }
    public string SandboxIdentitySha256 { get; }
    public string ProducerAssemblySha256 { get; }
    public string NativeIdentitySha256 { get; }
    private readonly string _distribution;

    private Intel8080BridgeStagedRuntime(string root, string bridgeRoot, string sandboxRoot, string nativeRoot,
        Intel8080BridgeRuntimeLock bridge, YosysWslRuntimeSnapshot sandbox,
        IReadOnlyDictionary<string, string> nativePins, PinnedRuntimeLease bridgeLease,
        PinnedRuntimeLease sandboxLease, PinnedRuntimeLease nativeLease)
    {
        Root = root; BridgeRoot = bridgeRoot; SandboxRoot = sandboxRoot; NativeRoot = nativeRoot;
        BridgeLockSha256 = bridge.LockSha256; SandboxIdentitySha256 = sandbox.IdentitySha256;
        _distribution = sandbox.Distribution;
        ProducerAssemblySha256 = bridge.Files["HardwareBridge.Intel8080.AddMlir.dll"];
        NativeIdentitySha256 = YosysWslRuntimeSnapshot.ComputeIdentity(nativePins);
        _bridgeLease = bridgeLease; _sandboxLease = sandboxLease; _nativeLease = nativeLease;
    }

    public static async Task<Intel8080BridgeStagedRuntime> CreateAsync(string bridgeRoot,
        string bridgeLockPath, string expectedBridgeLockSha256, YosysWslRuntimeProfile sandboxProfile,
        string nativeDirectory, IReadOnlyDictionary<string, string> nativeFileSha256,
        CancellationToken token = default)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Bridge staging requires Windows.");
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(nativeFileSha256);
        Dictionary<string, string> nativePins = new Dictionary<string, string>(nativeFileSha256, StringComparer.Ordinal);
        string[] nativeNames = ["libcrypto.so.3", "libdl.so.2", "libpthread.so.0", "librt.so.1", "libssl.so.3"];
        if (!nativePins.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(nativeNames) ||
            nativePins.Values.Any(x => x is not { Length: 64 } || x.Any(c => !char.IsAsciiHexDigit(c))))
            throw new InvalidDataException("The exact five pinned Linux native dependencies are required.");
        nativeDirectory = SafeToolPaths.RequireCanonicalAbsolute(nativeDirectory);
        SafeToolPaths.CheckComponentsNoLinks(nativeDirectory, directory: true);
        Intel8080BridgeRuntimeLock bridge = await Intel8080BridgeRuntimeLock.VerifyAsync(
            bridgeRoot, bridgeLockPath, expectedBridgeLockSha256, token).ConfigureAwait(false);
        if (!bridge.Files.ContainsKey("HardwareBridge.Intel8080.AddMlir.dll"))
            throw new InvalidDataException("Bridge producer assembly is not pinned.");
        YosysWslRuntimeSnapshot sandbox = await YosysWslRuntimeSnapshot.CaptureAsync(sandboxProfile, token)
            .ConfigureAwait(false);
        string? root = null;
        PinnedRuntimeLease? bridgeLease = null, sandboxLease = null, nativeLease = null;
        try
        {
            root = PrivateWindowsToolStage.Create("cw-8080-bridge-").FullName;
            string stagedBridge = Path.Combine(root, "bridge"), stagedSandbox = Path.Combine(root, "runtime"), stagedNative = Path.Combine(root, "native");
            Directory.CreateDirectory(stagedBridge); Directory.CreateDirectory(stagedSandbox); Directory.CreateDirectory(stagedNative);
            await CopyAsync(bridgeRoot, stagedBridge, bridge.Files, Intel8080BridgeRuntimeLock.MaximumTotalBytes, token).ConfigureAwait(false);
            await CopyAsync(sandbox.RuntimeDirectory, stagedSandbox, sandbox.FileSha256,
                YosysWslRuntimeSnapshot.MaximumTotalBytes, token).ConfigureAwait(false);
            await CopyAsync(nativeDirectory, stagedNative, nativePins, 64L * 1024 * 1024, token).ConfigureAwait(false);
            bridgeLease = await PinnedRuntimeLease.OpenAsync(root, stagedBridge, bridge.Files, token).ConfigureAwait(false);
            sandboxLease = await PinnedRuntimeLease.OpenAsync(root, stagedSandbox, sandbox.FileSha256, token).ConfigureAwait(false);
            nativeLease = await PinnedRuntimeLease.OpenAsync(root, stagedNative, nativePins, token).ConfigureAwait(false);
            return new(root, stagedBridge, stagedSandbox, stagedNative, bridge, sandbox, nativePins, bridgeLease, sandboxLease, nativeLease);
        }
        catch
        {
            if (nativeLease is not null) await nativeLease.DisposeAsync().ConfigureAwait(false);
            if (sandboxLease is not null) await sandboxLease.DisposeAsync().ConfigureAwait(false);
            if (bridgeLease is not null) await bridgeLease.DisposeAsync().ConfigureAwait(false);
            if (root is not null) Remove(root);
            throw;
        }
    }

    /// <summary>Checks the cgroup/identity boundary only; never launches Bridge or admits project data.</summary>
    public async Task ProbeCgroupAsync(bool userApproved, CancellationToken token = default)
    {
        if (!userApproved) throw new UnauthorizedAccessException("Explicit approval is required for the WSL boundary probe.");
        await _operations.WaitAsync(token).ConfigureAwait(false);
        try
        {
        if (_disposed) throw new ObjectDisposedException(nameof(Intel8080BridgeStagedRuntime));
        token.ThrowIfCancellationRequested();
        string full = SafeToolPaths.RequireCanonicalAbsolute(SandboxRoot);
        string? drive = Path.GetPathRoot(full);
        if (drive is null || drive.Length != 3 || drive[1] != ':' || new DriveInfo(drive).DriveType != DriveType.Fixed)
            throw new InvalidDataException("The WSL stage must use a local fixed drive.");
        string runtimeWsl = "/mnt/" + char.ToLowerInvariant(drive[0]) + "/" + full[3..].Replace('\\', '/');
        string lib = runtimeWsl + "/usr/lib/x86_64-linux-gnu";
        string loader = lib + "/ld-linux-x86-64.so.2", dash = runtimeWsl + "/usr/bin/dash";
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? throw new InvalidOperationException("Windows system root is unavailable.");
        string wsl = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wsl, directory: false);
            Dictionary<string, string> environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        { ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32") };
        const string probe = "uid= gid= groups= caps=; while read -r key value rest; do case \"$key\" in " +
            "Uid:) uid=$value ;; Gid:) gid=$value ;; Groups:) groups=$value ;; CapEff:) caps=$value ;; esac; done " +
            "< /proc/self/status; IFS=: read -r hierarchy controllers path < /proc/self/cgroup; " +
            "group=/sys/fs/cgroup$path; read -r memory < $group/memory.max; read -r swap < $group/memory.swap.max; " +
            "read -r pids < $group/pids.max; read -r cpu < $group/cpu.max; read -r oom < $group/memory.oom.group; " +
            "printf 'uid=%s gid=%s groups=%s caps=%s memory=%s swap=%s pids=%s cpu=%s oom=%s\\n' " +
            "\"$uid\" \"$gid\" \"$groups\" \"$caps\" \"$memory\" \"$swap\" \"$pids\" \"$cpu\" \"$oom\"";
        ToolProcessResult result = await WslCgroupProcessRunner.RunAsync(new BoundedProcessRunner(), wsl, _distribution,
            runtimeWsl, loader, lib, dash, [loader, "--library-path", lib, dash, "-c", probe], Root,
            environment, 4096, TimeSpan.FromSeconds(15), token).ConfigureAwait(false);
        const string expected = "uid=65534 gid=65534 groups= caps=0000000000000000 memory=4294967296 swap=0 pids=64 cpu=200000 100000 oom=1";
        if (result.ExitCode != 0 || result.OutputTruncated || result.StderrText.Length != 0 || result.StdoutText.Trim() != expected)
            throw new InvalidDataException("WSL cgroup boundary did not match the expected limits and unprivileged identity.");
        }
        finally { _operations.Release(); }
    }

    /// <summary>Runs only the fixed ADD candidate on a pinned private input tree; returns unqualified bytes.</summary>
    public async Task<IReadOnlyDictionary<string, byte[]>> RunStagedAddAsync(
        IReadOnlyDictionary<string, byte[]> inputFiles, string expectedProjectionSha256,
        string expectedDraftManifestSha256, bool userApproved, CancellationToken token = default)
    {
        if (!userApproved) throw new UnauthorizedAccessException("Explicit approval is required for this Bridge candidate run.");
        ArgumentNullException.ThrowIfNull(inputFiles);
        await _operations.WaitAsync(token).ConfigureAwait(false);
        PinnedRuntimeLease? inputLease = null;
        try
        {
            if (_disposed) throw new ObjectDisposedException(nameof(Intel8080BridgeStagedRuntime));
            token.ThrowIfCancellationRequested();
            string[] fixedNames = ["add-behavior-projection.json", "sources/Ops.cs", "sources/Flags.cs", "sources/Utils.cs", "draft/export-manifest.json"];
            if (inputFiles.Count != 12 || fixedNames.Any(x => !inputFiles.ContainsKey(x)) ||
                inputFiles.Keys.Count(x => Regex.IsMatch(x, @"\Adraft/source-[A-Fa-f0-9]{64}\.cs\z", RegexOptions.CultureInvariant)) != 7)
                throw new InvalidDataException("Bridge input tree must contain exactly the fixed projection, draft and seven source files.");
            long inputBytes = 0;
            foreach ((string name, byte[]? bytes) in inputFiles)
            {
                token.ThrowIfCancellationRequested();
                if (bytes is null || bytes.Length is < 1 or > 1024 * 1024)
                    throw new InvalidDataException("Bridge input exceeds its byte limits.");
                inputBytes = checked(inputBytes + bytes.Length);
                if (inputBytes > 12L * 1024 * 1024)
                    throw new InvalidDataException("Bridge input exceeds its byte limits.");
            }
            Dictionary<string, byte[]> frozen = inputFiles.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.Ordinal);
            static string Hash(byte[] value) => Convert.ToHexString(SHA256.HashData(value));
            static bool Matches(string expected, string actual) => expected is { Length: 64 } &&
                expected.All(char.IsAsciiHexDigit) && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(actual));
            if (!Matches(expectedProjectionSha256, Hash(frozen["add-behavior-projection.json"])) ||
                !Matches(expectedDraftManifestSha256, Hash(frozen["draft/export-manifest.json"])))
                throw new InvalidDataException("STALE: projection or reviewed draft manifest differs from its pin.");
            long total = 0; Dictionary<string, string> pins = new Dictionary<string, string>(StringComparer.Ordinal);
            string inputRoot = Path.Combine(Root, "input");
            if (Directory.Exists(inputRoot) || File.Exists(inputRoot)) throw new IOException("Bridge input stage already used.");
            Directory.CreateDirectory(inputRoot);
            foreach ((string relative, byte[] bytes) in frozen.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested(); total = checked(total + bytes.Length);
                if (bytes.Length is < 1 or > 1024 * 1024 || total > 12L * 1024 * 1024)
                    throw new InvalidDataException("Bridge input exceeds its byte limits.");
                string path = Path.Combine(inputRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using FileStream file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
                await file.WriteAsync(bytes, token).ConfigureAwait(false); await file.FlushAsync(token).ConfigureAwait(false);
                pins.Add(relative, Hash(bytes));
            }
            inputLease = await PinnedRuntimeLease.OpenAsync(Root, inputRoot, pins, token).ConfigureAwait(false);
            string WslPath(string path)
            {
                string full = SafeToolPaths.RequireCanonicalAbsolute(path); string? drive = Path.GetPathRoot(full);
                if (drive is null || drive.Length != 3 || drive[1] != ':' || new DriveInfo(drive).DriveType != DriveType.Fixed)
                    throw new InvalidDataException("WSL staging requires a local fixed drive.");
                return "/mnt/" + char.ToLowerInvariant(drive[0]) + "/" + full[3..].Replace('\\', '/');
            }
            string sandbox = WslPath(SandboxRoot), bridge = WslPath(BridgeRoot), native = WslPath(NativeRoot), input = WslPath(inputRoot);
            string hostLib = sandbox + "/usr/lib/x86_64-linux-gnu", hostLoader = hostLib + "/ld-linux-x86-64.so.2", dash = sandbox + "/usr/bin/dash";
            string[] guest = [hostLoader, "--library-path", hostLib, sandbox + "/usr/bin/bwrap", "--unshare-all", "--as-pid-1", "--die-with-parent", "--cap-drop", "ALL",
                "--proc", "/proc", "--dev", "/dev", "--tmpfs", "/tmp", "--size", "4194304", "--tmpfs", "/output",
                "--ro-bind", sandbox, "/sandbox", "--ro-bind", bridge, "/bridge", "--ro-bind", native, "/native", "--ro-bind", input, "/input",
                "--dir", "/lib64", "--ro-bind", hostLoader, "/lib64/ld-linux-x86-64.so.2",
                "--setenv", "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "1", "--setenv", "HOME", "/tmp",
                "--setenv", "LD_LIBRARY_PATH", "/native:/sandbox/usr/lib/x86_64-linux-gnu", "--chdir", "/tmp",
                "/bridge/HardwareBridge.Intel8080.AddMlir", "--staged-add"];
            string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? throw new InvalidOperationException("Windows system root unavailable.");
            string wsl = Path.Combine(systemRoot, "System32", "wsl.exe"); SafeToolPaths.CheckComponentsNoLinks(wsl, directory: false);
            Dictionary<string, string> env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            { ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32") };
            ToolProcessResult run = await WslCgroupProcessRunner.RunAsync(new BoundedProcessRunner(), wsl, _distribution,
                sandbox, hostLoader, hostLib, dash, guest, Root, env, 4 * 1024 * 1024, TimeSpan.FromSeconds(60), token).ConfigureAwait(false);
            if (run.ExitCode != 0 || run.OutputTruncated) throw new InvalidDataException("Bridge process failed or exceeded output limit: " + run.StderrText[..Math.Min(512, run.StderrText.Length)]);
            IReadOnlyDictionary<string, byte[]> output = Intel8080BridgeOutputEnvelope.Read(run.StandardOutput, run.OutputTruncated);
            Dictionary<string, byte[]> draftFiles = frozen.Where(x => x.Key.StartsWith("draft/source-", StringComparison.Ordinal))
                .ToDictionary(x => x.Key[6..], x => x.Value, StringComparer.Ordinal);
            Intel8080DraftReceiptValidator.Validate(output["draft-add-receipt.json"], frozen["draft/export-manifest.json"], draftFiles,
                ProducerAssemblySha256, output["studio/studio.project.json"], output["studio/hwir-preview.json"], output["add-sum9.hwir.json"]);
            return output;
        }
        finally
        {
            try { if (inputLease is not null) await inputLease.DisposeAsync().ConfigureAwait(false); }
            finally { _operations.Release(); }
        }
    }

    private static async Task CopyAsync(string sourceRoot, string targetRoot, IReadOnlyDictionary<string, string> pins,
        long maximumBytes, CancellationToken token)
    {
        long total = 0;
        foreach ((string relative, string sha) in pins.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            string source = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            string target = Path.Combine(targetRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
            byte[] buffer = new byte[65536]; long length = 0; int read;
            while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
            {
                length = checked(length + read); total = checked(total + read);
                if (length > 64L * 1024 * 1024 || total > maximumBytes)
                    throw new InvalidDataException("Staged runtime copy exceeds its bound.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            }
            await output.FlushAsync(token).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(sha)))
                throw new InvalidDataException("STALE: staged runtime differs from its pin: " + relative);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _operations.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            _disposed = true;
            try { await _nativeLease.DisposeAsync().ConfigureAwait(false); }
            finally { try { await _sandboxLease.DisposeAsync().ConfigureAwait(false); }
                finally { try { await _bridgeLease.DisposeAsync().ConfigureAwait(false); } finally { Remove(Root); } } }
        }
        finally { _operations.Release(); }
    }

    private static void Remove(string root)
    {
        try
        {
            SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
            Directory.Delete(root, recursive: true);
            if (Directory.Exists(root)) throw new IOException("Bridge staging cleanup could not be confirmed.");
        }
        catch (Exception ex)
        { throw new ToolCleanupUnconfirmedException("Bridge staging cleanup unconfirmed.", ex); }
    }
}
