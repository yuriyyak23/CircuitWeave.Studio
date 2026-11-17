using System.Diagnostics;
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;

internal static class FloodProbe
{
    public static async Task RunAsync(string executable, string expectedHash, string launcher, string launcherHash, bool stderrFlood)
    {
        executable = Path.GetFullPath(executable);
        var actual = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable)));
        if (!string.Equals(actual, expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Flood fixture SHA-256 mismatch.");
        var stage = Directory.CreateTempSubdirectory("cw-mxc-flood-stage-");
        try
        {
            var runner = new ResearchRunner(actual, launcher, launcherHash, Path.GetFileName(executable), "--version");
            var action = new ApprovedToolAction("flood", "studio.tools.language", [], TimeSpan.FromSeconds(15),
                maximumOutputBytesPerStream: 4096, duplex: true);
            var provider = new ApprovedToolProvider("flood-fixture", "test", actual,
                Path.GetDirectoryName(executable)!, executable, stage.FullName, [action]);
            var bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), duplexRunner: runner);
            var request = new StudioToolRequest("flood-fixture", [], stage.FullName, TimeSpan.FromSeconds(15));
            using var state = new FloodState(runner);
            bridge.ApprovalGate.ApproveOnce(request, "flood", "studio.tools.language");
            var result = await bridge.Executor.RunDuplexAsync(request, state.ReadAsync);
            var quotaObserved = stderrFlood
                ? result.Diagnostic.Contains("stderr quota", StringComparison.OrdinalIgnoreCase)
                : state.OverflowObserved;
            if (result.Status != ToolRunStatus.Blocked || !quotaObserved || state.Payload is null || !state.Payload.HasExited)
                throw new InvalidDataException("Flood was not refused or observed payload did not stop: " + result.Diagnostic);
            Console.WriteLine(stderrFlood ? "PASS real stderr flood quota and observed payload termination" :
                "PASS real stdout flood quota and observed payload termination");
        }
        finally { stage.Delete(); }
    }

    private sealed class FloodState(ResearchRunner runner) : IDisposable
    {
        public Process? Payload { get; private set; }
        public bool OverflowObserved { get; private set; }
        public async Task ReadAsync(Stream output, Stream input, CancellationToken token)
        {
            var id = await runner.PayloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            Payload = Process.GetProcessById(checked((int)id));
            _ = Payload.Handle;
            var buffer = new byte[1024];
            try { while (await output.ReadAsync(buffer, token) != 0) { } }
            catch (InvalidDataException) { OverflowObserved = true; throw; }
        }
        public void Dispose() => Payload?.Dispose();
    }
}
