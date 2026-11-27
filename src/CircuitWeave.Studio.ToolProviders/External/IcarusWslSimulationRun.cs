// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record IcarusWslSimulationResult(ToolRunStatus Status, string Message,
    string? ArtifactId = null, string? Top = null, string? SourceSha256 = null,
    string? TestbenchSha256 = null, string? IcarusPackageSha256 = null,
    string? IcarusRuntimeIdentitySha256 = null, string? DependencyRuntimeIdentitySha256 = null,
    string? CgroupRuntimeIdentitySha256 = null, int? Checks = null,
    string? ActivityVcd = null, string? ActivityVcdSha256 = null, int? ActivityVectors = null);

/// <summary>One explicit, sample-only Icarus simulation sanity check inside the bounded WSL guest.</summary>
public sealed class IcarusWslSimulationRun
{
    private const string PackageSha256 = "F19394CEE05AD526E0EB3873BC6C17A5828F56DF17FBE2DB40CB66513A2D4667";
    private const string IcarusRuntimeIdentity = "0CF9424DA6F06462D6FAE7F7E6A3BBF1483FDDBA178ADFDE62E7E8EAC24462F1";
    private const string OpenRoadRuntimeIdentity = "3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3";
    internal const string CgroupRuntimeIdentityForLock = "51B5715217A60FC8CE92F28C655E1FF8D5C841B433D4830292D92C293163642C";
    internal const string IcarusVersionForLock = "12.0-2build2";
    private const long MaximumGuestTmpfsBytes = 64L * 1024 * 1024;
    private const int MaximumInputBytes = 1024 * 1024;
    private const int MaximumCapturedBytes = 256 * 1024;
    private const string Loader = "/lib64/ld-linux-x86-64.so.2";
    internal const int ProductionWallBudgetSeconds = 120;
    private static readonly TimeSpan WallBudget = TimeSpan.FromSeconds(ProductionWallBudgetSeconds);
    private readonly IToolProcessRunner _processRunner;

    public IcarusWslSimulationRun() : this(new BoundedProcessRunner()) { }

