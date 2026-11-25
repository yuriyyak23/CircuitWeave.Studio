using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using Microsoft.Mxc.Sdk.V1;

// Research harness only: its policy is NOT qualified for untrusted projects.
if (!OperatingSystem.IsWindows() || args.Length is not (2 or 4 or 6 or 8))
    throw new ArgumentException("Supply server and SHA-256; optionally launcher, stdout and stderr fixtures with their SHA-256 values.");
var executable = Path.GetFullPath(args[0]);
var digest = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable)));
if (!string.Equals(digest, args[1], StringComparison.OrdinalIgnoreCase) ||
    !string.Equals(Path.GetFileName(executable), "slang-server.exe", StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Executable name or SHA-256 mismatch.");
string? launcherPath = null;
string? launcherHash = null;
if (args.Length >= 4)
{
    launcherPath = Path.GetFullPath(args[2]);
    launcherHash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(launcherPath)));
    if (!string.Equals(launcherHash, args[3], StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Launcher SHA-256 mismatch.");
}
await RunCase(false, false);
await RunCase(true, false);
await RunCase(false, true);
await RunCase(false, false, true);
await OutputQuotaProbe.RunAsync();
if (args.Length >= 6) await FloodProbe.RunAsync(args[4], args[5], launcherPath!, launcherHash!, false);
if (args.Length == 8) await FloodProbe.RunAsync(args[6], args[7], launcherPath!, launcherHash!, true);
Console.WriteLine("MXC RESEARCH PASS: synthetic navigation only; C:-only deny is bypassable on other volumes; isolation and RTL verification NOT QUALIFIED");

async Task RunCase(bool outside, bool malformed, bool wrongVersion = false)
{
    var source = Directory.CreateTempSubdirectory("cw-mxc-lsp-fixture-");
    var header = Path.Combine(source.FullName, "defs.svh");
    var leaf = Path.Combine(source.FullName, "leaf.sv");
    var top = Path.Combine(source.FullName, "top.sv");
    try
    {
        await File.WriteAllTextAsync(header, "`define WIDTH 8\n");
        await File.WriteAllTextAsync(leaf, "module leaf; endmodule\n");
        await File.WriteAllTextAsync(top, "`include \"" + (outside ? "C:/Windows/win.ini" : "defs.svh") +
            "\"\nmodule top; leaf u_leaf(); " + (malformed ? "assign broken = ; " : "") + "endmodule\n");
        using var stage = await SlangSourceStage.CreateAsync(source.FullName,
            ["defs.svh", "leaf.sv", "top.sv"], "top", [], new Dictionary<string, string>());
        var action = new ApprovedToolAction("definition", "studio.tools.language", [], TimeSpan.FromSeconds(20), duplex: true);
        var expectedVersion = wrongVersion ? "0.0.0-test-mismatch" : "0.3.1+2ad996f";
        var provider = new ApprovedToolProvider("slang-server", expectedVersion, digest,
            Path.GetDirectoryName(executable)!, executable, stage.Root, [action]);
        var runner = new ResearchRunner(digest, launcherPath, launcherHash);
        var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), duplexRunner: runner);
        var request = stage.CreateAppContainerInputManifest().Bind(
            new StudioToolRequest("slang-server", [], stage.Root, TimeSpan.FromSeconds(20)));
        var origin = new HdlExternalLocation("top.sv", 2, 14, null, stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
        var session = new SlangDefinitionSession(bridge.Executor, stage, expectedVersion, digest, new string('a', 64));
        var denied = await session.NavigateAsync(request, origin, false);
        if (denied.Receipt.Status != ToolRunStatus.Blocked || runner.StartCount != 0)
            throw new InvalidDataException("Unapproved session reached MXC.");
        bridge.ApprovalGate.ApproveOnce(request, "definition", "studio.tools.language");
        var result = await session.NavigateAsync(request, origin, false);
        if (wrongVersion)
        {
            if (result.Receipt.Status != ToolRunStatus.Blocked || result.Locations.Count != 0 || runner.StartCount != 1)
                throw new InvalidDataException("Mismatched server version was not refused after launch.");
            Console.WriteLine("PASS mismatched LSP server version refused");
            return;
        }
        if (result.Receipt.Status != ToolRunStatus.CompletedUnqualified ||
            !result.Locations.Any(x => x.FileId == "leaf.sv" && x.Line == 1 && x.Column == 8))
            throw new InvalidDataException("Synthetic definition failed: " + result.Receipt.Diagnostic);
        var includeError = result.Diagnostics.Any(x => x.Severity == "Error" && x.Message.Contains("win.ini", StringComparison.OrdinalIgnoreCase));
        if (outside != includeError) throw new InvalidDataException("Expected include diagnostic was not observed.");
        var syntaxError = result.Diagnostics.Any(x => x.Severity == "Error" && x.Location?.FileId == "top.sv" &&
            !x.DocumentVersionConfirmed);
        if (malformed && !syntaxError) throw new InvalidDataException("Expected selected-file syntax diagnostic was not observed.");
        Console.WriteLine(outside ? "PASS outside include diagnostic and navigation" : malformed ?
            "PASS invalid selected HDL diagnostic and navigation" : "PASS selected include and navigation");
        Console.WriteLine("PASS approval refusal before process launch");
        if (!outside && !malformed)
        {
            var leafOrigin = new HdlExternalLocation("leaf.sv", 1, 8, null,
                stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
            bridge.ApprovalGate.ApproveOnce(request, "definition", "studio.tools.language");
            var references = await session.NavigateAsync(request, leafOrigin, true);
            if (references.Receipt.Status != ToolRunStatus.CompletedUnqualified ||
                !references.Locations.Any(x => x.FileId == "top.sv" && x.Line == 2))
                throw new InvalidDataException("Cross-file reference was not returned in the pinned snapshot.");
            Console.WriteLine("PASS cross-file reference in selected snapshot");
            await CancellationProbe.RunAsync(bridge, request, runner);
            var launchesBeforeMutation = runner.StartCount;
            await File.AppendAllTextAsync(leaf, "// changed after snapshot\n");
            bridge.ApprovalGate.ApproveOnce(request, "definition", "studio.tools.language");
            var stale = await session.NavigateAsync(request, origin, false);
            if (stale.Receipt.Status != ToolRunStatus.Blocked || stale.Locations.Count != 0 ||
                runner.StartCount != launchesBeforeMutation)
                throw new InvalidDataException("Stale selected source reached MXC or returned a location.");
            Console.WriteLine("PASS stale source refused before process launch");
        }
    }
    finally { File.Delete(header); File.Delete(leaf); File.Delete(top); source.Delete(); }
}

sealed class ResearchRunner(string expectedHash, string? launcherPath, string? launcherHash,
    string payloadFileName = "payload.exe", string launcherMode = "--lsp") : IConfinedDuplexToolRunner
{
    public int StartCount { get; private set; }
    public uint LastProcessId { get; private set; }
    public bool UsesLauncher => launcherPath is not null;
    public TaskCompletionSource<uint> PayloadStarted { get; private set; } = NewPayloadSignal();
    public async Task RunAsync(ToolLaunchSpec launch, Func<Stream, Stream, CancellationToken, Task> session,
        CancellationToken cancellationToken)
    {
        var install = Directory.CreateTempSubdirectory("cw-mxc-probe-tool-");
        var copy = Path.Combine(install.FullName, launcherPath is null ? "slang-server.exe" : payloadFileName);
        var launcher = Path.Combine(install.FullName, "launcher.exe");
        try
        {
            File.Copy(launch.ExecutablePath, copy);
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(copy, cancellationToken))),
                expectedHash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Tool copy changed.");
            if (launcherPath is not null)
            {
                File.Copy(launcherPath, launcher);
                if (!string.Equals(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(launcher, cancellationToken))),
                    launcherHash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Launcher copy changed.");
            }
            var root = Path.GetPathRoot(launch.WorkingDirectory) ?? throw new IOException("No stage volume.");
            if (!string.Equals(root, @"C:\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("This local research test only covers the C: volume.");
            var request = new ContainerRequest("\"" + (launcherPath is null ? copy : launcher) + "\"" +
                (launcherPath is null ? "" : " " + launcherMode))
            {
                WorkingDirectory = launch.WorkingDirectory,
                Filesystem = new FilesystemPolicy { ReadonlyPaths = { install.FullName, launch.WorkingDirectory }, DeniedPaths = { root } },
                Network = new NetworkPolicy { Egress = new NetworkEgressPolicy { Default = NetworkAction.Deny },
                    Ingress = new NetworkIngressPolicy { Default = NetworkAction.Deny, HostLoopback = NetworkAction.Deny } },
                Ui = new UiPolicy { Disable = false },
                Containment = new Containment.ProcessContainer { Ui = new ProcessContainerUiPolicy { Isolation = ProcessContainerUiIsolation.Desktop } },
                TimeoutMs = 20000, InheritDefaultEnvironment = false,
                Environment = new Dictionary<string, string> { ["SYSTEMROOT"] = System.Environment.GetEnvironmentVariable("SystemRoot")!,
                    ["LOCALAPPDATA"] = launch.WorkingDirectory }
            };
            using var process = await MxcContainer.SpawnAsync(request, cancellationToken: cancellationToken);
            StartCount++;
            LastProcessId = process.Id;
            PayloadStarted = NewPayloadSignal();
            if (process.Warnings.Count != 0 || process.StandardInput is null || process.StandardOutput is null || process.StandardError is null)
                throw new IOException("MXC warnings or missing streams.");
            var stderr = DrainAsync(process.StandardError, PayloadStarted, launch.MaximumOutputBytesPerStream);
            using var stdout = new QuotaReadStream(process.StandardOutput, launch.MaximumOutputBytesPerStream);
            var work = Task.Run(() => session(stdout, process.StandardInput, cancellationToken));
            try
            {
                var completed = await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
                if (completed != work)
                    throw new TimeoutException("MXC session or stderr failed to finish within bounds.");
                await work;
            }
            finally
            {
                try { process.Kill(); } catch (InvalidOperationException) { }
                await process.WaitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
                await stderr.WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        finally { File.Delete(copy); File.Delete(launcher); install.Delete(); }
    }

    private static TaskCompletionSource<uint> NewPayloadSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task DrainAsync(Stream stream, TaskCompletionSource<uint> payload, int limit)
    {
        var buffer = new byte[4096];
        var total = 0;
        var prefix = new System.Text.StringBuilder();
        while (true)
        {
            var count = await stream.ReadAsync(buffer);
            if (count == 0) return;
            total = checked(total + count);
            if (total > limit) throw new InvalidDataException("MXC stderr quota exceeded.");
            if (!payload.Task.IsCompleted && prefix.Length < 1024)
            {
                prefix.Append(System.Text.Encoding.ASCII.GetString(buffer, 0, Math.Min(count, 1024 - prefix.Length)));
                const string marker = "CW_TEST_PAYLOAD_PID=";
                foreach (var candidate in prefix.ToString().Split('\n'))
                {
                    var line = candidate.TrimEnd('\r');
                    if (line.StartsWith(marker, StringComparison.Ordinal) &&
                        uint.TryParse(line[marker.Length..], out var id) && id != 0)
                    {
                        payload.TrySetResult(id);
                        break;
                    }
                }
            }
        }
    }
}
