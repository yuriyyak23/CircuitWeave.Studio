// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record NextpnrWslPhysicalResult(ToolRunStatus Status, string Message,
    string? ArtifactId = null, string? Top = null, string? SourceSha256 = null,
    string? NetlistSha256 = null, string? ToolVersion = null, string? ToolSha256 = null,
    string? RuntimeIdentitySha256 = null, string? PcfSha256 = null,
    string? AscSha256 = null, string? ReportSha256 = null, string? ReportJson = null,
    byte[]? AscBytes = null);

/// <summary>Explicit boardless iCE40 HX8K/CT256 placement and routing action in pinned WSL/bubblewrap.</summary>
public sealed class NextpnrWslPhysicalRun
{
    private const string Distribution = "Ubuntu";
    private const string Loader = "/lib64/ld-linux-x86-64.so.2";
    private const string SandboxLibraryPath = "/sandbox/usr/lib/x86_64-linux-gnu";
    private const int MaximumNetlistBytes = 1024 * 1024;
    private const int MaximumArtifactBytes = 1024 * 1024;
    private const int MaximumCapturedBytes = 1024 * 1024;
    private static readonly TimeSpan WallBudget = TimeSpan.FromSeconds(60);
    private readonly IToolProcessRunner _processRunner;
    private readonly bool _enforceGuestCgroup;

    public NextpnrWslPhysicalRun() : this(new BoundedProcessRunner(), enforceGuestCgroup: true) { }

