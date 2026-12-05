// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record OpenStaWslTimingResult(ToolRunStatus Status, string Message,
    string? ArtifactId = null, string? Top = null, string? SourceSha256 = null,
    string? NetlistSha256 = null, string? LibertySha256 = null, string? SdcSha256 = null,
    string? ToolSha256 = null, string? RuntimeIdentitySha256 = null,
    string? TimingReport = null, string? TimingReportSha256 = null,
    double? WorstSlackNs = null, string? Startpoint = null, string? Endpoint = null);

/// <summary>Runs one fixed, explicit, sample-only standalone OpenSTA report in a disposable WSL namespace.</summary>
public sealed class OpenStaWslTimingRun
{
    private const int MaximumInputBytes = 1024 * 1024;
    private const int MaximumCapturedBytes = 256 * 1024;
    private static readonly TimeSpan WallBudget = TimeSpan.FromSeconds(30);
    private readonly IToolProcessRunner _processRunner;
    private readonly bool _enforceGuestCgroup;
    private readonly string? _testOnlyScript;
    private readonly TimeSpan _wallBudget;
    private readonly long? _testOnlyMemoryLimitBytes;
    private readonly Action<string>? _testOnlyCleanupOutputObserver;
    private readonly Action<IReadOnlyList<string>>? _testOnlyBeforeLaunch;
    private readonly Func<DirectoryInfo>? _testOnlyStageFactory;
    private readonly Action<string>? _testOnlyAfterPathCheck;

    public OpenStaWslTimingRun() : this(new BoundedProcessRunner(), true) { }
    internal OpenStaWslTimingRun(IToolProcessRunner processRunner, bool enforceGuestCgroup = false,
        string? testOnlyScript = null, TimeSpan? testOnlyWallBudget = null, long? testOnlyMemoryLimitBytes = null,
        Action<string>? testOnlyCleanupOutputObserver = null,
        Action<IReadOnlyList<string>>? testOnlyBeforeLaunch = null,
        Func<DirectoryInfo>? testOnlyStageFactory = null,
        Action<string>? testOnlyAfterPathCheck = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _enforceGuestCgroup = enforceGuestCgroup;
        _testOnlyScript = testOnlyScript;
        _wallBudget = testOnlyWallBudget ?? WallBudget;
        _testOnlyMemoryLimitBytes = testOnlyMemoryLimitBytes;
        _testOnlyCleanupOutputObserver = testOnlyCleanupOutputObserver;
        _testOnlyBeforeLaunch = testOnlyBeforeLaunch;
        _testOnlyStageFactory = testOnlyStageFactory;
        _testOnlyAfterPathCheck = testOnlyAfterPathCheck;
    }