    internal IcarusWslSimulationRun(IToolProcessRunner processRunner) =>
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));

    public Task<IcarusWslSimulationResult> RunSampleAsync(YosysWslRuntimeProfile cgroupProfile,
        OpenRoadWslRuntimeProfile dependencyProfile, string icarusExperimentDirectory, string artifactId,
        string top, ReadOnlyMemory<byte> source,
        string expectedSourceSha256, bool userApproved, CancellationToken cancellationToken = default) =>
        RunSampleCoreAsync(cgroupProfile, dependencyProfile, icarusExperimentDirectory, artifactId, top,
            source, expectedSourceSha256, userApproved, Encoding.UTF8.GetBytes(Testbench), null, null, cancellationToken);

    internal Task<IcarusWslSimulationResult> RunCoreCandidateActivityAsync(YosysWslRuntimeProfile cgroupProfile,
        OpenRoadWslRuntimeProfile dependencyProfile, string icarusExperimentDirectory,
        ReadOnlyMemory<byte> source, string expectedSourceSha256, bool userApproved,
        CancellationToken cancellationToken = default)
    {
        if (source.Length != 394 || artifactDigest(source.Span) !=
            "7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C" ||
            !string.Equals(expectedSourceSha256, "7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C",
                StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(new IcarusWslSimulationResult(ToolRunStatus.Blocked,
                "Power activity experiment accepts only the exact published rtl-000 candidate bytes."));
        return RunSampleCoreAsync(cgroupProfile, dependencyProfile, icarusExperimentDirectory,
            "rtl-000", "scalar_addw", source, expectedSourceSha256, userApproved,
            Encoding.UTF8.GetBytes(CoreCandidateActivityTestbench), null, null,
            cancellationToken, captureActivityVcd: true);

        static string artifactDigest(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    }

    internal Task<IcarusWslSimulationResult> RunBoundaryProbeAsync(YosysWslRuntimeProfile cgroupProfile,
        OpenRoadWslRuntimeProfile dependencyProfile, string icarusExperimentDirectory, string artifactId,
        string top, ReadOnlyMemory<byte> source, string expectedSourceSha256, ReadOnlyMemory<byte> testbench,
        bool userApproved, CancellationToken cancellationToken = default, long? cgroupMemoryLimitBytes = null,
        int? cpuTimeLimitSeconds = null, int? wallTimeLimitSeconds = null,
        int concurrentVvpProcesses = 1)
    {
        if (testbench.Length is < 1 or > 64 * 1024)
            throw new ArgumentOutOfRangeException(nameof(testbench));
        if (concurrentVvpProcesses is < 1 or > 4)
            throw new ArgumentOutOfRangeException(nameof(concurrentVvpProcesses));
        bool exactProductionAggregateProbe = cgroupMemoryLimitBytes == 4L * 1024 * 1024 * 1024 &&
            concurrentVvpProcesses == 4;
        if (cgroupMemoryLimitBytes is long memoryLimit &&
            (memoryLimit < 64L * 1024 * 1024 || memoryLimit > 512L * 1024 * 1024 && !exactProductionAggregateProbe))
            throw new ArgumentOutOfRangeException(nameof(cgroupMemoryLimitBytes));
        if (cpuTimeLimitSeconds is int cpuLimit && (cpuLimit < 1 || cpuLimit > 130))
            throw new ArgumentOutOfRangeException(nameof(cpuTimeLimitSeconds));
        if (wallTimeLimitSeconds is int wallLimit && (wallLimit < 1 || wallLimit > ProductionWallBudgetSeconds))
            throw new ArgumentOutOfRangeException(nameof(wallTimeLimitSeconds));
        return RunSampleCoreAsync(cgroupProfile, dependencyProfile, icarusExperimentDirectory, artifactId, top,
            source, expectedSourceSha256, userApproved, testbench.ToArray(), cgroupMemoryLimitBytes,
            cpuTimeLimitSeconds, cancellationToken, wallTimeLimitSeconds: wallTimeLimitSeconds,
            concurrentVvpProcesses: concurrentVvpProcesses);
    }

    private async Task<IcarusWslSimulationResult> RunSampleCoreAsync(YosysWslRuntimeProfile cgroupProfile,
        OpenRoadWslRuntimeProfile dependencyProfile, string icarusExperimentDirectory, string artifactId,
        string top, ReadOnlyMemory<byte> source,
        string expectedSourceSha256, bool userApproved, byte[] benchBytes, long? cgroupMemoryLimitBytes,
        int? cpuTimeLimitSeconds, CancellationToken cancellationToken, bool captureActivityVcd = false,
        int? wallTimeLimitSeconds = null, int concurrentVvpProcesses = 1)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "Icarus simulation requires a separate explicit user request.");
        if (cancellationToken.IsCancellationRequested)
            return new(ToolRunStatus.Cancelled, "Icarus simulation cancelled before staging.");

        TimeSpan wallBudget = TimeSpan.FromSeconds(wallTimeLimitSeconds ?? (int)WallBudget.TotalSeconds);
        using CancellationTokenSource wallTimeout = new(wallBudget);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, wallTimeout.Token);

        string? stageRoot = null;
        string sourceSha = "";
        List<PinnedRuntimeLease> leases = new(2);
        IcarusWslRuntimeSnapshot? icarus = null;
        OpenRoadWslRuntimeSnapshot? dependency = null;
        try
        {
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("The sample Icarus WSL verifier requires Windows x64.");
            if ((!captureActivityVcd && (artifactId != "sample-rtl-candidate" || top != "scalar_addw_preview")) ||
                (captureActivityVcd && (artifactId != "rtl-000" || top != "scalar_addw")) ||
                source.Length is < 1 or > MaximumInputBytes ||
                !Regex.IsMatch(expectedSourceSha256 ?? "", @"\A[0-9A-Fa-f]{64}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Icarus verifier accepts only the fixed sample RTL artifact and top.");
            string expectedSha = expectedSourceSha256 ?? string.Empty;
            byte[] sourceBytes = source.ToArray();
            byte[] sourceDigest = SHA256.HashData(sourceBytes);
            if (!CryptographicOperations.FixedTimeEquals(sourceDigest, Convert.FromHexString(expectedSha)))
                throw new InvalidDataException("STALE: sample RTL bytes differ from the expected source SHA-256.");
            sourceSha = Convert.ToHexString(sourceDigest);

            icarus = await IcarusWslRuntimeSnapshot.CaptureAsync(icarusExperimentDirectory, cancellationToken)
                .ConfigureAwait(false);
            cgroupProfile = cgroupProfile with { Distribution = dependencyProfile.Distribution };
            YosysWslRuntimeSnapshot cgroupRuntime = await YosysWslRuntimeSnapshot.CaptureAsync(
                cgroupProfile, cancellationToken).ConfigureAwait(false);
            if (!cgroupRuntime.IdentitySha256.Equals(CgroupRuntimeIdentityForLock, StringComparison.Ordinal))
                throw new InvalidDataException("Icarus cgroup controller runtime identity differs from the fixed sample pin (observed " +
                    cgroupRuntime.IdentitySha256 + ").");
            dependency = await OpenRoadWslRuntimeSnapshot.CaptureAsync(dependencyProfile, cancellationToken)
                .ConfigureAwait(false);
            if (!dependency.Profile.IdentitySha256.Equals(OpenRoadRuntimeIdentity, StringComparison.Ordinal))
                throw new InvalidDataException("Icarus guest dependency runtime identity is not the fixed sample pin.");

            cancellationToken.ThrowIfCancellationRequested();
            DirectoryInfo stage = PrivateWindowsToolStage.Create("cw-icarus-wsl-");
            stageRoot = stage.FullName;
            string runtimeRoot = Path.Combine(stageRoot, "runtime");
            string icarusRoot = Path.Combine(runtimeRoot, "icarus");
            string cgroupRoot = Path.Combine(runtimeRoot, "cgroup");
            string dependencyRoot = Path.Combine(runtimeRoot, "openroad");
            string inputRoot = Path.Combine(stageRoot, "input");
            Directory.CreateDirectory(icarusRoot);
            Directory.CreateDirectory(cgroupRoot);
            Directory.CreateDirectory(dependencyRoot);
            Directory.CreateDirectory(inputRoot);
            await CopyPinnedFilesAsync(icarus.Root, icarus.Files, icarusRoot, linked.Token).ConfigureAwait(false);
            await CopyPinnedFilesAsync(cgroupRuntime.RuntimeDirectory, cgroupRuntime.FileSha256,
                cgroupRoot, linked.Token).ConfigureAwait(false);
            await CopyPinnedFilesAsync(dependency.Profile.RuntimeDirectory, dependency.Files.ToDictionary(
                pair => pair.Key, pair => pair.Value.Sha256, StringComparer.Ordinal), dependencyRoot,
                linked.Token).ConfigureAwait(false);

            string rtlPath = Path.Combine(inputRoot, "candidate.sv");
            string benchPath = Path.Combine(inputRoot, "sample-check.sv");
            await File.WriteAllBytesAsync(rtlPath, sourceBytes, linked.Token).ConfigureAwait(false);
            await File.WriteAllBytesAsync(benchPath, benchBytes, linked.Token).ConfigureAwait(false);

            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, icarusRoot, icarus.Files, linked.Token)
                .ConfigureAwait(false));
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, cgroupRoot, cgroupRuntime.FileSha256,
                linked.Token).ConfigureAwait(false));
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, dependencyRoot, dependency.Files.ToDictionary(
                pair => pair.Key, pair => pair.Value.Sha256, StringComparer.Ordinal), linked.Token)
                .ConfigureAwait(false));
            await using FileStream rtlLease = OpenReadLease(rtlPath);
            if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(rtlLease, linked.Token)
                    .ConfigureAwait(false), sourceDigest))
                throw new InvalidDataException("STALE: staged Icarus RTL differs from the accepted input bytes.");
            await using FileStream benchLease = OpenReadLease(benchPath);
            byte[] benchDigest = await SHA256.HashDataAsync(benchLease, linked.Token).ConfigureAwait(false);
            string wslStage = ToWslPath(stageRoot);
            string icarusWsl = wslStage + "/runtime/icarus";
            string cgroupWsl = wslStage + "/runtime/cgroup";
            string openRoadWsl = wslStage + "/runtime/openroad";
            string inputWsl = wslStage + "/input";
            string loaderHost = openRoadWsl + "/lib64/ld-linux-x86-64.so.2";
            string loaderGuest = "/runtime/openroad/lib64/ld-linux-x86-64.so.2";
            string openRoadLib = "/runtime/openroad/opt/or-tools/lib:/runtime/openroad/usr/lib/x86_64-linux-gnu:/runtime/openroad/lib/x86_64-linux-gnu";
            string hostOpenRoadLib = openRoadWsl + "/opt/or-tools/lib:" + openRoadWsl + "/usr/lib/x86_64-linux-gnu:" + openRoadWsl + "/lib/x86_64-linux-gnu";
            string hostCgroupLoader = cgroupWsl + "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2";
            string hostCgroupLib = cgroupWsl + "/usr/lib/x86_64-linux-gnu";
            string hostCgroupDash = cgroupWsl + "/usr/bin/dash";
            string bwrap = openRoadWsl + "/usr/bin/bwrap";
            string[] sandbox =
            [
                "--unshare-all", "--as-pid-1", "--die-with-parent", "--cap-drop", "ALL",
                "--proc", "/proc", "--dev", "/dev",
                "--size", MaximumGuestTmpfsBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--tmpfs", "/tmp", "--chmod", "1777", "/tmp",
                "--size", MaximumGuestTmpfsBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--tmpfs", "/output", "--chmod", "1777", "/output",
                "--ro-bind", wslStage + "/runtime", "/runtime",
                "--ro-bind", inputWsl, "/input", "--chdir", "/input",
                "--dir", "/lib64", "--ro-bind", loaderHost, Loader,
                "--dir", "/bin", "--ro-bind", openRoadWsl + "/usr/bin/dash", "/bin/sh",
                "--setenv", "HOME", "/tmp", "--setenv", "TMPDIR", "/tmp",
                "--setenv", "LD_LIBRARY_PATH", openRoadLib,
                "--uid", "65534", "--gid", "65534"
            ];
            string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
                throw new InvalidOperationException("Windows system root is unavailable.");
            string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
            SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
            Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
            { ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32") };
            string guestPrefix = "set -e; test -w /tmp && test -w /output || exit 125; " +
                "ulimit -v 2097152; ulimit -t " + (cpuTimeLimitSeconds ?? 90).ToString(
                    System.Globalization.CultureInfo.InvariantCulture) + "; ulimit -f 131072; " +
                loaderGuest + " --library-path " + openRoadLib + " /runtime/icarus/usr/bin/iverilog " +
                "-g2012 -B/runtime/icarus/usr/lib/x86_64-linux-gnu/ivl -s " +
                (captureActivityVcd ? "cw_addword_activity_tb" : "cw_scalar_addw_tb") + " " +
                "-o /output/sample.vvp /input/candidate.sv /input/sample-check.sv && ";
            string vvpCommand = loaderGuest + " --library-path " + openRoadLib +
                " /runtime/icarus/usr/bin/vvp /output/sample.vvp";
            string guestCommand = guestPrefix + (concurrentVvpProcesses == 1
                ? vvpCommand
                : "for worker in " + string.Join(" ", Enumerable.Range(1, concurrentVvpProcesses)) +
                    "; do " + vvpCommand + " & done; wait");
            string[] guestArgs = [loaderHost, "--library-path", hostOpenRoadLib, bwrap, .. sandbox,
                loaderGuest, "--library-path", openRoadLib, "/bin/sh", "-c", guestCommand];
            ToolProcessResult process = await WslCgroupProcessRunner.RunAsync(_processRunner, wslExe,
                dependency.Profile.Distribution, cgroupWsl, hostCgroupLoader, hostCgroupLib,
                hostCgroupDash, guestArgs, stageRoot, environment, MaximumCapturedBytes,
                wallBudget, linked.Token, memoryLimitBytes: cgroupMemoryLimitBytes,
                shellLoaderWsl: hostCgroupLoader, shellLibraryWsl: hostCgroupLib)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (wallTimeout.IsCancellationRequested)
                throw new TimeoutException("Icarus sample simulation exceeded its " +
                    wallBudget.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) +
                    "-second wall limit.");
            if (process.OutputTruncated)
                return new(ToolRunStatus.OutputLimitExceeded, "Icarus simulation output exceeded 256 KiB.",
                    artifactId, top, sourceSha);
            if (process.ExitCode != 0)
            {
                string diagnostic = (process.StdoutText + " " + process.StderrText).Trim();
                if (diagnostic.Length > 512) diagnostic = diagnostic[^512..];
                return new(ToolRunStatus.Blocked, "Pinned Icarus simulation refused or failed (exit=" +
                    process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    (diagnostic.Length == 0 ? ")." : ", output=" + diagnostic + ")."), artifactId, top, sourceSha,
                    Convert.ToHexString(benchDigest), icarus.PackageSha256, icarus.IdentitySha256,
                    dependency.Profile.IdentitySha256, cgroupRuntime.IdentitySha256);
            }
            Match pass = Regex.Match(process.StdoutText, @"(?m)^CW_ICARUS_SIM_PASS checks=([0-9]+)\r?$",
                RegexOptions.CultureInvariant);
            if (!pass.Success || !int.TryParse(pass.Groups[1].Value, out int checks) || checks != 263 ||
                Regex.Matches(process.StdoutText, @"(?m)^CW_ICARUS_SIM_PASS ", RegexOptions.CultureInvariant).Count != 1)
                throw new InvalidDataException("Icarus simulator output lacks the exact fixed 263-check pass marker.");
            string? activityVcd = null;
            string? activityVcdSha256 = null;
            int? activityVectors = null;
            if (captureActivityVcd)
            {
                const string begin = "CW_ACTIVITY_VCD_BEGIN\n";
                const string end = "\nCW_ACTIVITY_VCD_END";
                int vcdStart = process.StdoutText.IndexOf(begin, StringComparison.Ordinal);
                int vcdEnd = vcdStart < 0 ? -1 : process.StdoutText.IndexOf(end,
                    vcdStart + begin.Length, StringComparison.Ordinal);
                if (vcdStart < 0 || vcdEnd <= vcdStart ||
                    process.StdoutText.IndexOf(begin, vcdStart + begin.Length, StringComparison.Ordinal) >= 0 ||
                    process.StdoutText.IndexOf(end, vcdEnd + end.Length, StringComparison.Ordinal) >= 0)
                    throw new InvalidDataException("Icarus activity VCD markers are missing or duplicated.");
                activityVcd = process.StdoutText[(vcdStart + begin.Length)..vcdEnd].Trim() + "\n";
                byte[] vcdBytes = Encoding.UTF8.GetBytes(activityVcd);
                if (vcdBytes.Length is < 1 or > 128 * 1024 ||
                    !activityVcd.Contains("$timescale 1ns $end", StringComparison.Ordinal) ||
                    !activityVcd.Contains("$scope module cw_addword_activity_tb $end", StringComparison.Ordinal) ||
                    !activityVcd.Contains("$scope module dut $end", StringComparison.Ordinal) ||
                    !activityVcd.Contains("$var wire 64 ! op1 [63:0] $end", StringComparison.Ordinal) ||
                    !activityVcd.Contains("$var wire 64 \" op2 [63:0] $end", StringComparison.Ordinal) ||
                    !activityVcd.Contains("$var wire 64 # result [63:0] $end", StringComparison.Ordinal) ||
                    !activityVcd.Contains("$enddefinitions $end", StringComparison.Ordinal) ||
                    !Regex.IsMatch(activityVcd, @"(?m)^#2630$", RegexOptions.CultureInvariant))
                    throw new InvalidDataException("Icarus VCD does not match the bounded 263-vector Core activity contract.");
                activityVectors = 263;
                activityVcdSha256 = Convert.ToHexString(SHA256.HashData(vcdBytes));
            }
            return new(ToolRunStatus.CompletedUnqualified,
                (captureActivityVcd
                    ? "Icarus-generated Core RTL activity trace only; 263 directed/LFSR vectors spaced 10 ns apart · not a workload or power signoff · "
                    : "Independent-tool sample simulation sanity only; not formal equivalence, producer verification or signoff · ") +
                WslCgroupProcessRunner.BoundaryDescription,
                artifactId, top, sourceSha, Convert.ToHexString(benchDigest), icarus.PackageSha256,
                icarus.IdentitySha256, dependency.Profile.IdentitySha256, cgroupRuntime.IdentitySha256, checks,
                activityVcd, activityVcdSha256, activityVectors);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "Icarus sample simulation cancelled; no result admitted.", artifactId, top); }
        catch (OperationCanceledException) when (wallTimeout.IsCancellationRequested)
        { return new(ToolRunStatus.Blocked, "Icarus sample simulation exceeded its " +
            wallBudget.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) +
            "-second wall limit; no result admitted.", artifactId, top, sourceSha); }
        catch (TimeoutException)
        { return new(ToolRunStatus.Blocked, "Icarus sample simulation exceeded its " +
            wallBudget.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) +
            "-second wall limit; no result admitted.", artifactId, top, sourceSha); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or BadImageFormatException or NotSupportedException or InvalidOperationException or
            System.Security.SecurityException or CryptographicException or System.ComponentModel.Win32Exception or
            JsonException or KeyNotFoundException or FormatException or OverflowException)
        { return new(ToolRunStatus.Blocked, "Pinned Icarus WSL simulation refused (" + ex.GetType().Name +
            (ex is IOException or InvalidDataException or InvalidOperationException
                ? ": " + ex.Message[..Math.Min(ex.Message.Length, 512)] : "") + ").", artifactId, top); }
        finally
        {
            try { foreach (PinnedRuntimeLease lease in leases) await lease.DisposeAsync().ConfigureAwait(false); }
            finally
            {
                if (stageRoot is not null)
                {
                    try { SafeToolPaths.CheckComponentsNoLinks(stageRoot, directory: true); Directory.Delete(stageRoot, recursive: true); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
                }
            }
        }
    }

    private static async Task CopyPinnedFilesAsync(string sourceRoot,
        IReadOnlyDictionary<string, string> pins, string destinationRoot, CancellationToken token)
    {
        foreach ((string relative, string digest) in pins.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            string source = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            string destination = Path.Combine(destinationRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await using FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using FileStream output = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[64 * 1024]; long length = 0;
            while (true)
            {
                int read = await input.ReadAsync(buffer, token).ConfigureAwait(false);
                if (read == 0) break;
                length = checked(length + read); hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            }
            await output.FlushAsync(token).ConfigureAwait(false);
            if (input.Length != length || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(),
                    Convert.FromHexString(digest)))
                throw new InvalidDataException("STALE: staged pinned Icarus dependency changed: " + relative);
        }
    }

    private static FileStream OpenReadLease(string path) => new(path, FileMode.Open, FileAccess.Read,
        FileShare.Read, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static string ToWslPath(string path)
    {
        string full = SafeToolPaths.RequireCanonicalAbsolute(path); string? root = Path.GetPathRoot(full);
        if (root is null || root.Length != 3 || root[1] != ':' || root[2] != '\\' ||
            new DriveInfo(root).DriveType is DriveType.Network or DriveType.CDRom)
            throw new InvalidDataException("Icarus runner requires a local Windows drive path.");
        return "/mnt/" + char.ToLowerInvariant(root[0]) + "/" + full[3..].Replace('\\', '/');
    }

    private const string Testbench = "module cw_scalar_addw_tb;\n" +
        "reg [31:0] a, b; wire [63:0] result; integer checks = 0; reg [31:0] state; integer i;\n" +
        "scalar_addw_preview dut(.a(a), .b(b), .result(result));\n" +
        "task check_pair(input [31:0] x, input [31:0] y); reg [31:0] sum32; begin\n" +
        "a=x; b=y; #1; sum32=x+y; if (result !== {{32{sum32[31]}},sum32}) begin\n" +
        "$display(\"CW_FAIL a=%h b=%h got=%h expected=%h\",x,y,result,{{32{sum32[31]}},sum32}); $fatal(1); end checks=checks+1; end endtask\n" +
        "initial begin check_pair(0,0); check_pair(1,2); check_pair(32'hffffffff,1);\n" +
        "check_pair(32'h7fffffff,1); check_pair(32'h80000000,32'hffffffff);\n" +
        "check_pair(32'h12345678,32'h87654321); check_pair(32'hffffffff,32'hffffffff);\n" +
        "state=32'h6d2b79f5; for(i=0;i<256;i=i+1) begin state={state[30:0],state[31]^state[21]^state[1]^state[0]}; check_pair(state,state^32'ha5a55a5a); end\n" +
        "$display(\"CW_ICARUS_SIM_PASS checks=%0d\",checks); $finish; end endmodule\n";

    // Fixed trace generator for the exact Core rtl-000 candidate. The values are
    // sampled from the instantiated DUT after each settle interval; this is a
    // synthetic directed/LFSR stimulus, not representative workload activity.
    private const string CoreCandidateActivityTestbench = "module cw_addword_activity_tb;\n" +
        "reg [63:0] op1, op2; wire [63:0] result; integer checks=0; reg [31:0] state; integer i;\n" +
        "scalar_addw dut(.op1(op1),.op2(op2),.result(result));\n" +
        "task sample(input [63:0] x,input [63:0] y); begin op1=x; op2=y; #1; checks=checks+1; end endtask\n" +
        "initial begin\n" +
        "$display(\"CW_ACTIVITY_VCD_BEGIN\");\n" +
        "$display(\"$date generated by pinned Icarus\" );\n" +
        "$display(\"$version Icarus Verilog 12.0-2build2 $end\");\n" +
        "$display(\"$timescale 1ns $end\");\n" +
        "$display(\"$scope module cw_addword_activity_tb $end\");\n" +
        "$display(\"$scope module dut $end\");\n" +
        "$display(\"$var wire 64 ! op1 [63:0] $end\");\n" +
        "$display(\"$var wire 64 \\\" op2 [63:0] $end\");\n" +
        "$display(\"$var wire 64 # result [63:0] $end\");\n" +
        "$display(\"$upscope $end\"); $display(\"$upscope $end\");\n" +
        "$display(\"$enddefinitions $end\"); $display(\"#0\");\n" +
        "$display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result);\n" +
        "sample(0,0); $display(\"#10\"); $display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result);\n" +
        "sample(1,2); $display(\"#20\"); $display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result);\n" +
        "sample(64'hffffffff,1); $display(\"#30\"); $display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result);\n" +
        "sample(64'h7fffffff,1); $display(\"#40\"); $display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result);\n" +
        "sample(64'h80000000,64'hffffffff); $display(\"#50\"); $display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result);\n" +
        "sample(64'h12345678,64'h87654321); $display(\"#60\"); $display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result);\n" +
        "sample(64'hffffffff,64'hffffffff); $display(\"#70\"); $display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result);\n" +
        "state=32'h6d2b79f5; for(i=0;i<256;i=i+1) begin state={state[30:0],state[31]^state[21]^state[1]^state[0]}; sample({32'b0,state},{32'b0,state^32'ha5a55a5a}); $display(\"#%0d\",(i+8)*10); $display(\"b%064b !\",op1); $display(\"b%064b \\\"\",op2); $display(\"b%064b #\",result); end\n" +
        "$display(\"CW_ACTIVITY_VCD_END\"); $display(\"CW_ICARUS_SIM_PASS checks=%0d\",checks); $finish; end endmodule\n";
}

