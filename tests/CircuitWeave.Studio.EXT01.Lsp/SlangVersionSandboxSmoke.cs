using System.Net;
using System.Net.Sockets;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class SlangVersionSandboxSmoke
{
    public static async Task RunAsync(string executable, string sha)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var root = Directory.CreateTempSubdirectory("cw-slang-version-probe-");
        var source = Directory.CreateDirectory(Path.Combine(root.FullName, "source"));
        var fixture = Path.Combine(source.FullName, "probe.sv");
        var sentinel = Path.Combine(root.FullName, "private.txt");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            await File.WriteAllTextAsync(sentinel, "private");
            await File.WriteAllTextAsync(fixture, sentinel + "\n" + ((IPEndPoint)listener.LocalEndpoint).Port + "\n");
            using var stage = await SlangSourceStage.CreateAsync(source.FullName, ["probe.sv"], "probe", [], new Dictionary<string, string>());
            var version = new ApprovedToolAction("version", "studio.tools.language", ["--version"], TimeSpan.FromSeconds(5), 4096);
            var unsafeAction = new ApprovedToolAction("unsafe", "studio.tools.language", ["--help"], TimeSpan.FromSeconds(5), 4096);
            var provider = new ApprovedToolProvider("slang-server", "test", sha, Path.GetDirectoryName(executable)!, executable,
                stage.Root, [version, unsafeAction]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), new WindowsSlangVersionAppContainerRunner());
            async Task<ToolExecutionReceipt> Run(ApprovedToolAction action)
            {
                var request = new StudioToolRequest(provider.Id, action.ExactArguments, stage.Root, TimeSpan.FromSeconds(5));
                bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
                return await bridge.Executor.RunDetailedAsync(request);
            }
            var inputTree = stage.CreateAppContainerInputManifest();
            var versionRequest = inputTree.Bind(new StudioToolRequest(provider.Id, version.ExactArguments, stage.Root,
                TimeSpan.FromSeconds(5)));
            bridge.ApprovalGate.ApproveOnce(versionRequest, version.Id, version.Permission);
            var result = await bridge.Executor.RunDetailedWithInputTreeAsync(versionRequest, inputTree);
            if (result.Status != ToolRunStatus.CompletedUnqualified ||
                !result.CapturedStdout.Trim().StartsWith(
                    "read=1 write=1 child=1 network=1 outside_open_error=5 outside_read_error=0",
                    StringComparison.Ordinal))
                throw new InvalidDataException("Slang version confinement probe failed: " + result.Status + " " + result.Diagnostic +
                    $" stdout=[{result.CapturedStdout}] stderr=[{result.CapturedStderr}]");
            if ((await Run(unsafeAction)).Status != ToolRunStatus.Blocked)
                throw new InvalidDataException("Unexpected slang action was accepted.");
            await stage.RequireCurrentAsync();
            Console.WriteLine("PASS slang version AppContainer denied outside read, stage write, child and loopback; other arguments blocked");
        }
        finally { listener.Stop(); File.Delete(fixture); File.Delete(sentinel); source.Delete(); root.Delete(); }
    }
}
