using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public enum YosysWslAnalysisMode
{
    GenericStructure,
    Ice40HxSynthesis,
    Sky130HdAreaEstimation
}

internal enum YosysWslTestProbe
{
    None,
    ProcessCountLimit,
    MemoryLimit,
    AggregateMemoryLimit,
    WallTimeout
}

public sealed record YosysWslStructuralResult(ToolRunStatus Status, string Message,
    string? ArtifactId = null, string? Top = null, string? SourceSha256 = null,
    string? ToolVersion = null, string? RuntimeIdentitySha256 = null,
    string? Json = null, string? JsonSha256 = null, string? ToolSha256 = null,
    YosysWslAnalysisMode AnalysisMode = YosysWslAnalysisMode.GenericStructure,
    double? CellArea = null, string? CellAreaUnit = null, string? TechnologyLibrarySha256 = null);

/// <summary>One explicit Yosys synthesis run in a pinned WSL/bubblewrap namespace.</summary>
public sealed class YosysWslStructuralRun
{
    private readonly IToolProcessRunner _processRunner;
    private readonly int _addressSpaceLimitKiB;
    private readonly YosysWslTestProbe _testProbe;
    private readonly bool _enforceGuestCgroup;
    private readonly long _guestMemoryLimitBytes;
    private readonly TimeSpan _wallBudget;
    private static readonly TimeSpan DefaultWallBudget = TimeSpan.FromSeconds(20);
    private const int MaximumCapturedBytes = 1024 * 1024;
    private const int MaximumJsonBytes = 1024 * 1024;
    private const string WslExecutionUser = "nobody";
    private const string WslExecutionUid = "65534";
    private const string Loader = "/lib64/ld-linux-x86-64.so.2";
    private const string LibraryPath = "/runtime/usr/lib/x86_64-linux-gnu";

    public YosysWslStructuralRun() : this(new BoundedProcessRunner(), 2 * 1024 * 1024,
        YosysWslTestProbe.None, enforceGuestCgroup: true, wallBudget: DefaultWallBudget) { }

    internal YosysWslStructuralRun(IToolProcessRunner processRunner)
        : this(processRunner, 2 * 1024 * 1024) { }

    internal YosysWslStructuralRun(IToolProcessRunner processRunner, int addressSpaceLimitKiB,
        YosysWslTestProbe testProbe = YosysWslTestProbe.None, bool enforceGuestCgroup = false,
        long guestMemoryLimitBytes = 4L * 1024 * 1024 * 1024, TimeSpan? wallBudget = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        if (addressSpaceLimitKiB is < 1024 or > 2 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(addressSpaceLimitKiB));
        if (!Enum.IsDefined(testProbe)) throw new ArgumentOutOfRangeException(nameof(testProbe));
        _addressSpaceLimitKiB = addressSpaceLimitKiB;
        _testProbe = testProbe;
        _enforceGuestCgroup = enforceGuestCgroup;
        _guestMemoryLimitBytes = guestMemoryLimitBytes;
        _wallBudget = wallBudget ?? DefaultWallBudget;
        if (_wallBudget <= TimeSpan.Zero || _wallBudget > TimeSpan.FromMinutes(2))
            throw new ArgumentOutOfRangeException(nameof(wallBudget));
    }

