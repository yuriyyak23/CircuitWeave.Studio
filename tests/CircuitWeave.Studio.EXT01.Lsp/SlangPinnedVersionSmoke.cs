using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class SlangPinnedVersionSmoke
{
    public static async Task RunAsync(string executable, string sha256)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var stage = Directory.CreateTempSubdirectory("cw-slang-");
        try
        {
            var version = new ApprovedToolAction("version", "studio.tools.language", ["--version"],
                TimeSpan.FromSeconds(10), 4096);
            var unsafeAction = new ApprovedToolAction("unsafe", "studio.tools.language", ["--help"],
                TimeSpan.FromSeconds(10), 4096);
            var provider = new ApprovedToolProvider("slang-server", "0.3.1+2ad996f", sha256,
                Path.GetDirectoryName(executable)!, executable, stage.FullName, [version, unsafeAction]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]),
                new WindowsSlangVersionAppContainerRunner());
            var manifest = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]);
            async Task<ToolExecutionReceipt> Run(ApprovedToolAction action)
            {
                var request = manifest.Bind(new StudioToolRequest(provider.Id, action.ExactArguments, stage.FullName,
                    TimeSpan.FromSeconds(10)));
                bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
                return await bridge.Executor.RunDetailedWithInputTreeAsync(request, manifest);
            }

            for (var run = 1; run <= 2; run++)
            {
                var result = await Run(version);
                if (result.Status != ToolRunStatus.CompletedUnqualified ||
                    !result.CapturedStdout.Contains("0.3.1+2ad996f", StringComparison.Ordinal) ||
                    result.CapturedStderr.Length != 0)
                    throw new InvalidDataException($"Pinned slang-server version run {run} failed: " +
                        result.Status + " " + result.Diagnostic + " " + result.CapturedStderr);
            }
            if ((await Run(unsafeAction)).Status != ToolRunStatus.Blocked)
                throw new InvalidDataException("Slang version runner accepted an unapproved process action.");
            Console.WriteLine("PASS actual pinned slang-server --version twice in AppContainer; unsafe action refused");
        }
        finally { stage.Delete(); }
    }
}