    internal NextpnrWslPhysicalRun(IToolProcessRunner processRunner, bool enforceGuestCgroup = false)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _enforceGuestCgroup = enforceGuestCgroup;
    }

    public async Task<NextpnrWslPhysicalResult> RunAsync(NextpnrWslRuntimeProfile nextpnrProfile,
        YosysWslRuntimeProfile sandboxProfile, string artifactId, string top,
        string sourceSha256, ReadOnlyMemory<byte> netlist, string expectedNetlistSha256,
        bool userApproved, CancellationToken cancellationToken = default)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "No explicit user approval for nextpnr placement/routing.");
        if (cancellationToken.IsCancellationRequested)
            return new(ToolRunStatus.Cancelled, "nextpnr experiment cancelled.");
        string? stageRoot = null;
        List<PinnedRuntimeLease> runtimeLeases = new(2);
        try
        {
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("WSL nextpnr requires Windows x64.");
            if (string.IsNullOrWhiteSpace(artifactId) || artifactId.Length > 256 ||
                !Regex.IsMatch(top ?? "", @"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z") ||
                !Regex.IsMatch(sourceSha256 ?? "", @"\A[0-9a-fA-F]{64}\z") ||
                !Regex.IsMatch(expectedNetlistSha256 ?? "", @"\A[0-9a-fA-F]{64}\z") ||
                netlist.Length is < 1 or > MaximumNetlistBytes)
                throw new InvalidDataException("Invalid bounded nextpnr input identity.");
            string topName = top!;
            string sourceDigest = sourceSha256!;
            string netlistDigestPin = expectedNetlistSha256!;
            byte[] netlistBytes = netlist.ToArray();
            byte[] netlistDigest = SHA256.HashData(netlistBytes);
            if (!CryptographicOperations.FixedTimeEquals(netlistDigest, Convert.FromHexString(netlistDigestPin)))
                throw new InvalidDataException("STALE: Yosys netlist differs from the approved SHA-256.");
            ValidateNetlist(netlistBytes, topName);

            NextpnrWslRuntimeSnapshot nextpnrSnapshot = await NextpnrWslRuntimeSnapshot.CaptureAsync(
                nextpnrProfile, cancellationToken).ConfigureAwait(false);
            YosysWslRuntimeSnapshot sandboxSnapshot = await YosysWslRuntimeSnapshot.CaptureAsync(
                sandboxProfile, cancellationToken).ConfigureAwait(false);
            DirectoryInfo stage = PrivateWindowsToolStage.Create("cw-nextpnr-wsl-");
            stageRoot = stage.FullName;
            string nextpnrRoot = Path.Combine(stageRoot, "nextpnr-runtime");
            string sandboxRoot = Path.Combine(stageRoot, "sandbox-runtime");
            string inputRoot = Path.Combine(stageRoot, "input");
            string outputRoot = Path.Combine(stageRoot, "output");
            Directory.CreateDirectory(nextpnrRoot);
            Directory.CreateDirectory(sandboxRoot);
            Directory.CreateDirectory(inputRoot);
            Directory.CreateDirectory(outputRoot);
            await CopyRuntimeAsync(nextpnrSnapshot.FileSha256, nextpnrSnapshot.RuntimeDirectory,
                nextpnrRoot, NextpnrWslRuntimeSnapshot.MaximumTotalBytes, cancellationToken).ConfigureAwait(false);
            await CopyRuntimeAsync(sandboxSnapshot.FileSha256, sandboxSnapshot.RuntimeDirectory,
                sandboxRoot, YosysWslRuntimeSnapshot.MaximumTotalBytes, cancellationToken).ConfigureAwait(false);
            runtimeLeases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, nextpnrRoot, nextpnrSnapshot.FileSha256,
                cancellationToken).ConfigureAwait(false));
            runtimeLeases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, sandboxRoot, sandboxSnapshot.FileSha256,
                cancellationToken).ConfigureAwait(false));

            string netlistPath = Path.Combine(inputRoot, "netlist.json");
            string pcfPath = Path.Combine(inputRoot, "boardless-unconstrained.pcf");
            await File.WriteAllBytesAsync(netlistPath, netlistBytes, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(pcfPath, [], cancellationToken).ConfigureAwait(false);
            byte[] pcfDigest = SHA256.HashData([]);
            // Keep Windows share locks over both exact staged files for the full guest run.
            // Rehash through the locked handles to close the copy/verify/open race as well.
            SafeToolPaths.CheckComponentsNoLinks(netlistPath, directory: false);
            await using FileStream netlistLease = new(netlistPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            byte[] leasedNetlistDigest = await SHA256.HashDataAsync(netlistLease, cancellationToken).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(leasedNetlistDigest, netlistDigest))
                throw new InvalidDataException("STALE: staged nextpnr netlist changed before its read-only lease.");
            SafeToolPaths.CheckComponentsNoLinks(pcfPath, directory: false);
            await using FileStream pcfLease = new(pcfPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            byte[] leasedPcfDigest = await SHA256.HashDataAsync(pcfLease, cancellationToken).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(leasedPcfDigest, pcfDigest))
                throw new InvalidDataException("STALE: staged nextpnr PCF changed before its read-only lease.");

            string nextpnrRootWsl = ToWslPath(nextpnrRoot);
            string sandboxRootWsl = ToWslPath(sandboxRoot);
            string inputRootWsl = ToWslPath(inputRoot);
            string outputRootWsl = ToWslPath(outputRoot);
            string runtimeLoaderWsl = sandboxRootWsl + "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2";
            string runtimeLibraryWsl = sandboxRootWsl + "/usr/lib/x86_64-linux-gnu";
            string bwrapWsl = sandboxRootWsl + "/usr/bin/bwrap";
            await VerifyWslExecutionIdentityAsync(runtimeLoaderWsl, runtimeLibraryWsl,
                sandboxRootWsl + "/usr/bin/dash", stageRoot, cancellationToken).ConfigureAwait(false);

            string stagedInput = inputRootWsl + "/netlist.json";
            string stagedPcf = inputRootWsl + "/boardless-unconstrained.pcf";
            string outputAsc = "/output/result.asc";
            string outputReport = "/output/report.json";
            string nextpnrLib = "/runtime/usr/lib/x86_64-linux-gnu";
            string sandboxLib = "/sandbox/usr/lib/x86_64-linux-gnu";
            IReadOnlyList<string> sandbox =
            [
                "--unshare-all", "--as-pid-1", "--die-with-parent", "--cap-drop", "ALL",
                "--proc", "/proc", "--dev", "/dev",
                "--ro-bind", nextpnrRootWsl, "/runtime",
                "--ro-bind", sandboxRootWsl, "/sandbox",
                "--dir", "/usr", "--dir", "/usr/lib", "--dir", "/usr/share",
                "--ro-bind", nextpnrRootWsl + "/usr/lib/python3.14", "/usr/lib/python3.14",
                "--ro-bind", nextpnrRootWsl + "/usr/share/nextpnr", "/usr/share/nextpnr",
                "--dir", "/lib64",
                "--ro-bind", sandboxRootWsl + "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", Loader,
                "--dir", "/stage",
                "--ro-bind", stagedInput, "/stage/netlist.json",
                "--ro-bind", stagedPcf, "/stage/boardless-unconstrained.pcf",
                "--dir", "/output", "--bind", outputRootWsl, "/output",
                "--chdir", "/stage"
            ];
            // Linux bash/dash expresses RLIMIT_FSIZE in 512-byte units: 2048 is 1 MiB.
            string command = "ulimit -v 2097152; ulimit -t 120; ulimit -f 2048; " +
                "LD_LIBRARY_PATH=" + sandboxLib + " " + Loader + " --library-path " + sandboxLib +
                " /sandbox/usr/bin/prlimit --nproc=64 -- " + Loader + " --library-path " + nextpnrLib +
                " /runtime/usr/bin/nextpnr-ice40 --quiet --hx8k --package ct256 --json /stage/netlist.json" +
                " --pcf /stage/boardless-unconstrained.pcf --pcf-allow-unconstrained --seed 1 --threads 1" +
                " --asc " + outputAsc + " --report " + outputReport;
            ToolProcessResult result = await InvokeAsync(sandboxRootWsl, runtimeLoaderWsl, runtimeLibraryWsl,
                bwrapWsl, sandbox, command, stageRoot, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (result.OutputTruncated)
                return new(ToolRunStatus.OutputLimitExceeded, "nextpnr output exceeded the host capture limit.");
            if (result.ExitCode != 0)
                return new(ToolRunStatus.Blocked, "nextpnr placement/routing failed under the pinned boardless target.");

            string ascPath = Path.Combine(outputRoot, "result.asc");
            string reportPath = Path.Combine(outputRoot, "report.json");
            string[] outputEntries = Directory.EnumerateFileSystemEntries(outputRoot).ToArray();
            if (outputEntries.Length != 2 || !outputEntries.Any(x => Path.GetFileName(x) == "result.asc") ||
                !outputEntries.Any(x => Path.GetFileName(x) == "report.json"))
                throw new InvalidDataException("nextpnr produced an unexpected output file set.");
            byte[] asc = await ReadBoundedOutputAsync(ascPath, MaximumArtifactBytes, cancellationToken).ConfigureAwait(false);
            byte[] report = await ReadBoundedOutputAsync(reportPath, MaximumArtifactBytes, cancellationToken).ConfigureAwait(false);
            if (!Encoding.ASCII.GetString(asc.AsSpan(0, Math.Min(asc.Length, 128))).StartsWith(
                    ".comment from next-pnr", StringComparison.Ordinal))
                throw new InvalidDataException("nextpnr ASC output did not have the expected iCE40 format.");
            if (asc.Length <= 512 * 1024)
                throw new InvalidDataException("nextpnr ASC output is shorter than the known complete HX8K experiment artifact.");
            ValidateReport(report);
            string ascSha = Convert.ToHexString(SHA256.HashData(asc));
            string reportSha = Convert.ToHexString(SHA256.HashData(report));
            return new(ToolRunStatus.CompletedUnqualified,
                "BOARDLESS EXPERIMENT · HX8K candidate / CT256 · all top-level ports unconstrained and automatically placed · no clock/SDC · timing, board fit, verification NotRun · lineage Unmapped · " +
                WslCgroupProcessRunner.BoundaryDescription,
                artifactId!, topName, sourceDigest.ToUpperInvariant(), Convert.ToHexString(netlistDigest),
                nextpnrProfile.ExpectedVersion, nextpnrSnapshot.FileSha256["usr/bin/nextpnr-ice40"],
                nextpnrSnapshot.IdentitySha256, Convert.ToHexString(pcfDigest), ascSha, reportSha,
                Encoding.UTF8.GetString(report), asc);
        }
        catch (WslCleanupUnconfirmedException)
        { return new(ToolRunStatus.CleanupUnconfirmed, "nextpnr cgroup cleanup could not be confirmed."); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "nextpnr experiment cancelled."); }
        catch (TimeoutException)
        { return new(ToolRunStatus.Blocked, "nextpnr experiment exceeded its 60-second host wall limit."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or BadImageFormatException or NotSupportedException or InvalidOperationException or
            System.Security.SecurityException or CryptographicException or System.ComponentModel.Win32Exception or
            JsonException or KeyNotFoundException or FormatException or OverflowException)
        { return new(ToolRunStatus.Blocked, "Pinned WSL nextpnr action refused (" + ex.GetType().Name + ")."); }
        finally
        {
            try
            {
                foreach (PinnedRuntimeLease runtimeLease in runtimeLeases)
                    await runtimeLease.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            { throw new WslCleanupUnconfirmedException("Physical runtime lease cleanup could not be confirmed.", ex); }
            finally
            {
                if (stageRoot is not null)
                {
                    try
                    {
                        SafeToolPaths.CheckComponentsNoLinks(stageRoot, directory: true);
                        Directory.Delete(stageRoot, recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException or InvalidOperationException)
                    { throw new WslCleanupUnconfirmedException("nextpnr private stage cleanup could not be confirmed.", ex); }
                }
            }
        }
    }

    private async Task VerifyWslExecutionIdentityAsync(string loaderWsl, string libraryWsl, string dashWsl,
        string workingDirectory, CancellationToken token)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("Windows system root is unavailable.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
        string script = "uid= gid= groups= caps=; while read -r key value rest; do case \"$key\" in " +
            "Uid:) uid=$value ;; Gid:) gid=$value ;; Groups:) groups=$value ;; CapEff:) caps=$value ;; esac; done " +
            "< /proc/self/status; [ \"$uid\" = 65534 ] && [ \"$gid\" = 65534 ] && [ \"$groups\" = 65534 ] && " +
            "[ \"$caps\" = 0000000000000000 ] || exit 125; printf 'uid=%s gid=%s groups=%s caps=%s\\n' \"$uid\" \"$gid\" \"$groups\" \"$caps\"";
        ToolLaunchSpec launch = new(wslExe, workingDirectory,
            ["-d", Distribution, "--user", "nobody", "--exec", loaderWsl, "--library-path", libraryWsl,
                dashWsl, "-c", script], MinimalEnvironment(systemRoot), 4096, "", 0);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        ToolProcessResult result;
        try { result = await _processRunner.RunAsync(launch, linked.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested)
        { throw new TimeoutException("WSL nobody identity check exceeded five seconds."); }
        token.ThrowIfCancellationRequested();
        if (result.OutputTruncated || result.ExitCode != 0 || result.StandardError.Length != 0 ||
            result.StdoutText.Trim() != "uid=65534 gid=65534 groups=65534 caps=0000000000000000")
            throw new InvalidDataException("WSL nextpnr identity is not the pinned unprivileged nobody identity.");
    }

    private async Task<ToolProcessResult> InvokeAsync(string runtimeRootWsl, string loaderWsl, string libraryWsl, string bwrapWsl,
        IReadOnlyList<string> sandbox, string command, string workingDirectory, CancellationToken token)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("Windows system root is unavailable.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
        if (_enforceGuestCgroup)
        {
            string[] guestArguments = [loaderWsl, "--library-path", libraryWsl,
                bwrapWsl, .. sandbox, Loader, "--library-path", SandboxLibraryPath,
                "/sandbox/usr/bin/dash", "-c", command];
            return await WslCgroupProcessRunner.RunAsync(_processRunner, wslExe, Distribution,
                runtimeRootWsl, loaderWsl, libraryWsl, runtimeRootWsl + "/usr/bin/dash",
                guestArguments, workingDirectory, MinimalEnvironment(systemRoot),
                MaximumCapturedBytes, WallBudget, token).ConfigureAwait(false);
        }
        List<string> args = ["-d", Distribution, "--user", "nobody", "--exec", loaderWsl,
            "--library-path", libraryWsl, bwrapWsl, .. sandbox, Loader, "--library-path", SandboxLibraryPath,
            "/sandbox/usr/bin/dash", "-c", command];
        ToolLaunchSpec launch = new ToolLaunchSpec(wslExe, workingDirectory, args, MinimalEnvironment(systemRoot),
            MaximumCapturedBytes, "", 0);
        using CancellationTokenSource timeout = new(WallBudget);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        try
        {
            ToolProcessResult result = await _processRunner.RunAsync(launch, linked.Token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (timeout.IsCancellationRequested) throw new TimeoutException();
            return result;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested)
        { throw new TimeoutException(); }
    }

    private static Dictionary<string, string> MinimalEnvironment(string systemRoot) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32")
    };

    private static string ToWslPath(string path)
    {
        string full = SafeToolPaths.RequireCanonicalAbsolute(path);
        string? root = Path.GetPathRoot(full);
        if (root is null || root.Length != 3 || root[1] != ':' || root[2] != '\\' ||
            new DriveInfo(root).DriveType is DriveType.Network or DriveType.CDRom)
            throw new InvalidDataException("WSL nextpnr requires a local Windows drive-letter path.");
        return "/mnt/" + char.ToLowerInvariant(root[0]) + "/" + full[3..].Replace('\\', '/');
    }

    private static async Task CopyRuntimeAsync(IReadOnlyDictionary<string, string> pins, string sourceRoot,
        string destinationRoot, long maximumBytes, CancellationToken token)
    {
        long copiedTotal = 0;
        foreach ((string relative, string expected) in pins)
        {
            token.ThrowIfCancellationRequested();
            string source = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            string destination = Path.Combine(destinationRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
            string parent = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Invalid runtime path.");
            Directory.CreateDirectory(parent);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using FileStream output = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            byte[] buffer = new byte[64 * 1024]; long copied = 0;
            while (true)
            {
                int read = await input.ReadAsync(buffer, token).ConfigureAwait(false);
                if (read == 0) break;
                copied = checked(copied + read); copiedTotal = checked(copiedTotal + read);
                if (copied > NextpnrWslRuntimeSnapshot.MaximumFileBytes || copiedTotal > maximumBytes)
                    throw new InvalidDataException("Staged nextpnr runtime exceeded its size limit.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            }
            await output.FlushAsync(token).ConfigureAwait(false);
            if (input.Length != copied || !CryptographicOperations.FixedTimeEquals(
                    hash.GetHashAndReset(), Convert.FromHexString(expected)))
                throw new InvalidDataException("STALE: staged runtime differs from its pinned identity.");
        }
    }

    private static async Task<byte[]> ReadBoundedOutputAsync(string path, int maximumBytes, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maximumBytes)
            throw new InvalidDataException("nextpnr output is missing or exceeds its size limit.");
        byte[] bytes = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("nextpnr output changed while being captured.");
        return bytes;
    }

    private static void ValidateNetlist(ReadOnlyMemory<byte> bytes, string top)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        if (!doc.RootElement.TryGetProperty("modules", out JsonElement modules) ||
            modules.ValueKind != JsonValueKind.Object ||
            !modules.TryGetProperty(top, out JsonElement module) || !module.TryGetProperty("ports", out _) ||
            !module.TryGetProperty("cells", out _))
            throw new InvalidDataException("Yosys netlist must contain exactly the selected top module.");
    }

    private static void ValidateReport(ReadOnlyMemory<byte> bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        if (!doc.RootElement.TryGetProperty("utilization", out JsonElement utilization) ||
            utilization.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("fmax", out JsonElement fmax) || fmax.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("nextpnr report is missing utilization or timing summary fields.");
        foreach (JsonProperty resource in utilization.EnumerateObject())
        {
            if (!Regex.IsMatch(resource.Name, @"\A[A-Z0-9_]{1,64}\z") || resource.Value.ValueKind != JsonValueKind.Object ||
                !resource.Value.TryGetProperty("used", out JsonElement used) || !used.TryGetInt32(out int usedCount) || usedCount < 0 ||
                !resource.Value.TryGetProperty("available", out JsonElement available) || !available.TryGetInt32(out int capacity) || capacity < 0)
                throw new InvalidDataException("Invalid nextpnr utilization report entry.");
        }
        foreach ((string name, int expectedCapacity) in new[] { ("ICESTORM_LC", 7680), ("SB_IO", 256) })
        {
            if (!utilization.TryGetProperty(name, out JsonElement resource) ||
                !resource.TryGetProperty("available", out JsonElement capacity) ||
                !capacity.TryGetInt32(out int actualCapacity) || actualCapacity != expectedCapacity ||
                !resource.TryGetProperty("used", out JsonElement used) ||
                !used.TryGetInt32(out int usedCount) || usedCount > expectedCapacity)
                throw new InvalidDataException("nextpnr report does not match the locked HX8K candidate utilization schema.");
        }
    }
}
