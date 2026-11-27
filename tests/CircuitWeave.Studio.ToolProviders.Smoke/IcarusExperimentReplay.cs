using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class IcarusExperimentReplay
{
    public static async Task RunWallTimeoutProbeAsync(string[] args)
    {
        string profilePath = Path.GetFullPath(args[1]);
        string experimentRoot = Path.GetFullPath(args[2]);
        string rtlPath = Path.GetFullPath(args[3]);
        string top = args[4];
        bool productionWallLimit = args.Length == 6 && args[5] == "production";
        if (args.Length == 6 && !productionWallLimit)
            throw new ArgumentException("The optional wall-time mode must be the literal 'production'.");
        int wallLimitSeconds = productionWallLimit
            ? IcarusWslSimulationRun.ProductionWallBudgetSeconds
            : 10;
        int? cpuTimeLimitSeconds = productionWallLimit ? wallLimitSeconds + 10 : null;
        ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath);
        YosysWslRuntimeProfile cgroupRuntime = profile.YosysWslRuntime ??
            throw new InvalidDataException("The selected profile has no pinned WSL cgroup runtime.");
        OpenRoadWslRuntimeProfile dependencyRuntime = profile.OpenRoadWslRuntime ??
            throw new InvalidDataException("The selected profile has no pinned OpenROAD dependency runtime.");
        byte[] source = await File.ReadAllBytesAsync(rtlPath);
        string sourceSha = Convert.ToHexString(SHA256.HashData(source));
        const string neverFinishingBench = "module cw_scalar_addw_tb; reg [31:0] a,b; wire [63:0] result; " +
            "scalar_addw_preview dut(.a(a),.b(b),.result(result)); " +
            "initial begin a=0; b=0; forever #1 begin a=a+1; b=b+1; end end endmodule\n";
        Stopwatch elapsed = Stopwatch.StartNew();
        IcarusWallTimeoutProbeRunner timeoutRunner = new(dependencyRuntime.Distribution, wallLimitSeconds);
        IcarusWslSimulationResult result = await new IcarusWslSimulationRun(timeoutRunner).RunBoundaryProbeAsync(
            cgroupRuntime, dependencyRuntime, experimentRoot, "sample-rtl-candidate", top,
            source, sourceSha, Encoding.UTF8.GetBytes(neverFinishingBench), userApproved: true,
            cpuTimeLimitSeconds: cpuTimeLimitSeconds, wallTimeLimitSeconds: wallLimitSeconds);
        elapsed.Stop();
        if (result.Status != ToolRunStatus.Blocked || result.Checks is not null ||
            result.Message.Contains("CW_ICARUS_SIM_PASS", StringComparison.Ordinal) ||
            !result.Message.Contains("wall limit", StringComparison.OrdinalIgnoreCase) ||
            elapsed.Elapsed > TimeSpan.FromSeconds(wallLimitSeconds + 30) || !timeoutRunner.ObservedGuestVvpProcess ||
            timeoutRunner.CleanupCalls != 1 || !timeoutRunner.CleanupOutput.Contains("cgroup-oom-kill=0", StringComparison.Ordinal) ||
            timeoutRunner.WslProcessStillPresent())
            throw new InvalidOperationException("The live Icarus product wall timeout did not fail closed after cleanup: " +
                result.Status + " · elapsed=" + elapsed.Elapsed + " · cleanup=" + timeoutRunner.CleanupOutput +
                " · observed-vvp=" + timeoutRunner.ObservedGuestVvpProcess + " · cleanup-calls=" +
                timeoutRunner.CleanupCalls + " · wsl-still-present=" + timeoutRunner.WslProcessStillPresent() +
                " · guest-probe-calls=" + timeoutRunner.GuestProbeCalls + " · last-guest-probe=" +
                timeoutRunner.LastGuestProbe +
                " · " + result.Message);
        IcarusWslRuntimeSnapshot icarusSnapshot = await IcarusWslRuntimeSnapshot.CaptureAsync(
            experimentRoot, CancellationToken.None);
        YosysWslRuntimeSnapshot cgroupSnapshot = await YosysWslRuntimeSnapshot.CaptureAsync(
            cgroupRuntime with { Distribution = dependencyRuntime.Distribution }, CancellationToken.None);
        OpenRoadWslRuntimeSnapshot dependencySnapshot = await OpenRoadWslRuntimeSnapshot.CaptureAsync(
            dependencyRuntime, CancellationToken.None);
        string profileSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(profilePath)));
        string testbenchSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(neverFinishingBench)));
        DateTimeOffset completedUtc = DateTimeOffset.UtcNow;
        string resultsRoot = Path.Combine(experimentRoot, "results");
        Directory.CreateDirectory(resultsRoot);
        string receiptPath = Path.Combine(resultsRoot, "wall-timeout-probe-" +
            completedUtc.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".json");
        var receipt = new
        {
            schema = "circuitweave.studio.icarus-live-wall-timeout-probe/v1",
            completedAtUtc = completedUtc,
            profileSha256 = profileSha,
            artifactId = result.ArtifactId,
            top = result.Top,
            sourceSha256 = result.SourceSha256,
            testbenchSha256 = testbenchSha,
            icarusPackageSha256 = icarusSnapshot.PackageSha256,
            icarusRuntimeIdentitySha256 = icarusSnapshot.IdentitySha256,
            cgroupRuntimeIdentitySha256 = cgroupSnapshot.IdentitySha256,
            dependencyRuntimeIdentitySha256 = dependencySnapshot.Profile.IdentitySha256,
            guestProcess = "/runtime/icarus/usr/bin/vvp",
            nonterminatingTestbenchObservedRunning = timeoutRunner.ObservedGuestVvpProcess,
            wallLimitSeconds,
            productionWallLimitSeconds = IcarusWslSimulationRun.ProductionWallBudgetSeconds,
            productionWallLimitExhausted = productionWallLimit,
            cpuTimeLimitSecondsApplied = cpuTimeLimitSeconds ?? 90,
            productionCpuLimitApplied = !productionWallLimit,
            elapsedMilliseconds = elapsed.ElapsedMilliseconds,
            outcome = result.Status.ToString(),
            simulationResultAdmitted = false,
            checks = result.Checks,
            cleanupCalls = timeoutRunner.CleanupCalls,
            cleanupOutput = timeoutRunner.CleanupOutput.Trim(),
            observedWslProcessExited = !timeoutRunner.WslProcessStillPresent(),
            interpretation = productionWallLimit
                ? "The real pinned Icarus runtime compiled and started VVP in the production WSL/bubblewrap/cgroup host. The exact production 120 s wall deadline stopped the guest; cleanup removed the cgroup and no simulation result was admitted. A test-only 130 s RLIMIT_CPU was used so it would not preempt the wall timeout."
                : "The real pinned Icarus runtime compiled and started VVP in the production WSL/bubblewrap/cgroup host. The reduced 10 s live wall deadline stopped the guest; cleanup removed the cgroup and no simulation result was admitted. This does not exhaust the production 120 s budget."
        };
        byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(receipt,
            new JsonSerializerOptions { WriteIndented = true });
        await using (FileStream receiptStream = new(receiptPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await receiptStream.WriteAsync(receiptBytes);
        Console.WriteLine("PASS live Icarus product host wall timeout · pgrep observed pinned vvp running the nonterminating testbench; " +
            wallLimitSeconds + " s " + (productionWallLimit ? "production" : "test") +
            " ceiling stopped its WSL process · no pass/result admitted · cgroup cleanup confirmed · elapsed=" +
            elapsed.Elapsed + " · receipt=" + receiptPath);
    }

    public static async Task RunProductionCpuLimitProbeAsync(string[] args)
    {
        string profilePath = Path.GetFullPath(args[1]);
        string experimentRoot = Path.GetFullPath(args[2]);
        string rtlPath = Path.GetFullPath(args[3]);
        string top = args[4];
        ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath);
        YosysWslRuntimeProfile cgroupRuntime = profile.YosysWslRuntime ??
            throw new InvalidDataException("The selected profile has no pinned WSL cgroup runtime.");
        OpenRoadWslRuntimeProfile dependencyRuntime = profile.OpenRoadWslRuntime ??
            throw new InvalidDataException("The selected profile has no pinned OpenROAD dependency runtime.");
        byte[] source = Encoding.UTF8.GetBytes("module scalar_addw_preview(input [31:0] a, input [31:0] b, " +
            "output [63:0] result); reg [31:0] spin; wire [31:0] sum32=a+b; " +
            "assign result={{32{sum32[31]}},sum32}; initial begin spin=0; while(1) spin=spin+1; end endmodule\n");
        string sourceSha = Convert.ToHexString(SHA256.HashData(source));
        byte[] testbench = Encoding.UTF8.GetBytes("module cw_scalar_addw_tb; reg [31:0] a,b; " +
            "wire [63:0] result; scalar_addw_preview dut(.a(a),.b(b),.result(result)); " +
            "initial begin a=0; b=0; #1; $display(\"CW_CPU_PROBE_SHOULD_NOT_FINISH\"); $finish; end endmodule\n");
        const int cpuLimitSeconds = 90;
        const int wallLimitSeconds = IcarusWslSimulationRun.ProductionWallBudgetSeconds;
        Stopwatch elapsed = Stopwatch.StartNew();
        IcarusWallTimeoutProbeRunner probeRunner = new(dependencyRuntime.Distribution, wallLimitSeconds,
            captureCgroupCpuUsage: true);
        IcarusWslSimulationResult result = await new IcarusWslSimulationRun(probeRunner).RunBoundaryProbeAsync(
            cgroupRuntime, dependencyRuntime, experimentRoot, "sample-rtl-candidate", top, source, sourceSha,
            testbench, userApproved: true, cpuTimeLimitSeconds: cpuLimitSeconds,
            wallTimeLimitSeconds: wallLimitSeconds);
        elapsed.Stop();
        bool cpuLimitTermination = result.Message.Contains("exit=137", StringComparison.OrdinalIgnoreCase) &&
            result.Message.Contains("Killed", StringComparison.OrdinalIgnoreCase) &&
            probeRunner.CgroupCpuUsageMicroseconds is >= 85_000_000 and <= 105_000_000;
        if (result.Status != ToolRunStatus.Blocked || result.Checks is not null ||
            result.Message.Contains("CW_CPU_PROBE_SHOULD_NOT_FINISH", StringComparison.Ordinal) ||
            result.Message.Contains("wall limit", StringComparison.OrdinalIgnoreCase) ||
            !cpuLimitTermination || elapsed.Elapsed < TimeSpan.FromSeconds(75) ||
            elapsed.Elapsed > TimeSpan.FromSeconds(wallLimitSeconds) || !probeRunner.ObservedGuestVvpProcess ||
            probeRunner.CleanupCalls != 1 || !probeRunner.CleanupOutput.Contains("cgroup-oom-kill=0", StringComparison.Ordinal) ||
            probeRunner.WslProcessStillPresent())
            throw new InvalidOperationException("Production Icarus RLIMIT_CPU probe did not prove CPU-limit termination and cleanup: " +
                result.Status + " · elapsed=" + elapsed.Elapsed + " · observed-vvp=" + probeRunner.ObservedGuestVvpProcess +
                " · probe-calls=" + probeRunner.GuestProbeCalls + " · cleanup-calls=" + probeRunner.CleanupCalls +
                " · cpu-usec=" + probeRunner.CgroupCpuUsageMicroseconds + " · cleanup=" + probeRunner.CleanupOutput +
                " · wsl-still-present=" + probeRunner.WslProcessStillPresent() +
                " · " + result.Message);

        IcarusWslRuntimeSnapshot icarusSnapshot = await IcarusWslRuntimeSnapshot.CaptureAsync(
            experimentRoot, CancellationToken.None);
        YosysWslRuntimeSnapshot cgroupSnapshot = await YosysWslRuntimeSnapshot.CaptureAsync(
            cgroupRuntime with { Distribution = dependencyRuntime.Distribution }, CancellationToken.None);
        OpenRoadWslRuntimeSnapshot dependencySnapshot = await OpenRoadWslRuntimeSnapshot.CaptureAsync(
            dependencyRuntime, CancellationToken.None);
        DateTimeOffset completedUtc = DateTimeOffset.UtcNow;
        string profileSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(profilePath)));
        string testbenchSha = Convert.ToHexString(SHA256.HashData(testbench));
        string resultsRoot = Path.Combine(experimentRoot, "results");
        Directory.CreateDirectory(resultsRoot);
        string receiptPath = Path.Combine(resultsRoot, "production-cpu-limit-probe-" +
            completedUtc.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".json");
        var receipt = new
        {
            schema = "circuitweave.studio.icarus-live-cpu-limit-probe/v1",
            completedAtUtc = completedUtc,
            profileSha256 = profileSha,
            artifactId = result.ArtifactId,
            top = result.Top,
            sourceSha256 = result.SourceSha256,
            testbenchSha256 = testbenchSha,
            icarusPackageSha256 = icarusSnapshot.PackageSha256,
            icarusRuntimeIdentitySha256 = icarusSnapshot.IdentitySha256,
            cgroupRuntimeIdentitySha256 = cgroupSnapshot.IdentitySha256,
            dependencyRuntimeIdentitySha256 = dependencySnapshot.Profile.IdentitySha256,
            guestProcess = "/runtime/icarus/usr/bin/vvp",
            nonterminatingWorkloadObservedRunning = probeRunner.ObservedGuestVvpProcess,
            cpuTimeLimitSeconds = cpuLimitSeconds,
            wallTimeLimitSeconds = wallLimitSeconds,
            cgroupCpuUsageMicroseconds = probeRunner.CgroupCpuUsageMicroseconds,
            elapsedMilliseconds = elapsed.ElapsedMilliseconds,
            outcome = result.Status.ToString(),
            diagnostic = result.Message,
            simulationResultAdmitted = false,
            checks = result.Checks,
            cleanupCalls = probeRunner.CleanupCalls,
            cleanupOutput = probeRunner.CleanupOutput.Trim(),
            observedWslProcessExited = !probeRunner.WslProcessStillPresent(),
            interpretation = "The pinned Icarus guest ran a nonterminating zero-delay process under production RLIMIT_CPU=90 s and a production 120 s wall guard. The command ended with exit 137/Killed, while cgroup cpu.stat recorded 85–105 CPU seconds before cleanup; this distinguishes CPU-limit termination from the wall guard. The running VVP and WSL process exited, cleanup reported oom_kill=0, and no simulation result was admitted."
        };
        await File.WriteAllTextAsync(receiptPath,
            JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine("PASS production Icarus CPU limit · pinned VVP observed · RLIMIT_CPU=90 s stopped workload before 120 s wall guard · result withheld · cgroup cleanup confirmed · elapsed=" +
            elapsed.Elapsed + " · receipt=" + receiptPath);
    }

    public static async Task RunProductionMemoryCapProbeAsync(string[] args)
    {
        string profilePath = Path.GetFullPath(args[1]);
        string experimentRoot = Path.GetFullPath(args[2]);
        string top = args[4];
        ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath);
        YosysWslRuntimeProfile cgroupRuntime = profile.YosysWslRuntime ??
            throw new InvalidDataException("The selected profile has no pinned WSL cgroup runtime.");
        OpenRoadWslRuntimeProfile dependencyRuntime = profile.OpenRoadWslRuntime ??
            throw new InvalidDataException("The selected profile has no pinned OpenROAD dependency runtime.");
        const int processCount = 4;
        const int wordsPerProcess = 100_000_001;
        const long productionMemoryLimitBytes = 4L * 1024 * 1024 * 1024;
        byte[] source = Encoding.UTF8.GetBytes("module scalar_addw_preview(input [31:0] a, input [31:0] b, " +
            "output [63:0] result); reg [31:0] pressure [0:" + (wordsPerProcess - 1).ToString(
                System.Globalization.CultureInfo.InvariantCulture) + "]; integer i; wire [31:0] sum32=a+b; " +
            "assign result={{32{sum32[31]}},sum32}; initial begin " +
            "for (i=0;i<" + wordsPerProcess.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            ";i=i+1) pressure[i]=i; $display(\"CW_AGGREGATE_MEMORY_PROBE_SHOULD_NOT_FINISH\"); end endmodule\n");
        string sourceSha = Convert.ToHexString(SHA256.HashData(source));
        byte[] testbench = Encoding.UTF8.GetBytes("module cw_scalar_addw_tb; reg [31:0] a,b; wire [63:0] result; " +
            "scalar_addw_preview dut(.a(a),.b(b),.result(result)); " +
            "initial begin a=0; b=0; forever #1000000 a=a+1; end endmodule\n");
        Stopwatch elapsed = Stopwatch.StartNew();
        IcarusWallTimeoutProbeRunner probeRunner = new(dependencyRuntime.Distribution,
            IcarusWslSimulationRun.ProductionWallBudgetSeconds,
            guestProbeInterval: TimeSpan.FromMilliseconds(100));
        IcarusWslSimulationResult result = await new IcarusWslSimulationRun(probeRunner).RunBoundaryProbeAsync(
            cgroupRuntime, dependencyRuntime, experimentRoot, "sample-rtl-candidate", top, source, sourceSha,
            testbench, userApproved: true, cgroupMemoryLimitBytes: productionMemoryLimitBytes,
            wallTimeLimitSeconds: IcarusWslSimulationRun.ProductionWallBudgetSeconds,
            concurrentVvpProcesses: processCount);
        elapsed.Stop();
        bool productionOom = System.Text.RegularExpressions.Regex.IsMatch(probeRunner.CleanupOutput,
            @"(?m)^cgroup-oom-kill=[1-9][0-9]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (result.Status != ToolRunStatus.Blocked || result.Checks is not null ||
            result.Message.Contains("CW_AGGREGATE_MEMORY_PROBE_SHOULD_NOT_FINISH", StringComparison.Ordinal) ||
            result.Message.Contains("CW_AGGREGATE_MEMORY_TESTBENCH_SHOULD_NOT_FINISH", StringComparison.Ordinal) ||
            result.Message.Contains("wall limit", StringComparison.OrdinalIgnoreCase) || !productionOom ||
            elapsed.Elapsed > TimeSpan.FromSeconds(IcarusWslSimulationRun.ProductionWallBudgetSeconds + 10) ||
            !probeRunner.ObservedGuestVvpProcess || probeRunner.CleanupCalls != 1 || probeRunner.WslProcessStillPresent())
            throw new InvalidOperationException("Production Icarus aggregate cgroup memory cap did not record OOM and cleanup: " +
                result.Status + " · elapsed=" + elapsed.Elapsed + " · observed-vvp=" + probeRunner.ObservedGuestVvpProcess +
                " · cleanup-calls=" + probeRunner.CleanupCalls + " · wsl-still-present=" + probeRunner.WslProcessStillPresent() +
                " · process-exit=" + probeRunner.PrimaryExitCode + " · stdout=" + probeRunner.PrimaryOutput +
                " · stderr=" + probeRunner.PrimaryError + " · cleanup=" + probeRunner.CleanupOutput +
                " · " + result.Message);

        IcarusWslRuntimeSnapshot icarusSnapshot = await IcarusWslRuntimeSnapshot.CaptureAsync(
            experimentRoot, CancellationToken.None);
        YosysWslRuntimeSnapshot cgroupSnapshot = await YosysWslRuntimeSnapshot.CaptureAsync(
            cgroupRuntime with { Distribution = dependencyRuntime.Distribution }, CancellationToken.None);
        OpenRoadWslRuntimeSnapshot dependencySnapshot = await OpenRoadWslRuntimeSnapshot.CaptureAsync(
            dependencyRuntime, CancellationToken.None);
        DateTimeOffset completedUtc = DateTimeOffset.UtcNow;
        string profileSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(profilePath)));
        string testbenchSha = Convert.ToHexString(SHA256.HashData(testbench));
        string resultsRoot = Path.Combine(experimentRoot, "results");
        Directory.CreateDirectory(resultsRoot);
        string receiptPath = Path.Combine(resultsRoot, "production-memory-cap-probe-" +
            completedUtc.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".json");
        var receipt = new
        {
            schema = "circuitweave.studio.icarus-live-memory-cap-probe/v1",
            completedAtUtc = completedUtc,
            profileSha256 = profileSha,
            artifactId = result.ArtifactId,
            top = result.Top,
            sourceSha256 = result.SourceSha256,
            testbenchSha256 = testbenchSha,
            icarusPackageSha256 = icarusSnapshot.PackageSha256,
            icarusRuntimeIdentitySha256 = icarusSnapshot.IdentitySha256,
            cgroupRuntimeIdentitySha256 = cgroupSnapshot.IdentitySha256,
            dependencyRuntimeIdentitySha256 = dependencySnapshot.Profile.IdentitySha256,
            guestProcess = "/runtime/icarus/usr/bin/vvp",
            nonterminatingMemoryWorkloadObservedRunning = probeRunner.ObservedGuestVvpProcess,
            cgroupMemoryLimitBytes = productionMemoryLimitBytes,
            addressSpaceLimitBytesPerProcess = 2L * 1024 * 1024 * 1024,
            concurrentVvpProcesses = processCount,
            theoreticalArrayBytesPerProcess = (long)wordsPerProcess * sizeof(uint),
            elapsedMilliseconds = elapsed.ElapsedMilliseconds,
            outcome = result.Status.ToString(),
            diagnostic = result.Message,
            simulationResultAdmitted = false,
            checks = result.Checks,
            cleanupCalls = probeRunner.CleanupCalls,
            cleanupOutput = probeRunner.CleanupOutput.Trim(),
            observedWslProcessExited = !probeRunner.WslProcessStillPresent(),
            interpretation = "Four concurrent VVP processes each initialized a 400,000,004-byte array, below the per-process 2 GiB RLIMIT_AS. The verified 128 MiB OOM probe demonstrated that Icarus's runtime allocation exceeds the array's raw byte count; four copies therefore exceeded the production 4 GiB cgroup memory.max. Kernel cgroup OOM-kill was recorded in memory.events, all processes were removed during cleanup, and no simulation result was admitted."
        };
        await File.WriteAllTextAsync(receiptPath,
            JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine("PASS production Icarus aggregate memory cap · four pinned VVP processes observed · 4 GiB cgroup OOM recorded · cleanup removed group · no result admitted · elapsed=" +
            elapsed.Elapsed + " · receipt=" + receiptPath);
    }

    public static async Task RunCpuQuotaProbeAsync(string[] args)
    {
        string profilePath = Path.GetFullPath(args[1]);
        string experimentRoot = Path.GetFullPath(args[2]);
        string top = args[4];
        ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath);
        YosysWslRuntimeProfile cgroupRuntime = profile.YosysWslRuntime ??
            throw new InvalidDataException("The selected profile has no pinned WSL cgroup runtime.");
        OpenRoadWslRuntimeProfile dependencyRuntime = profile.OpenRoadWslRuntime ??
            throw new InvalidDataException("The selected profile has no pinned OpenROAD dependency runtime.");
        byte[] source = Encoding.UTF8.GetBytes("module scalar_addw_preview(input [31:0] a, input [31:0] b, " +
            "output [63:0] result); reg [31:0] spin; wire [31:0] sum32=a+b; " +
            "assign result={{32{sum32[31]}},sum32}; initial begin spin=0; while(1) spin=spin+1; end endmodule\n");
        string sourceSha = Convert.ToHexString(SHA256.HashData(source));
        byte[] testbench = Encoding.UTF8.GetBytes("module cw_scalar_addw_tb; reg [31:0] a,b; wire [63:0] result; " +
            "scalar_addw_preview dut(.a(a),.b(b),.result(result)); " +
            "initial begin a=0; b=0; forever #1000000 a=a+1; end endmodule\n");
        const int cpuProcesses = 3;
        const int testWallLimitSeconds = 10;
        Stopwatch elapsed = Stopwatch.StartNew();
        IcarusWallTimeoutProbeRunner probeRunner = new(dependencyRuntime.Distribution, testWallLimitSeconds,
            captureCgroupCpuUsage: true, guestProbeInterval: TimeSpan.FromMilliseconds(100));
        IcarusWslSimulationResult result = await new IcarusWslSimulationRun(probeRunner).RunBoundaryProbeAsync(
            cgroupRuntime, dependencyRuntime, experimentRoot, "sample-rtl-candidate", top, source, sourceSha,
            testbench, userApproved: true, cpuTimeLimitSeconds: 90,
            wallTimeLimitSeconds: testWallLimitSeconds, concurrentVvpProcesses: cpuProcesses);
        elapsed.Stop();
        if (result.Status != ToolRunStatus.Blocked || result.Checks is not null ||
            !result.Message.Contains("wall limit", StringComparison.OrdinalIgnoreCase) ||
            !probeRunner.ObservedGuestVvpProcess || probeRunner.CgroupCpuUsageMicroseconds is not > 5_000_000 ||
            probeRunner.CgroupCpuThrottledPeriods is not > 0 ||
            probeRunner.CgroupCpuThrottledMicroseconds is not > 0 || probeRunner.CleanupCalls != 1 ||
            !probeRunner.CleanupOutput.Contains("cgroup-oom-kill=0", StringComparison.Ordinal) ||
            probeRunner.WslProcessStillPresent() || elapsed.Elapsed > TimeSpan.FromSeconds(30))
            throw new InvalidOperationException("The product cgroup did not prove aggregate CPU quota throttling: " +
                result.Status + " · elapsed=" + elapsed.Elapsed + " · observed-vvp=" + probeRunner.ObservedGuestVvpProcess +
                " · cpu-usec=" + probeRunner.CgroupCpuUsageMicroseconds +
                " · throttled-periods=" + probeRunner.CgroupCpuThrottledPeriods +
                " · throttled-usec=" + probeRunner.CgroupCpuThrottledMicroseconds +
                " · cleanup=" + probeRunner.CleanupOutput + " · wsl-still-present=" + probeRunner.WslProcessStillPresent() +
                " · " + result.Message);

        IcarusWslRuntimeSnapshot icarusSnapshot = await IcarusWslRuntimeSnapshot.CaptureAsync(
            experimentRoot, CancellationToken.None);
        YosysWslRuntimeSnapshot cgroupSnapshot = await YosysWslRuntimeSnapshot.CaptureAsync(
            cgroupRuntime with { Distribution = dependencyRuntime.Distribution }, CancellationToken.None);
        OpenRoadWslRuntimeSnapshot dependencySnapshot = await OpenRoadWslRuntimeSnapshot.CaptureAsync(
            dependencyRuntime, CancellationToken.None);
        DateTimeOffset completedUtc = DateTimeOffset.UtcNow;
        string profileSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(profilePath)));
        string testbenchSha = Convert.ToHexString(SHA256.HashData(testbench));
        string resultsRoot = Path.Combine(experimentRoot, "results");
        Directory.CreateDirectory(resultsRoot);
        string receiptPath = Path.Combine(resultsRoot, "cpu-quota-probe-" +
            completedUtc.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".json");
        var receipt = new
        {
            schema = "circuitweave.studio.icarus-live-cpu-quota-probe/v1",
            completedAtUtc = completedUtc,
            profileSha256 = profileSha,
            artifactId = result.ArtifactId,
            top = result.Top,
            sourceSha256 = result.SourceSha256,
            testbenchSha256 = testbenchSha,
            icarusPackageSha256 = icarusSnapshot.PackageSha256,
            icarusRuntimeIdentitySha256 = icarusSnapshot.IdentitySha256,
            cgroupRuntimeIdentitySha256 = cgroupSnapshot.IdentitySha256,
            dependencyRuntimeIdentitySha256 = dependencySnapshot.Profile.IdentitySha256,
            guestProcess = "/runtime/icarus/usr/bin/vvp",
            concurrentCpuBoundVvpProcesses = cpuProcesses,
            configuredCpuMax = "200000 100000 (2 cores)",
            testWallLimitSeconds = testWallLimitSeconds,
            cgroupCpuUsageMicroseconds = probeRunner.CgroupCpuUsageMicroseconds,
            cgroupCpuThrottledPeriods = probeRunner.CgroupCpuThrottledPeriods,
            cgroupCpuThrottledMicroseconds = probeRunner.CgroupCpuThrottledMicroseconds,
            elapsedMilliseconds = elapsed.ElapsedMilliseconds,
            outcome = result.Status.ToString(),
            simulationResultAdmitted = false,
            checks = result.Checks,
            cleanupCalls = probeRunner.CleanupCalls,
            cleanupOutput = probeRunner.CleanupOutput.Trim(),
            observedWslProcessExited = !probeRunner.WslProcessStillPresent(),
            interpretation = "Three concurrent pinned VVP zero-delay loops exceeded the configured two-core CPU bandwidth. cgroup cpu.stat recorded throttled periods and throttled time before the internal 10 s wall guard; the product host then withheld the result, cleaned the cgroup and the observed WSL process exited. This validates enforcement of the production cpu.max configuration, not 2-core saturation over a full production-duration workload."
        };
        await File.WriteAllTextAsync(receiptPath,
            JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine("PASS Icarus 2-core CPU quota enforcement · three pinned VVP loops observed · cpu.stat throttling recorded · wall probe result withheld · cleanup confirmed · elapsed=" +
            elapsed.Elapsed + " · receipt=" + receiptPath);
    }

    public static async Task RunCoreActivityAsync(string[] args)
    {
        string profilePath = Path.GetFullPath(args[1]);
        string experimentRoot = Path.GetFullPath(args[2]);
        string rtlPath = Path.GetFullPath(args[3]);
        string outputRoot = Path.GetFullPath(args[4]);
        byte[] source = await File.ReadAllBytesAsync(rtlPath);
        string sourceSha = Convert.ToHexString(SHA256.HashData(source));
        ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath);
        YosysWslRuntimeProfile cgroup = profile.YosysWslRuntime ?? throw new InvalidDataException("Missing pinned cgroup runtime.");
        OpenRoadWslRuntimeProfile dependency = profile.OpenRoadWslRuntime ?? throw new InvalidDataException("Missing pinned OpenROAD runtime.");
        byte[] changedSource = (byte[])source.Clone();
        changedSource[0] ^= 1;
        IcarusNoProcessRunner noLaunch = new();
        IcarusWslSimulationResult refused = await new IcarusWslSimulationRun(noLaunch).RunCoreCandidateActivityAsync(
            cgroup, dependency, experimentRoot, changedSource,
            Convert.ToHexString(SHA256.HashData(changedSource)), userApproved: true);
        if (refused.Status != ToolRunStatus.Blocked || noLaunch.Calls != 0)
            throw new InvalidOperationException("Core activity experiment did not refuse mutated candidate bytes before process launch.");
        Console.WriteLine("PASS Core activity experiment refused mutated RTL bytes before WSL/process invocation.");
        IcarusWslSimulationResult result = await new IcarusWslSimulationRun().RunCoreCandidateActivityAsync(
            cgroup, dependency, experimentRoot, source, sourceSha, userApproved: true);
        if (result.Status != ToolRunStatus.CompletedUnqualified || result.ActivityVcd is null ||
            result.ActivityVcdSha256 is null || result.ActivityVectors != 263 || result.Checks != 263)
            throw new InvalidOperationException("Core candidate activity experiment did not produce the fixed complete VCD: " + result.Message);
        Directory.CreateDirectory(outputRoot);
        string vcdPath = Path.Combine(outputRoot, "core-rtl-activity.vcd");
        string reportPath = Path.Combine(outputRoot, "core-rtl-activity-report.json");
        await File.WriteAllTextAsync(vcdPath, result.ActivityVcd, new UTF8Encoding(false));
        var receipt = new
        {
            schema = "circuitweave.studio.icarus-core-candidate-activity/v1",
            status = result.Status.ToString(), qualification = "synthetic input activity only; power estimate not run",
            artifactId = result.ArtifactId, top = result.Top, sourceSha256 = result.SourceSha256,
            testbenchSha256 = result.TestbenchSha256, activityVcdSha256 = result.ActivityVcdSha256,
            activityVcdBytes = Encoding.UTF8.GetByteCount(result.ActivityVcd), activityVectors = result.ActivityVectors,
            checks = result.Checks, icarusPackageSha256 = result.IcarusPackageSha256,
            icarusRuntimeIdentitySha256 = result.IcarusRuntimeIdentitySha256,
            cgroupRuntimeIdentitySha256 = result.CgroupRuntimeIdentitySha256,
            dependencyRuntimeIdentitySha256 = result.DependencyRuntimeIdentitySha256,
            timingAssumption = "10 ns between vectors (100 MHz vector rate), synthetic directed/LFSR stimulus",
            message = result.Message
        };
        await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine("PASS exact Core rtl-000 activity trace; VCD SHA-256 " + result.ActivityVcdSha256);
        Console.WriteLine("VCD: " + vcdPath);
        Console.WriteLine("Receipt: " + reportPath);
    }

    public static async Task RunAsync(string[] args)
    {
string icarusProfilePath = Path.GetFullPath(args[1]);
    string icarusExperimentRoot = Path.GetFullPath(args[2]);
    string icarusRtlPath = Path.GetFullPath(args[3]);
    string icarusTop = args[4];
    ExternalToolProfile icarusProfile = await ExternalToolProfileReader.ReadAsync(icarusProfilePath);
    YosysWslRuntimeProfile icarusCgroupProfile = icarusProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned Yosys WSL cgroup runtime.");
    OpenRoadWslRuntimeProfile icarusDependencyProfile = icarusProfile.OpenRoadWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned OpenROAD WSL dependency runtime.");
    byte[] icarusSource = await File.ReadAllBytesAsync(icarusRtlPath);
    string icarusSourceSha = Convert.ToHexString(SHA256.HashData(icarusSource));
    const string artifact = "sample-rtl-candidate";
    var noLaunch = new IcarusNoProcessRunner();
    var host = new IcarusWslSimulationRun(noLaunch);

    IcarusWslSimulationResult denied = await host.RunSampleAsync(icarusCgroupProfile, icarusDependencyProfile,
        icarusExperimentRoot, artifact, icarusTop, icarusSource, icarusSourceSha, userApproved: false);
    if (denied.Status != ToolRunStatus.Blocked || noLaunch.Calls != 0)
        throw new Exception("Icarus consent refusal invoked a process runner.");
    Console.WriteLine("PASS Icarus denied consent with no process invocation.");

    using (CancellationTokenSource alreadyCancelled = new())
    {
        alreadyCancelled.Cancel();
        IcarusWslSimulationResult cancelled = await host.RunSampleAsync(icarusCgroupProfile, icarusDependencyProfile,
            icarusExperimentRoot, artifact, icarusTop, icarusSource, icarusSourceSha, userApproved: true, alreadyCancelled.Token);
        if (cancelled.Status != ToolRunStatus.Cancelled || noLaunch.Calls != 0)
            throw new Exception("Icarus pre-staging cancellation did not refuse without process invocation.");
    }
    Console.WriteLine("PASS Icarus cancellation before staging with no process invocation.");

    IcarusWslSimulationResult wrongTop = await host.RunSampleAsync(icarusCgroupProfile, icarusDependencyProfile,
        icarusExperimentRoot, artifact, "wrong_top", icarusSource, icarusSourceSha, userApproved: true);
    if (wrongTop.Status != ToolRunStatus.Blocked || noLaunch.Calls != 0)
        throw new Exception("Icarus accepted an unbound top or invoked a process.");
    Console.WriteLine("PASS Icarus refused a top other than scalar_addw_preview before process invocation.");

    IcarusWslSimulationResult staleSource = await host.RunSampleAsync(icarusCgroupProfile, icarusDependencyProfile,
        icarusExperimentRoot, artifact, icarusTop, icarusSource, new string('0', 64), userApproved: true);
    if (staleSource.Status != ToolRunStatus.Blocked || noLaunch.Calls != 0)
        throw new Exception("Icarus accepted source bytes with a stale expected SHA or invoked a process.");
    Console.WriteLine("PASS Icarus refused RTL SHA mismatch before runtime capture/process invocation.");

    byte[] oversized = new byte[1024 * 1024 + 1];
    string oversizedSha = Convert.ToHexString(SHA256.HashData(oversized));
    IcarusWslSimulationResult tooLarge = await host.RunSampleAsync(icarusCgroupProfile, icarusDependencyProfile,
        icarusExperimentRoot, artifact, icarusTop, oversized, oversizedSha, userApproved: true);
    if (tooLarge.Status != ToolRunStatus.Blocked || noLaunch.Calls != 0)
        throw new Exception("Icarus accepted oversized source input or invoked a process.");
    Console.WriteLine("PASS Icarus refused input above 1 MiB before runtime capture/process invocation.");

    string tamperedRoot = Path.Combine(Path.GetTempPath(), "cw-icarus-tamper-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tamperedRoot);
    try
    {
        foreach (string file in new[] { "package-lock.json", "runtime-lock.json", "iverilog_12.0-2build2_amd64.deb" })
            File.Copy(Path.Combine(icarusExperimentRoot, file), Path.Combine(tamperedRoot, file));
        string sourceRuntime = Path.Combine(icarusExperimentRoot, "runtime");
        string targetRuntime = Path.Combine(tamperedRoot, "runtime");
        foreach (string directory in Directory.EnumerateDirectories(sourceRuntime, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(targetRuntime, Path.GetRelativePath(sourceRuntime, directory)));
        foreach (string file in Directory.EnumerateFiles(sourceRuntime, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(targetRuntime, Path.GetRelativePath(sourceRuntime, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        string tamperedTool = Path.Combine(targetRuntime, "usr", "bin", "iverilog");
        byte[] changedTool = await File.ReadAllBytesAsync(tamperedTool);
        changedTool[0] ^= 0x01;
        await File.WriteAllBytesAsync(tamperedTool, changedTool);
        IcarusWslSimulationResult tampered = await host.RunSampleAsync(icarusCgroupProfile, icarusDependencyProfile,
            tamperedRoot, artifact, icarusTop, icarusSource, icarusSourceSha, userApproved: true);
        if (tampered.Status != ToolRunStatus.Blocked || noLaunch.Calls != 0)
            throw new Exception("Icarus runtime mutation did not fail closed before process invocation.");
        Console.WriteLine("PASS altered pinned iverilog bytes refused before WSL/process invocation.");
    }
    finally
    {
        string canonicalTemp = Path.GetFullPath(Path.GetTempPath());
        string canonicalTampered = Path.GetFullPath(tamperedRoot);
        string relativeTampered = Path.GetRelativePath(canonicalTemp, canonicalTampered);
        if (Path.IsPathRooted(relativeTampered) || relativeTampered == ".." ||
            relativeTampered.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("Refusing cleanup outside the temporary directory.");
        Directory.Delete(canonicalTampered, recursive: true);
    }

    using (CancellationTokenSource duringRun = new())
    {
        var cancelRunner = new IcarusCancellationRunner(duringRun);
        IcarusWslSimulationResult cancelled = await new IcarusWslSimulationRun(cancelRunner).RunSampleAsync(
            icarusCgroupProfile, icarusDependencyProfile, icarusExperimentRoot, artifact, icarusTop, icarusSource, icarusSourceSha,
            userApproved: true, duringRun.Token);
        if (cancelled.Status != ToolRunStatus.Cancelled || cancelRunner.Calls != 2)
            throw new Exception("Icarus in-flight cancellation did not invoke the cleanup path and withhold the result.");
        Console.WriteLine("PASS Icarus in-flight cancellation maps to Cancelled after the bounded-host cleanup path (fake runner; not process-kill evidence).");
    }

    StringBuilder longSimulationSource = new();
    longSimulationSource.AppendLine("`timescale 1ns/1ps");
    longSimulationSource.AppendLine("module scalar_addw_preview(input [31:0] a, input [31:0] b, output [63:0] result);");
    longSimulationSource.AppendLine("wire [31:0] sum32 = a + b;");
    longSimulationSource.AppendLine("assign result = {{32{sum32[31]}}, sum32};");
    longSimulationSource.AppendLine("genvar g; generate for (g=0; g<1024; g=g+1) begin : cancel_stress");
    longSimulationSource.AppendLine("reg clk = 1'b0; always #0.001 clk = ~clk;");
    longSimulationSource.AppendLine("end endgenerate endmodule");
    byte[] longSimulationBytes = Encoding.UTF8.GetBytes(longSimulationSource.ToString());
    string longSimulationSha = Convert.ToHexString(SHA256.HashData(longSimulationBytes));
    Console.WriteLine("Cancellation stress RTL SHA-256: " + longSimulationSha);
    byte[] liveCancellationBench = Encoding.UTF8.GetBytes(
        "module cw_scalar_addw_tb; reg [31:0] a,b; wire [63:0] result; " +
        "scalar_addw_preview dut(.a(a),.b(b),.result(result)); " +
        "initial begin a=0; b=0; forever #1 begin a=a+1; b=b+1; end end endmodule\n");
    using (CancellationTokenSource liveCancellation = new())
    {
        var liveRunner = new IcarusLiveCancellationRunner(liveCancellation, TimeSpan.FromMilliseconds(100));
        IcarusWslSimulationResult liveCancelled = await new IcarusWslSimulationRun(liveRunner).RunBoundaryProbeAsync(
            icarusCgroupProfile, icarusDependencyProfile, icarusExperimentRoot, artifact, icarusTop,
            longSimulationBytes, longSimulationSha, liveCancellationBench, userApproved: true, liveCancellation.Token);
        if (liveCancelled.Status != ToolRunStatus.Cancelled || !liveRunner.ObservedWslProcess ||
            !liveRunner.CancellationIssued ||
            liveRunner.CleanupCalls != 1 || liveRunner.WslProcessStillPresent())
            throw new Exception("Icarus live cancellation did not stop the observed WSL process and complete cleanup control flow: " +
                liveCancelled.Status + " · observed=" + liveRunner.ObservedWslProcess +
                " · cancellation issued=" + liveRunner.CancellationIssued +
                " · cleanup calls=" + liveRunner.CleanupCalls + " · still present=" + liveRunner.WslProcessStillPresent());
        Console.WriteLine("PASS live Icarus cancellation: observed the active WSL host process, cancelled the bounded runner, confirmed cgroup cleanup and WSL PID exit; result withheld.");
    }

    string overflowRtl = "module scalar_addw_preview(input [31:0] a, input [31:0] b, output [63:0] result);\n" +
        "wire [31:0] sum32 = a + b; assign result = {{32{sum32[31]}}, sum32};\n" +
        "integer i; initial begin for (i=0; i<20000; i=i+1) $display(\"CW_OUTPUT_BOUNDARY_PROBE_0123456789\"); end\nendmodule\n";
    byte[] overflowBytes = Encoding.UTF8.GetBytes(overflowRtl);
    string overflowSha = Convert.ToHexString(SHA256.HashData(overflowBytes));
    Console.WriteLine("Live output-overflow RTL SHA-256: " + overflowSha);
    byte[] probeBench = Encoding.UTF8.GetBytes("module cw_scalar_addw_tb; reg [31:0] a,b; wire [63:0] result; " +
        "scalar_addw_preview dut(.a(a),.b(b),.result(result)); initial begin a=1; b=2; #1; $finish; end endmodule\n");
    IcarusWslSimulationResult outputLimited = await new IcarusWslSimulationRun().RunBoundaryProbeAsync(
        icarusCgroupProfile, icarusDependencyProfile, icarusExperimentRoot, artifact, icarusTop,
        overflowBytes, overflowSha, probeBench, userApproved: true);
    if (outputLimited.Status != ToolRunStatus.OutputLimitExceeded ||
        outputLimited.Checks is not null || outputLimited.TestbenchSha256 is not null ||
        outputLimited.Message.Contains("CW_ICARUS_SIM_PASS", StringComparison.Ordinal))
        throw new Exception("Live Icarus output overflow was not stopped at the host capture limit or emitted a result marker: " +
            outputLimited.Status + " · " + outputLimited.Message);
    Console.WriteLine("PASS live Icarus stdout exceeded 256 KiB; bounded runner terminated capture, completed cgroup cleanup and withheld the simulation result.");

    string memoryRtl = "module scalar_addw_preview(input [31:0] a, input [31:0] b, output [63:0] result);\n" +
        "reg [31:0] pressure [0:600000000]; wire [31:0] sum32=a+b; assign result={{32{sum32[31]}},sum32};\n" +
        "initial begin pressure[600000000]=32'h1; $display(\"CW_MEMORY_BOUNDARY_PROBE_ALLOCATED\"); end endmodule\n";
    byte[] memoryBytes = Encoding.UTF8.GetBytes(memoryRtl);
    string memorySha = Convert.ToHexString(SHA256.HashData(memoryBytes));
    Console.WriteLine("Live memory-pressure RTL SHA-256: " + memorySha);
    IcarusWslSimulationResult memoryLimited = await new IcarusWslSimulationRun().RunBoundaryProbeAsync(
        icarusCgroupProfile, icarusDependencyProfile, icarusExperimentRoot, artifact, icarusTop,
        memoryBytes, memorySha, probeBench, userApproved: true);
    if (memoryLimited.Status != ToolRunStatus.Blocked || memoryLimited.Checks is not null ||
        memoryLimited.Message.Contains("CW_ICARUS_SIM_PASS", StringComparison.Ordinal) ||
        !memoryLimited.Message.Contains("memory", StringComparison.OrdinalIgnoreCase) &&
        !memoryLimited.Message.Contains("malloc", StringComparison.OrdinalIgnoreCase) &&
        !memoryLimited.Message.Contains("alloc", StringComparison.OrdinalIgnoreCase))
        throw new Exception("Live Icarus memory pressure did not fail within the 2 GiB address-space/cgroup boundary: " +
            memoryLimited.Status + " · " + memoryLimited.Message);
    Console.WriteLine("PASS live Icarus >2 GiB allocation request failed inside the bounded guest; no pass marker/result was admitted and host returned only after cleanup. " + memoryLimited.Message);

    string cgroupMemoryRtl = "module scalar_addw_preview(input [31:0] a, input [31:0] b, output [63:0] result);\n" +
        "reg [31:0] pressure [0:100000000]; integer i; wire [31:0] sum32=a+b; assign result={{32{sum32[31]}},sum32};\n" +
        "initial begin for(i=0;i<=100000000;i=i+1) pressure[i]=i; $display(\"CW_CGROUP_MEMORY_PROBE_ALLOCATED\"); end endmodule\n";
    byte[] cgroupMemoryBytes = Encoding.UTF8.GetBytes(cgroupMemoryRtl);
    string cgroupMemorySha = Convert.ToHexString(SHA256.HashData(cgroupMemoryBytes));
    Console.WriteLine("Live cgroup-OOM RTL SHA-256: " + cgroupMemorySha);
    IcarusCgroupOomProbeRunner cgroupOomRunner = new();
    IcarusWslSimulationResult cgroupOom = await new IcarusWslSimulationRun(cgroupOomRunner).RunBoundaryProbeAsync(
        icarusCgroupProfile, icarusDependencyProfile, icarusExperimentRoot, artifact, icarusTop,
        cgroupMemoryBytes, cgroupMemorySha, probeBench, userApproved: true,
        cgroupMemoryLimitBytes: 128L * 1024 * 1024);
    if (cgroupOom.Status != ToolRunStatus.Blocked || cgroupOom.Checks is not null ||
        cgroupOom.Message.Contains("CW_CGROUP_MEMORY_PROBE_ALLOCATED", StringComparison.Ordinal) ||
        !System.Text.RegularExpressions.Regex.IsMatch(cgroupOomRunner.CleanupOutput,
            @"(?m)^cgroup-oom-kill=[1-9][0-9]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        throw new Exception("Live Icarus cgroup memory ceiling did not record an OOM kill or withheld result: status=" +
            cgroupOom.Status + " · cleanup=" + cgroupOomRunner.CleanupOutput + " · " + cgroupOom.Message);
    Console.WriteLine("PASS live Icarus cgroup memory.max=128 MiB caused a recorded kernel OOM kill; cleanup read memory.events, removed the group and withheld the simulation result.");

    string cpuRtl = "module scalar_addw_preview(input [31:0] a, input [31:0] b, output [63:0] result);\n" +
        "wire [31:0] sum32=a+b; assign result={{32{sum32[31]}},sum32}; integer spin;\n" +
        "initial begin spin=0; while(1) spin=spin+1; end endmodule\n";
    byte[] cpuBytes = Encoding.UTF8.GetBytes(cpuRtl);
    string cpuSha = Convert.ToHexString(SHA256.HashData(cpuBytes));
    Console.WriteLine("Live CPU-limit RTL SHA-256: " + cpuSha);
    System.Diagnostics.Stopwatch cpuProbeClock = System.Diagnostics.Stopwatch.StartNew();
    IcarusWslSimulationResult cpuLimited = await new IcarusWslSimulationRun().RunBoundaryProbeAsync(
        icarusCgroupProfile, icarusDependencyProfile, icarusExperimentRoot, artifact, icarusTop,
        cpuBytes, cpuSha, probeBench, userApproved: true, cpuTimeLimitSeconds: 2);
    cpuProbeClock.Stop();
    if (cpuLimited.Status != ToolRunStatus.Blocked || cpuLimited.Checks is not null ||
        cpuLimited.Message.Contains("CW_ICARUS_SIM_PASS", StringComparison.Ordinal) || cpuProbeClock.Elapsed > TimeSpan.FromSeconds(30))
        throw new Exception("Live Icarus CPU-time limit did not stop the guest promptly or withheld a result: " +
            cpuLimited.Status + " · elapsed=" + cpuProbeClock.Elapsed + " · " + cpuLimited.Message);
    Console.WriteLine("PASS live Icarus zero-delay CPU loop stopped by test-only RLIMIT_CPU=2 s; no result admitted after bounded-host cleanup (elapsed " + cpuProbeClock.Elapsed + ").");

    if (!OperatingSystem.IsWindows())
        throw new PlatformNotSupportedException("The broad-ACL outside-include probe requires Windows and WSL.");
    IcarusWslSimulationResult outsideInclude = await IcarusOutsideIncludeProbe.RunAsync(
        icarusCgroupProfile, icarusDependencyProfile, icarusExperimentRoot, artifact, icarusTop);
    Console.WriteLine("PASS broad-ACL outside include refused after unisolated WSL nobody read control · " + outsideInclude.Message);

    IcarusWslSimulationResult icarusResult = await new IcarusWslSimulationRun().RunSampleAsync(
        icarusCgroupProfile, icarusDependencyProfile, icarusExperimentRoot, artifact, icarusTop, icarusSource, icarusSourceSha, userApproved: true);
    Console.WriteLine("Icarus sample simulation: " + icarusResult.Status + " · " + icarusResult.Message);
    Console.WriteLine("RTL SHA-256: " + (icarusResult.SourceSha256 ?? icarusSourceSha));
    Console.WriteLine("Testbench SHA-256: " + (icarusResult.TestbenchSha256 ?? "unavailable"));
    Console.WriteLine("Icarus runtime identity: " + (icarusResult.IcarusRuntimeIdentitySha256 ?? "unavailable"));
    Console.WriteLine("Checks: " + (icarusResult.Checks?.ToString() ?? "unavailable"));
    if (icarusResult.Status != ToolRunStatus.CompletedUnqualified || icarusResult.Checks != 263)
        throw new Exception("Icarus positive sample experiment failed: " + icarusResult.Message);
    return;
    }
}