    public async Task<YosysWslStructuralResult> RunAsync(YosysWslRuntimeProfile profile,
        string artifactId, ReadOnlyMemory<byte> source, string expectedSourceSha256, string top,
        bool userApproved, CancellationToken cancellationToken = default,
        YosysWslAnalysisMode analysisMode = YosysWslAnalysisMode.GenericStructure)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "No explicit user approval for this run.", AnalysisMode: analysisMode);
        if (cancellationToken.IsCancellationRequested)
            return new(ToolRunStatus.Cancelled, "Yosys run cancelled.", AnalysisMode: analysisMode);
        string? stageRoot = null;
        PinnedRuntimeLease? runtimeLease = null;
        try
        {
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("WSL Yosys requires Windows x64.");
            YosysWslRuntimeSnapshot.ValidateProfile(profile);
            if (!Enum.IsDefined(analysisMode))
                throw new InvalidDataException("Unsupported Yosys WSL analysis mode.");
            string topName = top ?? string.Empty;
            string expectedDigest = expectedSourceSha256 ?? string.Empty;
            if (string.IsNullOrWhiteSpace(artifactId) || artifactId.Length > 256 ||
                !Regex.IsMatch(topName, @"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z", RegexOptions.CultureInvariant) ||
                source.Length is < 1 or > MaximumJsonBytes ||
                !Regex.IsMatch(expectedDigest, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Invalid bounded Yosys input identity or top.");
            byte[] inputBytes = source.ToArray();
            byte[] inputHash = SHA256.HashData(inputBytes);
            if (!CryptographicOperations.FixedTimeEquals(inputHash, Convert.FromHexString(expectedDigest)))
                throw new InvalidDataException("STALE: input bytes do not match the accepted source SHA-256.");

            bool includeSky130Liberty = analysisMode == YosysWslAnalysisMode.Sky130HdAreaEstimation;
            YosysWslRuntimeSnapshot snapshot = await YosysWslRuntimeSnapshot.CaptureAsync(profile,
                cancellationToken, includeSky130HdLiberty: includeSky130Liberty).ConfigureAwait(false);
            string tempRoot = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
            SafeToolPaths.CheckComponentsNoLinks(tempRoot, directory: true);
            DirectoryInfo stage = PrivateWindowsToolStage.Create("cw-yosys-wsl-");
            stageRoot = stage.FullName;
            string runtimeRoot = Path.Combine(stageRoot, "runtime");
            string inputRoot = Path.Combine(stageRoot, "stage");
            Directory.CreateDirectory(runtimeRoot);
            Directory.CreateDirectory(inputRoot);
            await CopyRuntimeAsync(snapshot, runtimeRoot, cancellationToken).ConfigureAwait(false);
            runtimeLease = await PinnedRuntimeLease.OpenAsync(stageRoot, runtimeRoot, snapshot.FileSha256,
                cancellationToken).ConfigureAwait(false);

            string inputPath = Path.Combine(inputRoot, "input.sv");
            await File.WriteAllBytesAsync(inputPath, inputBytes, cancellationToken).ConfigureAwait(false);
            string processProbePath = Path.Combine(inputRoot, "process-count-probe.sh");
            string processChildProbePath = Path.Combine(inputRoot, "process-count-child.sh");
            if (_testProbe == YosysWslTestProbe.ProcessCountLimit)
            {
                await File.WriteAllTextAsync(processProbePath,
                    ProcessCountProbeScript.Replace("\r\n", "\n", StringComparison.Ordinal), new UTF8Encoding(false),
                    cancellationToken).ConfigureAwait(false);
                await File.WriteAllTextAsync(processChildProbePath, "while :; do :; done\n",
                    new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            }
            SafeToolPaths.CheckComponentsNoLinks(inputPath, directory: false);
            await using FileStream copiedInput = new(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            string copiedInputHash = Convert.ToHexString(await SHA256.HashDataAsync(copiedInput, cancellationToken)
                .ConfigureAwait(false));
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(copiedInputHash), inputHash))
                throw new InvalidDataException("STALE: private WSL input stage differs from the accepted bytes.");

            string stageWsl = ToWslPath(stageRoot);
            string runtimeWsl = stageWsl + "/runtime";
            string inputWsl = stageWsl + "/stage/input.sv";
            string processProbeWsl = stageWsl + "/stage/process-count-probe.sh";
            string processChildProbeWsl = stageWsl + "/stage/process-count-child.sh";
            string runtimeHostLibraryWsl = runtimeWsl + "/usr/lib/x86_64-linux-gnu";
            string runtimeLoaderWsl = runtimeHostLibraryWsl + "/ld-linux-x86-64.so.2";
            string bwrapWsl = runtimeWsl + "/usr/bin/bwrap";
            await VerifyWslExecutionIdentityAsync(profile.Distribution, runtimeLoaderWsl,
                runtimeHostLibraryWsl, runtimeWsl + "/usr/bin/dash", stageRoot, cancellationToken)
                .ConfigureAwait(false);
            string[] sandbox =
            [
                "--unshare-all", "--as-pid-1", "--die-with-parent",
                "--cap-drop", "ALL",
                "--proc", "/proc", "--dev", "/dev",
                "--ro-bind", runtimeWsl, "/runtime", "--dir", "/lib64",
                "--ro-bind", runtimeWsl + "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", Loader,
                "--ro-bind", runtimeWsl + "/usr/lib/x86_64-linux-gnu/yosys-abc", "/lib64/yosys-abc",
                "--dir", "/bin", "--ro-bind", runtimeWsl + "/usr/bin/dash", "/bin/sh",
                "--dir", "/usr", "--dir", "/usr/share",
                "--ro-bind", runtimeWsl + "/usr/share/yosys", "/usr/share/yosys",
                "--tmpfs", "/tmp",
                "--dir", "/stage", "--ro-bind", inputWsl, "/stage/input.sv",
                .. (_testProbe == YosysWslTestProbe.ProcessCountLimit
                    ? new[] { "--ro-bind", processProbeWsl, "/stage/process-count-probe.sh",
                        "--ro-bind", processChildProbeWsl, "/stage/process-count-child.sh" }
                    : Array.Empty<string>()),
                "--size", MaximumJsonBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--tmpfs", "/output", "--chdir", "/stage"
            ];

            string versionCommand = LimitsPrefix + "exec " + Loader + " --library-path " + LibraryPath +
                " /runtime/usr/bin/yosys -V";
            ToolProcessResult versionResult = await InvokeAsync(profile.Distribution, runtimeLoaderWsl,
                runtimeHostLibraryWsl, runtimeWsl, bwrapWsl, sandbox, versionCommand, stageRoot, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (versionResult.OutputTruncated || versionResult.ExitCode != 0 ||
                !string.Equals(versionResult.StdoutText.Trim(), profile.ExpectedVersionOutput, StringComparison.Ordinal))
                return new(ToolRunStatus.Blocked, "Pinned WSL Yosys version check failed.", artifactId, top,
                    Convert.ToHexString(inputHash), null, snapshot.IdentitySha256, AnalysisMode: analysisMode);

            string script = _testProbe is YosysWslTestProbe.MemoryLimit or YosysWslTestProbe.AggregateMemoryLimit
                ? "read_verilog -sv input.sv; hierarchy -check -top " + topName + "; proc; opt; stat"
                : _testProbe == YosysWslTestProbe.WallTimeout
                    ? "read_verilog -sv input.sv; hierarchy -check -top " + topName + "; proc; opt; stat"
                : analysisMode switch
                {
                    YosysWslAnalysisMode.GenericStructure =>
                        "read_verilog -sv input.sv; hierarchy -check -top " + topName +
                        "; proc; opt; write_json -",
                    YosysWslAnalysisMode.Ice40HxSynthesis =>
                        "read_verilog -sv input.sv; synth_ice40 -device hx -top " + topName + "; write_json -",
                    YosysWslAnalysisMode.Sky130HdAreaEstimation =>
                        "read_verilog -sv input.sv; hierarchy -check -top " + topName +
                        "; synth -top " + topName + " -noabc; dfflibmap -liberty /runtime/" +
                        YosysWslRuntimeSnapshot.Sky130HdLibertyKey + "; abc -liberty /runtime/" +
                        YosysWslRuntimeSnapshot.Sky130HdLibertyKey + "; clean; tee -q -o /output/statistics.json stat -top " + topName +
                        " -liberty /runtime/" + YosysWslRuntimeSnapshot.Sky130HdLibertyKey +
                        " -json",
                    _ => throw new InvalidDataException("Unsupported Yosys WSL analysis mode.")
                };
            string command;
            if (_testProbe == YosysWslTestProbe.ProcessCountLimit)
            {
                command = LimitsPrefix + "LD_LIBRARY_PATH=" + LibraryPath + " " + Loader + " --library-path " +
                    LibraryPath + " /runtime/usr/bin/prlimit --nproc=64 -- /runtime/usr/bin/dash " +
                    "/stage/process-count-probe.sh";
            }
            else if (_testProbe == YosysWslTestProbe.AggregateMemoryLimit)
            {
                string oneRun = "LD_LIBRARY_PATH=" + LibraryPath + " " + Loader + " --library-path " +
                    LibraryPath + " /runtime/usr/bin/yosys -Q -T -q -p '" + script + "'";
                command = string.Join(" ", Enumerable.Range(0, 4).Select(_ =>
                    "(" + LimitsPrefix + oneRun + ") >/dev/null 2>&1 &")) + " wait";
            }
            else if (_testProbe == YosysWslTestProbe.WallTimeout)
            {
                // Internal smoke-only stress design: exercise timeout and cleanup with the pinned Yosys binary.
                command = LimitsPrefix + "LD_LIBRARY_PATH=" + LibraryPath + " " + Loader +
                    " --library-path " + LibraryPath + " /runtime/usr/bin/prlimit --nproc=64 -- " +
                    Loader + " --library-path " + LibraryPath + " /runtime/usr/bin/yosys -Q -T -q -p '" +
                    script + "'";
            }
            else if (analysisMode == YosysWslAnalysisMode.Sky130HdAreaEstimation)
            {
                command = LimitsPrefix + "LD_LIBRARY_PATH=" + LibraryPath + " " +
                    Loader + " --library-path " + LibraryPath +
                    " /runtime/usr/bin/prlimit --nproc=64 -- " + Loader + " --library-path " + LibraryPath +
                    " /runtime/usr/bin/yosys -Q -T -q -p '" + script +
                    "' && while IFS= read -r line; do printf '%s\\n' \"$line\"; done < /output/statistics.json";
            }
            else
            {
                command = LimitsPrefix + "LD_LIBRARY_PATH=" + LibraryPath + " " +
                    Loader + " --library-path " + LibraryPath +
                    " /runtime/usr/bin/prlimit --nproc=64 -- " + Loader + " --library-path " + LibraryPath +
                    " /runtime/usr/bin/yosys -Q -T -q -p '" + script + "'";
            }
            ToolProcessResult result = await InvokeAsync(profile.Distribution, runtimeLoaderWsl,
                runtimeHostLibraryWsl, runtimeWsl, bwrapWsl, sandbox, command, stageRoot, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (result.OutputTruncated)
                return new(ToolRunStatus.OutputLimitExceeded,
                    "Pinned WSL Yosys output exceeded its per-stream capture limit.",
                    artifactId, top, Convert.ToHexString(inputHash), profile.ExpectedVersionOutput,
                    snapshot.IdentitySha256, AnalysisMode: analysisMode);
            if (result.ExitCode != 0)
                return new(ToolRunStatus.Blocked, "Pinned WSL Yosys structural run failed.",
                    artifactId, top, Convert.ToHexString(inputHash), profile.ExpectedVersionOutput,
                    snapshot.IdentitySha256, AnalysisMode: analysisMode);

            byte[] jsonBytes = result.StandardOutput;
            if (jsonBytes.Length is < 1 or > MaximumJsonBytes)
                throw new InvalidDataException("Yosys JSON is missing or exceeds the 1 MiB output limit.");
            double? cellArea = analysisMode == YosysWslAnalysisMode.Sky130HdAreaEstimation
                ? ValidateLibertyStatisticsJson(jsonBytes, topName)
                : null;
            if (cellArea is null) ValidateTopJson(jsonBytes, topName);
            string jsonSha = Convert.ToHexString(SHA256.HashData(jsonBytes));
            string message = analysisMode switch
            {
                YosysWslAnalysisMode.Ice40HxSynthesis =>
                    "ICE40 HX-FAMILY MAPPING · package/constraints/P&R NotRun · verification NotRun · " +
                    WslCgroupProcessRunner.BoundaryDescription,
                YosysWslAnalysisMode.Sky130HdAreaEstimation =>
                    "SKY130 HD LIBERTY MAPPING · pre-placement cell-area estimate · timing/power/P&R/signoff NotRun · " +
                    WslCgroupProcessRunner.BoundaryDescription,
                _ => "STRUCTURAL ONLY · verification NotRun · " + WslCgroupProcessRunner.BoundaryDescription
            };
            return new(ToolRunStatus.CompletedUnqualified, message,
                artifactId, topName, Convert.ToHexString(inputHash), profile.ExpectedVersionOutput,
                snapshot.IdentitySha256, Encoding.UTF8.GetString(jsonBytes), jsonSha,
                snapshot.FileSha256["usr/bin/yosys"], analysisMode, cellArea,
                cellArea is null ? null : "µm²",
                includeSky130Liberty ? snapshot.FileSha256[YosysWslRuntimeSnapshot.Sky130HdLibertyKey] : null);
        }
        catch (WslCleanupUnconfirmedException)
        { return new(ToolRunStatus.CleanupUnconfirmed, "Yosys cgroup cleanup could not be confirmed.", AnalysisMode: analysisMode); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "Yosys run cancelled.", AnalysisMode: analysisMode); }
        catch (TimeoutException)
        { return new(ToolRunStatus.Blocked, "Yosys run exceeded its " +
            _wallBudget.TotalSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            "-second wall limit.", AnalysisMode: analysisMode); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or BadImageFormatException or NotSupportedException or InvalidOperationException or
            System.Security.SecurityException or CryptographicException or System.ComponentModel.Win32Exception)
        { return new(ToolRunStatus.Blocked, "WSL Yosys run refused (" + ex.GetType().Name + ").",
            AnalysisMode: analysisMode); }
        finally
        {
            try
            {
                if (runtimeLease is not null) await runtimeLease.DisposeAsync().ConfigureAwait(false);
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
                    { throw new WslCleanupUnconfirmedException("Yosys private stage cleanup could not be confirmed.", ex); }
                }
            }
        }
    }

    // RLIMIT_AS is per-process; the production WSL wrapper adds the aggregate cgroup quota.
    private string LimitsPrefix => "ulimit -v " +
        _addressSpaceLimitKiB.ToString(System.Globalization.CultureInfo.InvariantCulture) +
        "; ulimit -t 120; ulimit -f 2048; ";

    private async Task VerifyWslExecutionIdentityAsync(string distribution,
        string hostLoaderWsl, string hostLibraryWsl, string runtimeDashWsl,
        string workingDirectory, CancellationToken token)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("Windows system root is unavailable.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
        List<string> args = ["-d", distribution, "--user", WslExecutionUser, "--exec",
            hostLoaderWsl, "--library-path", hostLibraryWsl, runtimeDashWsl, "-c",
            WslIdentityScript.Replace("\r\n", "\n", StringComparison.Ordinal)];
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = systemRoot,
            ["WINDIR"] = systemRoot,
            ["PATH"] = Path.Combine(systemRoot, "System32")
        };
        ToolLaunchSpec launch = new(wslExe, workingDirectory, args, environment, 4096, "", 0);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        ToolProcessResult result;
        try
        {
            result = await _processRunner.RunAsync(launch, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested)
        { throw new TimeoutException("WSL nobody identity check exceeded five seconds."); }
        token.ThrowIfCancellationRequested();
        const string expected = "uid=" + WslExecutionUid + " gid=" + WslExecutionUid +
            " groups=" + WslExecutionUid + " caps=0000000000000000";
        if (result.OutputTruncated || result.ExitCode != 0 || result.StdoutText.Trim() != expected ||
            result.StandardError.Length != 0)
            throw new InvalidDataException("WSL execution identity is not the pinned unprivileged nobody identity.");
    }

    private const string WslIdentityScript = """
        uid= gid= groups= caps=
        while read -r key value rest; do
          case "$key" in
            Uid:) uid=$value ;;
            Gid:) gid=$value ;;
            Groups:) groups=$value ;;
            CapEff:) caps=$value ;;
          esac
        done < /proc/self/status
        [ "$uid" = "65534" ] && [ "$gid" = "65534" ] &&
          [ "$groups" = "65534" ] && [ "$caps" = "0000000000000000" ] || exit 125
        printf 'uid=%s gid=%s groups=%s caps=%s\n' "$uid" "$gid" "$groups" "$caps"
        """;

    private const string ProcessCountProbeScript = """
        #!/bin/dash
        set -u
        children=
        count=0
        attempts=0
        while IFS= read -r limit_line; do
          case "$limit_line" in Max\ processes*) printf '%s\n' "$limit_line" ;; esac
        done < /proc/self/limits
        cleanup() {
          for child in $children; do kill "$child" 2>/dev/null || :; done
          for child in $children; do wait "$child" 2>/dev/null || :; done
        }
        trap cleanup EXIT HUP INT TERM
        while [ "$count" -lt 80 ] && [ "$attempts" -lt 128 ]; do
          attempts=$((attempts + 1))
          /runtime/usr/bin/dash /stage/process-count-child.sh &
          child=$!
          if kill -0 "$child" 2>/dev/null; then
            count=$((count + 1))
            children="$children $child"
          else
            break
          fi
        done
        printf 'spawned=%s\n' "$count"
        """;

    private static async Task CopyRuntimeAsync(YosysWslRuntimeSnapshot snapshot,
        string destinationRoot, CancellationToken token)
    {
        long copiedTotal = 0;
        foreach (string relative in snapshot.FileSha256.Keys.OrderBy(key => key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            string sourcePath = Path.Combine(snapshot.RuntimeDirectory,
                relative.Replace('/', Path.DirectorySeparatorChar));
            string destinationPath = Path.Combine(destinationRoot,
                relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(sourcePath, directory: false);
            string? parent = Path.GetDirectoryName(destinationPath);
            if (parent is null) throw new InvalidDataException("Invalid private runtime path.");
            Directory.CreateDirectory(parent);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using FileStream input = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using FileStream output = new(destinationPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            byte[] buffer = new byte[65536];
            long copied = 0;
            while (true)
            {
                int read = await input.ReadAsync(buffer, token).ConfigureAwait(false);
                if (read == 0) break;
                copied = checked(copied + read);
                copiedTotal = checked(copiedTotal + read);
                if (copied > YosysWslRuntimeSnapshot.MaximumFileBytes ||
                    copiedTotal > YosysWslRuntimeSnapshot.MaximumTotalBytes)
                    throw new InvalidDataException("Private WSL runtime copy exceeded its size limit.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            }
            await output.FlushAsync(token).ConfigureAwait(false);
            byte[] expected = Convert.FromHexString(snapshot.FileSha256[relative]);
            if (!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), expected))
                throw new InvalidDataException("STALE: copied WSL runtime differs from its pinned identity.");
        }
    }

    private async Task<ToolProcessResult> InvokeAsync(string distribution,
        string hostLoaderWsl, string hostLibraryWsl, string runtimeRootWsl, string bwrapWsl,
        IReadOnlyList<string> sandboxArguments, string command, string workingDirectory,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("Windows system root is unavailable.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        SafeToolPaths.CheckComponentsNoLinks(wslExe, directory: false);
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = systemRoot,
            ["WINDIR"] = systemRoot,
            ["PATH"] = Path.Combine(systemRoot, "System32")
        };
        if (_enforceGuestCgroup)
        {
            string[] guestArguments = [hostLoaderWsl, "--library-path", hostLibraryWsl,
                bwrapWsl, .. sandboxArguments, Loader, "--library-path", LibraryPath,
                "/runtime/usr/bin/dash", "-c", command];
            return await WslCgroupProcessRunner.RunAsync(_processRunner, wslExe, distribution,
                runtimeRootWsl, hostLoaderWsl, hostLibraryWsl,
                runtimeRootWsl + "/usr/bin/dash", guestArguments, workingDirectory,
                environment, MaximumCapturedBytes, _wallBudget, token, _guestMemoryLimitBytes).ConfigureAwait(false);
        }
        List<string> args = ["-d", distribution, "--user", "nobody", "--exec",
            hostLoaderWsl, "--library-path", hostLibraryWsl,
            bwrapWsl, .. sandboxArguments, Loader, "--library-path", LibraryPath,
            "/runtime/usr/bin/dash", "-c", command];
        ToolLaunchSpec launch = new(wslExe, workingDirectory, args, environment, MaximumCapturedBytes, "", 0);
        using CancellationTokenSource timeout = new(_wallBudget);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        try
        {
            ToolProcessResult result = await _processRunner.RunAsync(launch, linked.Token)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (timeout.IsCancellationRequested) throw new TimeoutException();
            return result;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested)
        { throw new TimeoutException(); }
    }

    private static string ToWslPath(string path)
    {
        string full = SafeToolPaths.RequireCanonicalAbsolute(path);
        string? root = Path.GetPathRoot(full);
        if (root is null || root.Length != 3 || root[1] != ':' || root[2] != '\\' ||
            new DriveInfo(root).DriveType is DriveType.Network or DriveType.CDRom)
            throw new InvalidDataException("WSL runner requires a local Windows drive-letter path.");
        char drive = char.ToLowerInvariant(root[0]);
        return "/mnt/" + drive + "/" + full[3..].Replace('\\', '/');
    }

    private static void ValidateTopJson(ReadOnlyMemory<byte> json, string top)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json,
                new JsonDocumentOptions { MaxDepth = 32 });
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("modules", out JsonElement modules) ||
                modules.ValueKind != JsonValueKind.Object || !modules.TryGetProperty(top, out JsonElement module) ||
                module.ValueKind != JsonValueKind.Object || !module.TryGetProperty("ports", out JsonElement ports) ||
                ports.ValueKind != JsonValueKind.Object || !module.TryGetProperty("cells", out JsonElement cells) ||
                cells.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Yosys JSON did not contain the selected top's structural maps.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Yosys JSON parse failed; bytes=" + json.Length + "; prefix=" +
                Encoding.UTF8.GetString(json.Span[..Math.Min(160, json.Length)]).Replace("\n", "\\n"), ex);
        }
    }

    private static double ValidateLibertyStatisticsJson(ReadOnlyMemory<byte> json, string top)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json,
                new JsonDocumentOptions { MaxDepth = 32 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("modules", out JsonElement modules) || modules.ValueKind != JsonValueKind.Object ||
                !(modules.TryGetProperty(top, out JsonElement module) ||
                  modules.TryGetProperty("\\" + top, out module)) || module.ValueKind != JsonValueKind.Object ||
                !module.TryGetProperty("num_cells_by_type", out JsonElement cellTypes) ||
                cellTypes.ValueKind != JsonValueKind.Object || !cellTypes.EnumerateObject().Any() ||
                !module.TryGetProperty("area", out JsonElement area))
                throw new InvalidDataException("Yosys Liberty statistics are missing the selected module, cells or area.");
            foreach (JsonProperty cell in cellTypes.EnumerateObject())
                if (!cell.Name.StartsWith("sky130_fd_sc_hd__", StringComparison.Ordinal) ||
                    cell.Value.ValueKind != JsonValueKind.Number || !cell.Value.TryGetInt32(out int count) || count <= 0)
                    throw new InvalidDataException("Yosys Liberty mapping contains an unrecognized or invalid cell type.");
            double value = area.ValueKind switch
            {
                JsonValueKind.Number when area.TryGetDouble(out double number) => number,
                JsonValueKind.String when double.TryParse(area.GetString(),
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                    out double number) => number,
                _ => double.NaN
            };
            if (!double.IsFinite(value) || value <= 0)
                throw new InvalidDataException("Yosys Liberty area is not a finite positive value.");
            return value;
        }
        catch (JsonException ex)
        { throw new InvalidDataException("Yosys Liberty statistics JSON could not be parsed.", ex); }
    }
}
