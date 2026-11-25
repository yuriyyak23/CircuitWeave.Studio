using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.Contracts;

if (args.Length is < 2 or > 4 || (args.Length == 3 && args[2] != "--run" && args[2] != "--blocked" && args[2] != "--outside-include-probe") ||
    (args.Length == 4 && args[2] != "--pulp-common-cells" && args[2] != "--plugin-probe"))
    throw new ArgumentException("Pass yosys.exe, library directory, and optional --blocked, --run, --outside-include-probe, --pulp-common-cells <root>, or --plugin-probe <slang.so>.");

var installation = await YosysWindowsInstallation.CaptureAsync(args[0], args[1]);
if (installation.FileSha256.Count != 9 || installation.IdentitySha256.Length != 64)
    throw new Exception("Installation identity is incomplete.");
await installation.RequireCurrentAsync();
Console.WriteLine("PASS installed Windows x64 Yosys and eight DLLs: " + installation.IdentitySha256);

if (OperatingSystem.IsWindows() && args.Length == 3 && args[2] == "--blocked")
{
    var fixture = Directory.CreateTempSubdirectory("cw-yosys-refusal-");
    DirectoryInfo? versionStage = null;
    try
    {
        var source = Path.Combine(fixture.FullName, "input.sv");
        await File.WriteAllTextAsync(source, "module top; endmodule\n");
        var observed = await new YosysStructuralRun().RunAsync(installation, "0.70+368", source, "top", true);
        if (observed.Status != ToolRunStatus.Blocked || observed.Json is not null ||
            !observed.Message.Contains("outside the selected stage", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Source execution did not fail closed: " + observed.Status + " " + observed.Message);
        var multi = await new YosysMultiFileRun().RunAsync(installation, "0.70+368", fixture.FullName,
            ["input.sv"], "top", [], new Dictionary<string, string>(), true);
        if (multi.Status != ToolRunStatus.Blocked || multi.Json is not null ||
            !multi.Message.Contains("outside the selected stage", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Multifile source execution did not fail closed.");
        var argv = new[] { WindowsYosysAppContainerRunner.IdentityArgument(installation), "-Q", "-T", "-q", "-p",
            "read_verilog -sv input.sv; hierarchy -top top; proc; opt; write_json" };
        var action = new ApprovedToolAction("netlist", "yosys-structural", argv, TimeSpan.FromSeconds(20), 1024 * 1024);
        var provider = new ApprovedToolProvider("yosys", "0.70", installation.FileSha256["yosys.exe"],
            Path.GetDirectoryName(installation.ExecutablePath)!, installation.ExecutablePath, fixture.FullName, [action]);
        var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), new WindowsYosysAppContainerRunner(installation));
        byte[] directStageBytes = await File.ReadAllBytesAsync(source);
        var directStageManifest = new AppContainerInputTreeManifest(
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            { ["input.sv"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(directStageBytes)) }, [""]);
        var request = directStageManifest.Bind(new StudioToolRequest("yosys", argv, fixture.FullName, TimeSpan.FromSeconds(20)));
        bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
        var direct = await bridge.Executor.RunDetailedWithInputTreeAsync(request, directStageManifest);
        if (direct.Status != ToolRunStatus.Blocked || direct.StartedAndRunning ||
            direct.CapturedStdout.Length != 0)
            throw new Exception("Direct approved runner bypassed the source-action block.");
        Console.WriteLine("PASS approved Yosys source action is blocked before HDL execution");

        var versionArguments = new[] { WindowsYosysAppContainerRunner.IdentityArgument(installation), "-V" };
        versionStage = Directory.CreateTempSubdirectory("cw-yosys-version-");
        var versionAction = new ApprovedToolAction("version", "yosys-structural", versionArguments,
            TimeSpan.FromSeconds(20), 4096);
        var versionProvider = new ApprovedToolProvider("yosys", "0.70+368",
            installation.FileSha256["yosys.exe"], Path.GetDirectoryName(installation.ExecutablePath)!,
            installation.ExecutablePath, versionStage.FullName, [versionAction]);
        var versionBridge = new ApprovedToolBridge(new ApprovedToolRegistry([versionProvider]),
            new WindowsYosysAppContainerRunner(installation));
        var versionStagePins = new AppContainerInputTreeManifest(
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]);
        var versionRequest = versionStagePins.Bind(new StudioToolRequest("yosys", versionArguments, versionStage.FullName,
            TimeSpan.FromSeconds(20)));
        versionBridge.ApprovalGate.ApproveOnce(versionRequest, versionAction.Id, versionAction.Permission);
        var versionReceipt = await versionBridge.Executor.RunDetailedWithInputTreeAsync(versionRequest, versionStagePins);
        if (versionReceipt.Status != ToolRunStatus.CompletedUnqualified ||
            !versionReceipt.CapturedStdout.StartsWith("Yosys 0.70+368", StringComparison.Ordinal))
            throw new Exception("Pinned Yosys version action failed under install-tree lease: " +
                versionReceipt.Status + " " + versionReceipt.Diagnostic + " " + versionReceipt.CapturedStderr);
        versionBridge.ApprovalGate.ApproveOnce(versionRequest, versionAction.Id, versionAction.Permission);
        var repeatedVersionReceipt = await versionBridge.Executor.RunDetailedWithInputTreeAsync(versionRequest, versionStagePins);
        if (repeatedVersionReceipt.Status != ToolRunStatus.CompletedUnqualified ||
            !repeatedVersionReceipt.CapturedStdout.StartsWith("Yosys 0.70+368", StringComparison.Ordinal))
            throw new Exception("Repeated pinned Yosys version action failed under a fresh private stage: " +
                repeatedVersionReceipt.Status + " " + repeatedVersionReceipt.Diagnostic);
        Console.WriteLine("PASS real pinned Yosys -V repeated through 9-file, size-bounded install-tree leases; source action remains blocked");

        var injectedActions = new[]
        {
            new[] { argv[0], "-s", "hook.ys" },
            new[] { argv[0], "-m", "hook.dll" },
            new[] { argv[0], "-c", "hook.tcl" },
            new[] { argv[0], "-y", "hook.py" },
            new[] { argv[0], "-Q", "-T", "-q", "-p",
                "read_verilog -sv input.sv; hierarchy -top top; plugin -i hook" }
        };
        for (var index = 0; index < injectedActions.Length; index++)
        {
            var actionId = "injection-" + index;
            var injectedAction = new ApprovedToolAction(actionId, "yosys-structural", injectedActions[index],
                TimeSpan.FromSeconds(20), 1024 * 1024);
            var injectedProvider = new ApprovedToolProvider("yosys", "0.70",
                installation.FileSha256["yosys.exe"], Path.GetDirectoryName(installation.ExecutablePath)!,
                installation.ExecutablePath, fixture.FullName, [injectedAction]);
            var injectedBridge = new ApprovedToolBridge(new ApprovedToolRegistry([injectedProvider]),
                new WindowsYosysAppContainerRunner(installation));
            var injectedRequest = new StudioToolRequest("yosys", injectedActions[index], fixture.FullName,
                TimeSpan.FromSeconds(20));
            injectedBridge.ApprovalGate.ApproveOnce(injectedRequest, actionId, injectedAction.Permission);
            var refused = await injectedBridge.Executor.RunDetailedAsync(injectedRequest);
            if (refused.Status != ToolRunStatus.Blocked || refused.StartedAndRunning ||
                refused.CapturedStdout.Length != 0)
                throw new Exception("Yosys script/plugin injection reached process launch: " + actionId);
        }
        Console.WriteLine("PASS approved Yosys script, plugin, Tcl, Python and inline hook injection refused prelaunch");

        await YosysScriptRefusalProbe.RunAsync(installation);
    }
    finally
    {
        versionStage?.Delete();
        fixture.Delete(recursive: true);
    }
}

if (OperatingSystem.IsWindows() && args.Length == 4 && args[2] == "--plugin-probe")
    await YosysPluginProbe.RunAsync(installation, args[3]);

if (OperatingSystem.IsWindows() && args.Length == 3 && args[2] == "--outside-include-probe")
    if (await YosysOutsideIncludeProbe.RunAsync(installation)) Environment.ExitCode = 2;

if (OperatingSystem.IsWindows() && args.Length == 4 && args[2] == "--pulp-common-cells")
{
    var result = await new YosysMultiFileRun().RunAsync(installation, "0.70+368", Path.GetFullPath(args[3]),
        ["src/cc_pkg.sv", "src/cc_heaviside.sv", "src/cc_boxcar.sv"], "cc_boxcar", [],
        new Dictionary<string, string>(), true);
    Console.WriteLine("PULP Yosys status=" + result.Status + " diagnostic=" + result.Message);
    if (result.Status == ToolRunStatus.CompletedUnqualified && result.Json is not null && result.Sources is not null)
    {
        var model = new CircuitWeave.Studio.Schematic.YosysNetlistInspector().Parse(System.Text.Encoding.UTF8.GetBytes(result.Json), "cc_boxcar");
        await result.Sources.RequireCurrentAsync();
        Console.WriteLine("PULP structural result: modules=" + model.Modules.Count + " · UNQUALIFIED / verification NOT RUN");
    }
    else if (result.Status != ToolRunStatus.ProcessFailed)
        throw new Exception("Unexpected PULP probe status: " + result.Status);
}

if (OperatingSystem.IsWindows() && args.Contains("--run"))
{
    var stage = Directory.CreateTempSubdirectory("cw-yosys-");
    var source = Path.Combine(stage.FullName, "input.sv");
    try
    {
        await File.WriteAllTextAsync(source, "module top(input a,b, output y); assign y=a & b; endmodule\n");
        var argv = new[] { WindowsYosysAppContainerRunner.IdentityArgument(installation), "-Q", "-T", "-q", "-p",
            "read_verilog -sv input.sv; hierarchy -top top; proc; opt; write_json" };
        var action = new ApprovedToolAction("netlist", "yosys-structural", argv, TimeSpan.FromSeconds(20), 1024 * 1024);
        var provider = new ApprovedToolProvider("yosys", "0.70", installation.FileSha256["yosys.exe"],
            Path.GetDirectoryName(installation.ExecutablePath)!, installation.ExecutablePath, stage.FullName, [action]);
        var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), new WindowsYosysAppContainerRunner(installation));
        byte[] initialSource = await File.ReadAllBytesAsync(source);
        AppContainerInputTreeManifest initialTree = new AppContainerInputTreeManifest(
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            { ["input.sv"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(initialSource)) }, [""]);
        var request = initialTree.Bind(new StudioToolRequest("yosys", argv, stage.FullName, TimeSpan.FromSeconds(20)));
        async Task<ToolExecutionReceipt> RunApprovedAsync(StudioToolRequest selectedRequest,
            CancellationToken token = default)
        {
            byte[] currentSource = await File.ReadAllBytesAsync(source, token);
            AppContainerInputTreeManifest inputTree = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { ["input.sv"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(currentSource)) }, [""]);
            return await bridge.Executor.RunDetailedWithInputTreeAsync(selectedRequest, inputTree, token);
        }
        if ((await bridge.Executor.RunDetailedAsync(request)).Status != ToolRunStatus.Blocked)
            throw new Exception("Unapproved execution was accepted.");
        bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
        var result = await RunApprovedAsync(request);
        if (result.Status != ToolRunStatus.CompletedUnqualified || !result.CapturedStdout.Contains("\"$and\""))
            throw new Exception("Confined Yosys failed: " + result.Diagnostic + " " + result.CapturedStderr);
        Console.WriteLine("PASS real confined Yosys AND netlist through one-use approval");
        if ((await bridge.Executor.RunDetailedAsync(request)).Status != ToolRunStatus.Blocked)
            throw new Exception("Permission reused.");
        await File.WriteAllTextAsync(source, "module top(input ; endmodule\n");
        byte[] malformedSource = await File.ReadAllBytesAsync(source);
        AppContainerInputTreeManifest malformedTree = new AppContainerInputTreeManifest(
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            { ["input.sv"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(malformedSource)) }, [""]);
        StudioToolRequest malformedRequest = malformedTree.Bind(new StudioToolRequest(
            "yosys", argv, stage.FullName, TimeSpan.FromSeconds(20)));
        bridge.ApprovalGate.ApproveOnce(malformedRequest, action.Id, action.Permission);
        result = await RunApprovedAsync(malformedRequest);
        if (result.Status != ToolRunStatus.ProcessFailed) throw new Exception("Invalid source was accepted: " + result.Status);
        Console.WriteLine("PASS no permission, one-use permission and invalid HDL");
        await File.WriteAllTextAsync(source, "module top(input a,b, output y); assign y=a & b; endmodule\n");
        var service = new YosysStructuralRun();
        var denied = await service.RunAsync(installation, "0.70+368", source, "top", false);
        if (denied.Status != ToolRunStatus.Blocked) throw new Exception("Service accepted missing approval.");
        var wrongVersion = await service.RunAsync(installation, "0.0", source, "top", true);
        if (wrongVersion.Status != ToolRunStatus.Blocked) throw new Exception("Wrong Yosys version accepted.");
        var observed = await service.RunAsync(installation, "0.70+368", source, "top", true);
        if (observed.Status != ToolRunStatus.CompletedUnqualified || observed.Json is null ||
            !observed.Json.Contains("\"$and\"") || observed.SourceSha256 is null || observed.JsonSha256 is null)
            throw new Exception("Structural service failed: " + observed.Message);
        Console.WriteLine("PASS approved structural service, version pin and provenance digests");
        var leaf = Path.Combine(stage.FullName, "leaf.sv");
        var topFile = Path.Combine(stage.FullName, "top.sv");
        var includeDirectory = Directory.CreateDirectory(Path.Combine(stage.FullName, "inc"));
        var header = Path.Combine(includeDirectory.FullName, "defs.svh");
        var sourceList = Path.Combine(stage.FullName, "files.txt");
        await File.WriteAllTextAsync(header, "`define WIDTH `WIDTH_ARG\n");
        await File.WriteAllTextAsync(leaf, "`include \"defs.svh\"\nmodule leaf(input [`WIDTH-1:0] a, output [`WIDTH-1:0] y); assign y=~a; endmodule\n");
        await File.WriteAllTextAsync(topFile, "module top(input [1:0] a, output [1:0] y); leaf u(a,y); endmodule\n");
        try
        {
            await File.WriteAllTextAsync(sourceList, "inc/defs.svh\nleaf.sv\ntop.sv\n");
            var selected = await SelectedHdlPaths.FromPlainListAsync(stage.FullName, sourceList);
            using var slangStage = await SlangSourceStage.CreateAsync(stage.FullName, selected, "top", ["inc"],
                new Dictionary<string, string> { ["WIDTH_ARG"] = "2" });
            var multi = await new YosysMultiFileRun().RunAsync(installation, "0.70+368", stage.FullName,
                selected, "top", ["inc"], new Dictionary<string, string> { ["WIDTH_ARG"] = "2" }, true);
            if (multi.Status != ToolRunStatus.CompletedUnqualified || multi.Sources is null ||
                multi.Json is null || !multi.Json.Contains("\"leaf\""))
                throw new Exception("Multi-file Yosys failed: " + multi.Message);
            if (multi.Sources.SnapshotSha256 != slangStage.Workspace.Source.SnapshotDigest ||
                multi.Sources.Context.TopModule != "top" || multi.Sources.Context.Defines["WIDTH_ARG"] != "2" ||
                !multi.Sources.Context.IncludeDirectories.SequenceEqual(["inc"]))
                throw new Exception("Yosys and slang source context observations differ.");
            using var reordered = await SlangSourceStage.CreateAsync(stage.FullName, selected.Reverse().ToArray(), "top", ["inc"],
                new Dictionary<string, string> { ["WIDTH_ARG"] = "2" });
            using var changedDefine = await SlangSourceStage.CreateAsync(stage.FullName, selected, "top", ["inc"],
                new Dictionary<string, string> { ["WIDTH_ARG"] = "3" });
            if (reordered.Workspace.Source.SnapshotDigest == multi.Sources.SnapshotSha256 ||
                changedDefine.Workspace.Source.SnapshotDigest == multi.Sources.SnapshotSha256)
                throw new Exception("Changed order or define did not change source context identity.");
            Console.WriteLine("PASS cross-tool snapshot identity and order/define mismatch detection");
            var mutableFiles = selected.ToList();
            var mutableIncludes = new List<string> { "inc" };
            var mutableDefines = new Dictionary<string, string> { ["WIDTH_ARG"] = "2" };
            var pending = new YosysMultiFileRun().RunAsync(installation, "0.70+368", stage.FullName,
                mutableFiles, "top", mutableIncludes, mutableDefines, true);
            mutableFiles.Clear(); mutableFiles.Add("../untrusted.sv");
            mutableIncludes.Clear(); mutableIncludes.Add("../outside");
            mutableDefines["WIDTH_ARG"] = "2; shell";
            var captured = await pending;
            if (captured.Status != ToolRunStatus.CompletedUnqualified || captured.Sources is null ||
                captured.Sources.SnapshotSha256 != multi.Sources.SnapshotSha256)
                throw new Exception("In-flight mutable selection changed the approved source context: " + captured.Message);
            Console.WriteLine("PASS in-flight source, include and define mutation cannot alter Yosys context");
            var graph = new CircuitWeave.Studio.Schematic.YosysNetlistInspector()
                .Parse(System.Text.Encoding.UTF8.GetBytes(multi.Json), "top");
            if (graph.Modules.Count < 2) throw new Exception("Multi-file hierarchy was not displayed.");
            var topModule = graph.Modules.Single(x => x.IsTop);
            var sourceBit = topModule.Ports.Single(x => x.Vector.Name == "a").Vector.Bits[0].NumericId
                ?? throw new Exception("Expected numeric port bit.");
            var lookup = CircuitWeave.Studio.Schematic.SchematicConnectivityLayout.FindBit(topModule, sourceBit);
            if (lookup.Total < 2 || !lookup.Endpoints.Any(x => x.Contains("Port a[0]", StringComparison.Ordinal)) ||
                !lookup.Endpoints.Any(x => x.Contains("Cell u / a", StringComparison.Ordinal)))
                throw new Exception("Real Yosys lookup lost port-to-instance connectivity.");
            Console.WriteLine("PASS real multi-file Yosys module-local bit lookup");
            await multi.Sources.RequireCurrentAsync();
            using var monitor = await CircuitWeave.Studio.Schematic.External.YosysObservationMonitor.StartAsync(stage.FullName,
                multi.Sources.Files.Select(f => f.RelativePath.Replace('/', Path.DirectorySeparatorChar)).ToArray(),
                ct => multi.Sources.RequireCurrentAsync(ct));
            await File.AppendAllTextAsync(header, "// stale\n");
            if ((await monitor.Completion.WaitAsync(TimeSpan.FromSeconds(5))).Kind !=
                CircuitWeave.Studio.Schematic.External.YosysObservationCompletionKind.Stale)
                throw new Exception("Changed header did not invalidate the displayed observation.");
            try { await multi.Sources.RequireCurrentAsync(); throw new Exception("Changed header accepted."); }
            catch (InvalidDataException) { }
            var unsafePath = await new YosysMultiFileRun().RunAsync(installation, "0.70+368", stage.FullName,
                ["../evil.sv"], "top", [], new Dictionary<string, string>(), true);
            if (unsafePath.Status != ToolRunStatus.Blocked) throw new Exception("Unsafe source path accepted.");
            Console.WriteLine("PASS imported ordered list with multi-file Yosys, include, stale header and unsafe path refusal");
        }
        finally { File.Delete(leaf); File.Delete(topFile); File.Delete(header); File.Delete(sourceList); includeDirectory.Delete(); }
        using var cancelledRun = new CancellationTokenSource();
        cancelledRun.Cancel();
        if ((await service.RunAsync(installation, "0.70+368", source, "top", true, cancelledRun.Token)).Status != ToolRunStatus.Cancelled)
            throw new Exception("Cancelled service was accepted.");
        var tinyAction = new ApprovedToolAction("tiny", "yosys-structural", argv, TimeSpan.FromSeconds(20), 32);
        var tinyProvider = new ApprovedToolProvider("yosys", "0.70", installation.FileSha256["yosys.exe"],
            Path.GetDirectoryName(installation.ExecutablePath)!, installation.ExecutablePath, stage.FullName, [tinyAction]);
        var tinyBridge = new ApprovedToolBridge(new ApprovedToolRegistry([tinyProvider]), new WindowsYosysAppContainerRunner(installation));
        tinyBridge.ApprovalGate.ApproveOnce(request, tinyAction.Id, tinyAction.Permission);
        var tinyResult = await tinyBridge.Executor.RunDetailedAsync(request);
        if (tinyResult.Status != ToolRunStatus.OutputLimitExceeded) throw new Exception("Output quota was not enforced: " + tinyResult.Status);
        Console.WriteLine("PASS cancelled service and real process output quota");
        // This generated design keeps real Yosys busy without executing arbitrary scripts.
        await File.WriteAllTextAsync(source, "module top(input a, output [299999:0] y); genvar i; generate for (i=0; i<300000; i=i+1) begin: g assign y[i]=a; end endgenerate endmodule\n");
        using (var activeCancellation = new CancellationTokenSource())
        {
            bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            var running = RunApprovedAsync(request, activeCancellation.Token);
            int pid;
            try { pid = await WaitForYosysAsync(running); }
            finally { activeCancellation.Cancel(); }
            var cancelled = await running.WaitAsync(TimeSpan.FromSeconds(10));
            if (cancelled.Status != ToolRunStatus.Cancelled) throw new Exception("Active cancellation returned " + cancelled.Status + ": " + cancelled.Diagnostic);
            await RequireExitedAsync(pid);
            Console.WriteLine("PASS cancellation of observed running Yosys process");
        }
        var timedRequest = new StudioToolRequest("yosys", argv, stage.FullName, TimeSpan.FromSeconds(5));
        bridge.ApprovalGate.ApproveOnce(timedRequest, action.Id, action.Permission);
        var timedRun = RunApprovedAsync(timedRequest);
        var timedPid = await WaitForYosysAsync(timedRun);
        var timedResult = await timedRun.WaitAsync(TimeSpan.FromSeconds(12));
        if (timedResult.Status != ToolRunStatus.TimedOut) throw new Exception("Active timeout returned " + timedResult.Status + ": " + timedResult.Diagnostic);
        await RequireExitedAsync(timedPid);
        Console.WriteLine("PASS timeout of observed running Yosys process");
    }
    finally
    {
        try { File.Delete(source); stage.Delete(); }
        catch (IOException ex) { Console.Error.WriteLine("Stage cleanup failed: " + ex.Message); }
    }
}