internal sealed record IcarusWslRuntimeSnapshot(string Root, string PackageSha256,
    string IdentitySha256, IReadOnlyDictionary<string, string> Files)
{
    private const int MaximumLockBytes = 1024 * 1024;
    private const int MaximumFileCount = 256;
    private const long MaximumTotalBytes = 64L * 1024 * 1024;

    public static async Task<IcarusWslRuntimeSnapshot> CaptureAsync(string experimentDirectory,
        CancellationToken token)
    {
        string root = Path.GetFullPath(experimentDirectory);
        string lockPath = Path.Combine(root, "runtime-lock.json");
        string packageLockPath = Path.Combine(root, "package-lock.json");
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(lockPath, directory: false);
        SafeToolPaths.CheckComponentsNoLinks(packageLockPath, directory: false);
        byte[] lockBytes = await ReadBoundedAsync(lockPath, MaximumLockBytes, token).ConfigureAwait(false);
        byte[] packageLockBytes = await ReadBoundedAsync(packageLockPath, MaximumLockBytes, token).ConfigureAwait(false);
        using JsonDocument doc = JsonDocument.Parse(lockBytes, new JsonDocumentOptions { MaxDepth = 16 });
        using JsonDocument packageDoc = JsonDocument.Parse(packageLockBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement json = doc.RootElement, packageJson = packageDoc.RootElement;
        if (json.GetProperty("schema").GetString() != "circuitweave.studio.icarus-wsl-runtime-lock/v1" ||
            json.GetProperty("toolVersion").GetString() != IcarusWslSimulationRun.IcarusVersionForLock ||
            packageJson.GetProperty("version").GetString() != IcarusWslSimulationRun.IcarusVersionForLock ||
            json.GetProperty("packageSha256").GetString() != PackageSha256ForLock ||
            packageJson.GetProperty("packageSha256").GetString() != PackageSha256ForLock ||
            json.GetProperty("dependencyRuntimeIdentitySha256").GetString() != DependencyIdentityForLock ||
            json.GetProperty("cgroupRuntimeIdentitySha256").GetString() != IcarusWslSimulationRun.CgroupRuntimeIdentityForLock ||
            json.GetProperty("runtimeIdentitySha256").GetString() != RuntimeIdentityForLock)
            throw new InvalidDataException("Icarus runtime lock/package identity differs from the fixed sample pins.");
        JsonElement filesElement = json.GetProperty("files");
        if (filesElement.ValueKind != JsonValueKind.Array || filesElement.GetArrayLength() is < 1 or > MaximumFileCount ||
            filesElement.GetArrayLength() != json.GetProperty("fileCount").GetInt32())
            throw new InvalidDataException("Icarus runtime lock file count is invalid.");
        SortedDictionary<string, string> files = new(StringComparer.Ordinal);
        StringBuilder canonical = new(); long total = 0;
        foreach (JsonElement file in filesElement.EnumerateArray())
        {
            string relative = file.GetProperty("path").GetString() ?? "";
            long length = file.GetProperty("length").GetInt64();
            string sha = file.GetProperty("sha256").GetString() ?? "";
            if (!Regex.IsMatch(relative, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z") ||
                relative.Split('/').Any(part => part is "." or "..") || length < 1 ||
                !Regex.IsMatch(sha, @"\A[0-9a-fA-F]{64}\z") || !files.TryAdd(relative, sha.ToUpperInvariant()))
                throw new InvalidDataException("Icarus runtime lock contains an invalid file entry.");
            total = checked(total + length);
            if (total > MaximumTotalBytes) throw new InvalidDataException("Icarus runtime exceeds its aggregate size bound.");
            canonical.Append(relative).Append('\t').Append(length.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append('\t').Append(sha.ToUpperInvariant()).Append('\n');
        }
        string identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString())));
        if (total != json.GetProperty("totalBytes").GetInt64() ||
            !identity.Equals(RuntimeIdentityForLock, StringComparison.Ordinal) ||
            !files.ContainsKey("usr/bin/iverilog") || !files.ContainsKey("usr/bin/vvp") ||
            !files.ContainsKey("usr/lib/x86_64-linux-gnu/ivl/ivl") ||
            !files.ContainsKey("usr/lib/x86_64-linux-gnu/ivl/ivlpp"))
            throw new InvalidDataException("Icarus runtime identity or required compiler/simulator files are incomplete.");
        string packageName = json.GetProperty("package").GetString() ?? "";
        if (packageName != "iverilog_12.0-2build2_amd64.deb")
            throw new InvalidDataException("Icarus runtime lock package name is not canonical.");
        string packagePath = Path.Combine(root, packageName);
        SafeToolPaths.CheckComponentsNoLinks(packagePath, directory: false);
        await using (FileStream package = new(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                         64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            byte[] sha = await SHA256.HashDataAsync(package, token).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(sha, Convert.FromHexString(PackageSha256ForLock)))
                throw new InvalidDataException("STALE: Icarus package bytes differ from the pinned Ubuntu archive package.");
        }
        foreach ((string relative, string expected) in files)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(root, "runtime", relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long expectedLength = filesElement.EnumerateArray().Single(entry =>
                entry.GetProperty("path").GetString() == relative).GetProperty("length").GetInt64();
            if (stream.Length != expectedLength || !CryptographicOperations.FixedTimeEquals(
                    await SHA256.HashDataAsync(stream, token).ConfigureAwait(false), Convert.FromHexString(expected)))
                throw new InvalidDataException("STALE: Icarus runtime file differs from its lock: " + relative);
        }
        string[] actual = Directory.EnumerateFiles(Path.Combine(root, "runtime"), "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(Path.Combine(root, "runtime"), path).Replace(Path.DirectorySeparatorChar, '/'))
            .OrderBy(path => path, StringComparer.Ordinal).ToArray();
        if (!actual.SequenceEqual(files.Keys.OrderBy(path => path, StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Icarus runtime file set differs from its exact lock.");
        return new(Path.Combine(root, "runtime"), PackageSha256ForLock, identity, files);
    }

    private static async Task<byte[]> ReadBoundedAsync(string path, int maximum, CancellationToken token)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            32 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 || stream.Length > maximum) throw new InvalidDataException("Icarus pin file exceeds its bound.");
        byte[] bytes = new byte[(int)stream.Length]; await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Icarus pin file changed while reading.");
        return bytes;
    }

    private const string PackageSha256ForLock = "F19394CEE05AD526E0EB3873BC6C17A5828F56DF17FBE2DB40CB66513A2D4667";
    private const string RuntimeIdentityForLock = "0CF9424DA6F06462D6FAE7F7E6A3BBF1483FDDBA178ADFDE62E7E8EAC24462F1";
    private const string DependencyIdentityForLock = "3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3";
}