    public async Task<OpenStaWslTimingResult> RunAsync(OpenStaWslRuntimeProfile runtimeProfile,
        YosysWslRuntimeProfile cgroupProfile, OpenRoadWslRuntimeProfile isolationProfile,
        OpenStaSampleExperimentProfile experiment,
        string artifactId, string top, ReadOnlyMemory<byte> source, string expectedSourceSha256,
        bool userApproved, CancellationToken cancellationToken = default)
    {
        if (!userApproved) return new(ToolRunStatus.Blocked, "No explicit user approval for the standalone OpenSTA experiment.");
        if (cancellationToken.IsCancellationRequested) return new(ToolRunStatus.Cancelled, "OpenSTA experiment cancelled.");
        string? stageRoot = null;
        List<PinnedRuntimeLease> leases = new(3);
        try
        {
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("WSL OpenSTA requires Windows x64.");
            OpenStaWslRuntimeSnapshot.ValidateProfile(runtimeProfile);
            YosysWslRuntimeSnapshot.ValidateProfile(cgroupProfile);
            OpenRoadWslRuntimeSnapshot.ValidateProfile(isolationProfile);
            if (artifactId != experiment.ArtifactId || top != experiment.Top ||
                !string.Equals(artifactId, "scalar_addw.sample.sv", StringComparison.Ordinal) ||
                !string.Equals(top, "scalar_addw_preview", StringComparison.Ordinal) ||
                source.Length is < 1 or > MaximumInputBytes ||
                !expectedSourceSha256.Equals(experiment.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                !Convert.ToHexString(SHA256.HashData(source.Span)).Equals(experiment.SourceSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("OpenSTA accepts only the exact pinned sample RTL artifact ID, top and source SHA.");

            OpenStaWslRuntimeSnapshot sta = await OpenStaWslRuntimeSnapshot.CaptureAsync(runtimeProfile, cancellationToken).ConfigureAwait(false);
            YosysWslRuntimeSnapshot cgroup = await YosysWslRuntimeSnapshot.CaptureAsync(cgroupProfile, cancellationToken).ConfigureAwait(false);
            OpenRoadWslRuntimeSnapshot sandbox = await OpenRoadWslRuntimeSnapshot.CaptureAsync(isolationProfile, cancellationToken).ConfigureAwait(false);
            DirectoryInfo stage = _testOnlyStageFactory?.Invoke() ?? PrivateWindowsToolStage.Create("cw-opensta-wsl-"); stageRoot = stage.FullName;
            string staRoot = Path.Combine(stageRoot, "runtime", "opensta");
            string cgroupRoot = Path.Combine(stageRoot, "runtime", "yosys");
            string sandboxRoot = Path.Combine(stageRoot, "runtime", "openroad");
            string inputRoot = Path.Combine(stageRoot, "input");
            Directory.CreateDirectory(staRoot); Directory.CreateDirectory(cgroupRoot); Directory.CreateDirectory(sandboxRoot); Directory.CreateDirectory(inputRoot);
            await CopyRuntimeAsync(sta.Profile.RuntimeDirectory, sta.Files.ToDictionary(x => x.Key, x => x.Value.Sha256, StringComparer.Ordinal), staRoot, OpenStaWslRuntimeSnapshot.MaximumFileBytes, cancellationToken).ConfigureAwait(false);
            await CopyRuntimeAsync(cgroup.RuntimeDirectory, cgroup.FileSha256, cgroupRoot, 512L * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            Dictionary<string, string> sandboxPins = sandbox.Files.ToDictionary(x => x.Key, x => x.Value.Sha256, StringComparer.Ordinal);
            await CopyRuntimeAsync(sandbox.Profile.RuntimeDirectory, sandboxPins, sandboxRoot, OpenRoadWslRuntimeSnapshot.MaximumFileBytes, cancellationToken).ConfigureAwait(false);
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, staRoot, sta.Files.ToDictionary(x => x.Key, x => x.Value.Sha256, StringComparer.Ordinal), cancellationToken,
                _testOnlyAfterPathCheck).ConfigureAwait(false));
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, cgroupRoot, cgroup.FileSha256, cancellationToken,
                _testOnlyAfterPathCheck).ConfigureAwait(false));
            leases.Add(await PinnedRuntimeLease.OpenAsync(stageRoot, sandboxRoot, sandboxPins, cancellationToken,
                _testOnlyAfterPathCheck).ConfigureAwait(false));

            await CopyCollateralAsync(experiment.NetlistPath, Path.Combine(inputRoot, "mapped.v"), experiment.NetlistSha256, 32 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            await CopyCollateralAsync(experiment.LibertyPath, Path.Combine(inputRoot, "sky130hd_tt.lib"), experiment.LibertySha256, 64 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            await CopyCollateralAsync(experiment.SdcPath, Path.Combine(inputRoot, "experiment.sdc"), experiment.SdcSha256, 1024 * 1024, cancellationToken).ConfigureAwait(false);
            const string tcl = "read_liberty /input/sky130hd_tt.lib\nread_verilog /input/mapped.v\nlink_design scalar_addw_preview\nread_sdc /input/experiment.sdc\nreport_checks -path_delay max -format full_clock_expanded -digits 6\nreport_worst_slack -max\nif {[catch {set outside [open /mnt/c/Windows/System32/drivers/etc/hosts r]}]} { puts OUTSIDE_READ_DENIED } else { close $outside; puts OUTSIDE_READ_SUCCEEDED; exit 17 }\nexit\n";
            string script = _testOnlyScript ?? tcl;
            string tclPath = Path.Combine(inputRoot, "run.tcl");
            await File.WriteAllTextAsync(tclPath, script, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            SafeToolPaths.CheckComponentsNoLinks(tclPath, directory: false);
            await using FileStream netlistLease = await OpenVerifiedReadLeaseAsync(Path.Combine(inputRoot, "mapped.v"), experiment.NetlistSha256, cancellationToken).ConfigureAwait(false);
            await using FileStream libertyLease = await OpenVerifiedReadLeaseAsync(Path.Combine(inputRoot, "sky130hd_tt.lib"), experiment.LibertySha256, cancellationToken).ConfigureAwait(false);
            await using FileStream sdcLease = await OpenVerifiedReadLeaseAsync(Path.Combine(inputRoot, "experiment.sdc"), experiment.SdcSha256, cancellationToken).ConfigureAwait(false);
            await using FileStream tclLease = OpenReadLease(tclPath);
            if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(tclLease, cancellationToken).ConfigureAwait(false), SHA256.HashData(Encoding.UTF8.GetBytes(script))))
                throw new InvalidDataException("STALE: fixed OpenSTA script changed while staging.");
            _testOnlyBeforeLaunch?.Invoke([Path.Combine(inputRoot, "mapped.v"),
                Path.Combine(inputRoot, "sky130hd_tt.lib"), Path.Combine(inputRoot, "experiment.sdc"), tclPath]);

            string stageWsl = ToWslPath(stageRoot), staWsl = stageWsl + "/runtime/opensta", openRoadWsl = stageWsl + "/runtime/openroad", inputWsl = stageWsl + "/input";
            const string staLib = "/runtime/opensta/usr/lib/x86_64-linux-gnu:/runtime/opensta/lib/x86_64-linux-gnu";
            const string staLoader = "/runtime/opensta/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2";
            string bubblewrap = openRoadWsl + "/usr/bin/bwrap";
            string[] sandboxArgs = ["--unshare-all", "--as-pid-1", "--die-with-parent", "--cap-drop", "ALL",
                "--proc", "/proc", "--dev", "/dev", "--size", "67108864", "--tmpfs", "/tmp", "--chmod", "1777", "/tmp",
                "--dir", "/runtime", "--ro-bind", staWsl, "/runtime/opensta", "--dir", "/input",
                "--ro-bind", inputWsl + "/mapped.v", "/input/mapped.v",
                "--ro-bind", inputWsl + "/sky130hd_tt.lib", "/input/sky130hd_tt.lib",
                "--ro-bind", inputWsl + "/experiment.sdc", "/input/experiment.sdc", "--ro-bind", inputWsl + "/run.tcl", "/input/run.tcl",
                "--dir", "/lib64", "--ro-bind", staWsl + "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "/lib64/ld-linux-x86-64.so.2",
                "--chdir", "/input", "--setenv", "HOME", "/tmp", "--setenv", "TCL_LIBRARY", "/runtime/opensta/usr/share/tcltk/tcl8.6",
                "--setenv", "TCLLIBPATH", "/runtime/opensta/usr/lib/tcltk/x86_64-linux-gnu/tclreadline2.3.8",
                "--setenv", "PATH", "/runtime/opensta/usr/bin", "--uid", "65534", "--gid", "65534"];
            string roadLoaderHost = openRoadWsl + "/lib64/ld-linux-x86-64.so.2";
            string roadLibHost = openRoadWsl + "/opt/or-tools/lib:" + openRoadWsl + "/usr/lib/x86_64-linux-gnu:" + openRoadWsl + "/lib/x86_64-linux-gnu";
            List<string> guest = [roadLoaderHost, "--library-path", roadLibHost, bubblewrap, .. sandboxArgs,
                staLoader, "--library-path", staLib, "/runtime/opensta/usr/bin/sta", "-no_init", "-no_splash", "-exit", "/input/run.tcl"];
            string cgroupRootWsl = stageWsl + "/runtime/yosys";
            ToolProcessResult process = await InvokeAsync(isolationProfile.Distribution, stageRoot,
                cgroupRootWsl, cgroupRootWsl + "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
                cgroupRootWsl + "/usr/lib/x86_64-linux-gnu", openRoadWsl, roadLoaderHost,
                roadLibHost, openRoadWsl + "/usr/bin/dash", guest, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (process.OutputTruncated) return new(ToolRunStatus.OutputLimitExceeded, "OpenSTA output exceeded the 256 KiB capture limit.", artifactId, top, experiment.SourceSha256, experiment.NetlistSha256, experiment.LibertySha256, experiment.SdcSha256, OpenStaWslRuntimeSnapshot.ExpectedExecutableSha256, sta.Profile.IdentitySha256);
            if (process.ExitCode != 0)
            {
                string diagnostic = (Encoding.UTF8.GetString(process.StandardError) + " " + process.StdoutText).Trim();
                if (diagnostic.Length > 384) diagnostic = diagnostic[..384];
                return new(ToolRunStatus.Blocked, "Pinned standalone OpenSTA failed inside the isolated guest (exit=" + process.ExitCode +"): " + diagnostic,
                    artifactId, top, experiment.SourceSha256, experiment.NetlistSha256, experiment.LibertySha256, experiment.SdcSha256,
                    OpenStaWslRuntimeSnapshot.ExpectedExecutableSha256, sta.Profile.IdentitySha256);
            }
            string report = process.StdoutText;
            if (!report.Contains("OUTSIDE_READ_DENIED", StringComparison.Ordinal) || report.Contains("OUTSIDE_READ_SUCCEEDED", StringComparison.Ordinal))
                throw new InvalidDataException("OpenSTA isolation probe did not deny the broad-ACL Windows hosts file.");
            Match slackMatch = Regex.Match(report, @"(?m)^\s*(?<slack>-?(?:\d+(?:\.\d*)?|\.\d+))\s+slack \(VIOLATED\)\s*$");
            Match pathMatch = Regex.Match(report,
                @"(?m)^Startpoint:\s*(?<start>[^\s(]+).*?^Endpoint:\s*(?<end>[^\s(]+)", RegexOptions.Singleline);
            if (!slackMatch.Success || !double.TryParse(slackMatch.Groups["slack"].Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double slack) || !double.IsFinite(slack))
                throw new InvalidDataException("OpenSTA output did not contain the pinned expected timing report structure.");
            string normalized = report.Replace("\r\n", "\n", StringComparison.Ordinal);
            return new(ToolRunStatus.CompletedUnqualified,
                "Independent sample-only OpenSTA result; virtual-clock assumptions, no placement parasitics/SPEF, lineage Unmapped.",
                artifactId, top, experiment.SourceSha256, experiment.NetlistSha256, experiment.LibertySha256, experiment.SdcSha256,
                OpenStaWslRuntimeSnapshot.ExpectedExecutableSha256, sta.Profile.IdentitySha256, normalized,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))), slack,
                pathMatch.Success ? pathMatch.Groups["start"].Value.Trim() : null,
                pathMatch.Success ? pathMatch.Groups["end"].Value.Trim() : null);
        }
        catch (WslCleanupUnconfirmedException)
        { return new(ToolRunStatus.CleanupUnconfirmed, "OpenSTA cgroup cleanup could not be confirmed."); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return new(ToolRunStatus.Cancelled, "OpenSTA experiment cancelled."); }
        catch (TimeoutException) { return new(ToolRunStatus.Blocked, "OpenSTA experiment exceeded its " + _wallBudget.TotalSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "-second host wall limit."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or
            BadImageFormatException or NotSupportedException or InvalidOperationException or System.Security.SecurityException or
            CryptographicException or System.ComponentModel.Win32Exception or KeyNotFoundException)
        {
            string diagnostic = ex is InvalidDataException or IOException or InvalidOperationException
                ? ": " + ex.Message[..Math.Min(ex.Message.Length, 384)] : "";
            return new(ToolRunStatus.Blocked, "Pinned WSL OpenSTA action refused (" + ex.GetType().Name + diagnostic + ").");
        }
        finally
        {
            try { foreach (PinnedRuntimeLease lease in leases) await lease.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex)
            { throw new WslCleanupUnconfirmedException("Physical runtime lease cleanup could not be confirmed.", ex); }
            finally { if (stageRoot is not null) try { SafeToolPaths.CheckComponentsNoLinks(stageRoot, directory: true); Directory.Delete(stageRoot, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException or InvalidOperationException)
                    { throw new WslCleanupUnconfirmedException("OpenSTA private stage cleanup could not be confirmed.", ex); } }
        }
    }

    private async Task<ToolProcessResult> InvokeAsync(string distribution, string stageRoot, string cgroupRootWsl,
        string cgroupLoaderWsl, string cgroupLibraryWsl, string sandboxRootWsl, string sandboxLoaderWsl,
        string sandboxLibraryWsl, string sandboxDashWsl, IReadOnlyList<string> guestArguments, CancellationToken token)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? throw new InvalidOperationException("Windows system root unavailable.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase) { ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32") };
        if (_enforceGuestCgroup)
            return await WslCgroupProcessRunner.RunAsync(_processRunner, wslExe, distribution, cgroupRootWsl,
                cgroupLoaderWsl, cgroupLibraryWsl, sandboxDashWsl, guestArguments,
                stageRoot, environment, MaximumCapturedBytes, _wallBudget, token,
                memoryLimitBytes: _testOnlyMemoryLimitBytes,
                shellLoaderWsl: sandboxLoaderWsl,
                shellLibraryWsl: sandboxLibraryWsl,
                cleanupOutputObserver: _testOnlyCleanupOutputObserver).ConfigureAwait(false);
        ToolLaunchSpec spec = new(wslExe, stageRoot, ["-d", distribution, "--user", "nobody", "--exec", .. guestArguments],
            environment, MaximumCapturedBytes, "", 0);
        using CancellationTokenSource timeout = new(_wallBudget);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        try { ToolProcessResult result = await _processRunner.RunAsync(spec, linked.Token).ConfigureAwait(false); token.ThrowIfCancellationRequested(); if (timeout.IsCancellationRequested) throw new TimeoutException(); return result; }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested) { throw new TimeoutException(); }
    }

    private static async Task CopyRuntimeAsync(string sourceRoot, IReadOnlyDictionary<string, string> pins, string destinationRoot, long maximumFileBytes, CancellationToken token)
    {
        foreach ((string relative, string expected) in pins.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested(); string source = Path.Combine(sourceRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(source, false); string destination = Path.Combine(destinationRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!); await CopyCollateralAsync(source, destination, expected, maximumFileBytes, token).ConfigureAwait(false);
        }
    }
    private static async Task CopyCollateralAsync(string source, string destination, string expected, long maximum, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(source, false); await using FileStream input = OpenReadLease(source);
        await using FileStream output = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); byte[] buffer = new byte[64 * 1024]; long length = 0;
        while (true) { int read = await input.ReadAsync(buffer, token).ConfigureAwait(false); if (read == 0) break; length = checked(length + read); if (length > maximum) throw new InvalidDataException("OpenSTA input exceeds its staging size limit."); hash.AppendData(buffer, 0, read); await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false); }
        await output.FlushAsync(token).ConfigureAwait(false); if (!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(expected))) throw new InvalidDataException("STALE: OpenSTA staged input differs from its pinned SHA-256.");
    }
    private static FileStream OpenReadLease(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
    private static async Task<FileStream> OpenVerifiedReadLeaseAsync(string path, string expectedSha, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        FileStream stream = OpenReadLease(path);
        try
        {
            byte[] digest = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expectedSha)))
                throw new InvalidDataException("STALE: staged OpenSTA input changed before guest launch.");
            return stream;
        }
        catch { await stream.DisposeAsync().ConfigureAwait(false); throw; }
    }
    private static string ToWslPath(string path)
    {
        string full = SafeToolPaths.RequireCanonicalAbsolute(path); string? root = Path.GetPathRoot(full);
        if (root is null || root.Length != 3 || root[1] != ':' || root[2] != '\\' || new DriveInfo(root).DriveType is DriveType.Network or DriveType.CDRom) throw new InvalidDataException("OpenSTA runner requires a local Windows drive path.");
        return "/mnt/" + char.ToLowerInvariant(root[0]) + "/" + full[3..].Replace('\\', '/');
    }
}