static async Task<int> WaitForYosysAsync(Task running)
{
    var deadline = DateTime.UtcNow.AddSeconds(4);
    while (DateTime.UtcNow < deadline && !running.IsCompleted)
    {
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("yosys"))
        {
            using (process)
            {
                try
                {
                    if (!process.HasExited && process.MainModule?.FileName.Contains("cw-yosys-bin-", StringComparison.OrdinalIgnoreCase) == true)
                        return process.Id;
                }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
            }
        }
        await Task.Delay(10);
    }
    throw new Exception("Did not observe a running confined Yosys process.");
}

static async Task RequireExitedAsync(int pid)
{
    try
    {
        using var process = System.Diagnostics.Process.GetProcessById(pid);
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3));
    }
    catch (ArgumentException) { }
}

var root = Directory.CreateTempSubdirectory("cw-yosys-identity-test-");
try
{
    var exe = Path.Combine(root.FullName, "yosys.exe");
    File.Copy(args[0], exe);
    foreach (var name in installation.FileSha256.Keys.Where(x => x != "yosys.exe"))
        File.Copy(Path.Combine(args[1], name), Path.Combine(root.FullName, name));
    var copied = await YosysWindowsInstallation.CaptureAsync(exe, root.FullName);
    if (copied.IdentitySha256 != installation.IdentitySha256) throw new Exception("Identity is not portable.");
    await using (var changed = new FileStream(Path.Combine(root.FullName, "zlib1.dll"), FileMode.Append))
        await changed.WriteAsync(new byte[] { 1 });
    try { await copied.RequireCurrentAsync(); throw new Exception("Changed DLL accepted."); }
    catch (InvalidDataException ex) when (ex.Message.StartsWith("STALE", StringComparison.Ordinal)) { }
    Console.WriteLine("PASS portable identity and changed DLL rejection");
    File.Delete(Path.Combine(root.FullName, "zlib1.dll"));
    try { await copied.RequireCurrentAsync(); throw new Exception("Missing DLL accepted."); }
    catch (FileNotFoundException) { }
    Console.WriteLine("PASS missing DLL rejection");
    File.Copy(exe, Path.Combine(root.FullName, "zlib1.dll"));
    try { await YosysWindowsInstallation.CaptureAsync(exe, root.FullName); throw new Exception("EXE accepted as DLL."); }
    catch (InvalidDataException) { }
    Console.WriteLine("PASS wrong PE type rejection");
    try { await YosysWindowsInstallation.CaptureAsync(Path.Combine(root.FullName, "other.exe"), root.FullName); throw new Exception("Wrong executable name accepted."); }
    catch (ArgumentException) { }
    Console.WriteLine("PASS wrong executable name rejection");
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    try { await YosysWindowsInstallation.CaptureAsync(exe, root.FullName, cancelled.Token); throw new Exception("Cancellation ignored."); }
    catch (OperationCanceledException) { }
    Console.WriteLine("PASS cancellation");
}
finally
{
    root.Delete(recursive: true);
}
