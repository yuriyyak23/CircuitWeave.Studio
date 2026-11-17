using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class FormatterSandboxSmoke
{
    private const string PinnedVersion = "v0.0-4298-g085eef05";

    public static async Task RunAsync(string executable, string hash)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var root = Directory.CreateTempSubdirectory("cw-format-sandbox-smoke-");
        var source = Path.Combine(root.FullName, "test.sv");
        try
        {
            await File.WriteAllTextAsync(source, "module top(input logic a, output logic y);assign y=~a;endmodule\n");
            var result = await new VeribleFormat().RunAsync(new VeriblePin(executable, PinnedVersion, hash), source, true);
            if (result.Status != ToolRunStatus.CompletedUnqualified ||
                result.Preview is null || !result.Preview.Contains("module top", StringComparison.Ordinal))
                throw new InvalidDataException("Pinned formatter positive control failed: " + result.Status + " " + result.Message + " " + result.Preview);
            Console.WriteLine("PASS pinned Verible formatted synthetic staged HDL through AppContainer");
            var unsafeAction = new ApprovedToolAction("unsafe", "hdl-format-preview",
                ["--inplace=true", "input.sv"], TimeSpan.FromSeconds(5));
            var provider = new ApprovedToolProvider("formatter-test", PinnedVersion, hash,
                Path.GetDirectoryName(executable)!, executable, root.FullName, [unsafeAction]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), new WindowsVeribleFormatAppContainerRunner());
            var request = new StudioToolRequest(provider.Id, unsafeAction.ExactArguments, root.FullName, TimeSpan.FromSeconds(5));
            bridge.ApprovalGate.ApproveOnce(request, unsafeAction.Id, unsafeAction.Permission);
            var denied = await bridge.Executor.RunDetailedAsync(request);
            if (denied.Status != ToolRunStatus.Blocked)
                throw new InvalidDataException("Formatter runner accepted an unrecognized action.");
            Console.WriteLine("PASS formatter runner refused inplace action even with a bridge grant");
        }
        finally { File.Delete(source); root.Delete(); }
    }
}
