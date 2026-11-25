using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class LintSandboxSmoke
{
    public static async Task RunAsync(string executable, string hash)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var root = Directory.CreateTempSubdirectory("cw-lint-probe-private-");
        var stage = Directory.CreateTempSubdirectory("cw-verible-");
        var sentinel = Path.Combine(root.FullName, "private.txt");
        var input = Path.Combine(stage.FullName, "input.sv");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            await File.WriteAllTextAsync(sentinel, "private");
            await File.WriteAllTextAsync(input, sentinel + "\n" + ((IPEndPoint)listener.LocalEndpoint).Port + "\n");
            var valid = new ApprovedToolAction("lint", "hdl-lint", ["--ruleset=default", "--rules=-module-filename",
                "--rules_config_search=false", "--autofix=no", "--lint_fatal=false", "--parse_fatal=false", "input.sv"], TimeSpan.FromSeconds(5));
            var unsafeAction = new ApprovedToolAction("unsafe", "hdl-lint", ["--autofix=patch", "input.sv"], TimeSpan.FromSeconds(5));
            var provider = new ApprovedToolProvider("lint-test", "test-sandbox", hash,
                Path.GetDirectoryName(executable)!, executable, stage.FullName, [valid, unsafeAction]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), new WindowsVeribleLintAppContainerRunner());
            var inputTree = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { ["input.sv"] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(input))) }, [""]);
            async Task<ToolExecutionReceipt> Run(ApprovedToolAction action)
            {
                var request = inputTree.Bind(new StudioToolRequest(provider.Id, action.ExactArguments, stage.FullName, TimeSpan.FromSeconds(5)));
                bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
                return await bridge.Executor.RunDetailedWithInputTreeAsync(request, inputTree);
            }
            var observed = await Run(valid);
            if (observed.Status != ToolRunStatus.CompletedUnqualified ||
                !observed.CapturedStdout.Trim().StartsWith(
                    "read=1 write=1 child=1 network=1 outside_open_error=5 outside_read_error=0",
                    StringComparison.Ordinal))
                throw new InvalidDataException("Lint confinement probe failed: " + observed.Status + " " + observed.Diagnostic);
            if ((await Run(unsafeAction)).Status != ToolRunStatus.Blocked)
                throw new InvalidDataException("Lint runner accepted autofix action.");
            Console.WriteLine("PASS lint AppContainer denied outside read, staged write and child; loopback not established; autofix refused");
        }
        finally { listener.Stop(); File.Delete(input); stage.Delete(); File.Delete(sentinel); root.Delete(); }
    }
}
